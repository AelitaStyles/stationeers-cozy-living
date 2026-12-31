// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace CozyLiving;

/// <summary>
/// Colour temperature preset fitted into a compatible light fixture.
/// </summary>
public enum BulbTemperature : byte {
	/// <summary>Unmodified vanilla factory bulb.</summary>
	Default = 0,

	/// <summary>2200 K deep golden amber glow (pubs, lounges, bedside mood lighting).</summary>
	Candlelight2200K = 1,

	/// <summary>2700 K classic warm incandescent white (living rooms, bedrooms, hotels).</summary>
	WarmWhite2700K = 2,

	/// <summary>3000 K clean warm-neutral white (kitchens, bathrooms, common areas).</summary>
	SoftWhite3000K = 3,

	/// <summary>4000 K balanced neutral white (offices, corridors, hab decks).</summary>
	NeutralWhite4000K = 4,

	/// <summary>5000 K crisp utilitarian white (workshops, factories, engineering bays).</summary>
	CoolWhite5000K = 5,

	/// <summary>6500 K stark blue-tinted daylight (hospitals, cleanrooms, airlocks).</summary>
	ColdDaylight6500K = 6
}

/// <summary>
/// Immutable metadata and normalised sRGB blackbody tint for a <see cref="BulbTemperature"/>.
/// </summary>
public readonly struct BulbTemperatureSpec {
	/// <summary>Preset this specification describes.</summary>
	public BulbTemperature Id { get; }

	/// <summary>Colour temperature in kelvin.</summary>
	public int Kelvin { get; }

	/// <summary>Descriptive preset name, such as "Warm White".</summary>
	public string Name { get; }

	/// <summary>Short note on where this temperature suits best.</summary>
	public string UsageSummary { get; }

	/// <summary>Tint as a hex colour string for rich text.</summary>
	public string HexColor { get; }

	/// <summary>Red tint component, 0 to 1.</summary>
	public float R { get; }

	/// <summary>Green tint component, 0 to 1.</summary>
	public float G { get; }

	/// <summary>Blue tint component, 0 to 1.</summary>
	public float B { get; }

	/// <summary>
	/// Creates an immutable colour temperature specification.
	/// </summary>
	public BulbTemperatureSpec(
		BulbTemperature id,
		int kelvin,
		string name,
		string usageSummary,
		string hexColor,
		float r,
		float g,
		float b
	) {
		Id = id;
		Kelvin = kelvin;
		Name = name;
		UsageSummary = usageSummary;
		HexColor = hexColor;
		R = r;
		G = g;
		B = b;
	}

	/// <summary>Formatted display label such as <c>Warm White (2700 K)</c>.</summary>
	public string DisplayLabel => Kelvin > 0 ? $"{Name} ({Kelvin} K)" : Name;

	/// <summary>Short Kelvin tag such as <c>2700K</c>.</summary>
	public string ShortTag => Kelvin > 0 ? $"{Kelvin}K" : "Stock";
}

/// <summary>
/// Catalogue of selectable bulb colour temperatures, cycling helpers, and optical glass-filtering maths.
/// Pure C# (no UnityEngine dependency) so it can be unit-tested directly.
/// </summary>
public static class BulbTemperatureCatalog {
	/// <summary>Default selection for newly crafted packs.</summary>
	public const BulbTemperature DefaultPackSelection = BulbTemperature.WarmWhite2700K;

	private static readonly BulbTemperatureSpec DefaultSpec = new(
		BulbTemperature.Default,
		kelvin: 0,
		name: "Factory Default",
		usageSummary: "Standard unmodified fixture lamp.",
		hexColor: "#FFFFFF",
		r: 1f,
		g: 1f,
		b: 1f
	);

	private static readonly BulbTemperatureSpec[] SelectableSpecs = {
		new(
			BulbTemperature.Candlelight2200K,
			kelvin: 2200,
			name: "Candlelight",
			usageSummary: "Deep golden amber for lounges, bars, and mood lighting.",
			hexColor: "#FF943D",
			r: 1.00f,
			g: 0.58f,
			b: 0.24f
		),
		new(
			BulbTemperature.WarmWhite2700K,
			kelvin: 2700,
			name: "Warm White",
			usageSummary: "Cosy home incandescent glow for quarters and bedrooms.",
			hexColor: "#FFB86B",
			r: 1.00f,
			g: 0.72f,
			b: 0.42f
		),
		new(
			BulbTemperature.SoftWhite3000K,
			kelvin: 3000,
			name: "Soft White",
			usageSummary: "Clean, welcoming warmth for kitchens, galleys, and common rooms.",
			hexColor: "#FFC98A",
			r: 1.00f,
			g: 0.79f,
			b: 0.54f
		),
		new(
			BulbTemperature.NeutralWhite4000K,
			kelvin: 4000,
			name: "Neutral White",
			usageSummary: "Balanced crisp white for corridors, offices, and greenhouses.",
			hexColor: "#FFE6C7",
			r: 1.00f,
			g: 0.90f,
			b: 0.78f
		),
		new(
			BulbTemperature.CoolWhite5000K,
			kelvin: 5000,
			name: "Cool White",
			usageSummary: "Bright utilitarian white for workshops, factories, and engineering bays.",
			hexColor: "#FFF7F0",
			r: 1.00f,
			g: 0.97f,
			b: 0.94f
		),
		new(
			BulbTemperature.ColdDaylight6500K,
			kelvin: 6500,
			name: "Cold Daylight",
			usageSummary: "Stark, faintly blue clinical light for medbays, cleanrooms, and airlocks.",
			hexColor: "#DBEDFF",
			r: 0.86f,
			g: 0.93f,
			b: 1.00f
		)
	};

	/// <summary>All selectable colour temperature presets in ascending Kelvin order.</summary>
	public static IReadOnlyList<BulbTemperatureSpec> Selectable => SelectableSpecs;

	/// <summary>Returns true if <paramref name="temperature"/> is a valid selectable preset.</summary>
	public static bool IsSelectable(BulbTemperature temperature) {
		return temperature >= BulbTemperature.Candlelight2200K
			&& temperature <= BulbTemperature.ColdDaylight6500K;
	}

	/// <summary>
	/// Clamps an arbitrary byte value to a valid <see cref="BulbTemperature"/>,
	/// falling back to <see cref="BulbTemperature.Default"/> if out of range.
	/// </summary>
	public static BulbTemperature Sanitize(byte rawValue) {
		BulbTemperature candidate = (BulbTemperature)rawValue;
		return candidate == BulbTemperature.Default || IsSelectable(candidate)
			? candidate
			: BulbTemperature.Default;
	}

	/// <summary>
	/// Clamps an arbitrary byte value to a valid selectable pack preset,
	/// falling back to <see cref="DefaultPackSelection"/> if invalid.
	/// </summary>
	public static BulbTemperature SanitizePackSelection(byte rawValue) {
		BulbTemperature candidate = (BulbTemperature)rawValue;
		return IsSelectable(candidate) ? candidate : DefaultPackSelection;
	}

	/// <summary>Returns the specification for <paramref name="temperature"/>.</summary>
	public static BulbTemperatureSpec GetSpec(BulbTemperature temperature) {
		if (!IsSelectable(temperature)) {
			return DefaultSpec;
		}
		return SelectableSpecs[(int)temperature - 1];
	}

	/// <summary>Cycles to the next or previous selectable preset, wrapping around.</summary>
	public static BulbTemperature Cycle(BulbTemperature current, int step = 1) {
		int count = SelectableSpecs.Length;
		int currentIndex = IsSelectable(current)
			? (int)current - 1
			: (int)DefaultPackSelection - 1;
		int nextIndex = ((currentIndex + step) % count + count) % count;
		return SelectableSpecs[nextIndex].Id;
	}

	/// <summary>
	/// Multiplies a fixture's painted glass/light RGB colour by the bulb's Kelvin tint
	/// (simulating a coloured glass diffuser over a warm or cool light source).
	/// </summary>
	public static (float R, float G, float B) BlendLightColor(
		float glassR,
		float glassG,
		float glassB,
		BulbTemperature temperature
	) {
		if (!IsSelectable(temperature)) {
			return (Clamp01(glassR), Clamp01(glassG), Clamp01(glassB));
		}

		BulbTemperatureSpec spec = GetSpec(temperature);
		return (
			Clamp01(glassR * spec.R),
			Clamp01(glassG * spec.G),
			Clamp01(glassB * spec.B)
		);
	}

	/// <summary>Clamps <paramref name="value"/> to the inclusive unit range [0, 1].</summary>
	private static float Clamp01(float value) {
		if (value < 0f) {
			return 0f;
		}
		if (value > 1f) {
			return 1f;
		}
		return value;
	}
}
