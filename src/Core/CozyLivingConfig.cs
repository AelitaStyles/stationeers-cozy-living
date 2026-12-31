// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using BepInEx.Configuration;
using Stationeers.ModKit;

namespace CozyLiving;

/// <summary>
/// BepInEx configuration entries for Cozy Living (editable in StationeersLaunchPad's mod config menu).
/// </summary>
internal static class CozyLivingConfig {
	private static ConfigEntry<float> _flashingLightDegreesPerSecond;
	private static ConfigEntry<bool> _tintFlashingLightGlass;
	private static ConfigEntry<bool> _batteryLightDefaultEmergency;

	/// <summary>Rotation speed of the vanilla Flashing Light in degrees per second (default 360).</summary>
	public static float FlashingLightDegreesPerSecond => ConfigHelper.Read(_flashingLightDegreesPerSecond, 360f);

	/// <summary>Whether to tint the vanilla Flashing Light's glass dome to match its painted colour.</summary>
	public static bool TintFlashingLightGlass => ConfigHelper.Read(_tintFlashingLightGlass, true);

	/// <summary>Whether Wall Light Battery defaults to Automatic Emergency Backup mode.</summary>
	public static bool BatteryLightDefaultEmergency => ConfigHelper.Read(_batteryLightDefaultEmergency, true);

	/// <summary>Binds all Cozy Living configuration entries to <paramref name="config"/>.</summary>
	public static void Bind(ConfigFile config) {
		if (config == null) {
			return;
		}

		_flashingLightDegreesPerSecond = config.Bind(
			section: "Lighting",
			key: "FlashingLightRotationSpeed",
			defaultValue: 360f,
			configDescription: new ConfigDescription(
				"Flashing Light rotation speed in degrees/sec (vanilla: 720, default: 360, 0: stationary).",
				new AcceptableValueRange<float>(0f, 720f)
			)
		);

		_tintFlashingLightGlass = config.Bind(
			section: "Lighting",
			key: "TintFlashingLightGlass",
			defaultValue: true,
			description: "Tint the Flashing Light glass dome to match its paint colour."
		);

		_batteryLightDefaultEmergency = config.Bind(
			section: "Lighting",
			key: "BatteryLightDefaultEmergency",
			defaultValue: true,
			description: "Default Wall Light Battery to Automatic Emergency Backup mode."
		);

		JukeboxConfig.Bind(config);
		RadioConfig.Bind(config);
		TvConfig.Bind(config);
	}

	/// <summary>Clears cached config entry references on plugin shutdown.</summary>
	public static void Reset() {
		_flashingLightDegreesPerSecond = null;
		_tintFlashingLightGlass = null;
		_batteryLightDefaultEmergency = null;
	}
}
