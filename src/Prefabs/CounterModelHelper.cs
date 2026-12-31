// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// GLB model binding, door hinge pivoting, and collider fitting helpers for
/// <see cref="CounterRegistrar"/>.
/// </summary>
internal static class CounterModelHelper {
	/// <summary>Z shift pushing straight counters back flush against a 13 cm <c>StructureWallFlat</c> inside their footprint.</summary>
	internal const float WallFlushOffsetZ = -0.074f;
	/// <summary>Additional Z shift matching the powered backsplash mesh move so appliance cords stay seated in the sockets.</summary>
	internal const float BacksplashFlushDeltaZ = -0.051f;
	/// <summary>Horizontal centre shift applied to end-counter doors, slots, switch, and cords so wall-flush ends span 1.125 m cleanly.</summary>
	internal const float EndWallShiftX = 0.1875f;
	/// <summary>One-SmallGrid X shift keeping the wall-side power/data port inside the room on powered end counters.</summary>
	internal const float EndConnectionShiftX = 0.50f;

	// Inner corner meshes span [-0.375, +0.250] on X and Z; clamp SmallGrid bounds to [-0.296, +0.250]
	// so the corner occupies strictly 1x1 interior SmallCell without colliding with wall-cell cables/pipes.
	private static readonly Bounds InnerCornerGridBounds = new(
		new Vector3(-0.023f, 0.315f, -0.023f),
		new Vector3(0.546f, 0.63f, 0.546f)
	);
	// Outer corner meshes span [-0.250, +0.2221] on X and Z (exact 1x1 SmallCell wrap for outside L-turns).
	private static readonly Bounds OuterCornerGridBounds = new(
		new Vector3(-0.01395f, 0.315f, -0.01395f),
		new Vector3(0.4721f, 0.63f, 0.4721f)
	);
	// With StructureBench1's BoundsGridRatio=0.74 and BoundsGridExtraWidth=0.086, clamping a wall-flush
	// face to 0.296 keeps its scaled edge below 0.25 so SmallGrid bounds stay strictly inside the room.
	private const float WallFlushBoundsLimit = 0.296f;
	private static readonly HashSet<int> InnerCornerCounterHashes = new();
	private static readonly HashSet<int> OuterCornerCounterHashes = new();
	private static readonly HashSet<int> StraightCounterHashes = new();
	private static readonly HashSet<int> LeftEndCounterHashes = new();
	private static readonly HashSet<int> RightEndCounterHashes = new();

	/// <summary>Clears cached counter bounds hashes on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		InnerCornerCounterHashes.Clear();
		OuterCornerCounterHashes.Clear();
		StraightCounterHashes.Clear();
		LeftEndCounterHashes.Clear();
		RightEndCounterHashes.Clear();
	}

	/// <summary>
	/// Clamps counter SmallGrid bounds after <see cref="Structure.CachePrefabBounds"/> scans child
	/// renderers so wall-flush backs and end edges stay inside their interior SmallCells and never
	/// collide with cables or pipes inside adjacent walls.
	/// </summary>
	public static void TryApplyCounterBounds(Structure structure) {
		if (structure == null) {
			return;
		}
		int hash = structure.PrefabHash;
		if (TryGetCornerBounds(hash, out Bounds cornerBounds)) {
			structure.Bounds = cornerBounds;
			structure.GridBounds = new GridBounds(structure);
			return;
		}
		if (!StraightCounterHashes.Contains(hash)) {
			return;
		}

		Bounds b = structure.Bounds;
		Vector3 min = b.min;
		Vector3 max = b.max;
		bool changed = ClampWallFlushBounds(hash, ref min, ref max);
		if (changed) {
			b.SetMinMax(min, max);
			structure.Bounds = b;
			structure.GridBounds = new GridBounds(structure);
		}
	}

	private static bool TryGetCornerBounds(int hash, out Bounds bounds) {
		if (InnerCornerCounterHashes.Contains(hash)) {
			bounds = InnerCornerGridBounds;
			return true;
		}
		if (OuterCornerCounterHashes.Contains(hash)) {
			bounds = OuterCornerGridBounds;
			return true;
		}
		bounds = default;
		return false;
	}

	private static Bounds GetCornerBoundsForShape(CounterShape shape) =>
		shape == CounterShape.OuterCorner ? OuterCornerGridBounds : InnerCornerGridBounds;

	private static bool ClampWallFlushBounds(int hash, ref Vector3 min, ref Vector3 max) {
		bool changed = false;
		if (min.z < -WallFlushBoundsLimit) {
			min.z = -WallFlushBoundsLimit;
			changed = true;
		}
		if (RightEndCounterHashes.Contains(hash) && min.x < -WallFlushBoundsLimit) {
			min.x = -WallFlushBoundsLimit;
			changed = true;
		}
		if (LeftEndCounterHashes.Contains(hash) && max.x > WallFlushBoundsLimit) {
			max.x = WallFlushBoundsLimit;
			changed = true;
		}
		return changed;
	}

	/// <summary>Returns the X centre shift for end counters whose closed edge sits flush against a perpendicular wall.</summary>
	internal static float GetEndShiftX(CounterShape shape) =>
		shape switch {
			CounterShape.RightEnd => EndWallShiftX,
			CounterShape.LeftEnd => -EndWallShiftX,
			_ => 0f
		};

	/// <summary>Configures a cloned <see cref="CozyCounter"/> prefab.</summary>
	public static void ConfigureCounter(CozyCounter target, Bench source, CounterSpec spec) {
		bool isCorner = spec.IsCorner;
		target.PrefabName = spec.PrefabName;
		target.PrefabHash = Animator.StringToHash(spec.PrefabName);
		target.CustomName = spec.DisplayName;

		if (!spec.IsPowered || isCorner) {
			CounterStructureHelper.StripPowerComponents(target);
		} else {
			target.SwitchOnOff?.SetParentThing(target);
		}

		if (isCorner) {
			ConfigureCornerPrefab(target, spec.Shape);
		} else {
			ConfigureStraightPrefab(target, spec);
		}

		if (PrefabRegistryHelper.IsHeadless) {
			// Keep Interactables count and ordering identical to clients for multiplayer RPCs.
			if (!isCorner) {
				CounterStructureHelper.AddHeadlessDoorOpenInteractables(target, spec.IsShort);
			}
		} else {
			BindCounterModel(target, source, spec.ModelPath, spec.IsPowered && !isCorner, spec.IsWood, spec.Shape);
		}
	}

	private static void ConfigureCornerPrefab(CozyCounter target, CounterShape shape) {
		HashSet<int> bucket = shape == CounterShape.OuterCorner ? OuterCornerCounterHashes : InnerCornerCounterHashes;
		bucket.Add(target.PrefabHash);
		Bounds cornerBounds = GetCornerBoundsForShape(shape);
		CounterStructureHelper.StripAllSlots(target);
		CounterStructureHelper.UpdateCornerBoxCollider(target, cornerBounds);
		target.Bounds = cornerBounds;
		target.GridBounds = new GridBounds(target);
	}

	private static void ConfigureStraightPrefab(CozyCounter target, CounterSpec spec) {
		RegisterStraightCounterHashes(target.PrefabHash, spec.Shape);
		float shiftX = GetEndShiftX(spec.Shape);
		if (spec.IsShort) {
			CounterStructureHelper.DisableSecondApplianceSlot(target);
		}
		CounterStructureHelper.AddCupboardSlots(target, shiftX, spec.IsShort);
		CounterStructureHelper.OffsetVanillaChildren(target, shiftX, WallFlushOffsetZ, WallFlushOffsetZ + BacksplashFlushDeltaZ);
		if (spec.IsPowered) {
			CounterStructureHelper.OffsetEndConnectionPortX(target, spec.Shape);
		}
	}

	private static void RegisterStraightCounterHashes(int hash, CounterShape shape) {
		StraightCounterHashes.Add(hash);
		if (shape == CounterShape.LeftEnd) {
			LeftEndCounterHashes.Add(hash);
		} else if (shape == CounterShape.RightEnd) {
			RightEndCounterHashes.Add(hash);
		}
	}

	private static readonly string[] PreservedPoweredChildren = { "SwitchOnOff", "cord_L", "cord_R" };

	private static void BindCounterModel(
		CozyCounter target,
		Bench source,
		string modelPath,
		bool isPowered,
		bool isWood,
		CounterShape shape
	) {
		bool isCorner = shape == CounterShape.Corner || shape == CounterShape.OuterCorner;
		GameObject customModel = CozyAssetCatalog.LoadModel(modelPath);
		if (customModel == null) {
			CozyLivingPlugin.Log?.LogWarning($"Could not load embedded model '{modelPath}' for {target.PrefabName}.");
			return;
		}

		GameObject modelRoot = InstantiatePreservingPoweredParts(target, customModel, source, isPowered);
		if (modelRoot == null) {
			return;
		}
		modelRoot.name = "CozyCounterVisuals";
		RemoveDuplicateVanillaChildren(modelRoot.transform);
		if (!isCorner) {
			modelRoot.transform.localPosition += new Vector3(0f, 0f, WallFlushOffsetZ);
		}

		DisableVanillaRootMesh(target);

		MeshRenderer bodyRenderer = TagBodyMesh(modelRoot.transform);
		if (!isCorner) {
			CounterStructureHelper.SetupDoorPivot(target, modelRoot.transform, "Door_L", "Door_L_Pivot");
			if (shape != CounterShape.Short) {
				CounterStructureHelper.SetupDoorPivot(target, modelRoot.transform, "Door_R", "Door_R_Pivot");
			}
		}

		if (isWood) {
			CozySurfaceMaterialApplier.ApplyWoodToStructure(target, WoodSurfaceFamily.Wall, WoodFinishCatalog.DefaultFinish);
		}

		MeshRenderer[] allRenderers = CollectActiveRenderers(target, isPowered);
		PrefabRegistryHelper.RebuildThingRenderers(target, allRenderers);
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(target);
		if (bodyRenderer != null) {
			PrefabRegistryHelper.ClearVanillaBuildStateVisuals(
				target,
				primaryVisualizer: bodyRenderer,
				preserveLinkedObjects: true,
				visualizerOnAllStates: true,
				clearBlueprint: true
			);
			PrefabRegistryHelper.BindBuildStateRenderers(target, bodyRenderer);
			if (isCorner) {
				Bounds cornerBounds = GetCornerBoundsForShape(shape);
				CounterStructureHelper.UpdateCornerBoxCollider(target, cornerBounds);
				target.Bounds = cornerBounds;
				target.GridBounds = new GridBounds(target);
			} else {
				CounterStructureHelper.UpdateRootBoxCollider(target, bodyRenderer, shape);
			}
		}
		PrefabRegistryHelper.RefreshInteractableBounds(target);
	}

	private static GameObject InstantiatePreservingPoweredParts(
		CozyCounter target,
		GameObject customModel,
		Bench source,
		bool isPowered
	) {
		if (!isPowered) {
			return InstantiateCounterBundle(target, customModel, source);
		}

		// InstantiateBundleModel strips MeshRenderer/MeshFilter from all vanilla descendants of target;
		// temporarily shelter SwitchOnOff (plus its Switch child) and cord_L/cord_R so powered counters
		// keep their working switch visuals, SwitchOnOff.switchRenderer reference, and appliance cords.
		GameObject shelter = new("CozyCounterPoweredPartsShelter");
		shelter.SetActive(false);
		List<Transform> sheltered = new(PreservedPoweredChildren.Length);
		try {
			for (int i = 0; i < PreservedPoweredChildren.Length; i++) {
				Transform child = target.transform.Find(PreservedPoweredChildren[i]);
				if (child != null) {
					child.SetParent(shelter.transform, worldPositionStays: false);
					sheltered.Add(child);
				}
			}
			return InstantiateCounterBundle(target, customModel, source);
		} finally {
			for (int i = 0; i < sheltered.Count; i++) {
				sheltered[i].SetParent(target.transform, worldPositionStays: false);
			}
			Object.DestroyImmediate(shelter);
		}
	}

	private static GameObject InstantiateCounterBundle(CozyCounter target, GameObject customModel, Bench source) =>
		PrefabMaterialHelper.InstantiateBundleModel(
			target,
			customModel,
			source,
			eulerCorrection: new Vector3(0f, 180f, 0f),
			alignToVanillaBounds: false,
			preserveBundleTransform: true
		);

	private static void RemoveDuplicateVanillaChildren(Transform modelRoot) {
		string[] duplicates = {
			"SwitchOnOff", "Switch", "cord_L", "cord_R",
			"Slot1", "Slot2",
			"SphereColliderTriggerPowerConnection1", "SphereColliderTriggerDataConnection1"
		};
		for (int i = 0; i < duplicates.Length; i++) {
			Transform dup = PrefabRegistryHelper.FindChildByNames(modelRoot, duplicates[i]);
			if (dup != null) {
				Object.DestroyImmediate(dup.gameObject);
			}
		}
	}

	private static void DisableVanillaRootMesh(CozyCounter target) {
		MeshRenderer rootMr = target.GetComponent<MeshRenderer>();
		if (rootMr != null) {
			rootMr.enabled = false;
		}
	}

	private static MeshRenderer TagBodyMesh(Transform modelRoot) {
		MeshRenderer[] renderers = modelRoot.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
		for (int i = 0; i < renderers.Length; i++) {
			string name = renderers[i].gameObject.name;
			if (!string.Equals(name, "Door_L", StringComparison.OrdinalIgnoreCase)
				&& !string.Equals(name, "Door_R", StringComparison.OrdinalIgnoreCase)) {
				renderers[i].gameObject.name = "CozyCounterBody";
				return renderers[i];
			}
		}
		return null;
	}

	private static MeshRenderer[] CollectActiveRenderers(CozyCounter target, bool isPowered) {
		MeshRenderer[] all = target.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
		List<MeshRenderer> kept = new(all.Length);
		for (int i = 0; i < all.Length; i++) {
			MeshRenderer mr = all[i];
			if (mr == null || mr.gameObject == target.gameObject) {
				continue;
			}
			if (!isPowered && !mr.gameObject.activeInHierarchy) {
				continue;
			}
			kept.Add(mr);
		}
		return kept.ToArray();
	}
}
