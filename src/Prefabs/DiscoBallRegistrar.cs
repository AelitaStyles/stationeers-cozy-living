// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Structures;
using Assets.Scripts.Util;
using Reagents;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Registers the contraband <c>Kit (Disco Ball)</c> (<c>ItemKitDiscoBall</c>) and its
/// <c>StructureDiscoBall</c> fixture, plus its firmware-gated Electronics Printer recipe.
/// </summary>
internal static class DiscoBallRegistrar {
	/// <summary>Prefab name of the Disco Ball construction kit.</summary>
	public const string KitPrefabName = "ItemKitDiscoBall";

	private const string SourceKitPrefabName = "ItemKitFurniture";
	private const string SourceLightPrefabName = "StructureLightRoundSmall";
	private const string ModelPath = "LightKit/StructureDiscoBall";

	private static bool _prefabsRegistered;

	/// <summary>Registers localisations, <c>Kit (Disco Ball)</c>, and <c>StructureDiscoBall</c>.</summary>
	public static void Register() {
		try {
			RegisterLocalizations();
			if (_prefabsRegistered) {
				return;
			}
			if (Prefab.Find<MultiConstructor>(SourceKitPrefabName) == null
				|| Prefab.Find<WallLight>(SourceLightPrefabName) == null) {
				return;
			}

			_prefabsRegistered = true;
			RegisterAllPrefabs();
			EnsureRecipesRegistered();
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to register Disco Ball prefabs: {ex}");
		}
	}

	public static void EnsureRecipesRegistered() {
		RegisterLocalizations();
		DynamicThingRecipeComparable target = ElectronicsPrinter.RecipeComparable;
		if (target == null) {
			return;
		}

		Recipe recipe = new() {
			Time = 6f,
			Energy = 250f,
			Iron = 4f,
			Copper = 2f,
			Silicon = 4f,
			Silver = 2f
		};
		PrefabRecipeHelper.TryInjectRecipe(target, KitPrefabName, recipe, MachineTier.TierOne);
	}

	public static void RegisterLocalizations() => DiscoBallLocalizations.Register();

	public static void ResetPrefabs() => _prefabsRegistered = false;

	private static void RegisterAllPrefabs() {
		MultiConstructor sourceKit = Prefab.Find<MultiConstructor>(SourceKitPrefabName);
		WallLight sourceLight = Prefab.Find<WallLight>(SourceLightPrefabName);

		MultiConstructor kit = PrefabRegistryHelper.CloneKit(sourceKit, KitPrefabName, "Kit (Disco Ball)");
		if (kit == null) {
			return;
		}
		kit.Constructables = new List<Structure>();

		WallLight discoBall = RegisterDiscoBall(sourceLight);
		if (discoBall != null) {
			PrefabRegistryHelper.AttachConstructable(kit, discoBall);
		}

		Sprite kitThumb = PrefabThumbnailRenderer.AssignRenderedThumbnail(kit, fallbackSource: discoBall ?? (Thing)sourceKit);
		PrefabRegistryHelper.RegisterCraftableDynamicThing(kit, MachineTier.TierOne, kitThumb);
		CozyLivingPlugin.Log?.LogInfo("Registered Kit (Disco Ball) with StructureDiscoBall.");
	}

	private static WallLight RegisterDiscoBall(WallLight source) {
		WallLight existing = Prefab.Find<WallLight>(WoodFinishCatalog.DiscoBallPrefabName);
		if (existing != null) {
			return existing;
		}

		GameObject customModel = CozyAssetCatalog.LoadModel(ModelPath);
		WallLight clone = PrefabCloneHelper.CloneDormant<WallLight>(
			source,
			WoodFinishCatalog.DiscoBallPrefabName,
			target => {
				target.CustomName = "Disco Ball";
				CustomLightModelHelper.BindLightModel(target, source, customModel, hasWoodShade: false, isDiscoBall: true);
			}
		);
		if (clone == null) {
			return null;
		}

		PrefabThumbnailRenderer.AssignRenderedThumbnail(clone, fallbackSource: source);
		PrefabRegistryHelper.RegisterStructurePrefab(clone);
		return clone;
	}
}

internal static class DiscoBallLocalizations {
	public static void Register() {
		PrefabLocalization.RegisterThing(
			Animator.StringToHash(DiscoBallRegistrar.KitPrefabName),
			"Kit (Disco Ball)",
			"Unlisted lighting kit that builds a ceiling-mounted disco ball.\n"
				+ CozyStationpediaRegistrar.ContrabandGuideLink
		);
		PrefabLocalization.RegisterThing(
			Animator.StringToHash(WoodFinishCatalog.DiscoBallPrefabName),
			"Disco Ball",
			"Powered mirrored disco ball. Fits Lightbulb Pack colour temperatures.\n"
				+ CozyStationpediaRegistrar.ContrabandGuideLink
		);
	}
}
