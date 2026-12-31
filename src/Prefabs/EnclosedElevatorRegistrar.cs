// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Registers Cozy Living's Enclosed Elevator carriage (<c>CozyElevatorCarriage</c>) and
/// two level variants (<c>StructureCozyElevatorLevel</c>, <c>StructureCozyElevatorLevelCabled</c>)
/// directly onto the vanilla <c>ItemKitElevator</c> so they share vanilla elevator shafts.
/// </summary>
internal static class EnclosedElevatorRegistrar {
	public const string CarriagePrefabName = "CozyElevatorCarriage";
	public const string LevelPrefabName = "StructureCozyElevatorLevel";
	public const string LevelCabledPrefabName = "StructureCozyElevatorLevelCabled";

	private const string ElevatorKitPrefabName = "ItemKitElevator";
	private const string VanillaCarriageName = "ElevatorCarrage";
	private const string VanillaLevelName = "StructureElevatorLevelIndustrial";
	private const string VanillaLevelCabledName = "StructureElevatorLevelFront";

	private static bool _prefabsRegistered;

	/// <summary>Registers the enclosed carriage and both level prefabs on <c>ItemKitElevator</c>.</summary>
	public static void Register() {
		try {
			RegisterLocalizations();

			if (_prefabsRegistered) {
				return;
			}

			MultiConstructor elevatorKit = Prefab.Find<MultiConstructor>(ElevatorKitPrefabName);
			if (elevatorKit == null) {
				return;
			}

			_prefabsRegistered = true;
			ElevatorCarrage carriage = RegisterCarriagePrefab();
			if (carriage == null) {
				return;
			}

			RegisterLevelVariant(
				elevatorKit,
				VanillaLevelName,
				LevelPrefabName,
				"Enclosed Elevator Level",
				"EnclosedElevator/StructureElevatorLevel",
				carriage
			);

			RegisterLevelVariant(
				elevatorKit,
				VanillaLevelCabledName,
				LevelCabledPrefabName,
				"Enclosed Elevator Level (Cabled)",
				"EnclosedElevator/StructureElevatorLevelCabled",
				carriage
			);
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to register Enclosed Elevator prefabs: {ex}");
		}
	}

	/// <summary>Re-applies localisation after XML data files reload.</summary>
	public static void EnsureLocalizationsRegistered() {
		try {
			RegisterLocalizations();
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to register Enclosed Elevator localisations: {ex}");
		}
	}

	/// <summary>Clears registration state on <c>Prefab.Clear</c>.</summary>
	public static void ResetPrefabs() {
		_prefabsRegistered = false;
	}

	private static void RegisterLocalizations() {
		PrefabLocalization.RegisterThing(
			Animator.StringToHash(CarriagePrefabName),
			"Enclosed Elevator Carriage",
			"Two-door enclosed lift carriage with interior lighting.\n"
				+ CozyStationpediaRegistrar.GuideLink
		);
		PrefabLocalization.RegisterThing(
			Animator.StringToHash(LevelPrefabName),
			"Enclosed Elevator Level",
			"Two-door enclosed lift landing by SKÏS. Fits standard elevator shafts.\n"
				+ CozyStationpediaRegistrar.GuideLink
		);
		PrefabLocalization.RegisterThing(
			Animator.StringToHash(LevelCabledPrefabName),
			"Enclosed Elevator Level (Cabled)",
			"Two-door enclosed lift landing with power and data conduit. Fits standard elevator shafts.\n"
				+ CozyStationpediaRegistrar.GuideLink
		);
	}

	private static ElevatorCarrage RegisterCarriagePrefab() {
		ElevatorCarrage existing = Prefab.Find<ElevatorCarrage>(CarriagePrefabName);
		if (existing != null) {
			return existing;
		}

		ElevatorCarrage source = Prefab.Find<ElevatorCarrage>(VanillaCarriageName);
		if (source == null) {
			CozyLivingPlugin.Log?.LogWarning($"Could not find {VanillaCarriageName}; skipping Enclosed Elevator.");
			return null;
		}

		GameObject customModel = CozyAssetCatalog.LoadModel("EnclosedElevator/ElevatorCarriage", "ElevatorCarriage");
		ElevatorCarrage clone = PrefabCloneHelper.CloneDormant<ElevatorCarrage>(
			source,
			CarriagePrefabName,
			target => {
				target.CustomName = "Enclosed Elevator Carriage";
				EnclosedElevatorModelHelper.BindCarriageModel(target, source, customModel);
			}
		);

		if (clone == null) {
			return null;
		}

		Prefab.RegisterExisting(clone);
		PrefabRegistryHelper.RegisterSourcePrefab(clone);
		CozyLivingPlugin.Log?.LogInfo($"Registered Enclosed Elevator Carriage ({CarriagePrefabName}).");
		return clone;
	}

	private static void RegisterLevelVariant(
		MultiConstructor elevatorKit,
		string sourcePrefabName,
		string prefabName,
		string displayName,
		string modelPath,
		ElevatorCarrage carriage
	) {
		ElevatorLevel existing = Prefab.Find<ElevatorLevel>(prefabName);
		if (existing != null) {
			PrefabRegistryHelper.AttachConstructable(elevatorKit, existing);
			return;
		}

		ElevatorLevel source = Prefab.Find<ElevatorLevel>(sourcePrefabName);
		if (source == null) {
			CozyLivingPlugin.Log?.LogWarning($"Could not find {sourcePrefabName}; skipping {prefabName}.");
			return;
		}

		GameObject customModel = CozyAssetCatalog.LoadModel(modelPath);
		ElevatorLevel clone = PrefabCloneHelper.CloneDormant<ElevatorLevel>(
			source,
			prefabName,
			target => {
				target.CustomName = displayName;
				target.CarragePrefab = carriage;
				target.CanCreateCarrage = true;
				EnclosedElevatorModelHelper.BindLevelModel(target, source, customModel);
			}
		);

		if (clone == null) {
			return;
		}

		PrefabThumbnailRenderer.AssignRenderedThumbnail(clone, fallbackSource: source);
		PrefabRegistryHelper.RegisterStructurePrefab(clone);
		PrefabRegistryHelper.AttachConstructable(elevatorKit, clone);
		CozyLivingPlugin.Log?.LogInfo($"Registered {displayName} ({prefabName}) on {ElevatorKitPrefabName}.");
	}
}
