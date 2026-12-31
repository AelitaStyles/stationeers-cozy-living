// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Assets.Scripts.Objects.Pipes;
using Assets.Scripts.Objects.Structures;
using HarmonyLib;

namespace CozyLiving;

/// <summary>
/// Adds automatic emergency-backup behaviour and <see cref="LogicType.Mode"/> support to
/// vanilla <see cref="WallLightBattery"/> fixtures.
/// </summary>
[HarmonyPatch]
internal static class BatteryLightPatches {
	private static readonly ConcurrentDictionary<long, byte> TransitionCounters = new();

	/// <summary>Clears per-light debounce counters on world unload or shutdown.</summary>
	public static void ClearSessionState() {
		TransitionCounters.Clear();
	}

	/// <summary>Removes debounce state for a destroyed light.</summary>
	public static void Remove(long referenceId) {
		TransitionCounters.TryRemove(referenceId, out _);
	}

	/// <summary>Evaluates grid power health and debounced blackout transitions for Automatic battery lights.</summary>
	[HarmonyPatch(typeof(WallLightBattery), nameof(WallLightBattery.OnPowerTick))]
	[HarmonyPostfix]
	private static void WallLightBattery_OnPowerTick_Postfix(WallLightBattery __instance) {
		if (!IsEligibleForPowerTick(__instance)) {
			return;
		}

		if (LightBulbStateRegistry.GetBatteryMode(__instance) != BatteryLightMode.Automatic) {
			TransitionCounters.TryRemove(__instance.ReferenceId, out _);
			return;
		}

		bool hasGridPower = HasHealthyGridPower(__instance);
		BatteryCell battery = __instance.Battery;
		bool hasBatteryCharge = battery != null && !battery.IsEmpty;

		byte ticks = GetTransitionTicks(__instance.ReferenceId);
		int? desiredOnOff = BatteryBackupLogic.EvaluateAutomaticState(
			__instance.OnOff,
			hasGridPower,
			hasBatteryCharge,
			ref ticks
		);

		StoreTransitionTicks(__instance.ReferenceId, ticks);

		if (desiredOnOff.HasValue && __instance.InteractOnOff != null) {
			OnServer.Interact(__instance.InteractOnOff, desiredOnOff.Value, skipAnimation: true);
		}
	}

	/// <summary>Returns true when simulation is running and the battery light is an active world structure.</summary>
	private static bool IsEligibleForPowerTick(WallLightBattery light) {
		return GameManager.RunSimulation
			&& light != null
			&& !light.IsCursor
			&& GameManager.GameState == GameState.Running;
	}

	/// <summary>Returns true when the battery light's cable network has healthy grid power.</summary>
	private static bool HasHealthyGridPower(WallLightBattery light) {
		CableNetwork network = light.PowerCableNetwork;
		return network != null
			&& BatteryBackupLogic.IsGridPowerHealthy(true, network.PotentialLoad, network.ShortfallLoad);
	}

	/// <summary>Gets the current debounce tick counter for <paramref name="referenceId"/>.</summary>
	private static byte GetTransitionTicks(long referenceId) {
		return TransitionCounters.TryGetValue(referenceId, out byte existing) ? existing : (byte)0;
	}

	/// <summary>Persists or clears the debounce tick counter for <paramref name="referenceId"/>.</summary>
	private static void StoreTransitionTicks(long referenceId, byte ticks) {
		if (ticks == 0) {
			TransitionCounters.TryRemove(referenceId, out _);
		} else {
			TransitionCounters[referenceId] = ticks;
		}
	}

	/// <summary>Exposes <see cref="LogicType.Mode"/> as readable on completed <see cref="WallLightBattery"/> structures.</summary>
	[HarmonyPatch(typeof(Device), nameof(Device.CanLogicRead), typeof(LogicType))]
	[HarmonyPostfix]
	private static void Device_CanLogicRead_Postfix(Device __instance, LogicType logicType, ref bool __result) {
		if (logicType == LogicType.Mode && __instance is WallLightBattery && __instance.IsStructureCompleted) {
			__result = true;
		}
	}

	/// <summary>Exposes <see cref="LogicType.Mode"/> as writable on completed <see cref="WallLightBattery"/> structures.</summary>
	[HarmonyPatch(typeof(Device), nameof(Device.CanLogicWrite), typeof(LogicType))]
	[HarmonyPostfix]
	private static void Device_CanLogicWrite_Postfix(Device __instance, LogicType logicType, ref bool __result) {
		if (logicType == LogicType.Mode && __instance is WallLightBattery && __instance.IsStructureCompleted) {
			__result = true;
		}
	}

	/// <summary>Returns the current <see cref="BatteryLightMode"/> (0 = Automatic, 1 = Manual) for <see cref="LogicType.Mode"/> reads.</summary>
	[HarmonyPatch(typeof(Device), nameof(Device.GetLogicValue), typeof(LogicType))]
	[HarmonyPrefix]
	private static bool Device_GetLogicValue_Prefix(Device __instance, LogicType logicType, ref double __result) {
		if (logicType == LogicType.Mode && __instance is WallLightBattery batteryLight) {
			__result = (double)LightBulbStateRegistry.GetBatteryMode(batteryLight);
			return false;
		}
		return true;
	}

	/// <summary>Updates the <see cref="BatteryLightMode"/> on <see cref="LogicType.Mode"/> writes during simulation.</summary>
	[HarmonyPatch(typeof(Device), nameof(Device.SetLogicValue), typeof(LogicType), typeof(double))]
	[HarmonyPrefix]
	private static bool Device_SetLogicValue_Prefix(Device __instance, LogicType logicType, double value) {
		if (logicType == LogicType.Mode && __instance is WallLightBattery batteryLight) {
			if (GameManager.RunSimulation) {
				BatteryLightMode mode = value >= 0.5 ? BatteryLightMode.Manual : BatteryLightMode.Automatic;
				LightBulbStateRegistry.SetBatteryMode(batteryLight, mode, broadcast: true);
			}
			return false;
		}
		return true;
	}
}
