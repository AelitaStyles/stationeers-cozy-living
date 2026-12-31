// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using HarmonyLib;

namespace CozyLiving;

/// <summary>
/// Ensures placing a Cozy Living Enclosed Elevator level onto an existing carriage-less
/// vanilla shaft network spawns its enclosed carriage automatically.
/// </summary>
[HarmonyPatch]
internal static class ElevatorShaftPatches {
	[HarmonyPatch(typeof(ElevatorShaftNetwork), nameof(ElevatorShaftNetwork.Register), typeof(ElevatorShaft))]
	[HarmonyPostfix]
	private static void ElevatorShaftNetwork_Register_Postfix(ElevatorShaftNetwork __instance, ElevatorShaft elevatorShaft) {
		if (!CanSpawnCarriage(__instance, elevatorShaft, out ElevatorLevel level)) {
			return;
		}

		ElevatorCarrage carriage = Thing.Create<ElevatorCarrage>(
			level.CarragePrefab,
			level.BottomPosition.position,
			level.ThingTransformLocalRotation
		);

		if (carriage != null) {
			__instance.Register(carriage);
			level.SetElevatorTarget(level.ShaftLevel);
		}
	}

	private static bool CanSpawnCarriage(ElevatorShaftNetwork network, ElevatorShaft shaft, out ElevatorLevel level) {
		level = shaft as ElevatorLevel;
		if (level == null || network == null || network.Carrage != null || network.Shafts.Count <= 1) {
			return false;
		}
		if (!GameManager.RunSimulation || GameManager.GameState != GameState.Running) {
			return false;
		}
		return level.CanCreateCarrage
			&& level.CarragePrefab != null
			&& level.BottomPosition != null
			&& IsCozyElevatorLevel(level.PrefabName);
	}

	private static bool IsCozyElevatorLevel(string prefabName) {
		return string.Equals(prefabName, EnclosedElevatorRegistrar.LevelPrefabName, StringComparison.OrdinalIgnoreCase)
			|| string.Equals(prefabName, EnclosedElevatorRegistrar.LevelCabledPrefabName, StringComparison.OrdinalIgnoreCase);
	}
}
