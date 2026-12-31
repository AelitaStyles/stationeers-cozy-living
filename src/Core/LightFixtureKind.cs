// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace CozyLiving;

/// <summary>
/// Lamp form factor accepted by a light fixture or supplied by a pack.
/// </summary>
public enum LightFixtureKind : byte {
	None = 0,
	Bulb = 1,
	Tube = 2
}

/// <summary>
/// Maps Stationeers light prefab names to their compatible lamp form factor (<see cref="LightFixtureKind"/>).
/// </summary>
public static class LightFixtureClassifier {
	/// <summary>Prefab name of the lightbulb pack.</summary>
	public const string BulbPackPrefabName = "ItemCozyLightBulbPack";

	/// <summary>Prefab name of the light tube pack.</summary>
	public const string TubePackPrefabName = "ItemCozyLightTubePack";

	private static readonly HashSet<string> TubePrefabs = new(StringComparer.OrdinalIgnoreCase) {
		"StructureLightLong",
		"StructureLightLongAngled",
		"StructureLightLongWide",
		"StructureWallPaddedArchLightsFittings",
		"StructureWallPaddingLightFitting",
		"StructureWallPaddedArchLightFittingTop",
		WoodFinishCatalog.LightSlabPrefabName
	};

	private static readonly HashSet<string> BulbPrefabs = new(StringComparer.OrdinalIgnoreCase) {
		"StructureWallLight",
		"StructureWallLightBattery",
		"StructureLightRound",
		"StructureLightRoundSmall",
		"StructureLightRoundAngled",
		"StructureFlashingLight",
		"StructureCrewModuleLight",
		"ApplianceDeskLampLeft",
		"ApplianceDeskLampRight",
		"ItemFlashlight",
		"ItemHeadlamp",
		WoodFinishCatalog.LightPendantSimplePrefabName,
		WoodFinishCatalog.LightPendantSimpleWoodPrefabName,
		WoodFinishCatalog.LightPendantSmallPrefabName,
		WoodFinishCatalog.LightPendantSmallWoodPrefabName,
		WoodFinishCatalog.LightPendantBallPrefabName,
		WoodFinishCatalog.DiscoBallPrefabName
	};

	/// <summary>
	/// Classifies a light fixture by prefab name. When <paramref name="isWallLight"/> is true,
	/// unknown modded wall lights fall back to <see cref="LightFixtureKind.Tube"/> if their name
	/// contains <c>Long</c>, otherwise <see cref="LightFixtureKind.Bulb"/>.
	/// </summary>
	public static LightFixtureKind Classify(string prefabName, bool isWallLight = false) {
		if (string.IsNullOrEmpty(prefabName)) {
			return isWallLight ? LightFixtureKind.Bulb : LightFixtureKind.None;
		}

		if (TubePrefabs.Contains(prefabName)) {
			return LightFixtureKind.Tube;
		}

		if (BulbPrefabs.Contains(prefabName)) {
			return LightFixtureKind.Bulb;
		}

		if (!isWallLight) {
			return LightFixtureKind.None;
		}

		return prefabName.IndexOf("Long", StringComparison.OrdinalIgnoreCase) >= 0
			? LightFixtureKind.Tube
			: LightFixtureKind.Bulb;
	}

	/// <summary>Returns the prefab name of the matching lamp pack for <paramref name="kind"/>.</summary>
	public static string GetPackPrefabName(LightFixtureKind kind) {
		return kind switch {
			LightFixtureKind.Bulb => BulbPackPrefabName,
			LightFixtureKind.Tube => TubePackPrefabName,
			_ => null
		};
	}

	/// <summary>Returns the capitalised lamp noun (<c>Lightbulb</c> or <c>Light Tube</c>).</summary>
	public static string GetLampDisplayName(LightFixtureKind kind) {
		return kind switch {
			LightFixtureKind.Tube => "Light Tube",
			LightFixtureKind.Bulb => "Lightbulb",
			_ => "Lamp"
		};
	}
}
