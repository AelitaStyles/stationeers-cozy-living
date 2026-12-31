// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace CozyLiving;

/// <summary>
/// Selectable wood finishes carried by <c>ItemWoodPanels</c> and applied to wood structures.
/// </summary>
public enum WoodFinish : byte {
	Pine = 0,
	Oak = 1,
	DarkOak = 2
}

/// <summary>
/// Surface texture family used by a wood-finished structure.
/// </summary>
public enum WoodSurfaceFamily : byte {
	None = 0,
	Flooring = 1,
	Wall = 2,
	Pendant = 3
}

/// <summary>
/// Display metadata for a single <see cref="WoodFinish"/> preset.
/// </summary>
public readonly struct WoodFinishSpec {
	public WoodFinish Id { get; }
	public string Name { get; }
	public string ShortTag { get; }
	public string HexColor { get; }

	public WoodFinishSpec(WoodFinish id, string name, string shortTag, string hexColor) {
		Id = id;
		Name = name;
		ShortTag = shortTag;
		HexColor = hexColor;
	}
}

/// <summary>
/// Catalogue of selectable wood finishes and prefab classification helpers.
/// </summary>
public static class WoodFinishCatalog {
	public const string WoodPanelsPrefabName = "ItemWoodPanels";
	public const string FlooringKitPrefabName = "ItemKitCozyFlooring";
	public const string DecorativeWallsKitPrefabName = "ItemKitCozyDecorativeWalls";

	public const string WoodFloorPrefabName = "StructureFloorWood";
	public const string WoodFloorEdgePrefabName = "StructureFloorWoodEdge";
	public const string WoodFloorCornerPrefabName = "StructureFloorWoodCorner";
	public const string WoodFloorInnerCornerPrefabName = "StructureFloorWoodInnerCorner";

	public const string CarpetFloorPrefabName = "StructureFloorCarpet";
	public const string CarpetFloorEdgePrefabName = "StructureFloorCarpetEdge";
	public const string CarpetFloorCornerPrefabName = "StructureFloorCarpetCorner";
	public const string CarpetFloorInnerCornerPrefabName = "StructureFloorCarpetInnerCorner";

	public const string TileFloorPrefabName = "StructureFloorTiles";

	public const string WoodWallSlabPrefabName = "StructureWallWoodSlab";
	public const string WoodWallSlabMiddlePrefabName = "StructureWallWoodSlabMiddle";
	public const string WoodWallSlabEndPrefabName = "StructureWallWoodSlabEnd";
	public const string WoodWallSlatsPrefabName = "StructureWallWoodSlats";
	public const string WoodWallSlatsMiddlePrefabName = "StructureWallWoodSlatsMiddle";
	public const string WoodWallSlatsEndPrefabName = "StructureWallWoodSlatsEnd";

	public const string LightSlabPrefabName = "StructureLightSlab";
	public const string LightPendantSimplePrefabName = "StructureLightPendantSimple";
	public const string LightPendantSimpleWoodPrefabName = "StructureLightPendantSimpleWood";
	public const string LightPendantSmallPrefabName = "StructureLightPendantSmall";
	public const string LightPendantSmallWoodPrefabName = "StructureLightPendantSmallWood";
	public const string LightPendantBallPrefabName = "StructureLightPendantBall";
	public const string DiscoBallPrefabName = "StructureDiscoBall";

	public const string CounterWoodStandalonePrefabName = "StructureCounterWoodStandalone";
	public const string CounterWoodLeftEndPrefabName = "StructureCounterWoodLeftEnd";
	public const string CounterWoodMiddlePrefabName = "StructureCounterWoodMiddle";
	public const string CounterWoodShortPrefabName = "StructureCounterWoodShort";
	public const string CounterWoodRightEndPrefabName = "StructureCounterWoodRightEnd";
	public const string CounterWoodCornerPrefabName = "StructureCounterWoodCorner";
	public const string CounterWoodPowerlessStandalonePrefabName = "StructureCounterWoodPowerlessStandalone";
	public const string CounterWoodPowerlessLeftEndPrefabName = "StructureCounterWoodPowerlessLeftEnd";
	public const string CounterWoodPowerlessMiddlePrefabName = "StructureCounterWoodPowerlessMiddle";
	public const string CounterWoodPowerlessShortPrefabName = "StructureCounterWoodPowerlessShort";
	public const string CounterWoodPowerlessRightEndPrefabName = "StructureCounterWoodPowerlessRightEnd";
	public const string CounterWoodPowerlessCornerPrefabName = "StructureCounterWoodPowerlessCorner";
	public const string CounterWoodOuterCornerPrefabName = "StructureCounterWoodOuterCorner";

	public const WoodFinish DefaultFinish = WoodFinish.Oak;

	private static readonly WoodFinishSpec[] Specs = {
		new(WoodFinish.Pine, "Pine", "Pine", "#E3C391"),
		new(WoodFinish.Oak, "Oak", "Oak", "#C4955F"),
		new(WoodFinish.DarkOak, "Dark Oak", "Dark Oak", "#8C6342")
	};

	private static readonly HashSet<string> WoodFloorPrefabs = new(StringComparer.OrdinalIgnoreCase) {
		WoodFloorPrefabName,
		WoodFloorEdgePrefabName,
		WoodFloorCornerPrefabName,
		WoodFloorInnerCornerPrefabName
	};

	private static readonly HashSet<string> CarpetFloorPrefabs = new(StringComparer.OrdinalIgnoreCase) {
		CarpetFloorPrefabName,
		CarpetFloorEdgePrefabName,
		CarpetFloorCornerPrefabName,
		CarpetFloorInnerCornerPrefabName
	};

	private static readonly HashSet<string> WoodWallPrefabs = new(StringComparer.OrdinalIgnoreCase) {
		WoodWallSlabPrefabName,
		WoodWallSlabMiddlePrefabName,
		WoodWallSlabEndPrefabName,
		WoodWallSlatsPrefabName,
		WoodWallSlatsMiddlePrefabName,
		WoodWallSlatsEndPrefabName,
		CounterWoodStandalonePrefabName,
		CounterWoodLeftEndPrefabName,
		CounterWoodMiddlePrefabName,
		CounterWoodShortPrefabName,
		CounterWoodRightEndPrefabName,
		CounterWoodCornerPrefabName,
		CounterWoodPowerlessStandalonePrefabName,
		CounterWoodPowerlessLeftEndPrefabName,
		CounterWoodPowerlessMiddlePrefabName,
		CounterWoodPowerlessShortPrefabName,
		CounterWoodPowerlessRightEndPrefabName,
		CounterWoodPowerlessCornerPrefabName,
		CounterWoodOuterCornerPrefabName
	};

	private static readonly HashSet<string> WoodPendantPrefabs = new(StringComparer.OrdinalIgnoreCase) {
		LightPendantSimpleWoodPrefabName,
		LightPendantSmallWoodPrefabName
	};

	private static readonly HashSet<string> VanillaWoodTablePrefabs = new(StringComparer.OrdinalIgnoreCase) {
		"KitchenTableShort",
		"KitchenTableTall",
		"KitchenTableSimpleShort",
		"KitchenTableSimpleTall",
		"StructureSmallTableBacklessDouble",
		"StructureSmallTableBacklessSingle",
		"StructureSmallTableDinnerSingle",
		"StructureSmallTableRectangleDouble",
		"StructureSmallTableRectangleSingle",
		"StructureSmallTableThickDouble",
		"StructureSmallTableThickSingle"
	};

	private static readonly HashSet<string> RectangularVanillaTablePrefabs = new(StringComparer.OrdinalIgnoreCase) {
		"StructureSmallTableRectangleDouble",
		"StructureSmallTableRectangleSingle"
	};

	private static readonly HashSet<string> VanillaWoodFramePrefabs = new(StringComparer.OrdinalIgnoreCase) {
		"StructureChair",
		"StructureChairRectangleDouble",
		"StructureChairRectangleSingle",
		"StructureChairBoothMiddle",
		"StructureChairBoothCornerLeft",
		"StructureChairThickDouble",
		"StructureChairThickSingle",
		"StructureChairBacklessDouble",
		"StructureChairBacklessSingle",
		"StructureFlatBench",
		"StructureAngledBench",
		"StructureCrewModuleChair",
		"StructureSingleBed",
		"StructureBlockBed"
	};

	/// <summary>All selectable wood finishes in scroll order.</summary>
	public static IReadOnlyList<WoodFinishSpec> All => Specs;

	/// <summary>Returns the display specification for <paramref name="finish"/>.</summary>
	public static WoodFinishSpec GetSpec(WoodFinish finish) {
		int index = (int)finish;
		return index >= 0 && index < Specs.Length ? Specs[index] : Specs[(int)DefaultFinish];
	}

	/// <summary>Sanitises a persisted or network-received finish byte.</summary>
	public static WoodFinish Sanitize(byte raw) {
		return raw < Specs.Length ? (WoodFinish)raw : DefaultFinish;
	}

	/// <summary>Cycles <paramref name="current"/> forward or backward by <paramref name="delta"/> steps.</summary>
	public static WoodFinish Cycle(WoodFinish current, int delta) {
		int count = Specs.Length;
		int idx = (int)Sanitize((byte)current);
		int next = ((idx + delta) % count + count) % count;
		return (WoodFinish)next;
	}

	/// <summary>Returns the <see cref="WoodSurfaceFamily"/> for a structure prefab name, or <see cref="WoodSurfaceFamily.None"/>.</summary>
	public static WoodSurfaceFamily ClassifyWoodSurface(string prefabName) {
		if (string.IsNullOrEmpty(prefabName)) {
			return WoodSurfaceFamily.None;
		}
		if (WoodFloorPrefabs.Contains(prefabName)) {
			return WoodSurfaceFamily.Flooring;
		}
		if (WoodWallPrefabs.Contains(prefabName)) {
			return WoodSurfaceFamily.Wall;
		}
		if (WoodPendantPrefabs.Contains(prefabName)) {
			return WoodSurfaceFamily.Pendant;
		}
		return WoodSurfaceFamily.None;
	}

	/// <summary>Returns <c>true</c> if <paramref name="prefabName"/> is one of Cozy Living's paintable carpet floor variants.</summary>
	public static bool IsCarpetFloor(string prefabName) {
		return !string.IsNullOrEmpty(prefabName) && CarpetFloorPrefabs.Contains(prefabName);
	}

	/// <summary>Returns <c>true</c> if <paramref name="prefabName"/> is Cozy Living's paintable tile floor.</summary>
	public static bool IsTileFloor(string prefabName) {
		return string.Equals(prefabName, TileFloorPrefabName, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>Returns <c>true</c> if <paramref name="prefabName"/> is a supported vanilla <c>Table</c> eligible for wood tabletops.</summary>
	public static bool IsVanillaWoodTable(string prefabName) {
		return !string.IsNullOrEmpty(prefabName) && VanillaWoodTablePrefabs.Contains(prefabName);
	}

	/// <summary>Returns <c>true</c> if <paramref name="prefabName"/> is a rectangular coffee table whose top slab is neutral.</summary>
	public static bool IsRectangularVanillaTable(string prefabName) {
		return !string.IsNullOrEmpty(prefabName) && RectangularVanillaTablePrefabs.Contains(prefabName);
	}

	/// <summary>Returns <c>true</c> if <paramref name="prefabName"/> is a supported vanilla seat or bed eligible for wooden frames.</summary>
	public static bool IsVanillaWoodFrameFurniture(string prefabName) {
		return !string.IsNullOrEmpty(prefabName) && VanillaWoodFramePrefabs.Contains(prefabName);
	}

	/// <summary>Returns <c>true</c> if <paramref name="prefabName"/> is any supported vanilla furniture piece eligible for Cozy Living wood.</summary>
	public static bool IsVanillaWoodFurniture(string prefabName) {
		return IsVanillaWoodTable(prefabName) || IsVanillaWoodFrameFurniture(prefabName);
	}
}
