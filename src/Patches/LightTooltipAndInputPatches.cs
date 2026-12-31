// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Inventory;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using HarmonyLib;
using Stationeers.ModKit;

namespace CozyLiving;

/// <summary>
/// Harmony patches that intercept mouse-wheel scrolling on held <see cref="IScrollCycleItem"/> items
/// and append fitted lamp colour temperatures and battery modes to light hover tooltips.
/// </summary>
[HarmonyPatch]
internal static class LightTooltipAndInputPatches {
	/// <summary>Intercepts mouse-wheel scrolling while holding a scrollable Cozy Living item.</summary>
	[HarmonyPatch(typeof(InventoryManager), nameof(InventoryManager.CheckDisplaySlotInput))]
	[HarmonyPrefix]
	private static bool InventoryManager_CheckDisplaySlotInput_Prefix(InventoryManager __instance) {
		return !InteractionHelper.TryHandleHeldItemScroll(__instance);
	}

	/// <summary>Appends fitted lamp temperature and battery backup mode lines to light hover tooltips.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
	[HarmonyPostfix]
	private static void Thing_GetPassiveTooltip_Postfix(Thing __instance, ref PassiveTooltip __result) {
		if (!LightBulbStateRegistry.IsSupportedLight(__instance)) {
			return;
		}

		BulbTemperature temp = LightBulbStateRegistry.GetTemperature(__instance);
		if (temp != BulbTemperature.Default) {
			LightFixtureKind kind = LightBulbStateRegistry.ClassifyLightThing(__instance);
			BulbTemperatureSpec spec = BulbTemperatureCatalog.GetSpec(temp);
			string lampLabel = LightFixtureClassifier.GetLampDisplayName(kind);
			InteractionHelper.AppendPassiveTooltipLine(ref __result, $"<color={spec.HexColor}>{lampLabel}: {spec.DisplayLabel}</color>");
		}

		if (__instance is WallLightBattery batteryLight) {
			BatteryLightMode mode = LightBulbStateRegistry.GetBatteryMode(batteryLight);
			string modeName = BatteryBackupLogic.GetDisplayName(mode);
			InteractionHelper.AppendPassiveTooltipLine(ref __result, $"Mode: {modeName}");
		}
	}
}
