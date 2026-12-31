// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using LaunchPadBooster.Utils;
using Stationeers.ModKit;

namespace CozyLiving;

/// <summary>
/// Optional soft-compatibility bridge that registers Cozy Living's unauthorised media circuitboards
/// and pirate firmware floppy with Authorised Personnel's <c>ContrabandApi</c> so walk-in
/// Security Scanners flag them automatically when both mods are installed.
/// </summary>
internal static class ContrabandCompatBridge {
	private static readonly string[] ContrabandPrefabs = {
		"CircuitboardJukebox",
		"CircuitboardRadio",
		"CircuitboardTv",
		"MotherboardPCModded",
		DancefloorRegistrar.KitPrefabName,
		DiscoBallRegistrar.KitPrefabName,
		ContrabandFirmwareDisk.PrefabName
	};

	private static readonly SoftApiBridge<Action<string>> ApiBridge = new(
		"AuthorisedPersonnel.Api.ContrabandApi",
		apiType => CompatUtils.TryMakeDelegate(apiType, "RegisterPrefab", out Action<string> fn) ? fn : null,
		msg => CozyLivingPlugin.Log?.LogWarning(msg)
	);
	private static bool _registered;

	/// <summary>
	/// Probes loaded assemblies for <c>AuthorisedPersonnel.Api.ContrabandApi</c> and registers
	/// all contraband media items once. Safe to call repeatedly across load phases.
	/// </summary>
	public static void TryRegister() {
		if (_registered || !ApiBridge.TryGet(out Action<string> registerPrefab)) {
			return;
		}

		for (int i = 0; i < ContrabandPrefabs.Length; i++) {
			try {
				registerPrefab(ContrabandPrefabs[i]);
			} catch (Exception ex) {
				CozyLivingPlugin.Log?.LogWarning($"ContrabandApi.RegisterPrefab failed: {ex.Message}");
			}
		}
		_registered = true;
		CozyLivingPlugin.Log?.LogInfo(
			$"Registered {ContrabandPrefabs.Length} contraband media items with Authorised Personnel."
		);
	}

	/// <summary>Disposes the assembly probe and clears registration state on plugin shutdown.</summary>
	public static void Shutdown() {
		ApiBridge.Dispose();
		_registered = false;
	}
}
