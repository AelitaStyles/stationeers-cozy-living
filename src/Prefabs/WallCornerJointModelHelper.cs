// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Bounds, collider, embedded GLB mesh binding, and build-state wiring helpers for
/// <see cref="WallCornerJointRegistrar"/>.
/// </summary>
internal static class WallCornerJointModelHelper {
	private static readonly Vector3 JointCenter = new(0.065f, 0.065f, 0.065f);
	private static readonly Vector3 JointSize = new(0.13f, 0.13f, 0.13f);
	private static readonly List<Mesh> CreatedMeshes = new();

	/// <summary>Configures a cloned flat wall corner joint's metadata, bounds, collider, and mesh.</summary>
	public static void ConfigureJoint(WallPillar clone, string prefabName, string displayName, string modelPath) {
		clone.PrefabName = prefabName;
		clone.PrefabHash = Animator.StringToHash(prefabName);
		clone.CustomName = displayName;

		ApplyJointBounds(clone);
		ApplyJointMesh(clone, prefabName, modelPath);
	}

	/// <summary>Destroys all cloned joint meshes on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		for (int i = 0; i < CreatedMeshes.Count; i++) {
			if (CreatedMeshes[i] != null) {
				Object.Destroy(CreatedMeshes[i]);
			}
		}
		CreatedMeshes.Clear();
	}

	private static void ApplyJointBounds(WallPillar clone) {
		BoxCollider box = clone.GetComponent<BoxCollider>();
		if (box != null) {
			box.center = JointCenter;
			box.size = JointSize;
		}
		clone.SmallCollisionType = SmallGridBlock.None;
		clone.DualRegister = false;
		clone.SelectionDisplay = SelectionHighlightMethod.Bounds;
		clone.Bounds = new Bounds(JointCenter, JointSize);
		clone.GridBounds = new GridBounds(clone);
	}

	private static void ApplyJointMesh(WallPillar clone, string prefabName, string modelPath) {
		if (GameManager.IsBatchMode) {
			return;
		}

		GameObject loaded = CozyAssetCatalog.LoadModel(modelPath);
		MeshFilter srcFilter = loaded != null ? loaded.GetComponentInChildren<MeshFilter>(includeInactive: true) : null;
		MeshFilter dstFilter = clone.GetComponent<MeshFilter>();
		MeshRenderer dstRenderer = clone.GetComponent<MeshRenderer>();
		if (srcFilter?.sharedMesh == null || dstFilter == null || dstRenderer == null) {
			CozyLivingPlugin.Log?.LogWarning($"Could not bind corner joint model '{modelPath}' for {prefabName}.");
			return;
		}

		Mesh meshCopy = Object.Instantiate(srcFilter.sharedMesh);
		meshCopy.name = prefabName;
		DancefloorMaterials.RotateMesh180Y(meshCopy);
		meshCopy.Optimize();
		CreatedMeshes.Add(meshCopy);
		dstFilter.sharedMesh = meshCopy;

		PrefabRegistryHelper.ClearVanillaBuildStateVisuals(
			clone,
			primaryVisualizer: dstRenderer,
			preserveLinkedObjects: true,
			visualizerOnAllStates: true,
			clearBlueprint: true
		);
		PrefabRegistryHelper.RebuildThingRenderers(clone, dstRenderer);
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(clone);
		PrefabRegistryHelper.BindBuildStateRenderers(clone, dstRenderer);
	}
}
