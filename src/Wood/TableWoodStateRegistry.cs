// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace CozyLiving;

/// <summary>
/// Tracks optional Cozy Living wood tabletop finishes applied to vanilla <see cref="Table"/>
/// structures (defaulting to <see cref="NoWood"/> so unmodified vanilla tables remain painted).
/// </summary>
internal static class TableWoodStateRegistry {
	/// <summary>Save-state key prefix for a vanilla table's fitted wood tabletop finish.</summary>
	public const string SaveStatePrefix = "CozyTableWood:";

	/// <summary>Sentinel byte representing a standard non-wood vanilla tabletop.</summary>
	public const byte NoWood = byte.MaxValue;

	private static readonly ThingByteSettingStore<byte> Store = new(
		statePrefix: SaveStatePrefix,
		defaultValue: NoWood,
		isDefault: static v => v == NoWood,
		pack: static v => v,
		unpack: SanitizeRaw,
		maxJoinEntries: 65536
	);

	/// <summary>Sanitises a persisted or network-received raw tabletop finish byte.</summary>
	public static byte SanitizeRaw(byte raw) =>
		raw < WoodFinishCatalog.All.Count ? raw : NoWood;

	/// <summary>Returns <c>true</c> when <paramref name="thing"/> currently has a wood tabletop applied.</summary>
	public static bool HasWood(Thing thing) =>
		thing != null && Store.Get(thing.ReferenceId) != NoWood;

	/// <summary>Gets the fitted <see cref="WoodFinish"/> for <paramref name="thing"/> if one is applied.</summary>
	public static bool TryGetFinish(Thing thing, out WoodFinish finish) {
		if (thing != null) {
			byte raw = Store.Get(thing.ReferenceId);
			if (raw != NoWood) {
				finish = WoodFinishCatalog.Sanitize(raw);
				return true;
			}
		}
		finish = WoodFinishCatalog.DefaultFinish;
		return false;
	}

	/// <summary>Applies a wood finish to a vanilla table's tabletop, refreshes visuals, and optionally broadcasts.</summary>
	public static void SetFinish(Thing table, WoodFinish finish, bool broadcast) {
		if (table == null) {
			return;
		}
		byte raw = (byte)WoodFinishCatalog.Sanitize((byte)finish);
		SetRaw(table, raw, broadcast, notifyVisuals: true);
	}

	/// <summary>Clears any wood tabletop finish from <paramref name="table"/>, returning it to painted/vanilla visuals.</summary>
	public static void ClearFinish(Thing table, bool broadcast, bool notifyVisuals = true) {
		if (table == null) {
			return;
		}
		SetRaw(table, NoWood, broadcast, notifyVisuals);
	}

	/// <summary>Applies a tabletop finish byte received over multiplayer.</summary>
	public static void ApplyNetworkRaw(long referenceId, byte raw) {
		byte sanitized = SanitizeRaw(raw);
		if (ThingLifetime.TryFindAlive(referenceId, out Thing thing)) {
			SetRaw(thing, sanitized, broadcast: false, notifyVisuals: true);
		} else {
			Store.SetLocal(referenceId, sanitized);
		}
	}

	/// <summary>Persists any non-default wood tabletop finish for <paramref name="table"/> into <paramref name="savedData"/>.</summary>
	public static void WriteToSaveData(Thing table, ThingSaveData savedData) {
		if (table == null || savedData == null) {
			return;
		}
		ThingStatePersistence.Remove(savedData, SaveStatePrefix);
		Store.WriteToSaveData(table.ReferenceId, savedData);
	}

	/// <summary>Restores a persisted wood tabletop finish for <paramref name="table"/> from <paramref name="saveData"/>.</summary>
	public static void ReadFromSaveData(Thing table, ThingSaveData saveData) {
		if (table == null || saveData == null) {
			return;
		}
		Store.ReadFromSaveData(table.ReferenceId, saveData, (_, _) => RefreshVisuals(table));
	}

	/// <summary>Serialises all wooden tabletop states into the join suffix.</summary>
	public static void SerializeJoinSnapshot(RocketBinaryWriter writer) =>
		Store.SerializeJoinSnapshot(writer);

	/// <summary>Deserialises wooden tabletop states from the join suffix and hydrates live tables.</summary>
	public static bool DeserializeJoinSnapshot(RocketBinaryReader reader) =>
		Store.DeserializeJoinSnapshot(reader, static (refId, raw) => ApplyNetworkRaw(refId, raw));

	/// <summary>Re-applies wood tabletop or frame visuals if <paramref name="furniture"/> has a stored finish.</summary>
	public static void RefreshVisuals(Thing furniture) {
		if (GameManager.IsBatchMode || furniture == null || furniture.IsCursor || !WoodFinishCatalog.IsVanillaWoodFurniture(furniture.PrefabName)) {
			return;
		}
		if (SprayerMkIITableCompat.TryNotifyVisualsChanged(furniture)) {
			return;
		}
		TableWoodVisuals.ApplyOrRestore(furniture);
	}

	/// <summary>Removes tracked state for a destroyed table.</summary>
	public static void Remove(long referenceId) => Store.Remove(referenceId);

	/// <summary>Clears all per-world tabletop wood states on world unload.</summary>
	public static void ClearSessionState() => Store.Clear();

	private static void SetRaw(Thing table, byte raw, bool broadcast, bool notifyVisuals) {
		byte sanitized = SanitizeRaw(raw);
		Store.SetLocal(table.ReferenceId, sanitized);
		if (notifyVisuals) {
			RefreshVisuals(table);
		}
		if (broadcast && (NetworkManager.IsServer || NetworkManager.IsClient)) {
			new TableWoodSyncMessage(table.ReferenceId, sanitized).SendToPeers();
		}
	}
}
