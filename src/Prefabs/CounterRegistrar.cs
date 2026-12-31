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

/// <summary>Modular counter layout geometry shape.</summary>
internal enum CounterShape {
	Standalone,
	LeftEnd,
	Middle,
	Short,
	RightEnd,
	Corner,
	OuterCorner
}

/// <summary>Metadata defining a registered modular counter prefab variant.</summary>
internal readonly struct CounterSpec {
	public readonly string PrefabName;
	public readonly string DisplayName;
	public readonly string ModelPath;
	public readonly bool IsPowered;
	public readonly bool IsWood;
	public readonly CounterShape Shape;

	public bool IsCorner => Shape == CounterShape.Corner || Shape == CounterShape.OuterCorner;
	public bool IsShort => Shape == CounterShape.Short;

	public CounterSpec(string prefabName, string displayName, bool isPowered, bool isWood, CounterShape shape) {
		PrefabName = prefabName;
		DisplayName = displayName;
		ModelPath = $"CounterKit/{prefabName}";
		IsPowered = isPowered;
		IsWood = isWood;
		Shape = shape;
	}

	public string BuildDescription() {
		string baseText;
		if (Shape == CounterShape.OuterCorner) {
			baseText = "Decorative outer corner counter.";
		} else if (Shape == CounterShape.Corner) {
			baseText = "Decorative inner corner counter.";
		} else if (IsShort) {
			baseText = IsPowered
				? "1 m powered counter with one appliance mount and two cupboard slots."
				: "1 m unpowered counter with two cupboard slots.";
		} else {
			baseText = IsPowered
				? "Powered counter with two appliance mounts and four cupboard slots."
				: "Unpowered counter with four cupboard slots.";
		}
		string full = IsWood ? baseText + " Clad with Wood Panels." : baseText;
		return full + "\n" + CozyStationpediaRegistrar.GuideLink;
	}
}

/// <summary>Catalogue of all 26 modular counter variants.</summary>
internal static class CounterCatalog {
	internal static readonly CounterSpec[] Specs = {
		new("StructureCounterStandalone", "Counter (Standalone)", true, false, CounterShape.Standalone),
		new("StructureCounterLeftEnd", "Counter (Left End)", true, false, CounterShape.LeftEnd),
		new("StructureCounterMiddle", "Counter (Middle)", true, false, CounterShape.Middle),
		new("StructureCounterShort", "Counter (Short)", true, false, CounterShape.Short),
		new("StructureCounterRightEnd", "Counter (Right End)", true, false, CounterShape.RightEnd),
		new("StructureCounterCorner", "Counter (Inner Corner)", false, false, CounterShape.Corner),

		new("StructureCounterPowerlessStandalone", "Counter, Unpowered (Standalone)", false, false, CounterShape.Standalone),
		new("StructureCounterPowerlessLeftEnd", "Counter, Unpowered (Left End)", false, false, CounterShape.LeftEnd),
		new("StructureCounterPowerlessMiddle", "Counter, Unpowered (Middle)", false, false, CounterShape.Middle),
		new("StructureCounterPowerlessShort", "Counter, Unpowered (Short)", false, false, CounterShape.Short),
		new("StructureCounterPowerlessRightEnd", "Counter, Unpowered (Right End)", false, false, CounterShape.RightEnd),
		new("StructureCounterPowerlessCorner", "Counter, Unpowered (Inner Corner)", false, false, CounterShape.Corner),
		new("StructureCounterOuterCorner", "Counter (Outer Corner)", false, false, CounterShape.OuterCorner),

		new(WoodFinishCatalog.CounterWoodStandalonePrefabName, "Wood Counter (Standalone)", true, true, CounterShape.Standalone),
		new(WoodFinishCatalog.CounterWoodLeftEndPrefabName, "Wood Counter (Left End)", true, true, CounterShape.LeftEnd),
		new(WoodFinishCatalog.CounterWoodMiddlePrefabName, "Wood Counter (Middle)", true, true, CounterShape.Middle),
		new(WoodFinishCatalog.CounterWoodShortPrefabName, "Wood Counter (Short)", true, true, CounterShape.Short),
		new(WoodFinishCatalog.CounterWoodRightEndPrefabName, "Wood Counter (Right End)", true, true, CounterShape.RightEnd),
		new(WoodFinishCatalog.CounterWoodCornerPrefabName, "Wood Counter (Inner Corner)", false, true, CounterShape.Corner),

		new(WoodFinishCatalog.CounterWoodPowerlessStandalonePrefabName, "Wood Counter, Unpowered (Standalone)", false, true, CounterShape.Standalone),
		new(WoodFinishCatalog.CounterWoodPowerlessLeftEndPrefabName, "Wood Counter, Unpowered (Left End)", false, true, CounterShape.LeftEnd),
		new(WoodFinishCatalog.CounterWoodPowerlessMiddlePrefabName, "Wood Counter, Unpowered (Middle)", false, true, CounterShape.Middle),
		new(WoodFinishCatalog.CounterWoodPowerlessShortPrefabName, "Wood Counter, Unpowered (Short)", false, true, CounterShape.Short),
		new(WoodFinishCatalog.CounterWoodPowerlessRightEndPrefabName, "Wood Counter, Unpowered (Right End)", false, true, CounterShape.RightEnd),
		new(WoodFinishCatalog.CounterWoodPowerlessCornerPrefabName, "Wood Counter, Unpowered (Inner Corner)", false, true, CounterShape.Corner),
		new(WoodFinishCatalog.CounterWoodOuterCornerPrefabName, "Wood Counter (Outer Corner)", false, true, CounterShape.OuterCorner)
	};

	public static void RegisterLocalizations(string kitPrefabName) {
		PrefabLocalization.RegisterThing(
			Animator.StringToHash(kitPrefabName),
			"Kit (Counters)",
			"SKÏS modular cabinetry kit with 26 powered, unpowered, corner, compact, and wood counter variants.\n"
				+ CozyStationpediaRegistrar.GuideLink
		);

		for (int i = 0; i < Specs.Length; i++) {
			CounterSpec spec = Specs[i];
			PrefabLocalization.RegisterThing(
				Animator.StringToHash(spec.PrefabName),
				spec.DisplayName,
				spec.BuildDescription()
			);
		}
	}
}

/// <summary>
/// Registers <c>Kit (Counters)</c> (<c>ItemKitCozyCounters</c>) with all 20 modular counter
/// variants (powered, powerless, wood powered, wood powerless across Standalone, Left End,
/// Middle, Right End, and decorative Corner pieces) plus its Tier 1 Autolathe recipe.
/// </summary>
internal static class CounterRegistrar {
	public const string KitPrefabName = "ItemKitCozyCounters";
	private const string SourceKitPrefabName = "ItemKitFurniture";
	private const string SourceBenchPrefabName = "StructureBench1";

	private static bool _prefabsRegistered;

	/// <summary>Registers localisations, <c>Kit (Counters)</c>, and all 20 counter variants.</summary>
	public static void Register() {
		try {
			RegisterLocalizations();
			if (_prefabsRegistered) {
				return;
			}
			if (Prefab.Find<MultiConstructor>(SourceKitPrefabName) == null
				|| Prefab.Find<Bench>(SourceBenchPrefabName) == null) {
				return;
			}

			_prefabsRegistered = true;
			RegisterAllPrefabs();
			EnsureRecipesRegistered();
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to register Counter prefabs: {ex}");
		}
	}

	public static void EnsureRecipesRegistered() {
		RegisterLocalizations();
		DynamicThingRecipeComparable target = Autolathe.RecipeComparable;
		if (target == null) {
			return;
		}

		Recipe recipe = new() {
			Time = 5f,
			Energy = 500f,
			Iron = 5f,
			Copper = 2f
		};
		PrefabRecipeHelper.TryInjectRecipe(target, KitPrefabName, recipe, MachineTier.TierOne);
	}

	public static void RegisterLocalizations() => CounterCatalog.RegisterLocalizations(KitPrefabName);

	public static void ResetPrefabs() {
		_prefabsRegistered = false;
		CounterModelHelper.Reset();
	}

	private static void RegisterAllPrefabs() {
		MultiConstructor sourceKit = Prefab.Find<MultiConstructor>(SourceKitPrefabName);
		Bench sourceBench = Prefab.Find<Bench>(SourceBenchPrefabName);

		MultiConstructor kit = PrefabRegistryHelper.CloneKit(sourceKit, KitPrefabName, "Kit (Counters)");
		if (kit == null) {
			return;
		}
		kit.Constructables = new List<Structure>();

		CozyCounter firstCounter = null;
		CounterSpec[] specs = CounterCatalog.Specs;
		for (int i = 0; i < specs.Length; i++) {
			CozyCounter variant = RegisterVariant(sourceBench, specs[i]);
			if (variant != null) {
				firstCounter ??= variant;
				PrefabRegistryHelper.AttachConstructable(kit, variant);
			}
		}

		Sprite kitThumb = PrefabThumbnailRenderer.AssignRenderedThumbnail(kit, fallbackSource: firstCounter ?? (Thing)sourceKit);
		PrefabRegistryHelper.RegisterCraftableDynamicThing(kit, MachineTier.TierOne, kitThumb);
		CozyLivingPlugin.Log?.LogInfo($"Registered Kit (Counters) with {kit.Constructables.Count} counter variants.");
	}

	private static CozyCounter RegisterVariant(Bench source, CounterSpec spec) {
		CozyCounter existing = Prefab.Find<CozyCounter>(spec.PrefabName);
		if (existing != null) {
			return existing;
		}

		CozyCounter clone = PrefabCloneHelper.CloneDormantWithSwap<Bench, CozyCounter>(
			source,
			spec.PrefabName,
			target => CounterModelHelper.ConfigureCounter(target, source, spec)
		);
		if (clone == null) {
			return null;
		}

		PrefabRegistryHelper.RegisterStructurePrefab(clone);
		PrefabThumbnailRenderer.AssignRenderedThumbnail(clone, fallbackSource: source);
		return clone;
	}
}
