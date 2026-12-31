// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Model-binding and build-state wiring helpers for Cozy Living's flooring and decorative wall prefabs.
/// </summary>
internal static class FlooringAndWallModelHelper {
	/// <summary>Configures display name, finish tool, custom GLB model, build states, and initial surface material.</summary>
	public static void ConfigureClone(
		Wall target,
		Wall sourceWall,
		string displayName,
		WoodSurfaceFamily woodFamily,
		bool isCarpet,
		bool isTile,
		GameObject customModel,
		Item finishMaterial
	) {
		target.CustomName = displayName;
		target.PaintableMaterial = sourceWall.PaintableMaterial;
		AssignFinishTool(target, finishMaterial);

		if (customModel != null && !PrefabRegistryHelper.IsHeadless) {
			BindWallModel(target, sourceWall, woodFamily, isCarpet, isTile, customModel);
		}
	}

	private static void AssignFinishTool(Wall target, Item finishMaterial) {
		if (finishMaterial == null || target.BuildStates == null || target.BuildStates.Count <= 1) {
			return;
		}
		BuildState finalState = target.BuildStates[1];
		if (finalState?.Tool != null) {
			finalState.Tool.ToolEntry = finishMaterial;
			finalState.Tool.EntryQuantity = 1;
		}
	}

	private static void BindWallModel(
		Wall target,
		Wall sourceWall,
		WoodSurfaceFamily woodFamily,
		bool isCarpet,
		bool isTile,
		GameObject customModel
	) {
		GameObject modelRoot = PrefabMaterialHelper.InstantiateBundleModel(
			target,
			customModel,
			sourceWall,
			eulerCorrection: new Vector3(0f, 180f, 0f),
			alignToVanillaBounds: false,
			preserveBundleTransform: true
		);
		if (modelRoot == null) {
			return;
		}

		Transform ruptured = PrefabRegistryHelper.FindChildByNames(modelRoot.transform, "WallFlatRuptured");
		if (ruptured != null) {
			Object.DestroyImmediate(ruptured.gameObject);
		}

		MeshRenderer buildState0Mr = PrefabRegistryHelper.FindRendererByChildNames(modelRoot.transform, "WallFlatBuildState01");
		MeshRenderer finishedMr = PrefabRegistryHelper.FindRendererByChildNames(modelRoot.transform, "WallFlat")
			?? modelRoot.GetComponentInChildren<MeshRenderer>(includeInactive: true);

		BindWallMeshReference(target, finishedMr);
		PrefabRegistryHelper.ClearVanillaBuildStateVisuals(target, finishedMr, preserveLinkedObjects: true, visualizerOnAllStates: false, clearBlueprint: true);
		PrefabRegistryHelper.RebuildThingRenderers(target, buildState0Mr, finishedMr);
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(target);
		PrefabRegistryHelper.BindBuildStateRenderers(target, buildState0Mr ?? finishedMr, finishedMr);
		ApplyInitialSurface(target, woodFamily, isCarpet, isTile);
	}

	private static void BindWallMeshReference(Wall target, MeshRenderer finishedMr) {
		MeshFilter finishedMf = finishedMr != null ? finishedMr.GetComponent<MeshFilter>() : null;
		if (finishedMf != null && finishedMf.sharedMesh != null) {
			target._wallMesh = finishedMf;
			target._originalMesh = finishedMf.sharedMesh;
		}
	}

	private static void ApplyInitialSurface(Wall target, WoodSurfaceFamily woodFamily, bool isCarpet, bool isTile) {
		if (isCarpet) {
			CozySurfaceMaterialApplier.ApplyCarpetToStructure(target, null);
		} else if (isTile) {
			CozySurfaceMaterialApplier.ApplyTileToStructure(target, null);
		} else if (woodFamily != WoodSurfaceFamily.None) {
			CozySurfaceMaterialApplier.ApplyWoodToStructure(target, woodFamily, WoodFinishCatalog.DefaultFinish);
		}
	}
}
