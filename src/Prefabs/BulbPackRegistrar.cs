// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Util;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Registers the <c>ItemCozyLightBulbPack</c> and <c>ItemCozyLightTubePack</c> prefabs
/// and optional custom embedded models.
/// </summary>
internal static class BulbPackRegistrar {
	private const string SourceBoxPrefabName = "ItemKitTables";

	private static readonly string[] BulbModelCandidates = {
		"ItemKitBulbs",
		"ItemCozyLightBulbPack"
	};

	private static readonly string[] TubeModelCandidates = {
		"ItemKitTubeBulbs",
		"ItemCozyLightTubePack"
	};

	private static bool _prefabsRegistered;

	/// <summary>
	/// Registers both lamp pack prefabs, localisation, and Electronics Printer recipes.
	/// Safe to call repeatedly; idempotent per prefab-load cycle.
	/// </summary>
	public static void Register() {
		try {
			BulbPackRecipeRegistrar.RegisterLocalizations();

			if (!_prefabsRegistered) {
				if (Prefab.Find<MultiConstructor>(SourceBoxPrefabName) == null) {
					return;
				}
				_prefabsRegistered = true;
				RegisterPackPrefabs();
			}

			BulbPackRecipeRegistrar.RegisterRecipes();
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to register lamp pack prefabs: {ex}");
		}
	}

	/// <summary>
	/// Re-attempts Electronics Printer recipe injection once XML data files finish loading.
	/// </summary>
	public static void EnsureRecipesRegistered() {
		try {
			BulbPackRecipeRegistrar.RegisterLocalizations();
			BulbPackRecipeRegistrar.RegisterRecipes();
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to inject Electronics Printer recipes: {ex}");
		}
	}

	/// <summary>
	/// Clears prefab registration caches on <c>Prefab.Clear</c>.
	/// </summary>
	public static void ResetPrefabs() {
		_prefabsRegistered = false;
		PrefabCloneHelper.Reset();
	}

	/// <summary>
	/// Unloads the embedded asset pack and clears caches on plugin shutdown.
	/// </summary>
	public static void Shutdown() {
		ResetPrefabs();
		BulbPackRecipeRegistrar.ResetLocalizations();
	}

	/// <summary>Clones and registers the bulb and tube pack prefabs from the vanilla table kit box.</summary>
	private static void RegisterPackPrefabs() {
		MultiConstructor sourceBox = Prefab.Find<MultiConstructor>(SourceBoxPrefabName);
		if (sourceBox == null) {
			CozyLivingPlugin.Log?.LogWarning(
				$"Could not find {SourceBoxPrefabName}; skipping lamp pack registration."
			);
			return;
		}

		RegisterSinglePack(
			sourceBox,
			LightFixtureClassifier.BulbPackPrefabName,
			"Lightbulb Pack",
			LightFixtureKind.Bulb,
			LoadCustomModel(BulbModelCandidates)
		);

		RegisterSinglePack(
			sourceBox,
			LightFixtureClassifier.TubePackPrefabName,
			"Light Tube Pack",
			LightFixtureKind.Tube,
			LoadCustomModel(TubeModelCandidates)
		);
	}

	/// <summary>Loads an optional custom model from the embedded asset pack when not running headless.</summary>
	private static GameObject LoadCustomModel(string[] candidates) {
		return CozyAssetCatalog.LoadModel(candidates);
	}

	/// <summary>Clones a single <see cref="LightBulbPack"/> prefab, attaches its custom model and thumbnail, and registers it as craftable.</summary>
	private static void RegisterSinglePack(
		MultiConstructor sourceBox,
		string prefabName,
		string displayName,
		LightFixtureKind kind,
		GameObject customModel
	) {
		if (Prefab.Find<LightBulbPack>(prefabName) != null) {
			return;
		}

		LightBulbPack pack = PrefabCloneHelper.CloneDormantWithSwap<MultiConstructor, LightBulbPack>(
			sourceBox,
			prefabName,
			clone => BulbPackConfigurator.Configure(clone, sourceBox, displayName, kind, customModel)
		);

		if (pack == null) {
			CozyLivingPlugin.Log?.LogWarning($"Failed to clone {prefabName} from {SourceBoxPrefabName}.");
			return;
		}

		Sprite thumb = PrefabThumbnailRenderer.AssignRenderedThumbnail(
			pack,
			ambientLight: new Color(0.24f, 0.25f, 0.28f),
			fallbackSource: sourceBox
		) ?? sourceBox.Thumbnail;
		PrefabRegistryHelper.RegisterCraftableDynamicThing(pack, MachineTier.TierOne, thumb);

		string modelNote = customModel != null ? "[custom model]" : "[vanilla box placeholder]";
		CozyLivingPlugin.Log?.LogInfo(
			$"Registered {displayName} ({prefabName}, capacity {LightBulbPack.DefaultPackCapacity}) {modelNote}"
		);
	}
}

/// <summary>Configures stack properties, optional custom model, bounds, and label materials on a cloned <see cref="LightBulbPack"/>.</summary>
internal static class BulbPackConfigurator {
	/// <summary>Initialises stack/consumable properties and attaches the optional custom model on a cloned pack.</summary>
	public static void Configure(
		LightBulbPack clone,
		MultiConstructor sourceBox,
		string displayName,
		LightFixtureKind kind,
		GameObject customModel
	) {
		clone.CustomName = displayName;
		clone.PackKind = kind;
		clone.SelectedTemperature = BulbTemperatureCatalog.DefaultPackSelection;
		clone.MaxQuantity = LightBulbPack.DefaultPackCapacity;
		clone.UseAmount = 1f;
		clone.SetQuantity(LightBulbPack.DefaultPackCapacity);
		clone.AllowSplitting = true;
		clone.DestroyAtZero = true;
		clone.PaintableMaterial = null;
		clone.CustomColor = new ColorSwatch();

		if (customModel == null || PrefabRegistryHelper.IsHeadless) {
			return;
		}

		GameObject modelRoot = PrefabMaterialHelper.InstantiateBundleModel(
			clone,
			customModel,
			sourceBox,
			eulerCorrection: null,
			alignToVanillaBounds: false,
			preserveBundleTransform: true
		);
		if (modelRoot != null) {
			PrefabMeshNormalRepair.RepairRendererMeshes(modelRoot, BulbPackLabelMaterials.LabelMaterialSlotIndex);
			PrefabRegistryHelper.FitBoundsToModel(clone, modelRoot);
			PrefabRegistryHelper.EnsureRendererPropertyDictionaries(clone);
			BulbPackLabelMaterials.ApplyToPack(clone);
		}
	}
}
