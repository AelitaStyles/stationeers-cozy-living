// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Util;
using LaunchPadBooster.Utils;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Registers <c>Kit (Flooring)</c> (Wood Floor and Carpet Floor variants) and
/// <c>Kit (Decorative Walls)</c> (Wood Slab Wall and Wood Slats Wall).
/// </summary>
internal static class FlooringAndWallRegistrar {
	private const string SourceWallPrefabName = "StructureWallFlat";
	private const string SourceKitPrefabName = "ItemKitWallFlat";
	private const string PlasticSheetsPrefabName = PrefabNames.PlasticSheets;

	private readonly struct SurfaceStructureSpec {
		public readonly string PrefabName;
		public readonly string DisplayName;
		public readonly string ModelPath;
		public readonly WoodSurfaceFamily WoodFamily;
		public readonly bool IsCarpet;
		public readonly bool IsTile;

		public SurfaceStructureSpec(
			string prefabName,
			string displayName,
			string modelPath,
			WoodSurfaceFamily woodFamily,
			bool isCarpet,
			bool isTile = false
		) {
			PrefabName = prefabName;
			DisplayName = displayName;
			ModelPath = modelPath;
			WoodFamily = woodFamily;
			IsCarpet = isCarpet;
			IsTile = isTile;
		}
	}

	private static readonly SurfaceStructureSpec[] FlooringSpecs = {
		new(WoodFinishCatalog.WoodFloorPrefabName, "Wood Floor", "FlooringKit/StructureFloorFancy", WoodSurfaceFamily.Flooring, false),
		new(WoodFinishCatalog.WoodFloorEdgePrefabName, "Wood Floor (Edge)", "FlooringKit/StructureFloorFancyEdge", WoodSurfaceFamily.Flooring, false),
		new(WoodFinishCatalog.WoodFloorCornerPrefabName, "Wood Floor (Corner)", "FlooringKit/StructureFloorFancyCorner", WoodSurfaceFamily.Flooring, false),
		new(WoodFinishCatalog.WoodFloorInnerCornerPrefabName, "Wood Floor (Inner Corner)", "FlooringKit/StructureFloorFancyInnerCorner", WoodSurfaceFamily.Flooring, false),
		new(WoodFinishCatalog.CarpetFloorPrefabName, "Carpet Floor", "FlooringKit/StructureFloorFancy", WoodSurfaceFamily.None, true),
		new(WoodFinishCatalog.CarpetFloorEdgePrefabName, "Carpet Floor (Edge)", "FlooringKit/StructureFloorFancyEdge", WoodSurfaceFamily.None, true),
		new(WoodFinishCatalog.CarpetFloorCornerPrefabName, "Carpet Floor (Corner)", "FlooringKit/StructureFloorFancyCorner", WoodSurfaceFamily.None, true),
		new(WoodFinishCatalog.CarpetFloorInnerCornerPrefabName, "Carpet Floor (Inner Corner)", "FlooringKit/StructureFloorFancyInnerCorner", WoodSurfaceFamily.None, true),
		new(WoodFinishCatalog.TileFloorPrefabName, "Tile Floor", "FlooringKit/StructureFloorFancy", WoodSurfaceFamily.None, false, isTile: true)
	};

	private static readonly SurfaceStructureSpec[] DecorativeWallSpecs = {
		new(WoodFinishCatalog.WoodWallSlabPrefabName, "Wood Slab Wall", "WallKit/StructureWallWoodSlab", WoodSurfaceFamily.Wall, false),
		new(WoodFinishCatalog.WoodWallSlabMiddlePrefabName, "Wood Slab Wall (Middle)", "WallKit/StructureWallWoodSlabMiddle", WoodSurfaceFamily.Wall, false),
		new(WoodFinishCatalog.WoodWallSlabEndPrefabName, "Wood Slab Wall (End)", "WallKit/StructureWallWoodSlabEnd", WoodSurfaceFamily.Wall, false),
		new(WoodFinishCatalog.WoodWallSlatsPrefabName, "Wood Slats Wall", "WallKit/StructureWallWoodSlats", WoodSurfaceFamily.Wall, false),
		new(WoodFinishCatalog.WoodWallSlatsMiddlePrefabName, "Wood Slats Wall (Middle)", "WallKit/StructureWallWoodSlatsMiddle", WoodSurfaceFamily.Wall, false),
		new(WoodFinishCatalog.WoodWallSlatsEndPrefabName, "Wood Slats Wall (End)", "WallKit/StructureWallWoodSlatsEnd", WoodSurfaceFamily.Wall, false)
	};

	private static bool _prefabsRegistered;

	/// <summary>Registers both kits, all flooring/wall structure variants, and flat wall corner joints.</summary>
	public static void Register() {
		WallCornerJointRegistrar.Register();
		try {
			if (_prefabsRegistered
				|| Prefab.Find<Wall>(SourceWallPrefabName) == null
				|| Prefab.Find<MultiConstructor>(SourceKitPrefabName) == null) {
				return;
			}
			_prefabsRegistered = true;
			RegisterAllPrefabs();
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to register flooring and wall prefabs: {ex}");
		}
	}

	/// <summary>Re-applies localisations for flat wall corner joints after XML data files reload.</summary>
	public static void EnsureLocalizationsRegistered() => WallCornerJointRegistrar.EnsureLocalizationsRegistered();

	/// <summary>Clears registration state and cached floor UV meshes on <c>Prefab.Clear</c>.</summary>
	public static void ResetPrefabs() {
		_prefabsRegistered = false;
		WallCornerJointRegistrar.ResetPrefabs();
		WoodFloorWorldUvHelper.Reset();
	}

	private static void RegisterAllPrefabs() {
		Wall sourceWall = Prefab.Find<Wall>(SourceWallPrefabName);
		MultiConstructor sourceKit = Prefab.Find<MultiConstructor>(SourceKitPrefabName);
		Item woodPanels = Prefab.Find<Item>(WoodFinishCatalog.WoodPanelsPrefabName);
		Item plasticSheets = Prefab.Find<Item>(PlasticSheetsPrefabName);

		MultiConstructor flooringKit = RegisterKit(sourceKit, WoodFinishCatalog.FlooringKitPrefabName, "Kit (Flooring)");
		if (flooringKit != null) {
			RegisterVariants(flooringKit, sourceWall, FlooringSpecs, woodPanels, plasticSheets);
		}

		MultiConstructor wallsKit = RegisterKit(sourceKit, WoodFinishCatalog.DecorativeWallsKitPrefabName, "Kit (Decorative Walls)");
		if (wallsKit != null) {
			RegisterVariants(wallsKit, sourceWall, DecorativeWallSpecs, woodPanels, plasticSheets);
		}
	}

	private static MultiConstructor RegisterKit(MultiConstructor sourceKit, string prefabName, string displayName) {
		MultiConstructor existing = Prefab.Find<MultiConstructor>(prefabName);
		if (existing != null) {
			return existing;
		}

		MultiConstructor kit = PrefabRegistryHelper.CloneKit(sourceKit, prefabName, displayName);
		if (kit == null) {
			return null;
		}

		PrefabRegistryHelper.RegisterCraftableDynamicThing(kit, MachineTier.TierOne, sourceKit.Thumbnail);
		CozyLivingPlugin.Log?.LogInfo($"Registered {displayName} ({prefabName}).");
		return kit;
	}

	private static void RegisterVariants(
		MultiConstructor kit,
		Wall sourceWall,
		SurfaceStructureSpec[] specs,
		Item woodPanels,
		Item plasticSheets
	) {
		for (int i = 0; i < specs.Length; i++) {
			Wall variant = RegisterSingleStructure(sourceWall, specs[i], woodPanels, plasticSheets);
			if (variant != null) {
				PrefabRegistryHelper.AttachConstructable(kit, variant);
			}
		}
	}

	private static Wall RegisterSingleStructure(
		Wall sourceWall,
		SurfaceStructureSpec spec,
		Item woodPanels,
		Item plasticSheets
	) {
		Wall existing = Prefab.Find<Wall>(spec.PrefabName);
		if (existing != null) {
			return existing;
		}

		GameObject customModel = CozyAssetCatalog.LoadModel(spec.ModelPath);
		Item finishMaterial = spec.IsCarpet || spec.IsTile ? plasticSheets : woodPanels;

		Wall clone = PrefabCloneHelper.CloneDormant<Wall>(
			sourceWall,
			spec.PrefabName,
			target => FlooringAndWallModelHelper.ConfigureClone(
				target,
				sourceWall,
				spec.DisplayName,
				spec.WoodFamily,
				spec.IsCarpet,
				spec.IsTile,
				customModel,
				finishMaterial
			)
		);

		if (clone == null) {
			return null;
		}

		PrefabThumbnailRenderer.AssignRenderedThumbnail(clone, fallbackSource: sourceWall);
		PrefabRegistryHelper.RegisterStructurePrefab(clone);
		return clone;
	}
}
