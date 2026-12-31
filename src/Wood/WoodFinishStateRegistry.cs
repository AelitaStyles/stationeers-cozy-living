// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace CozyLiving;

/// <summary>
/// Tracks per-structure <see cref="WoodFinish"/> selections for Cozy Living wood floors,
/// decorative walls, and wooden pendant lights, applies surface materials, and syncs across peers.
/// </summary>
internal static class WoodFinishStateRegistry {
	/// <summary>Save-state key prefix for an explicit wood finish.</summary>
	public const string WoodFinishStatePrefix = "CozyWood:";

	private static readonly ThingByteSettingStore<WoodFinish> FinishStore = new(
		statePrefix: WoodFinishStatePrefix,
		defaultValue: WoodFinishCatalog.DefaultFinish,
		isDefault: static v => v == WoodFinishCatalog.DefaultFinish,
		pack: static v => (byte)v,
		unpack: WoodFinishCatalog.Sanitize,
		maxJoinEntries: 65536
	);

	private static readonly Dictionary<long, WoodFinish> PendingPanelSelections = new();

	/// <summary>Returns the current wood finish for <paramref name="thing"/>, or <see cref="WoodFinishCatalog.DefaultFinish"/>.</summary>
	public static WoodFinish GetFinish(Thing thing) =>
		thing != null ? FinishStore.Get(thing.ReferenceId) : WoodFinishCatalog.DefaultFinish;

	/// <summary>Sets the wood finish on <paramref name="thing"/>, updates its materials, and optionally syncs to peers.</summary>
	public static void SetFinish(Thing thing, WoodFinish finish, bool broadcast) {
		if (thing == null) {
			return;
		}

		WoodFinish sanitized = WoodFinishCatalog.Sanitize((byte)finish);
		FinishStore.SetLocal(thing.ReferenceId, sanitized);
		ApplyVisuals(thing, sanitized);

		if (broadcast && (NetworkManager.IsServer || NetworkManager.IsClient)) {
			new WoodFinishSyncMessage(thing.ReferenceId, (byte)sanitized).SendToPeers();
		}
	}

	/// <summary>Persists any non-default wood finish for <paramref name="thing"/> into <paramref name="savedData"/>.</summary>
	public static void WriteToSaveData(Thing thing, ThingSaveData savedData) {
		if (thing == null || savedData == null) {
			return;
		}
		ThingStatePersistence.Remove(savedData, WoodFinishStatePrefix);
		FinishStore.WriteToSaveData(thing.ReferenceId, savedData);
	}

	/// <summary>Restores a persisted wood finish for <paramref name="thing"/> from <paramref name="saveData"/>.</summary>
	public static void ReadFromSaveData(Thing thing, ThingSaveData saveData) {
		if (thing == null || saveData == null) {
			return;
		}
		FinishStore.ReadFromSaveData(thing.ReferenceId, saveData, (_, finish) => ApplyVisuals(thing, finish));
	}

	/// <summary>Serialises all non-default wood finishes to the multiplayer join suffix.</summary>
	public static void SerializeJoinSnapshot(RocketBinaryWriter writer) =>
		FinishStore.SerializeJoinSnapshot(writer);

	/// <summary>Deserialises wood finishes from the multiplayer join suffix and hydrates live structures immediately.</summary>
	public static bool DeserializeJoinSnapshot(RocketBinaryReader reader) =>
		FinishStore.DeserializeJoinSnapshot(reader, static (refId, finish) => ApplyNetworkFinish(refId, finish));

	/// <summary>Applies a wood finish received over the network, hydrating immediately if the structure is already spawned.</summary>
	public static void ApplyNetworkFinish(long referenceId, WoodFinish finish) {
		WoodFinish sanitized = WoodFinishCatalog.Sanitize((byte)finish);
		if (ThingLifetime.TryFindAlive(referenceId, out Thing thing)) {
			SetFinish(thing, sanitized, broadcast: false);
		} else {
			FinishStore.SetLocal(referenceId, sanitized);
		}
	}

	/// <summary>Re-applies any stored wood finish visuals to <paramref name="thing"/> once loaded.</summary>
	public static void ConsumePendingIfAny(Thing thing) {
		if (thing == null) {
			return;
		}
		WoodFinish stored = FinishStore.Get(thing.ReferenceId);
		if (stored != WoodFinishCatalog.DefaultFinish) {
			ApplyVisuals(thing, stored);
		}
	}

	/// <summary>Applies <paramref name="finish"/> to <paramref name="thing"/> when it belongs to a wood surface family.</summary>
	public static void ApplyVisuals(Thing thing, WoodFinish? overrideFinish = null) {
		if (GameManager.IsBatchMode || thing == null) {
			return;
		}
		WoodSurfaceFamily family = WoodFinishCatalog.ClassifyWoodSurface(thing.PrefabName);
		if (family == WoodSurfaceFamily.None) {
			return;
		}
		CozySurfaceMaterialApplier.ApplyWoodToStructure(thing, family, overrideFinish ?? GetFinish(thing));
	}

	/// <summary>Records a wood panel selection received before the item spawned.</summary>
	public static void SetPendingPanelSelection(long referenceId, WoodFinish finish) {
		PendingPanelSelections[referenceId] = WoodFinishCatalog.Sanitize((byte)finish);
	}

	/// <summary>Consumes any pending wood panel selection for <paramref name="referenceId"/>.</summary>
	public static bool TryConsumePendingPanelSelection(long referenceId, out WoodFinish finish) {
		if (PendingPanelSelections.TryGetValue(referenceId, out finish)) {
			PendingPanelSelections.Remove(referenceId);
			return true;
		}
		finish = WoodFinishCatalog.DefaultFinish;
		return false;
	}

	/// <summary>Removes any pending network selection for a destroyed <see cref="WoodPanelItem"/>.</summary>
	public static void RemovePanel(long referenceId) {
		PendingPanelSelections.Remove(referenceId);
	}

	/// <summary>Removes tracked state for a destroyed structure.</summary>
	public static void Remove(long referenceId) {
		FinishStore.Remove(referenceId);
		PendingPanelSelections.Remove(referenceId);
	}

	/// <summary>Clears all per-world wood finish and corner joint state on <c>WorldManager.ClearWorld</c>.</summary>
	public static void ClearSessionState() {
		FinishStore.Clear();
		PendingPanelSelections.Clear();
		WallCornerJoint.ClearSessionState();
	}
}
