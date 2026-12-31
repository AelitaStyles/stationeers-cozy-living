// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Registers 13 cm 3-way corner joint caps (Square, Round, Triangle, and Triangle Flat)
/// cloned from the vanilla <see cref="WallPillar"/> flat corner pieces and attaches them
/// to vanilla <c>ItemKitWallFlat</c> (<c>Kit (Flat Wall)</c>).
/// </summary>
internal static class WallCornerJointRegistrar {
	private const string FlatWallKitPrefabName = "ItemKitWallFlat";

	private readonly struct CornerJointSpec {
		public readonly string PrefabName;
		public readonly string DisplayName;
		public readonly string Description;
		public readonly string SourcePrefabName;
		public readonly string ModelPath;

		public CornerJointSpec(
			string prefabName,
			string displayName,
			string description,
			string sourcePrefabName,
			string modelPath
		) {
			PrefabName = prefabName;
			DisplayName = displayName;
			Description = description;
			SourcePrefabName = sourcePrefabName;
			ModelPath = modelPath;
		}
	}

	private static readonly CornerJointSpec[] Specs = {
		new(
			"StructureWallFlatCornerJointSquare",
			"Wall (Flat Corner Joint Square)",
			"Corner joint cap for meeting Wall (Flat Corner Square) pieces.\n"
				+ CozyStationpediaRegistrar.GuideLink,
			"StructureWallFlatCornerSquare",
			"WallCornerKit/StructureWallFlatCornerJointSquare"
		),
		new(
			"StructureWallFlatCornerJointRound",
			"Wall (Flat Corner Joint Round)",
			"Corner joint cap for meeting Wall (Flat Corner Round) pieces.\n"
				+ CozyStationpediaRegistrar.GuideLink,
			"StructureWallFlatCornerRound",
			"WallCornerKit/StructureWallFlatCornerJointRound"
		),
		new(
			"StructureWallFlatCornerJointTriangle",
			"Wall (Flat Corner Joint Triangle)",
			"Corner joint cap for meeting Wall (Flat Corner Triangle) pieces.\n"
				+ CozyStationpediaRegistrar.GuideLink,
			"StructureWallFlatCornerTriangle",
			"WallCornerKit/StructureWallFlatCornerJointTriangle"
		),
		new(
			"StructureWallFlatCornerJointTriangleFlat",
			"Wall (Flat Corner Joint Triangle Flat)",
			"Corner joint cap for meeting Wall (Flat Corner Triangle Flat) pieces.\n"
				+ CozyStationpediaRegistrar.GuideLink,
			"StructureWallFlatCornerTriangleFlat",
			"WallCornerKit/StructureWallFlatCornerJointTriangleFlat"
		)
	};

	private static bool _prefabsRegistered;

	/// <summary>Registers all four flat wall corner joint prefabs on <c>ItemKitWallFlat</c>.</summary>
	public static void Register() {
		try {
			RegisterLocalizations();
			if (_prefabsRegistered) {
				return;
			}

			MultiConstructor flatWallKit = Prefab.Find<MultiConstructor>(FlatWallKitPrefabName);
			if (flatWallKit == null || Prefab.Find<WallPillar>(Specs[0].SourcePrefabName) == null) {
				return;
			}

			_prefabsRegistered = true;
			int count = 0;
			for (int i = 0; i < Specs.Length; i++) {
				if (RegisterVariant(flatWallKit, Specs[i])) {
					count++;
				}
			}

			CozyLivingPlugin.Log?.LogInfo($"Registered {count} Flat Wall corner joint variants on {FlatWallKitPrefabName}.");
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to register Flat Wall corner joints: {ex}");
		}
	}

	/// <summary>Re-applies localisations after XML data files reload.</summary>
	public static void EnsureLocalizationsRegistered() {
		try {
			RegisterLocalizations();
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to register Flat Wall corner joint localisations: {ex}");
		}
	}

	/// <summary>Clears registration state and destroys cloned joint meshes on <c>Prefab.Clear</c>.</summary>
	public static void ResetPrefabs() {
		_prefabsRegistered = false;
		WallCornerJointModelHelper.Reset();
	}

	private static void RegisterLocalizations() {
		for (int i = 0; i < Specs.Length; i++) {
			CornerJointSpec spec = Specs[i];
			PrefabLocalization.RegisterThing(
				Animator.StringToHash(spec.PrefabName),
				spec.DisplayName,
				spec.Description
			);
		}
	}

	private static bool RegisterVariant(MultiConstructor flatWallKit, CornerJointSpec spec) {
		WallCornerJoint existing = Prefab.Find<WallCornerJoint>(spec.PrefabName);
		if (existing != null) {
			PrefabRegistryHelper.AttachConstructable(flatWallKit, existing);
			return true;
		}

		WallPillar source = Prefab.Find<WallPillar>(spec.SourcePrefabName);
		if (source == null) {
			return false;
		}

		WallCornerJoint clone = PrefabCloneHelper.CloneDormantWithSwap<WallPillar, WallCornerJoint>(
			source,
			spec.PrefabName,
			target => WallCornerJointModelHelper.ConfigureJoint(target, spec.PrefabName, spec.DisplayName, spec.ModelPath)
		);
		if (clone == null) {
			return false;
		}

		PrefabRegistryHelper.RegisterStructurePrefab(clone);
		PrefabThumbnailRenderer.AssignRenderedThumbnail(clone, fallbackSource: source);
		PrefabRegistryHelper.AttachConstructable(flatWallKit, clone);
		return true;
	}
}
