// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Util;
using Reagents;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Registers localisation and Tier 1 Autolathe recipes for Wood Panels, Kit (Flooring),
/// Kit (Decorative Walls), and all their constructable variants.
/// </summary>
internal static class CozyAutolatheRecipeRegistrar {
	/// <summary>Registers display names and Stationpedia descriptions for all wood/flooring/wall prefabs.</summary>
	public static void RegisterLocalizations() {
		Register(
			WoodFinishCatalog.WoodPanelsPrefabName,
			"Wood Panels",
			"Synthetic timber panelling by SKÏS for wood floors, decorative walls, counters, wooden pendants, and standard SKÏS tables. Scroll or right-click to pick Pine, Oak, or Dark Oak."
		);
		Register(
			WoodFinishCatalog.FlooringKitPrefabName,
			"Kit (Flooring)",
			"SKÏS flooring kit for Wood, Carpet, and Tile floors. Finish wood with Wood Panels; finish carpet or tile with Plastic Sheets."
		);
		Register(
			WoodFinishCatalog.DecorativeWallsKitPrefabName,
			"Kit (Decorative Walls)",
			"SKÏS wall cladding kit for Wood Slab and Wood Slats walls. Finish with Wood Panels."
		);

		Register(WoodFinishCatalog.WoodFloorPrefabName, "Wood Floor", "Wood flooring. Finish or clad with Wood Panels.");
		Register(WoodFinishCatalog.WoodFloorEdgePrefabName, "Wood Floor (Edge)", "Edged wood flooring. Finish or clad with Wood Panels.");
		Register(WoodFinishCatalog.WoodFloorCornerPrefabName, "Wood Floor (Corner)", "Outer corner wood flooring. Finish or clad with Wood Panels.");
		Register(WoodFinishCatalog.WoodFloorInnerCornerPrefabName, "Wood Floor (Inner Corner)", "Inner corner wood flooring. Finish or clad with Wood Panels.");

		Register(WoodFinishCatalog.CarpetFloorPrefabName, "Carpet Floor", "Carpet flooring. Finish with Plastic Sheets; paintable.");
		Register(WoodFinishCatalog.CarpetFloorEdgePrefabName, "Carpet Floor (Edge)", "Edged carpet flooring. Finish with Plastic Sheets; paintable.");
		Register(WoodFinishCatalog.CarpetFloorCornerPrefabName, "Carpet Floor (Corner)", "Outer corner carpet flooring. Finish with Plastic Sheets; paintable.");
		Register(WoodFinishCatalog.CarpetFloorInnerCornerPrefabName, "Carpet Floor (Inner Corner)", "Inner corner carpet flooring. Finish with Plastic Sheets; paintable.");
		Register(WoodFinishCatalog.TileFloorPrefabName, "Tile Floor", "Ceramic tile flooring. Finish with Plastic Sheets; paintable.");

		Register(WoodFinishCatalog.WoodWallSlabPrefabName, "Wood Slab Wall", "Solid wood wall panel. Finish or clad with Wood Panels.");
		Register(WoodFinishCatalog.WoodWallSlabMiddlePrefabName, "Wood Slab Wall (Middle)", "Full-width wood slab wall for continuous runs. Finish or clad with Wood Panels.");
		Register(WoodFinishCatalog.WoodWallSlabEndPrefabName, "Wood Slab Wall (End)", "End-piece wood slab wall; roll 180 deg for the opposite side. Finish or clad with Wood Panels.");
		Register(WoodFinishCatalog.WoodWallSlatsPrefabName, "Wood Slats Wall", "Slatted wood wall panel. Finish or clad with Wood Panels.");
		Register(WoodFinishCatalog.WoodWallSlatsMiddlePrefabName, "Wood Slats Wall (Middle)", "Full-width slatted wood wall for continuous runs. Finish or clad with Wood Panels.");
		Register(WoodFinishCatalog.WoodWallSlatsEndPrefabName, "Wood Slats Wall (End)", "End-piece slatted wood wall; roll 180 deg for the opposite side. Finish or clad with Wood Panels.");
	}

	/// <summary>Injects Tier 1 Autolathe recipes for Wood Panels, Kit (Flooring), and Kit (Decorative Walls).</summary>
	public static void RegisterRecipes() {
		DynamicThingRecipeComparable target = Autolathe.RecipeComparable;
		if (target == null) {
			return;
		}

		bool anyAdded = false;
		anyAdded |= PrefabRecipeHelper.TryInjectRecipe(
			target,
			WoodFinishCatalog.WoodPanelsPrefabName,
			new Recipe { Time = 1f, Energy = 200f, Silicon = 1f },
			MachineTier.TierOne,
			refreshList: false
		);
		anyAdded |= PrefabRecipeHelper.TryInjectRecipe(
			target,
			WoodFinishCatalog.FlooringKitPrefabName,
			new Recipe { Time = 5f, Energy = 500f, Steel = 1f },
			MachineTier.TierOne,
			refreshList: false
		);
		anyAdded |= PrefabRecipeHelper.TryInjectRecipe(
			target,
			WoodFinishCatalog.DecorativeWallsKitPrefabName,
			new Recipe { Time = 5f, Energy = 500f, Steel = 1f },
			MachineTier.TierOne,
			refreshList: false
		);

		if (anyAdded) {
			target.GenerateRecipieList();
			CozyLivingPlugin.Log?.LogInfo(
				"Registered Tier 1 Autolathe recipes for ItemWoodPanels, Kit (Flooring), and Kit (Decorative Walls)."
			);
		}
	}

	private static void Register(string prefabName, string displayName, string description) {
		PrefabLocalization.RegisterThing(
			Animator.StringToHash(prefabName),
			displayName,
			description + "\n" + CozyStationpediaRegistrar.GuideLink
		);
	}
}
