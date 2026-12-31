// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Harmony patches that delegate light attack interactions to <see cref="LightInteractionActions"/>
/// and refund fitted custom lamps when light structures are cleanly deconstructed.
/// </summary>
[HarmonyPatch]
internal static class LightInteractionPatches {
	/// <summary>Intercepts tool and lamp pack attacks against supported structure lights.</summary>
	[HarmonyPatch(typeof(Structure), nameof(Structure.AttackWith))]
	[HarmonyPrefix]
	private static bool Structure_AttackWith_Prefix(
		Structure __instance,
		Attack attack,
		bool doAction,
		ref Thing.DelayedActionInstance __result
	) {
		if (!LightBulbStateRegistry.IsSupportedStructureLight(__instance)) {
			return true;
		}

		if (LightInteractionActions.TryHandleLightAttack(__instance, attack, doAction, out Thing.DelayedActionInstance actionResult)) {
			__result = actionResult;
			return false;
		}

		return true;
	}

	/// <summary>Intercepts tool and lamp pack attacks against supported non-structure lights.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.AttackWith))]
	[HarmonyPrefix]
	private static bool Thing_AttackWith_Prefix(
		Thing __instance,
		Attack attack,
		bool doAction,
		ref Thing.DelayedActionInstance __result
	) {
		if (!LightBulbStateRegistry.IsSupportedNonStructureLight(__instance)) {
			return true;
		}

		if (LightInteractionActions.TryHandleLightAttack(__instance, attack, doAction, out Thing.DelayedActionInstance actionResult)) {
			__result = actionResult;
			return false;
		}

		return true;
	}

	/// <summary>Refunds a fitted custom lamp when a supported light structure is deconstructed cleanly.</summary>
	[HarmonyPatch(typeof(Structure), nameof(Structure.StructureDestroyed))]
	[HarmonyPrefix]
	private static void Structure_StructureDestroyed_Prefix(Structure __instance, bool destroyedFromDamage) {
		if (!GameManager.RunSimulation || __instance == null || destroyedFromDamage) {
			return;
		}

		if (!LightBulbStateRegistry.IsSupportedStructureLight(__instance)) {
			return;
		}

		BulbTemperature temp = LightBulbStateRegistry.GetTemperature(__instance);
		if (temp == BulbTemperature.Default) {
			return;
		}

		LightFixtureKind kind = LightBulbStateRegistry.ClassifyLightThing(__instance);
		LightBulbStateRegistry.Remove(__instance.ReferenceId);
		LightInteractionActions.SpawnRefundPack(__instance.Position + Vector3.up * 0.1f, kind, temp);
	}
}
