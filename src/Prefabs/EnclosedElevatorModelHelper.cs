// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Model-binding and 2-door controller wiring for Cozy Living's Enclosed Elevator levels and carriage.
/// </summary>
internal static class EnclosedElevatorModelHelper {
	private const float DefaultDoorSlideDistance = 0.3901f;

	/// <summary>Replaces the vanilla housing and 4-door meshes on <paramref name="target"/> with the 2-door enclosed model.</summary>
	public static void BindLevelModel(ElevatorLevel target, ElevatorLevel source, GameObject customModel) {
		if (target == null) {
			return;
		}

		EnclosedElevatorColliderHelper.AttachLevelFrameColliders(target);
		if (customModel == null || PrefabRegistryHelper.IsHeadless) {
			return;
		}

		RemoveVanillaLevelDoorsAndBody(target);
		GameObject modelRoot = InstantiateAndRemap(target, source, customModel);
		if (modelRoot == null) {
			return;
		}

		WireLevelDoors(target, modelRoot);
		RebuildElevatorRenderers(target);
	}

	/// <summary>Replaces the vanilla carriage mesh on <paramref name="target"/> with the enclosed 2-door cab and ceiling light.</summary>
	public static void BindCarriageModel(ElevatorCarrage target, ElevatorCarrage source, GameObject customModel) {
		if (target == null) {
			return;
		}

		EnclosedElevatorColliderHelper.AttachCarriageEnclosureColliders(target);
		if (customModel == null || PrefabRegistryHelper.IsHeadless) {
			return;
		}

		StripRootMeshOnly(target.gameObject);
		GameObject modelRoot = InstantiateAndRemap(target, source, customModel);
		if (modelRoot == null) {
			return;
		}

		WireCarriageDoors(target, modelRoot);
		CozyElevatorCarriageLight.Attach(target, modelRoot);
		RebuildElevatorRenderers(target);
	}

	/// <summary>Clears cached elevator materials on <c>Prefab.Clear</c> or shutdown.</summary>
	public static void Reset() {
		CozyElevatorCarriageLight.Reset();
	}

	private static GameObject InstantiateAndRemap(Thing target, Thing source, GameObject customModel) {
		GameObject modelRoot = Object.Instantiate(customModel, target.transform, false);
		modelRoot.name = $"{target.PrefabName}_Model";
		modelRoot.transform.localPosition = customModel.transform.localPosition;
		modelRoot.transform.localRotation = Quaternion.Euler(0f, 180f, 0f) * customModel.transform.localRotation;
		modelRoot.transform.localScale = customModel.transform.localScale;
		PrefabRegistryHelper.SetLayerRecursively(modelRoot, target.gameObject.layer);

		PrefabSurfaceHelper.RemapModelMaterials(
			modelRoot,
			source,
			Prefab.Find<Thing>("StructureGlassDoor"),
			Prefab.Find<Thing>("StructureLightRound")
		);
		PrefabMaterialHelper.RebindBundleShaders(modelRoot, PrefabMaterialHelper.ResolveStationeersShader(source));
		return modelRoot;
	}

	private static void RemoveVanillaLevelDoorsAndBody(ElevatorLevel target) {
		StripRootMeshOnly(target.gameObject);
		DestroyChildIfFound(target.transform, "Door_L");
		DestroyChildIfFound(target.transform, "Door_R");
		target.DoorColliders?.Clear();
	}

	private static void StripRootMeshOnly(GameObject root) {
		MeshRenderer mr = root.GetComponent<MeshRenderer>();
		if (mr != null) {
			Object.DestroyImmediate(mr);
		}
		MeshFilter mf = root.GetComponent<MeshFilter>();
		if (mf != null) {
			Object.DestroyImmediate(mf);
		}
	}

	private static void DestroyChildIfFound(Transform root, string childName) {
		Transform child = root.Find(childName);
		if (child != null) {
			Object.DestroyImmediate(child.gameObject);
		}
	}

	private static void WireLevelDoors(ElevatorLevel target, GameObject modelRoot) {
		Transform doorL = PrefabRegistryHelper.FindChildByNames(modelRoot.transform, "Door_inner_L");
		Transform doorR = PrefabRegistryHelper.FindChildByNames(modelRoot.transform, "Door_inner_R");
		Transform openL = PrefabRegistryHelper.FindChildByNames(modelRoot.transform, "DoorOpenPosition_L");
		Transform openR = PrefabRegistryHelper.FindChildByNames(modelRoot.transform, "DoorOpenPosition_R");

		Vector3 closedL = doorL != null ? doorL.localPosition : Vector3.zero;
		Vector3 closedR = doorR != null ? doorR.localPosition : Vector3.zero;
		Vector3 targetOpenL = openL != null ? openL.localPosition : ComputeOutwardOpenPos(closedL);
		Vector3 targetOpenR = openR != null ? openR.localPosition : ComputeOutwardOpenPos(closedR);

		RenameDoor(doorL, "CozyDoor_L");
		RenameDoor(doorR, "CozyDoor_R");

		Collider colL = EnsureDoorCollider(doorL);
		Collider colR = EnsureDoorCollider(doorR);
		target.DoorColliders ??= new List<Collider>();
		if (colL != null) {
			target.DoorColliders.Add(colL);
		}
		if (colR != null) {
			target.DoorColliders.Add(colR);
		}

		AttachDoorController(target.gameObject, doorL, doorR, closedL, targetOpenL, closedR, targetOpenR, colL, colR);
	}

	private static void WireCarriageDoors(ElevatorCarrage target, GameObject modelRoot) {
		Transform doorL = PrefabRegistryHelper.FindChildByNames(modelRoot.transform, "Door_inner_L.001", "Door_inner_L");
		Transform doorR = PrefabRegistryHelper.FindChildByNames(modelRoot.transform, "Door_inner_R.001", "Door_inner_R");

		Vector3 closedL = doorL != null ? doorL.localPosition : Vector3.zero;
		Vector3 closedR = doorR != null ? doorR.localPosition : Vector3.zero;
		Vector3 openL = ComputeOutwardOpenPos(closedL);
		Vector3 openR = ComputeOutwardOpenPos(closedR);

		RenameDoor(doorL, "CozyDoor_L");
		RenameDoor(doorR, "CozyDoor_R");

		Collider colL = EnsureDoorCollider(doorL);
		Collider colR = EnsureDoorCollider(doorR);
		AttachDoorController(target.gameObject, doorL, doorR, closedL, openL, closedR, openR, colL, colR);
	}

	private static void AttachDoorController(
		GameObject host,
		Transform doorL,
		Transform doorR,
		Vector3 closedL,
		Vector3 openL,
		Vector3 closedR,
		Vector3 openR,
		Collider colL,
		Collider colR
	) {
		CozyElevatorDoorController controller = host.AddComponent<CozyElevatorDoorController>();
		controller.DoorLeft = doorL;
		controller.DoorRight = doorR;
		controller.ClosedPosLeft = closedL;
		controller.OpenPosLeft = openL;
		controller.ClosedPosRight = closedR;
		controller.OpenPosRight = openR;
		controller.DoorColliderLeft = colL;
		controller.DoorColliderRight = colR;
	}

	private static Vector3 ComputeOutwardOpenPos(Vector3 closedPos) {
		float sign = closedPos.x >= 0f ? 1f : -1f;
		return new Vector3(closedPos.x + sign * DefaultDoorSlideDistance, closedPos.y, closedPos.z);
	}

	private static void RenameDoor(Transform door, string name) {
		if (door != null) {
			door.name = name;
		}
	}

	private static Collider EnsureDoorCollider(Transform door) {
		if (door == null) {
			return null;
		}

		BoxCollider existing = door.GetComponent<BoxCollider>();
		if (existing != null) {
			return existing;
		}

		MeshFilter mf = door.GetComponent<MeshFilter>();
		if (mf == null || mf.sharedMesh == null) {
			return null;
		}

		BoxCollider box = door.gameObject.AddComponent<BoxCollider>();
		Bounds b = mf.sharedMesh.bounds;
		box.center = b.center;
		// Keep door colliders at least 12 cm thick (matching vanilla's 10 cm doors) so players cannot clip through.
		box.size = new Vector3(Mathf.Max(b.size.x, 0.10f), Mathf.Max(b.size.y, 0.10f), Mathf.Max(b.size.z, 0.12f));
		box.isTrigger = false;
		box.enabled = true;
		return box;
	}

	private static void RebuildElevatorRenderers(Thing target) {
		MeshRenderer[] allRenderers = target.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
		PrefabRegistryHelper.RebuildThingRenderers(target, allRenderers);
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(target);

		if (target is Structure structure && allRenderers.Length > 0) {
			PrefabRegistryHelper.ClearVanillaBuildStateVisuals(
				structure,
				primaryVisualizer: allRenderers[0],
				preserveLinkedObjects: true,
				visualizerOnAllStates: true,
				clearBlueprint: true
			);
			PrefabRegistryHelper.BindBuildStateRenderers(structure, allRenderers[0]);
		}
	}
}
