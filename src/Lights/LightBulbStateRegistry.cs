// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Appliances;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace CozyLiving;

/// <summary>
/// Tracks fitted <see cref="BulbTemperature"/> and <see cref="BatteryLightMode"/> per light fixture,
/// coordinates multiplayer synchronisation and late-join queues, and delegates visual updates
/// to <see cref="LightBulbVisualApplier"/>.
/// </summary>
internal static class LightBulbStateRegistry {
	/// <summary>Save-state key prefix for a fitted bulb temperature.</summary>
	public const string BulbStatePrefix = "CozyBulb:";

	/// <summary>Save-state key prefix for an explicit battery light mode.</summary>
	public const string BatteryModeStatePrefix = "CozyBatMode:";

	private static readonly ThingByteSettingStore<BulbTemperature> TemperatureStore = new(
		statePrefix: BulbStatePrefix,
		defaultValue: BulbTemperature.Default,
		isDefault: static v => v == BulbTemperature.Default,
		pack: static v => (byte)v,
		unpack: BulbTemperatureCatalog.Sanitize,
		maxJoinEntries: 65536
	);

	private static readonly Dictionary<long, BulbTemperature> PendingPackSelections = new();
	private static readonly ConcurrentDictionary<long, BatteryLightMode> BatteryModes = new();
	private static readonly MainThreadFlushQueue<long> PendingModeBroadcasts = new();

	/// <summary>Returns true when <paramref name="thing"/> is a supported structure light fixture.</summary>
	public static bool IsSupportedStructureLight(Thing thing) {
		return thing is WallLight || LightModCompat.IsSpotlight(thing);
	}

	/// <summary>Returns true when <paramref name="thing"/> is a supported non-structure light (desk lamp, flashlight, headlamp).</summary>
	public static bool IsSupportedNonStructureLight(Thing thing) {
		return thing is DeskLamp || thing is Flashlight || thing is Headlamp;
	}

	/// <summary>Returns true when <paramref name="thing"/> is any supported light fixture tracked by Cozy Living.</summary>
	public static bool IsSupportedLight(Thing thing) {
		return IsSupportedStructureLight(thing) || IsSupportedNonStructureLight(thing);
	}

	/// <summary>Classifies a supported light <see cref="Thing"/> into its compatible lamp form factor.</summary>
	public static LightFixtureKind ClassifyLightThing(Thing thing) {
		if (thing == null) {
			return LightFixtureKind.None;
		}
		if (thing is Flashlight || thing is Headlamp || LightModCompat.IsSpotlight(thing)) {
			return LightFixtureKind.Bulb;
		}
		return LightFixtureClassifier.Classify(thing.PrefabName, thing is WallLight);
	}

	/// <summary>Returns the configured default <see cref="BatteryLightMode"/> for unmodified battery lights.</summary>
	public static BatteryLightMode DefaultBatteryMode =>
		CozyLivingConfig.BatteryLightDefaultEmergency
			? BatteryLightMode.Automatic
			: BatteryLightMode.Manual;

	/// <summary>Returns the operating mode of <paramref name="batteryLight"/> (thread-safe for <c>OnPowerTick</c>).</summary>
	public static BatteryLightMode GetBatteryMode(WallLightBattery batteryLight) {
		if (batteryLight == null) {
			return DefaultBatteryMode;
		}
		return BatteryModes.TryGetValue(batteryLight.ReferenceId, out BatteryLightMode mode)
			? mode
			: DefaultBatteryMode;
	}

	/// <summary>Returns true if <paramref name="batteryLight"/> has an explicit non-default mode stored.</summary>
	public static bool HasExplicitBatteryMode(WallLightBattery batteryLight, out BatteryLightMode mode) {
		mode = DefaultBatteryMode;
		return batteryLight != null && BatteryModes.TryGetValue(batteryLight.ReferenceId, out mode);
	}

	/// <summary>Sets the operating mode of a <see cref="WallLightBattery"/> and optionally broadcasts changes to peers.</summary>
	public static void SetBatteryMode(WallLightBattery batteryLight, BatteryLightMode mode, bool broadcast) {
		if (batteryLight == null) {
			return;
		}

		BatteryLightMode sanitized = BatteryBackupLogic.Sanitize((byte)mode);
		BatteryLightMode current = GetBatteryMode(batteryLight);
		bool hadExplicit = BatteryModes.TryGetValue(batteryLight.ReferenceId, out BatteryLightMode previousExplicit);

		BatteryModes[batteryLight.ReferenceId] = sanitized;

		// Ignore idempotent writes (for example, an IC10 loop writing Mode every tick) so debounce and network traffic stay undisturbed.
		if (current == sanitized && hadExplicit && previousExplicit == sanitized) {
			return;
		}

		if (current != sanitized) {
			BatteryLightPatches.Remove(batteryLight.ReferenceId);
		}

		if (broadcast) {
			// IC10 may call this off the main thread, so the network send is deferred to FlushPendingBroadcasts.
			PendingModeBroadcasts.Enqueue(batteryLight.ReferenceId);
		}
	}

	/// <summary>Sends battery light mode changes queued by IC10 writes to multiplayer peers; call from the main thread.</summary>
	public static void FlushPendingBroadcasts() {
		if (!NetworkManager.IsServer && !NetworkManager.IsClient) {
			if (PendingModeBroadcasts.HasPending) {
				PendingModeBroadcasts.Clear();
			}
			return;
		}
		PendingModeBroadcasts.FlushAll(static referenceId => {
			if (BatteryModes.TryGetValue(referenceId, out BatteryLightMode mode)) {
				new BatteryLightModeMessage(referenceId, (byte)mode).SendToPeers();
			}
		});
	}

	/// <summary>Records a battery mode by <paramref name="referenceId"/> when the target fixture has not spawned yet.</summary>
	public static void SetStoredBatteryMode(long referenceId, BatteryLightMode mode) {
		BatteryModes[referenceId] = BatteryBackupLogic.Sanitize((byte)mode);
	}

	/// <summary>Returns a snapshot of all explicit battery light modes for join-prefix serialisation.</summary>
	public static KeyValuePair<long, BatteryLightMode>[] SnapshotBatteryModes() {
		return BatteryModes.ToArray();
	}

	/// <summary>Returns the currently fitted bulb temperature for <paramref name="thing"/>, or Default.</summary>
	public static BulbTemperature GetTemperature(Thing thing) =>
		thing != null ? TemperatureStore.Get(thing.ReferenceId) : BulbTemperature.Default;

	/// <summary>Persists any non-default bulb temperature for <paramref name="thing"/> into <paramref name="savedData"/>.</summary>
	public static void WriteTemperatureToSaveData(Thing thing, ThingSaveData savedData) {
		if (thing == null || savedData == null) {
			return;
		}
		ThingStatePersistence.Remove(savedData, BulbStatePrefix);
		TemperatureStore.WriteToSaveData(thing.ReferenceId, savedData);
	}

	/// <summary>Restores a persisted bulb temperature for <paramref name="thing"/> from <paramref name="saveData"/>.</summary>
	public static void ReadTemperatureFromSaveData(Thing thing, ThingSaveData saveData) {
		if (thing == null || saveData == null) {
			return;
		}
		TemperatureStore.ReadFromSaveData(thing.ReferenceId, saveData, (_, _) => ApplyVisuals(thing));
	}

	/// <summary>Serialises all fitted bulb temperatures to the multiplayer join suffix.</summary>
	public static void SerializeTemperatureJoinSnapshot(RocketBinaryWriter writer) =>
		TemperatureStore.SerializeJoinSnapshot(writer);

	/// <summary>Deserialises fitted bulb temperatures from the multiplayer join suffix.</summary>
	public static bool DeserializeTemperatureJoinSnapshot(RocketBinaryReader reader, Action<long, BulbTemperature> onEntry) =>
		TemperatureStore.DeserializeJoinSnapshot(reader, onEntry);

	/// <summary>Records a bulb temperature by <paramref name="referenceId"/> when the target fixture has not spawned yet.</summary>
	public static void SetStoredTemperature(long referenceId, BulbTemperature temperature) {
		TemperatureStore.SetLocal(referenceId, BulbTemperatureCatalog.Sanitize((byte)temperature));
	}

	/// <summary>
	/// Re-applies any stored bulb temperature visuals for <paramref name="thing"/> once it finishes loading.
	/// </summary>
	public static void ConsumePendingIfAny(Thing thing) {
		if (thing == null) {
			return;
		}
		if (TemperatureStore.Get(thing.ReferenceId) != BulbTemperature.Default) {
			ApplyVisuals(thing);
		}
	}

	/// <summary>
	/// Sets or clears the fitted bulb temperature on <paramref name="thing"/>, updates its light and emissive
	/// visuals on clients, and optionally broadcasts the change to multiplayer peers.
	/// </summary>
	public static void SetTemperature(Thing thing, BulbTemperature temperature, bool broadcast) {
		if (thing == null) {
			return;
		}

		BulbTemperature sanitized = BulbTemperatureCatalog.Sanitize((byte)temperature);
		TemperatureStore.SetLocal(thing.ReferenceId, sanitized);

		ApplyVisuals(thing);

		if (broadcast && (NetworkManager.IsServer || NetworkManager.IsClient)) {
			new LightBulbSyncMessage(thing.ReferenceId, (byte)sanitized).SendToPeers();
		}
	}

	/// <summary>
	/// Records a <see cref="LightBulbPack"/> selection received before the pack has finished spawning on a client.
	/// </summary>
	public static void SetPendingPackSelection(long referenceId, BulbTemperature temperature) {
		PendingPackSelections[referenceId] = BulbTemperatureCatalog.SanitizePackSelection((byte)temperature);
	}

	/// <summary>
	/// Applies any pending network selection for <paramref name="pack"/> once it finishes loading.
	/// </summary>
	public static void ConsumePendingPackSelection(LightBulbPack pack) {
		if (pack == null) {
			return;
		}
		if (PendingPackSelections.TryGetValue(pack.ReferenceId, out BulbTemperature pending)) {
			PendingPackSelections.Remove(pack.ReferenceId);
			pack.SetSelectedTemperature(pending, broadcast: false);
		}
	}

	/// <summary>Removes any pending network selection for a destroyed <see cref="LightBulbPack"/>.</summary>
	public static void RemovePack(long referenceId) {
		PendingPackSelections.Remove(referenceId);
	}

	/// <summary>Removes tracking state for a destroyed light.</summary>
	public static void Remove(long referenceId) {
		TemperatureStore.Remove(referenceId);
		BatteryModes.TryRemove(referenceId, out _);
		BatteryLightPatches.Remove(referenceId);
	}

	/// <summary>Clears all per-world fitted bulb state on <c>WorldManager.ClearWorld</c>.</summary>
	public static void ClearSessionState() {
		TemperatureStore.Clear();
		PendingPackSelections.Clear();
		BatteryModes.Clear();
		PendingModeBroadcasts.Clear();
	}

	/// <summary>Recomputes and applies light colours and emissive materials for <paramref name="thing"/> from its fitted bulb.</summary>
	public static void ApplyVisuals(Thing thing) {
		LightBulbVisualApplier.ApplyVisuals(thing, GetTemperature(thing));
	}

	/// <summary>Re-applies the fitted bulb's light colour to <paramref name="thing"/> when a non-default bulb is fitted.</summary>
	public static void ReapplyLightColors(Thing thing) {
		BulbTemperature temp = GetTemperature(thing);
		if (temp != BulbTemperature.Default) {
			LightBulbVisualApplier.ApplyLightColorsOnly(thing, temp);
		}
	}
}
