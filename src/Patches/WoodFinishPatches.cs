// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using HarmonyLib;
using Stationeers.ModKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Harmony patches for finishing/refinishing wood structures and vanilla tabletops with
/// <see cref="WoodPanelItem"/>, displaying fitted finishes in hover tooltips, and delegating
/// standalone spray-painting over wooden tabletops when Sprayer MkII is not installed.
/// </summary>
[HarmonyPatch]
internal static class WoodFinishPatches {
	private static readonly int FinishCompleteSoundHash = Animator.StringToHash("ScrewdriverFinished");

	/// <summary>Intercepts wood panel attacks on completed wood structures and vanilla tables.</summary>
	[HarmonyPatch(typeof(Structure), nameof(Structure.AttackWith))]
	[HarmonyPrefix]
	private static bool Structure_AttackWith_Prefix(
		Structure __instance,
		Attack attack,
		bool doAction,
		ref Thing.DelayedActionInstance __result
	) {
		if (TryHandleWoodRefinish(__instance, in attack, doAction, out Thing.DelayedActionInstance action)) {
			__result = action;
			return false;
		}
		return true;
	}

	/// <summary>
	/// Intercepts spray attacks on wooden vanilla tabletops when Sprayer MkII is not installed
	/// so painting over wood clears the wood surface and restores the sprayed swatch.
	/// </summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.AttackWith))]
	[HarmonyPrefix]
	private static bool Thing_AttackWith_WoodTableSprayPrefix(
		Thing __instance,
		Attack attack,
		bool doAction,
		ref Thing.DelayedActionInstance __result
	) {
		if (TableWoodSprayExecutor.TryExecute(__instance, in attack, doAction, out Thing.DelayedActionInstance action)) {
			__result = action;
			return false;
		}
		return true;
	}

	/// <summary>Applies the held wood panel's selected finish when constructing a wood structure to completion.</summary>
	[HarmonyPatch(typeof(Structure), nameof(Structure.AttackWith))]
	[HarmonyPostfix]
	private static void Structure_AttackWith_Postfix(Structure __instance, Attack attack, bool doAction) {
		ApplyWoodFinishOnCompletion(__instance, in attack, doAction);
	}

	/// <summary>Appends the fitted wood finish line to completed wood structure and wooden table hover tooltips.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.GetPassiveTooltip))]
	[HarmonyPostfix]
	private static void Thing_GetPassiveTooltip_Postfix(Thing __instance, ref PassiveTooltip __result) {
		if (__instance is not Structure structure || !structure.IsStructureCompleted) {
			return;
		}

		if (WoodFinishCatalog.ClassifyWoodSurface(structure.PrefabName) != WoodSurfaceFamily.None) {
			WoodFinishSpec spec = WoodFinishCatalog.GetSpec(WoodFinishStateRegistry.GetFinish(structure));
			InteractionHelper.AppendPassiveTooltipLine(ref __result, $"<color={spec.HexColor}>Wood: {spec.Name}</color>");
			return;
		}

		if (TryClassifyVanillaWoodFurniture(structure, out bool isFrame)
			&& TableWoodStateRegistry.TryGetFinish(structure, out WoodFinish furnitureFinish)) {
			WoodFinishSpec spec = WoodFinishCatalog.GetSpec(furnitureFinish);
			string label = isFrame ? "Frame" : "Tabletop";
			InteractionHelper.AppendPassiveTooltipLine(ref __result, $"<color={spec.HexColor}>{label}: {spec.Name}</color>");
		}
	}

	private static bool TryHandleWoodRefinish(
		Structure structure,
		in Attack attack,
		bool doAction,
		out Thing.DelayedActionInstance result
	) {
		result = null;
		if (structure == null || attack.SourceItem is not WoodPanelItem panels || !structure.IsStructureCompleted) {
			return false;
		}

		if (WoodFinishCatalog.ClassifyWoodSurface(structure.PrefabName) != WoodSurfaceFamily.None) {
			result = HandleWoodRefinish(structure, panels, doAction);
			return true;
		}

		if (TryClassifyVanillaWoodFurniture(structure, out bool isFrame)) {
			result = HandleFurnitureWoodRefinish(structure, panels, isFrame, doAction);
			return true;
		}

		return false;
	}

	private static bool TryClassifyVanillaWoodFurniture(Structure structure, out bool isFrame) {
		if (structure is Table && WoodFinishCatalog.IsVanillaWoodTable(structure.PrefabName)) {
			isFrame = false;
			return true;
		}
		if (structure is Seat && WoodFinishCatalog.IsVanillaWoodFrameFurniture(structure.PrefabName)) {
			isFrame = true;
			return true;
		}
		isFrame = false;
		return false;
	}

	private static void ApplyWoodFinishOnCompletion(Structure structure, in Attack attack, bool doAction) {
		if (!doAction
			|| !GameManager.RunSimulation
			|| structure == null
			|| !structure.IsStructureCompleted
			|| attack.SourceItem is not WoodPanelItem panels) {
			return;
		}

		if (WoodFinishCatalog.ClassifyWoodSurface(structure.PrefabName) != WoodSurfaceFamily.None) {
			WoodFinishStateRegistry.SetFinish(structure, panels.SelectedFinish, broadcast: true);
		}
	}

	private static Thing.DelayedActionInstance HandleWoodRefinish(Structure structure, WoodPanelItem panels, bool doAction) {
		WoodFinish current = WoodFinishStateRegistry.GetFinish(structure);
		if (current == panels.SelectedFinish) {
			return InteractionHelper.DelayedActionFailure("Clad", "Already clad");
		}

		WoodFinishSpec spec = panels.SelectedSpec;
		var action = new Thing.DelayedActionInstance {
			Duration = 0.3f,
			ActionMessage = $"Clad ({spec.Name})",
			ActionCompleteSoundHash = FinishCompleteSoundHash
		};

		if (doAction && GameManager.RunSimulation) {
			WoodFinishStateRegistry.SetFinish(structure, panels.SelectedFinish, broadcast: true);
		}

		return action;
	}

	private static Thing.DelayedActionInstance HandleFurnitureWoodRefinish(
		Structure furniture,
		WoodPanelItem panels,
		bool isFrame,
		bool doAction
	) {
		string targetLabel = isFrame ? "Frame" : "Tabletop";
		if (TableWoodStateRegistry.TryGetFinish(furniture, out WoodFinish current) && current == panels.SelectedFinish) {
			return InteractionHelper.DelayedActionFailure($"Clad {targetLabel}", "Already clad");
		}

		WoodFinishSpec spec = panels.SelectedSpec;
		var action = new Thing.DelayedActionInstance {
			Duration = 0.3f,
			ActionMessage = $"Clad {targetLabel} ({spec.Name})",
			ActionCompleteSoundHash = FinishCompleteSoundHash
		};

		if (doAction && GameManager.RunSimulation) {
			TableWoodStateRegistry.SetFinish(furniture, panels.SelectedFinish, broadcast: true);
		}

		return action;
	}
}
