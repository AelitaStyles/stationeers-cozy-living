// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Util;
using Objects.Electrical;
using Reagents;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Registers <c>Kit (Dancefloor)</c> (<c>ItemKitDancefloor</c>) with its two variants:
/// <c>StructureDancefloor</c> (4-square tile) and <c>StructureDancefloorConnector</c>
/// (edge power connector + On/Off switch), plus its Electronics Printer recipe.
/// </summary>
internal static class DancefloorRegistrar {
	/// <summary>Prefab name of the Dancefloor construction kit.</summary>
	public const string KitPrefabName = "ItemKitDancefloor";
	/// <summary>Prefab name of the standard 2 m × 2 m dancefloor tile.</summary>
	public const string TilePrefabName = "StructureDancefloor";
	/// <summary>Prefab name of the edge power-connector dancefloor tile.</summary>
	public const string ConnectorPrefabName = "StructureDancefloorConnector";

	private const string SourceKitPrefabName = "ItemKitLandingPadBasic";
	private const string SourceTilePrefabName = "Landingpad_BlankPiece";
	private const string SourceConnectorPrefabName = "Landingpad_ThreshholdPiece";

	private static bool _prefabsRegistered;

	/// <summary>Registers localisations, kit, and both dancefloor structure prefabs.</summary>
	public static void Register() {
		try {
			RegisterLocalizations();
			if (_prefabsRegistered) {
				return;
			}
			if (Prefab.Find<MultiConstructor>(SourceKitPrefabName) == null
				|| Prefab.Find<LandingPadTile>(SourceTilePrefabName) == null
				|| Prefab.Find<LandingPadTaxiThreshold>(SourceConnectorPrefabName) == null) {
				return;
			}

			_prefabsRegistered = true;
			RegisterAllPrefabs();
			EnsureRecipesRegistered();
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to register Dancefloor prefabs: {ex}");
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
			Iron = 10f,
			Copper = 5f,
			Gold = 2f,
			Silicon = 5f
		};
		PrefabRecipeHelper.TryInjectRecipe(target, KitPrefabName, recipe, MachineTier.TierOne);
	}

	public static void RegisterLocalizations() => DancefloorLocalizations.Register();

	public static void ResetPrefabs() => _prefabsRegistered = false;

	private static void RegisterAllPrefabs() {
		MultiConstructor sourceKit = Prefab.Find<MultiConstructor>(SourceKitPrefabName);
		LandingPadTile sourceTile = Prefab.Find<LandingPadTile>(SourceTilePrefabName);
		LandingPadTaxiThreshold sourceConnector = Prefab.Find<LandingPadTaxiThreshold>(SourceConnectorPrefabName);

		MultiConstructor kit = PrefabRegistryHelper.CloneKit(sourceKit, KitPrefabName, "Kit (Dancefloor)");
		if (kit == null) {
			return;
		}
		kit.Constructables = new List<Structure>();

		DancefloorTile tile = RegisterTile(sourceTile);
		DancefloorConnector connector = RegisterConnector(sourceConnector);

		PrefabRegistryHelper.AttachConstructable(kit, tile);
		PrefabRegistryHelper.AttachConstructable(kit, connector);

		Sprite kitThumb = PrefabThumbnailRenderer.AssignRenderedThumbnail(kit, fallbackSource: tile);
		PrefabRegistryHelper.RegisterCraftableDynamicThing(kit, MachineTier.TierOne, kitThumb);
		CozyLivingPlugin.Log?.LogInfo("Registered Kit (Dancefloor) with Dancefloor and Dancefloor (Power Connector).");
	}

	private static DancefloorTile RegisterTile(LandingPadTile source) {
		DancefloorTile existing = Prefab.Find<DancefloorTile>(TilePrefabName);
		if (existing != null) {
			return existing;
		}

		DancefloorTile tile = PrefabCloneHelper.CloneDormantWithSwap<LandingPadTile, DancefloorTile>(
			source,
			TilePrefabName,
			DancefloorModelHelper.ConfigureTile
		);
		if (tile == null) {
			return null;
		}

		PrefabRegistryHelper.RegisterStructurePrefab(tile);
		PrefabThumbnailRenderer.AssignRenderedThumbnail(tile, fallbackSource: source);
		return tile;
	}

	private static DancefloorConnector RegisterConnector(LandingPadTaxiThreshold source) {
		DancefloorConnector existing = Prefab.Find<DancefloorConnector>(ConnectorPrefabName);
		if (existing != null) {
			return existing;
		}

		DancefloorConnector connector = PrefabCloneHelper.CloneDormantWithSwap<LandingPadTaxiThreshold, DancefloorConnector>(
			source,
			ConnectorPrefabName,
			DancefloorModelHelper.ConfigureConnector
		);
		if (connector == null) {
			return null;
		}

		PrefabRegistryHelper.RegisterStructurePrefab(connector);
		PrefabThumbnailRenderer.AssignRenderedThumbnail(connector, fallbackSource: source);
		return connector;
	}
}

internal static class DancefloorLocalizations {
	public static void Register() {
		PrefabLocalization.RegisterThing(
			Animator.StringToHash(DancefloorRegistrar.KitPrefabName),
			"Kit (Dancefloor)",
			"Unlisted kit for illuminated dancefloor tiles. Power one connector edge piece to light the connected floor.\n"
				+ CozyStationpediaRegistrar.ContrabandGuideLink
		);
		PrefabLocalization.RegisterThing(
			Animator.StringToHash(DancefloorRegistrar.TilePrefabName),
			"Dancefloor",
			"2 m x 2 m illuminated dancefloor tile. Draws power from adjacent dancefloor pieces.\n"
				+ CozyStationpediaRegistrar.ContrabandGuideLink
		);
		PrefabLocalization.RegisterThing(
			Animator.StringToHash(DancefloorRegistrar.ConnectorPrefabName),
			"Dancefloor (Power Connector)",
			"Dancefloor edge tile with a cable port to power connected tiles.\n"
				+ CozyStationpediaRegistrar.ContrabandGuideLink
		);
	}
}
