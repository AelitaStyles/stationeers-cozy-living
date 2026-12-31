// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Util;
using LaunchPadBooster.Utils;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Registers the <c>ItemWoodPanels</c> craftable finishing material (cloned from <c>ItemPlasticSheets</c>).
/// </summary>
internal static class WoodPanelRegistrar {
	private const string SourceSheetsPrefabName = PrefabNames.PlasticSheets;
	private static bool _prefabRegistered;

	/// <summary>Registers <c>ItemWoodPanels</c> if the vanilla source sheets prefab is loaded.</summary>
	public static void Register() {
		try {
			if (_prefabRegistered || Prefab.Find<Stackable>(SourceSheetsPrefabName) == null) {
				return;
			}
			_prefabRegistered = true;
			RegisterPanelPrefab();
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to register ItemWoodPanels: {ex}");
		}
	}

	/// <summary>Clears registration state on <c>Prefab.Clear</c>.</summary>
	public static void ResetPrefabs() {
		_prefabRegistered = false;
	}

	private static void RegisterPanelPrefab() {
		if (Prefab.Find<WoodPanelItem>(WoodFinishCatalog.WoodPanelsPrefabName) != null) {
			return;
		}

		Stackable source = Prefab.Find<Stackable>(SourceSheetsPrefabName);
		if (source == null) {
			return;
		}

		GameObject customModel = CozyAssetCatalog.LoadModel("Materials/ItemWoodPanels", "ItemWoodPanels");
		WoodPanelItem panels = PrefabCloneHelper.CloneDormantWithSwap<Stackable, WoodPanelItem>(
			source,
			WoodFinishCatalog.WoodPanelsPrefabName,
			clone => ConfigureClonedPanels(clone, source, customModel)
		);

		if (panels == null) {
			CozyLivingPlugin.Log?.LogWarning($"Failed to clone {WoodFinishCatalog.WoodPanelsPrefabName}.");
			return;
		}

		Sprite thumb = PrefabThumbnailRenderer.AssignRenderedThumbnail(panels, fallbackSource: source) ?? source.Thumbnail;
		PrefabRegistryHelper.RegisterCraftableDynamicThing(panels, MachineTier.TierOne, thumb);
		CozyLivingPlugin.Log?.LogInfo($"Registered Wood Panels ({WoodFinishCatalog.WoodPanelsPrefabName}).");
	}

	private static void ConfigureClonedPanels(WoodPanelItem clone, Stackable source, GameObject customModel) {
		clone.CustomName = "Wood Panels";
		clone.SelectedFinish = WoodFinishCatalog.DefaultFinish;
		clone.PaintableMaterial = null;
		clone.CustomColor = new ColorSwatch();

		if (customModel == null || PrefabRegistryHelper.IsHeadless) {
			return;
		}

		GameObject modelRoot = PrefabMaterialHelper.InstantiateBundleModel(
			clone,
			customModel,
			source,
			eulerCorrection: null,
			alignToVanillaBounds: false,
			preserveBundleTransform: true
		);
		if (modelRoot != null) {
			PrefabRegistryHelper.FitBoundsToModel(clone, modelRoot);
			PrefabRegistryHelper.EnsureRendererPropertyDictionaries(clone);
			CozySurfaceMaterialApplier.ApplyThreeToneToPanelPrefab(clone);
		}
	}
}
