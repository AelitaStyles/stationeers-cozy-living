// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Applies cached wood and carpet <see cref="Material"/>s onto Cozy Living items and structures,
/// keeping <see cref="ThingRenderer"/> caches in sync.
/// </summary>
internal static class CozySurfaceMaterialApplier {
	internal const string WoodMaterialPrefix = "CozyWood_";
	internal const string CarpetMaterialPrefix = "CozyCarpet_";
	internal const string TileMaterialPrefix = "CozyTile_";
	private const string PlaceholderSlotName = "Material";

	/// <summary>Applies the chosen wood finish to all decorative wood submesh slots on <paramref name="thing"/>.</summary>
	public static void ApplyWoodToStructure(Thing thing, WoodSurfaceFamily family, WoodFinish finish) {
		if (GameManager.IsBatchMode || thing == null || family == WoodSurfaceFamily.None) {
			return;
		}
		PrefabSurfaceHelper.ReplaceMatchingMaterials(thing, CozySurfaceMaterials.GetWoodMaterial(family, finish), IsWoodStructureSlot);
	}

	/// <summary>Applies the selected wood finish across all three wood panel slots on <paramref name="panels"/>.</summary>
	public static void ApplyWoodToPanels(WoodPanelItem panels) {
		if (GameManager.IsBatchMode || panels == null) {
			return;
		}
		PrefabSurfaceHelper.ReplaceMatchingMaterials(panels, CozySurfaceMaterials.GetWoodMaterial(WoodSurfaceFamily.Wall, panels.SelectedFinish), IsWoodPanelSlot);
	}

	/// <summary>Applies the default three-tone (Pine, Oak, Dark Oak) materials to the <c>ItemWoodPanels</c> prefab.</summary>
	public static void ApplyThreeToneToPanelPrefab(Thing prefab) {
		if (GameManager.IsBatchMode || prefab == null) {
			return;
		}

		Material pine = CozySurfaceMaterials.GetWoodMaterial(WoodSurfaceFamily.Wall, WoodFinish.Pine);
		Material oak = CozySurfaceMaterials.GetWoodMaterial(WoodSurfaceFamily.Wall, WoodFinish.Oak);
		Material darkOak = CozySurfaceMaterials.GetWoodMaterial(WoodSurfaceFamily.Wall, WoodFinish.DarkOak);

		foreach (MeshRenderer mr in prefab.GetComponentsInChildren<MeshRenderer>(includeInactive: true)) {
			ApplyThreeToneToRenderer(prefab, mr, pine, oak, darkOak);
		}
	}

	/// <summary>Applies the painted carpet material to all carpet submesh slots on <paramref name="thing"/>.</summary>
	public static void ApplyCarpetToStructure(Thing thing, ColorSwatch swatch) {
		if (GameManager.IsBatchMode || thing == null) {
			return;
		}
		PrefabSurfaceHelper.ReplaceMatchingMaterials(thing, CozySurfaceMaterials.GetCarpetMaterial(swatch), IsCarpetSlot);
	}

	/// <summary>Applies the painted tile material to all tile submesh slots on <paramref name="thing"/>.</summary>
	public static void ApplyTileToStructure(Thing thing, ColorSwatch swatch) {
		if (GameManager.IsBatchMode || thing == null) {
			return;
		}
		PrefabSurfaceHelper.ReplaceMatchingMaterials(thing, CozySurfaceMaterials.GetTileMaterial(swatch), IsTileSlot);
	}

	private static void ApplyThreeToneToRenderer(Thing prefab, MeshRenderer mr, Material pine, Material oak, Material darkOak) {
		if (mr == null || mr.sharedMaterials == null) {
			return;
		}

		Material[] mats = mr.sharedMaterials;
		bool changed = false;
		for (int i = 0; i < mats.Length; i++) {
			Material replacement = PrefabSurfaceHelper.StripBlenderSuffix(mats[i]?.name) switch {
				"Pine" => pine,
				"Oak" => oak,
				"Dark Oak" => darkOak,
				_ => null
			};
			if (replacement != null && mats[i] != replacement) {
				mats[i] = replacement;
				changed = true;
			}
		}

		if (changed) {
			PrefabRegistryHelper.ApplySharedMaterials(prefab, mr, mats);
		}
	}

	private static bool IsWoodStructureSlot(string name) {
		return string.Equals(name, PlaceholderSlotName, StringComparison.OrdinalIgnoreCase)
			|| string.Equals(name, "Wood", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith(WoodMaterialPrefix, StringComparison.Ordinal);
	}

	private static bool IsWoodPanelSlot(string name) {
		return string.Equals(name, "Pine", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(name, "Oak", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(name, "Dark Oak", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith(WoodMaterialPrefix, StringComparison.Ordinal);
	}

	private static bool IsCarpetSlot(string name) {
		return string.Equals(name, PlaceholderSlotName, StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith(CarpetMaterialPrefix, StringComparison.Ordinal);
	}

	private static bool IsTileSlot(string name) {
		return string.Equals(name, PlaceholderSlotName, StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith(TileMaterialPrefix, StringComparison.Ordinal);
	}
}
