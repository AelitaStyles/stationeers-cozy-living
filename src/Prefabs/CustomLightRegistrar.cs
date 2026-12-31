// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Registers Cozy Living's custom light fixtures (Slab Light, Pendant Lights, Globe Pendant Light,
/// and Disco Ball) and attaches them to the vanilla Lights kit (<c>ItemWallLight</c>).
/// </summary>
internal static class CustomLightRegistrar {
	private const string LightsKitPrefabName = "ItemWallLight";
	private const string LongLightSourceName = "StructureLightLong";
	private const string RoundSmallLightSourceName = "StructureLightRoundSmall";

	private readonly struct CustomLightSpec {
		public readonly string PrefabName;
		public readonly string DisplayName;
		public readonly string Description;
		public readonly string SourcePrefabName;
		public readonly string ModelPath;
		public readonly bool HasWoodShade;
		public readonly bool IsDiscoBall;

		public CustomLightSpec(
			string prefabName,
			string displayName,
			string description,
			string sourcePrefabName,
			string modelPath,
			bool hasWoodShade,
			bool isDiscoBall = false
		) {
			PrefabName = prefabName;
			DisplayName = displayName;
			Description = description;
			SourcePrefabName = sourcePrefabName;
			ModelPath = modelPath;
			HasWoodShade = hasWoodShade;
			IsDiscoBall = isDiscoBall;
		}
	}

	private static readonly CustomLightSpec[] Specs = {
		new(
			WoodFinishCatalog.LightSlabPrefabName,
			"Slab Light",
			"Flush ceiling light by SKÏS. Fits Light Tube Pack colour temperatures.\n"
				+ CozyStationpediaRegistrar.GuideLink,
			LongLightSourceName,
			"LightKit/StructureLightSlab",
			hasWoodShade: false
		),
		new(
			WoodFinishCatalog.LightPendantSimplePrefabName,
			"Pendant Light",
			"Ceiling pendant light by SKÏS. Fits Lightbulb Pack colour temperatures.\n"
				+ CozyStationpediaRegistrar.GuideLink,
			RoundSmallLightSourceName,
			"LightKit/StructureLightPendantSimple",
			hasWoodShade: false
		),
		new(
			WoodFinishCatalog.LightPendantSimpleWoodPrefabName,
			"Wood Pendant Light",
			"Wooden pendant light by SKÏS. Fits Lightbulb Pack colour temperatures and Wood Panels finishes.\n"
				+ CozyStationpediaRegistrar.GuideLink,
			RoundSmallLightSourceName,
			"LightKit/StructureLightPendantSimpleWood",
			hasWoodShade: true
		),
		new(
			WoodFinishCatalog.LightPendantSmallPrefabName,
			"Small Pendant Light",
			"Compact pendant light by SKÏS. Fits Lightbulb Pack colour temperatures.\n"
				+ CozyStationpediaRegistrar.GuideLink,
			RoundSmallLightSourceName,
			"LightKit/StructureLightPendantSmall",
			hasWoodShade: false
		),
		new(
			WoodFinishCatalog.LightPendantSmallWoodPrefabName,
			"Small Wood Pendant Light",
			"Compact wooden pendant light by SKÏS. Fits Lightbulb Pack colour temperatures and Wood Panels finishes.\n"
				+ CozyStationpediaRegistrar.GuideLink,
			RoundSmallLightSourceName,
			"LightKit/StructureLightPendantSmallWood",
			hasWoodShade: true
		),
		new(
			WoodFinishCatalog.LightPendantBallPrefabName,
			"Globe Pendant Light",
			"Frosted globe pendant light by SKÏS. Fits Lightbulb Pack colour temperatures.\n"
				+ CozyStationpediaRegistrar.GuideLink,
			RoundSmallLightSourceName,
			"LightKit/StructureLightPendantBall",
			hasWoodShade: false
		)
	};

	private static bool _prefabsRegistered;

	/// <summary>Registers all custom light prefabs and attaches them to <c>ItemWallLight</c>.</summary>
	public static void Register() {
		try {
			RegisterLocalizations();

			if (_prefabsRegistered) {
				return;
			}

			MultiConstructor lightsKit = Prefab.Find<MultiConstructor>(LightsKitPrefabName);
			if (lightsKit == null) {
				return;
			}

			_prefabsRegistered = true;
			for (int i = 0; i < Specs.Length; i++) {
				WallLight light = RegisterSingleLight(Specs[i]);
				if (light != null) {
					PrefabRegistryHelper.AttachConstructable(lightsKit, light);
				}
			}
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to register custom light prefabs: {ex}");
		}
	}

	/// <summary>Re-applies localisation after XML data files reload.</summary>
	public static void EnsureLocalizationsRegistered() {
		try {
			RegisterLocalizations();
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to register custom light localisations: {ex}");
		}
	}

	/// <summary>Clears registration state on <c>Prefab.Clear</c>.</summary>
	public static void ResetPrefabs() {
		_prefabsRegistered = false;
		CustomLightModelHelper.Reset();
	}

	private static void RegisterLocalizations() {
		for (int i = 0; i < Specs.Length; i++) {
			PrefabLocalization.RegisterThing(
				Animator.StringToHash(Specs[i].PrefabName),
				Specs[i].DisplayName,
				Specs[i].Description
			);
		}
	}

	private static WallLight RegisterSingleLight(CustomLightSpec spec) {
		WallLight existing = Prefab.Find<WallLight>(spec.PrefabName);
		if (existing != null) {
			return existing;
		}

		WallLight source = Prefab.Find<WallLight>(spec.SourcePrefabName);
		if (source == null) {
			return null;
		}

		GameObject customModel = CozyAssetCatalog.LoadModel(spec.ModelPath);
		WallLight clone = PrefabCloneHelper.CloneDormant<WallLight>(
			source,
			spec.PrefabName,
			target => {
				target.CustomName = spec.DisplayName;
				LightBulbVisualApplier.SuppressLensFlares(target);
				CustomLightModelHelper.BindLightModel(target, source, customModel, spec.HasWoodShade, spec.IsDiscoBall);
			}
		);

		if (clone == null) {
			return null;
		}

		PrefabThumbnailRenderer.AssignRenderedThumbnail(clone, fallbackSource: source);
		PrefabRegistryHelper.RegisterStructurePrefab(clone);
		CozyLivingPlugin.Log?.LogInfo($"Registered {spec.DisplayName} ({spec.PrefabName}) on {LightsKitPrefabName}.");
		return clone;
	}
}
