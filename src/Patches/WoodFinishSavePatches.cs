// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using HarmonyLib;
using Stationeers.PrefabKit;

namespace CozyLiving;

/// <summary>
/// Harmony patches for carpet paint tinting, cloned <see cref="Wall"/> renderer initialisation,
/// and <see cref="ThingStatePersistence"/> save/load/cleanup of wood finishes and wooden tabletops.
/// </summary>
[HarmonyPatch]
internal static class WoodFinishSavePatches {
	/// <summary>Initialises <see cref="ThingRenderer"/> property dictionaries on cloned wood and carpet walls/floors.</summary>
	[HarmonyPatch(typeof(Wall), nameof(Wall.Awake))]
	[HarmonyPrefix]
	private static void Wall_Awake_Prefix(Wall __instance) {
		if (!GameManager.IsBatchMode && __instance != null && IsCozyWallOrFloor(__instance.PrefabName)) {
			PrefabRegistryHelper.EnsureRendererPropertyDictionaries(__instance);
		}
	}

	private static bool IsCozyWallOrFloor(string prefabName) =>
		WoodFinishCatalog.ClassifyWoodSurface(prefabName) != WoodSurfaceFamily.None
		|| WoodFinishCatalog.IsCarpetFloor(prefabName)
		|| WoodFinishCatalog.IsTileFloor(prefabName);

	private static bool IsSupportedWoodTable(Thing thing) =>
		(thing is Table && WoodFinishCatalog.IsVanillaWoodTable(thing.PrefabName))
		|| (thing is Seat && WoodFinishCatalog.IsVanillaWoodFrameFurniture(thing.PrefabName));

	/// <summary>Re-applies carpet, tile, or wooden tabletop visuals whenever a paintable structure is painted.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.SetCustomColor), typeof(int), typeof(bool))]
	[HarmonyPostfix]
	private static void Thing_SetCustomColor_Postfix(Thing __instance) {
		if (__instance == null) {
			return;
		}
		if (WoodFinishCatalog.IsCarpetFloor(__instance.PrefabName)) {
			CozySurfaceMaterialApplier.ApplyCarpetToStructure(__instance, __instance.CustomColor);
		} else if (WoodFinishCatalog.IsTileFloor(__instance.PrefabName)) {
			CozySurfaceMaterialApplier.ApplyTileToStructure(__instance, __instance.CustomColor);
		} else if (IsSupportedWoodTable(__instance) && TableWoodStateRegistry.HasWood(__instance)) {
			TableWoodStateRegistry.RefreshVisuals(__instance);
		}
	}

	/// <summary>Applies pending wood finishes, world-aligned wood floor UVs, wooden tabletops, or carpet/tile paint tints once loaded.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.OnFinishedLoad))]
	[HarmonyPostfix]
	private static void Thing_OnFinishedLoad_Postfix(Thing __instance) {
		if (__instance == null) {
			return;
		}

		WoodSurfaceFamily woodFamily = WoodFinishCatalog.ClassifyWoodSurface(__instance.PrefabName);
		if (woodFamily != WoodSurfaceFamily.None) {
			WoodFinishStateRegistry.ConsumePendingIfAny(__instance);
			if (woodFamily == WoodSurfaceFamily.Flooring) {
				WoodFloorWorldUvHelper.ApplyIfWoodFloor(__instance);
			}
		} else if (WoodFinishCatalog.IsCarpetFloor(__instance.PrefabName)) {
			CozySurfaceMaterialApplier.ApplyCarpetToStructure(__instance, __instance.CustomColor);
		} else if (WoodFinishCatalog.IsTileFloor(__instance.PrefabName)) {
			CozySurfaceMaterialApplier.ApplyTileToStructure(__instance, __instance.CustomColor);
		} else if (IsSupportedWoodTable(__instance) && TableWoodStateRegistry.HasWood(__instance)) {
			TableWoodStateRegistry.RefreshVisuals(__instance);
		}
	}

	/// <summary>Applies world-aligned wood floor UVs as soon as a newly placed or loaded floor registers on the grid.</summary>
	[HarmonyPatch(typeof(Structure), nameof(Structure.OnRegistered))]
	[HarmonyPostfix]
	private static void Structure_OnRegistered_Postfix(Structure __instance) {
		WoodFloorWorldUvHelper.ApplyIfWoodFloor(__instance);
	}

	/// <summary>Ensures world-aligned wood floor UVs stay synced when a floor transitions build states.</summary>
	[HarmonyPatch(typeof(Structure), nameof(Structure.OnBuildStateUpdated))]
	[HarmonyPostfix]
	private static void Structure_OnBuildStateUpdated_Postfix(Structure __instance) {
		WoodFloorWorldUvHelper.ApplyIfWoodFloor(__instance);
	}

	/// <summary>Re-applies world-aligned wood floor UVs and wooden tabletop visuals after build-state visualiser updates.</summary>
	[HarmonyPatch(typeof(Structure), nameof(Structure.UpdateStateVisualizer))]
	[HarmonyPostfix]
	private static void Structure_UpdateStateVisualizer_Postfix(Structure __instance) {
		WoodFloorWorldUvHelper.ApplyIfWoodFloor(__instance);
		if (IsSupportedWoodTable(__instance) && TableWoodStateRegistry.HasWood(__instance)) {
			TableWoodStateRegistry.RefreshVisuals(__instance);
		}
	}

	/// <summary>Removes tracked wood finish state when a wood structure or wooden table is destroyed.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.OnDestroy))]
	[HarmonyPrefix]
	private static void Thing_OnDestroy_Prefix(Thing __instance) {
		if (__instance == null) {
			return;
		}
		if (WoodFinishCatalog.ClassifyWoodSurface(__instance.PrefabName) != WoodSurfaceFamily.None) {
			WoodFinishStateRegistry.Remove(__instance.ReferenceId);
		} else if (IsSupportedWoodTable(__instance)) {
			TableWoodStateRegistry.Remove(__instance.ReferenceId);
		}
	}

	/// <summary>Persists explicit wood finishes in <c>ThingSaveData.States</c>.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.InitialiseSaveData))]
	[HarmonyPostfix]
	private static void Thing_InitialiseSaveData_Postfix(Thing __instance, ref ThingSaveData savedData) {
		if (savedData == null || __instance == null) {
			return;
		}
		if (WoodFinishCatalog.ClassifyWoodSurface(__instance.PrefabName) != WoodSurfaceFamily.None) {
			WoodFinishStateRegistry.WriteToSaveData(__instance, savedData);
		} else if (IsSupportedWoodTable(__instance)) {
			TableWoodStateRegistry.WriteToSaveData(__instance, savedData);
		}
	}

	/// <summary>Restores persisted wood finishes from <c>ThingSaveData.States</c>.</summary>
	[HarmonyPatch(typeof(Thing), nameof(Thing.DeserializeSave))]
	[HarmonyPostfix]
	private static void Thing_DeserializeSave_Postfix(Thing __instance, ThingSaveData saveData) {
		if (saveData == null || __instance == null) {
			return;
		}
		if (WoodFinishCatalog.ClassifyWoodSurface(__instance.PrefabName) != WoodSurfaceFamily.None) {
			WoodFinishStateRegistry.ReadFromSaveData(__instance, saveData);
		} else if (IsSupportedWoodTable(__instance)) {
			TableWoodStateRegistry.ReadFromSaveData(__instance, saveData);
		}
	}
}
