// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Registers the windowless Composite Door variant (<c>StructureCompositeDoorWindowless</c>) on
/// vanilla <c>ItemKitDoor</c> and delegates diegetic integration to <see cref="WindowlessDoorModelHelper"/>.
/// </summary>
internal static class WindowlessDoorRegistrar {
	public const string PrefabName = "StructureCompositeDoorWindowless";

	private const string DoorKitPrefabName = "ItemKitDoor";
	private const string SourceDoorPrefabName = "StructureCompositeDoor";
	private const string StandardModelPath = "DoorsKit/StructureCompositeDoorWindowless";

	private static bool _prefabsRegistered;

	/// <summary>Registers the windowless Composite Door on <c>ItemKitDoor</c> and hooks Delightful Diegetics if loaded.</summary>
	public static void Register() {
		try {
			RegisterLocalizations();
			WindowlessDoorModelHelper.TryRegisterDiegeticOverride(PrefabName, SourceDoorPrefabName);

			if (_prefabsRegistered) {
				return;
			}

			MultiConstructor doorKit = Prefab.Find<MultiConstructor>(DoorKitPrefabName);
			Door source = Prefab.Find<Door>(SourceDoorPrefabName);
			if (doorKit == null || source == null) {
				return;
			}

			_prefabsRegistered = true;
			RegisterVariant(doorKit, source);
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to register Windowless Composite Door: {ex}");
		}
	}

	/// <summary>Re-applies localisation after XML data files reload.</summary>
	public static void EnsureLocalizationsRegistered() {
		try {
			RegisterLocalizations();
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to register Windowless Composite Door localisation: {ex}");
		}
	}

	/// <summary>Clears cached meshes and registration flags on <c>Prefab.Clear</c>.</summary>
	public static void ResetPrefabs() {
		_prefabsRegistered = false;
		WindowlessDoorModelHelper.Reset();
	}

	/// <summary>Unregisters the soft Delightful Diegetics override on plugin shutdown.</summary>
	public static void Shutdown() {
		WindowlessDoorModelHelper.TryUnregisterDiegeticOverride(PrefabName);
	}

	private static void RegisterLocalizations() {
		PrefabLocalization.RegisterThing(
			Animator.StringToHash(PrefabName),
			"Solid Door",
			"Windowless composite door by SKÏS.\n"
				+ CozyStationpediaRegistrar.GuideLink
		);
	}

	private static void RegisterVariant(MultiConstructor doorKit, Door source) {
		Door existing = Prefab.Find<Door>(PrefabName);
		if (existing != null) {
			PrefabRegistryHelper.AttachConstructable(doorKit, existing);
			return;
		}

		GameObject model = PrefabRegistryHelper.IsHeadless ? null : CozyAssetCatalog.LoadModel(StandardModelPath);
		Door clone = PrefabCloneHelper.CloneDormant<Door>(
			source,
			PrefabName,
			target => {
				target.CustomName = "Solid Door";
				WindowlessDoorModelHelper.ApplyWindowlessPanels(target, model, PrefabName);
			}
		);

		if (clone == null) {
			return;
		}

		PrefabThumbnailRenderer.AssignRenderedThumbnail(clone, fallbackSource: source);
		PrefabRegistryHelper.RegisterStructurePrefab(clone);
		PrefabRegistryHelper.AttachConstructable(doorKit, clone);
		CozyLivingPlugin.Log?.LogInfo($"Registered Composite Door (Windowless) ({PrefabName}) on {DoorKitPrefabName}.");
	}
}
