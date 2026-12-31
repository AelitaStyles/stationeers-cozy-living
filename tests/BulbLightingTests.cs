// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Xunit;

namespace CozyLiving.Tests;

/// <summary>
/// Unit tests for <see cref="BulbTemperatureCatalog"/> and <see cref="LightFixtureClassifier"/>.
/// </summary>
public sealed class BulbLightingTests {
	/// <summary>Verifies selectable presets are ordered by ascending Kelvin with normalised RGB channels.</summary>
	[Fact]
	public void SelectablePresets_AreInAscendingKelvinOrder() {
		int previousKelvin = 0;
		Assert.Equal(6, BulbTemperatureCatalog.Selectable.Count);

		foreach (BulbTemperatureSpec spec in BulbTemperatureCatalog.Selectable) {
			Assert.True(BulbTemperatureCatalog.IsSelectable(spec.Id));
			Assert.True(spec.Kelvin > previousKelvin, $"Expected {spec.Kelvin} > {previousKelvin}");
			Assert.InRange(spec.R, 0f, 1f);
			Assert.InRange(spec.G, 0f, 1f);
			Assert.InRange(spec.B, 0f, 1f);
			previousKelvin = spec.Kelvin;
		}
	}

	/// <summary>Verifies forward and backward cycling wraps around the preset catalogue.</summary>
	[Fact]
	public void Cycle_WrapsForwardAndBackward() {
		Assert.Equal(
			BulbTemperature.WarmWhite2700K,
			BulbTemperatureCatalog.Cycle(BulbTemperature.Candlelight2200K, 1)
		);
		Assert.Equal(
			BulbTemperature.Candlelight2200K,
			BulbTemperatureCatalog.Cycle(BulbTemperature.ColdDaylight6500K, 1)
		);
		Assert.Equal(
			BulbTemperature.ColdDaylight6500K,
			BulbTemperatureCatalog.Cycle(BulbTemperature.Candlelight2200K, -1)
		);
	}

	/// <summary>Verifies out-of-range temperature bytes fall back to safe defaults.</summary>
	[Fact]
	public void Sanitize_RejectsInvalidValuesSafely() {
		Assert.Equal(BulbTemperature.Default, BulbTemperatureCatalog.Sanitize(0));
		Assert.Equal(BulbTemperature.Default, BulbTemperatureCatalog.Sanitize(99));
		Assert.Equal(
			BulbTemperatureCatalog.DefaultPackSelection,
			BulbTemperatureCatalog.SanitizePackSelection(0)
		);
		Assert.Equal(
			BulbTemperatureCatalog.DefaultPackSelection,
			BulbTemperatureCatalog.SanitizePackSelection(255)
		);
	}

	/// <summary>Verifies the factory default bulb leaves painted glass colour unchanged.</summary>
	[Fact]
	public void BlendLightColor_DefaultPreservesGlassColor() {
		var blended = BulbTemperatureCatalog.BlendLightColor(0.8f, 0.2f, 0.4f, BulbTemperature.Default);
		Assert.Equal(0.8f, blended.R, 4);
		Assert.Equal(0.2f, blended.G, 4);
		Assert.Equal(0.4f, blended.B, 4);
	}

	/// <summary>Verifies a warm bulb behind clear white glass outputs the bulb's own tint.</summary>
	[Fact]
	public void BlendLightColor_WarmBulbBehindWhiteGlassEmitsWarmTint() {
		BulbTemperatureSpec warm = BulbTemperatureCatalog.GetSpec(BulbTemperature.WarmWhite2700K);
		var blended = BulbTemperatureCatalog.BlendLightColor(1f, 1f, 1f, BulbTemperature.WarmWhite2700K);
		Assert.Equal(warm.R, blended.R, 4);
		Assert.Equal(warm.G, blended.G, 4);
		Assert.Equal(warm.B, blended.B, 4);
	}

	/// <summary>Verifies a candlelight bulb behind red glass deepens into amber-red.</summary>
	[Fact]
	public void BlendLightColor_WarmBulbBehindRedGlassShiftsDeeperAmberRed() {
		var blended = BulbTemperatureCatalog.BlendLightColor(1f, 0.25f, 0.25f, BulbTemperature.Candlelight2200K);
		Assert.Equal(1.0f, blended.R, 4);
		Assert.True(blended.G < 0.20f);
		Assert.True(blended.B < 0.10f);
	}

	/// <summary>Verifies vanilla and modded light prefabs classify to the expected lamp form factor.</summary>
	[Theory]
	[InlineData("StructureWallLight", true, LightFixtureKind.Bulb)]
	[InlineData("StructureWallLightBattery", true, LightFixtureKind.Bulb)]
	[InlineData("StructureLightRound", true, LightFixtureKind.Bulb)]
	[InlineData("StructureLightRoundSmall", true, LightFixtureKind.Bulb)]
	[InlineData("StructureLightRoundAngled", true, LightFixtureKind.Bulb)]
	[InlineData("StructureFlashingLight", true, LightFixtureKind.Bulb)]
	[InlineData("StructureCrewModuleLight", true, LightFixtureKind.Bulb)]
	[InlineData("ApplianceDeskLampLeft", false, LightFixtureKind.Bulb)]
	[InlineData("ApplianceDeskLampRight", false, LightFixtureKind.Bulb)]
	[InlineData("ItemFlashlight", false, LightFixtureKind.Bulb)]
	[InlineData("ItemHeadlamp", false, LightFixtureKind.Bulb)]
	[InlineData("StructureLightLong", true, LightFixtureKind.Tube)]
	[InlineData("StructureLightLongAngled", true, LightFixtureKind.Tube)]
	[InlineData("StructureLightLongWide", true, LightFixtureKind.Tube)]
	[InlineData("StructureWallPaddedArchLightsFittings", true, LightFixtureKind.Tube)]
	[InlineData("StructureCustomModLongLight", true, LightFixtureKind.Tube)]
	[InlineData("StructureCustomModSconce", true, LightFixtureKind.Bulb)]
	[InlineData("StructureWallIron", false, LightFixtureKind.None)]
	public void Classifier_MapsFixturesToBulbOrTube(string prefabName, bool isWallLight, LightFixtureKind expected) {
		Assert.Equal(expected, LightFixtureClassifier.Classify(prefabName, isWallLight));
	}
}
