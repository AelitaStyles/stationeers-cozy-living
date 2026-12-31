// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Xunit;

namespace CozyLiving.Tests;

public sealed class WoodFinishTests {
	[Fact]
	public void Catalog_HasThreeFinishesInScrollOrder() {
		Assert.Equal(3, WoodFinishCatalog.All.Count);
		Assert.Equal(WoodFinish.Pine, WoodFinishCatalog.All[0].Id);
		Assert.Equal(WoodFinish.Oak, WoodFinishCatalog.All[1].Id);
		Assert.Equal(WoodFinish.DarkOak, WoodFinishCatalog.All[2].Id);
	}

	[Fact]
	public void Cycle_WrapsForwardAndBackward() {
		Assert.Equal(WoodFinish.Oak, WoodFinishCatalog.Cycle(WoodFinish.Pine, 1));
		Assert.Equal(WoodFinish.DarkOak, WoodFinishCatalog.Cycle(WoodFinish.Oak, 1));
		Assert.Equal(WoodFinish.Pine, WoodFinishCatalog.Cycle(WoodFinish.DarkOak, 1));
		Assert.Equal(WoodFinish.DarkOak, WoodFinishCatalog.Cycle(WoodFinish.Pine, -1));
	}

	[Theory]
	[InlineData((byte)0, WoodFinish.Pine)]
	[InlineData((byte)1, WoodFinish.Oak)]
	[InlineData((byte)2, WoodFinish.DarkOak)]
	[InlineData((byte)99, WoodFinishCatalog.DefaultFinish)]
	public void Sanitize_ClampsInvalidBytesToDefault(byte raw, WoodFinish expected) {
		Assert.Equal(expected, WoodFinishCatalog.Sanitize(raw));
	}

	[Theory]
	[InlineData(WoodFinishCatalog.WoodFloorPrefabName, WoodSurfaceFamily.Flooring)]
	[InlineData(WoodFinishCatalog.WoodFloorEdgePrefabName, WoodSurfaceFamily.Flooring)]
	[InlineData(WoodFinishCatalog.WoodFloorCornerPrefabName, WoodSurfaceFamily.Flooring)]
	[InlineData(WoodFinishCatalog.WoodWallSlabPrefabName, WoodSurfaceFamily.Wall)]
	[InlineData(WoodFinishCatalog.WoodWallSlatsPrefabName, WoodSurfaceFamily.Wall)]
	[InlineData(WoodFinishCatalog.CounterWoodShortPrefabName, WoodSurfaceFamily.Wall)]
	[InlineData(WoodFinishCatalog.CounterWoodPowerlessShortPrefabName, WoodSurfaceFamily.Wall)]
	[InlineData(WoodFinishCatalog.CounterWoodCornerPrefabName, WoodSurfaceFamily.Wall)]
	[InlineData(WoodFinishCatalog.CounterWoodPowerlessCornerPrefabName, WoodSurfaceFamily.Wall)]
	[InlineData(WoodFinishCatalog.CounterWoodOuterCornerPrefabName, WoodSurfaceFamily.Wall)]
	[InlineData(WoodFinishCatalog.LightPendantSimpleWoodPrefabName, WoodSurfaceFamily.Pendant)]
	[InlineData(WoodFinishCatalog.CarpetFloorPrefabName, WoodSurfaceFamily.None)]
	[InlineData("StructureWallFlat", WoodSurfaceFamily.None)]
	public void ClassifyWoodSurface_MapsPrefabsCorrectly(string prefabName, WoodSurfaceFamily expected) {
		Assert.Equal(expected, WoodFinishCatalog.ClassifyWoodSurface(prefabName));
	}

	[Theory]
	[InlineData(WoodFinishCatalog.CarpetFloorPrefabName, true)]
	[InlineData(WoodFinishCatalog.CarpetFloorEdgePrefabName, true)]
	[InlineData(WoodFinishCatalog.CarpetFloorCornerPrefabName, true)]
	[InlineData(WoodFinishCatalog.WoodFloorPrefabName, false)]
	public void IsCarpetFloor_MatchesCarpetVariantsOnly(string prefabName, bool expected) {
		Assert.Equal(expected, WoodFinishCatalog.IsCarpetFloor(prefabName));
	}

	[Theory]
	[InlineData("KitchenTableShort", true, false)]
	[InlineData("KitchenTableTall", true, false)]
	[InlineData("KitchenTableSimpleShort", true, false)]
	[InlineData("StructureSmallTableDinnerSingle", true, false)]
	[InlineData("StructureSmallTableBacklessDouble", true, false)]
	[InlineData("StructureSmallTableThickSingle", true, false)]
	[InlineData("StructureSmallTableRectangleSingle", true, true)]
	[InlineData("StructureSmallTableRectangleDouble", true, true)]
	[InlineData("StructureChairRectangleDouble", false, false)]
	[InlineData("StructureBench", false, false)]
	public void VanillaWoodTableClassification_MatchesTablesAndRectangularVariant(
		string prefabName,
		bool expectedTable,
		bool expectedRectangular
	) {
		Assert.Equal(expectedTable, WoodFinishCatalog.IsVanillaWoodTable(prefabName));
		Assert.Equal(expectedRectangular, WoodFinishCatalog.IsRectangularVanillaTable(prefabName));
	}

	[Theory]
	[InlineData("StructureChair", true)]
	[InlineData("StructureChairRectangleDouble", true)]
	[InlineData("StructureChairBoothMiddle", true)]
	[InlineData("StructureFlatBench", true)]
	[InlineData("StructureSingleBed", true)]
	[InlineData("StructureBlockBed", true)]
	[InlineData("KitchenTableShort", false)]
	[InlineData("StructureBench", false)]
	public void IsVanillaWoodFrameFurniture_MatchesSeatsAndBedsOnly(string prefabName, bool expected) {
		Assert.Equal(expected, WoodFinishCatalog.IsVanillaWoodFrameFurniture(prefabName));
	}

	[Theory]
	[InlineData(WoodFinishCatalog.LightSlabPrefabName, true, LightFixtureKind.Tube)]
	[InlineData(WoodFinishCatalog.LightPendantSimplePrefabName, true, LightFixtureKind.Bulb)]
	[InlineData(WoodFinishCatalog.LightPendantSimpleWoodPrefabName, true, LightFixtureKind.Bulb)]
	public void LightClassifier_ClassifiesNewCozyLights(string prefabName, bool isWallLight, LightFixtureKind expected) {
		Assert.Equal(expected, LightFixtureClassifier.Classify(prefabName, isWallLight));
	}

	[Fact]
	public void QuantizeTileFrac_SnapsTinySignedNoiseAroundIntegersToZero() {
		Assert.Equal(0, WoodFloorUvMath.QuantizeTileFrac(0f, 1f));
		Assert.Equal(0, WoodFloorUvMath.QuantizeTileFrac(1e-6f, 1f));
		Assert.Equal(0, WoodFloorUvMath.QuantizeTileFrac(-1e-6f, 1f));
		Assert.Equal(0, WoodFloorUvMath.QuantizeTileFrac(1.999999f, 1f));
		Assert.Equal(0, WoodFloorUvMath.QuantizeTileFrac(-2.000001f, 1f));
		Assert.Equal(500, WoodFloorUvMath.QuantizeTileFrac(2.5f, 1f));
		Assert.Equal(500, WoodFloorUvMath.QuantizeTileFrac(-1.5f, 1f));
	}

	[Fact]
	public void WoodFloorUvKey_MatchesAcrossBigGridCellsAtSameRotation() {
		var bx = new QuantizedVec3(1000, 0, 0);
		var by = new QuantizedVec3(0, 1000, 0);
		var bz = new QuantizedVec3(0, 0, 1000);

		var keyA = new WoodFloorUvKey(
			42,
			2,
			bx,
			by,
			bz,
			new QuantizedVec3(
				WoodFloorUvMath.QuantizeTileFrac(0f, WoodFloorUvMath.FloorTileMeters),
				WoodFloorUvMath.QuantizeTileFrac(-1f, WoodFloorUvMath.FloorTileMeters),
				WoodFloorUvMath.QuantizeTileFrac(0f, WoodFloorUvMath.FloorTileMeters)
			)
		);
		var keyB = new WoodFloorUvKey(
			42,
			2,
			bx,
			by,
			bz,
			new QuantizedVec3(
				WoodFloorUvMath.QuantizeTileFrac(6f, WoodFloorUvMath.FloorTileMeters),
				WoodFloorUvMath.QuantizeTileFrac(3f, WoodFloorUvMath.FloorTileMeters),
				WoodFloorUvMath.QuantizeTileFrac(-4f, WoodFloorUvMath.FloorTileMeters)
			)
		);
		var keyRotated = new WoodFloorUvKey(
			42,
			2,
			new QuantizedVec3(0, 0, -1000),
			by,
			new QuantizedVec3(1000, 0, 0),
			keyA.FracOrigin
		);

		Assert.Equal(keyA, keyB);
		Assert.Equal(keyA.GetHashCode(), keyB.GetHashCode());
		Assert.NotEqual(keyA, keyRotated);
	}

	[Fact]
	public void ProjectWorldUv_KeepsPatternDirectionAndSeamAlignmentAcrossRotatedTiles() {
		// Tile A centred at (0, 0, 0) unrotated; Tile B centred at (2, 0, 0) rotated 90° around Y.
		// Shared seam vertex at world (1, 0.13, 1): local offset (+1, 0.13, +1) on A, (-1, 0.13, +1) on B.
		float fracAx = WoodFloorUvMath.UnquantizeTileFrac(WoodFloorUvMath.QuantizeTileFrac(0f, 1f), 1f);
		float fracBx = WoodFloorUvMath.UnquantizeTileFrac(WoodFloorUvMath.QuantizeTileFrac(2f, 1f), 1f);

		WoodFloorUvMath.ProjectWorldUv(fracAx + 1f, 0.13f, 1f, 0f, 1f, 0f, 1f, out float uA, out float vA);
		WoodFloorUvMath.ProjectWorldUv(fracBx - 1f, 0.13f, 1f, 0f, 1f, 0f, 1f, out float uB, out float vB);

		// Modulo-1 coordinates match across the seam (exact integer difference).
		Assert.Equal(0f, (uA - uB) % 1f, 5);
		Assert.Equal(0f, (vA - vB) % 1f, 5);

		// Stepping +0.5 m in world +X advances U by +0.5 on both tiles regardless of tile rotation.
		WoodFloorUvMath.ProjectWorldUv(fracAx + 0.5f, 0.13f, 0f, 0f, 1f, 0f, 1f, out float uA2, out float vA2);
		WoodFloorUvMath.ProjectWorldUv(fracBx + 0.5f, 0.13f, 0f, 0f, 1f, 0f, 1f, out float uB2, out float vB2);
		Assert.Equal(uA2, uB2, 5);
		Assert.Equal(vA2, vB2, 5);
	}
}
