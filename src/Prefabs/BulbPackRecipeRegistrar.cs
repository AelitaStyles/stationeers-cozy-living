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
/// Registers localisation strings and Tier 1 Electronics Printer recipes for Cozy Living lamp packs.
/// </summary>
internal static class BulbPackRecipeRegistrar {
	/// <summary>Registers display names and descriptions for both lamp pack prefabs.</summary>
	public static void RegisterLocalizations() {
		PrefabLocalization.RegisterThing(
			Animator.StringToHash(LightFixtureClassifier.BulbPackPrefabName),
			"Lightbulb Pack",
			"Ten replacement bulbs in six colour temperatures (2200 K to 6500 K). "
				+ "Fits standard, round, battery, flashing, crew module, pendant, and desk lights, plus flashlights and headlamps. "
				+ "Scroll or right-click to select; remove fitted bulbs with a Screwdriver.\n"
				+ CozyStationpediaRegistrar.GuideLink
		);

		PrefabLocalization.RegisterThing(
			Animator.StringToHash(LightFixtureClassifier.TubePackPrefabName),
			"Light Tube Pack",
			"Ten replacement tubes in six colour temperatures (2200 K to 6500 K). "
				+ "Fits long, padded-wall, and Slab lights. "
				+ "Scroll or right-click to select; remove fitted tubes with a Screwdriver.\n"
				+ CozyStationpediaRegistrar.GuideLink
		);
	}

	/// <summary>Injects Tier 1 Electronics Printer recipes for both lamp packs and refreshes the recipe list if added.</summary>
	public static void RegisterRecipes() {
		DynamicThingRecipeComparable target = ElectronicsPrinter.RecipeComparable;
		if (target == null) {
			return;
		}

		bool anyAdded = false;
		anyAdded |= PrefabRecipeHelper.TryInjectRecipe(
			target,
			LightFixtureClassifier.BulbPackPrefabName,
			new Recipe {
				Time = 5f,
				Energy = 250f,
				Iron = 1f,
				Copper = 1f,
				Silicon = 1f
			},
			MachineTier.TierOne,
			refreshList: false
		);

		anyAdded |= PrefabRecipeHelper.TryInjectRecipe(
			target,
			LightFixtureClassifier.TubePackPrefabName,
			new Recipe {
				Time = 5f,
				Energy = 250f,
				Iron = 1f,
				Copper = 1f,
				Silicon = 2f
			},
			MachineTier.TierOne,
			refreshList: false
		);

		if (anyAdded) {
			target.GenerateRecipieList();
			CozyLivingPlugin.Log?.LogInfo(
				"Registered Tier 1 Electronics Printer recipes for ItemCozyLightBulbPack and ItemCozyLightTubePack."
			);
		}
	}

	/// <summary>Clears registered localisation entries on plugin shutdown.</summary>
	public static void ResetLocalizations() {
		PrefabLocalization.Reset();
	}
}
