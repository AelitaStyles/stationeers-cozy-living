// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Globalization;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using HarmonyLib;
using Stationeers.ModKit;
using Stationeers.PrefabKit;

namespace CozyLiving;

/// <summary>
/// Harmony patches that preserve fitted bulb colour temperatures and battery light modes across
/// paint updates, power/on-off toggles, world save/load (via <see cref="ThingStatePersistence"/>),
/// late-join synchronisation, and destruction.
/// </summary>
[HarmonyPatch]
internal static class LightVisualAndSavePatches {
	/// <summary>Re-applies bulb tints after a wall light (or overriding subclass) is painted.</summary>
	[HarmonyPatch(typeof(WallLight), nameof(WallLight.SetCustomColor), typeof(int), typeof(bool))]
	[HarmonyPostfix]
	private static void WallLight_SetCustomColor_Postfix(WallLight __instance) {
		// Ensures overriding subclasses such as LightPosts' StructureLightPole re-apply bulb tints after painting.
		LightBulbStateRegistry.ReapplyLightColors(__instance);
	}

	/// <summary>Re-applies bulb tints whenever vanilla wall-light colour refresh runs.</summary>
	[HarmonyPatch(typeof(WallLight), nameof(WallLight.SetLightsCustomColor))]
	[HarmonyPostfix]
	private static void WallLight_SetLightsCustomColor_Postfix(WallLight __instance) {
		LightBulbStateRegistry.ReapplyLightColors(__instance);
	}

	/// <summary>Re-applies the tinted emissive diffuser material when a wall light turns on.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.SetCustomColor), typeof(bool))]
	[HarmonyPostfix]
	private static void Thing_SetCustomColorEmissive_Postfix(Thing __instance, bool emissive) {
		if (!emissive || __instance is not WallLight wallLight) {
			return;
		}
		BulbTemperature temp = LightBulbStateRegistry.GetTemperature(wallLight);
		if (temp != BulbTemperature.Default) {
			LightBulbVisualApplier.ApplyEmissiveTint(wallLight, temp);
		}
	}

	/// <summary>Preserves compact bounds on hanging lights and counters after vanilla bounds caching.</summary>
	[HarmonyPatch(typeof(Structure), nameof(Structure.CachePrefabBounds))]
	[HarmonyPostfix]
	private static void Structure_CachePrefabBounds_Postfix(Structure __instance) {
		CustomLightModelHelper.TryApplyCompactBounds(__instance);
		CounterModelHelper.TryApplyCounterBounds(__instance);
	}

	/// <summary>Initialises <see cref="ThingRenderer"/> property dictionaries on cloned wall-light prefabs.</summary>
	[HarmonyPatch(typeof(WallLight), nameof(WallLight.Awake))]
	[HarmonyPrefix]
	private static void WallLight_Awake_Prefix(WallLight __instance) {
		if (!GameManager.IsBatchMode) {
			PrefabRegistryHelper.EnsureRendererPropertyDictionaries(__instance);
		}
	}

	/// <summary>Suppresses vanilla lens flares on newly instantiated wall lights.</summary>
	[HarmonyPatch(typeof(WallLight), nameof(WallLight.Awake))]
	[HarmonyPostfix]
	private static void WallLight_Awake_Postfix(WallLight __instance) {
		LightBulbVisualApplier.SuppressLensFlares(__instance);
	}

	/// <summary>Suppresses flares and applies any pending join or save bulb state once a wall light finishes loading.</summary>
	[HarmonyPatch(typeof(WallLight), nameof(WallLight.OnFinishedLoad))]
	[HarmonyPostfix]
	private static void WallLight_OnFinishedLoad_Postfix(WallLight __instance) {
		LightBulbVisualApplier.SuppressLensFlares(__instance);
		LightBulbStateRegistry.ConsumePendingIfAny(__instance);
	}

	/// <summary>Re-applies fitted bulb tints after a flashlight updates its beam state.</summary>
	[HarmonyPatch(typeof(Flashlight), nameof(Flashlight.UpdateBeamStates))]
	[HarmonyPostfix]
	private static void Flashlight_UpdateBeamStates_Postfix(Flashlight __instance) {
		LightBulbStateRegistry.ReapplyLightColors(__instance);
	}

	/// <summary>Suppresses flares and applies pending state for non-wall supported lights after loading.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.OnFinishedLoad))]
	[HarmonyPostfix]
	private static void Thing_OnFinishedLoad_Postfix(Thing __instance) {
		if (LightBulbStateRegistry.IsSupportedNonStructureLight(__instance) || LightModCompat.IsSpotlight(__instance)) {
			LightBulbVisualApplier.SuppressLensFlares(__instance);
			LightBulbStateRegistry.ConsumePendingIfAny(__instance);
		}
	}

	/// <summary>Removes per-light state when a wall light is destroyed.</summary>
	[HarmonyPatch(typeof(WallLight), nameof(WallLight.OnDestroy))]
	[HarmonyPrefix]
	private static void WallLight_OnDestroy_Prefix(WallLight __instance) {
		if (__instance != null) {
			LightBulbStateRegistry.Remove(__instance.ReferenceId);
		}
	}

	/// <summary>Removes per-light state when a supported non-wall light is destroyed.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.OnDestroy))]
	[HarmonyPrefix]
	private static void Thing_OnDestroy_Prefix(Thing __instance) {
		if (__instance != null
			&& (LightBulbStateRegistry.IsSupportedNonStructureLight(__instance) || LightModCompat.IsSpotlight(__instance))) {
			LightBulbStateRegistry.Remove(__instance.ReferenceId);
		}
	}

	/// <summary>Persists fitted bulb temperature and explicit battery mode in <c>ThingSaveData.States</c>.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.InitialiseSaveData))]
	[HarmonyPostfix]
	private static void Thing_InitialiseSaveData_Postfix(Thing __instance, ref ThingSaveData savedData) {
		if (savedData == null || !LightBulbStateRegistry.IsSupportedLight(__instance)) {
			return;
		}

		LightBulbStateRegistry.WriteTemperatureToSaveData(__instance, savedData);

		if (__instance is WallLightBattery batteryLight
			&& LightBulbStateRegistry.HasExplicitBatteryMode(batteryLight, out BatteryLightMode mode)) {
			ThingStatePersistence.Write(
				savedData,
				LightBulbStateRegistry.BatteryModeStatePrefix,
				((byte)mode).ToString(CultureInfo.InvariantCulture)
			);
		} else {
			ThingStatePersistence.Remove(savedData, LightBulbStateRegistry.BatteryModeStatePrefix);
		}
	}

	/// <summary>Restores fitted bulb temperature and battery mode from <c>ThingSaveData.States</c>.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.DeserializeSave))]
	[HarmonyPostfix]
	private static void Thing_DeserializeSave_Postfix(Thing __instance, ThingSaveData saveData) {
		if (saveData == null || !LightBulbStateRegistry.IsSupportedLight(__instance)) {
			return;
		}

		LightBulbStateRegistry.ReadTemperatureFromSaveData(__instance, saveData);

		if (__instance is WallLightBattery batteryLight
			&& ThingStatePersistence.TryRead(saveData, LightBulbStateRegistry.BatteryModeStatePrefix, out string rawMode)
			&& byte.TryParse(rawMode, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte parsedMode)) {
			LightBulbStateRegistry.SetBatteryMode(batteryLight, BatteryBackupLogic.Sanitize(parsedMode), broadcast: false);
		}
	}
}
