// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Model-binding helpers for Cozy Living's custom <see cref="WallLight"/> prefabs.
/// </summary>
internal static class CustomLightModelHelper {
	private static readonly Bounds FallbackRoundSmallBounds = new(
		new Vector3(0f, -0.065f, 0.069f),
		new Vector3(0.239f, 0.369f, 0.200f)
	);
	private static readonly Dictionary<int, Bounds> CompactBoundsByPrefabHash = new();

	/// <summary>Clears cached compact hanging-light bounds and disco-ball light cookies on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		CompactBoundsByPrefabHash.Clear();
		DiscoBallLightProjector.ResetCookies();
	}

	/// <summary>
	/// Restores compact 1-cell <see cref="Thing.Bounds"/> and <see cref="Structure.GridBounds"/> on
	/// hanging <c>StructureLightRoundSmall</c>-based fixtures after <see cref="Structure.CachePrefabBounds"/>
	/// scans child renderers (for example when building the construction cursor).
	/// </summary>
	public static void TryApplyCompactBounds(Structure structure) {
		if (structure == null || !CompactBoundsByPrefabHash.TryGetValue(structure.PrefabHash, out Bounds compact)) {
			return;
		}
		structure.Bounds = compact;
		structure.GridBounds = new GridBounds(structure);
	}

	public static void BindLightModel(WallLight target, WallLight source, GameObject customModel, bool hasWoodShade, bool isDiscoBall = false) {
		LightBulbVisualApplier.SuppressLensFlares(target);
		if (customModel == null || PrefabRegistryHelper.IsHeadless) {
			return;
		}

		GameObject modelRoot = PrefabMaterialHelper.InstantiateBundleModel(
			target,
			customModel,
			source,
			eulerCorrection: new Vector3(0f, 180f, 0f),
			alignToVanillaBounds: false,
			preserveBundleTransform: true
		);
		if (modelRoot == null) {
			return;
		}

		CustomLightSetupHelper.RepositionLightOrigin(target, modelRoot);

		MeshRenderer[] renderers = modelRoot.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
		LightBulbVisualApplier.DisableShadowCasting(renderers);
		MeshRenderer primary = FindPrimaryBodyRenderer(renderers);

		bool hasRootCollider = target.GetComponent<BoxCollider>() != null;
		PrefabRegistryHelper.ClearVanillaBuildStateVisuals(
			target,
			primaryVisualizer: primary,
			preserveLinkedObjects: true,
			visualizerOnAllStates: true,
			clearBlueprint: true
		);
		PrefabRegistryHelper.RebuildThingRenderers(target, renderers);
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(target);
		PrefabRegistryHelper.BindBuildStateRenderers(target, primary);
		if (hasRootCollider) {
			PrefabRegistryHelper.FitBoundsToModel(target, modelRoot);
			FitOnOffInteractCollider(target, modelRoot, useBulbOnly: true);
		} else {
			// Keep vanilla StructureLightRoundSmall 1-cell Bounds and GridBounds intact even after
			// InventoryManager/Structure.CachePrefabBounds re-scans child renderers on cursors and spawns.
			Bounds compactBounds = source != null && source.Bounds.size.sqrMagnitude > 1e-6f
				? source.Bounds
				: FallbackRoundSmallBounds;
			CompactBoundsByPrefabHash[target.PrefabHash] = compactBounds;
			target.Bounds = compactBounds;
			target.GridBounds = new GridBounds(target);
			FitOnOffInteractCollider(target, modelRoot, useBulbOnly: false);
		}

		if (hasWoodShade) {
			CozySurfaceMaterialApplier.ApplyWoodToStructure(target, WoodSurfaceFamily.Pendant, WoodFinishCatalog.DefaultFinish);
		}
		if (isDiscoBall) {
			CustomLightSetupHelper.BindDiscoBall(target, modelRoot);
		} else {
			CustomLightSetupHelper.ConfigureBulbEmission(target, source, modelRoot, renderers);
		}
	}

	private static void FitOnOffInteractCollider(WallLight target, GameObject modelRoot, bool useBulbOnly) {
		Transform onOffTf = PrefabRegistryHelper.FindChildByNames(target.transform, "BoxColliderOnOff");
		BoxCollider onOffCol = onOffTf != null ? onOffTf.GetComponent<BoxCollider>() : null;
		if (onOffCol == null) {
			return;
		}

		Bounds? localBounds = useBulbOnly
			? TryComputeChildBounds(target.transform, modelRoot.transform, "Bulb")
			: TryComputeCombinedModelBounds(target.transform, modelRoot);
		if (!localBounds.HasValue) {
			return;
		}

		Bounds b = localBounds.Value;
		onOffTf.localPosition = b.center;
		onOffTf.localRotation = Quaternion.identity;
		onOffTf.localScale = Vector3.one;
		onOffCol.center = Vector3.zero;
		onOffCol.size = new Vector3(
			Mathf.Max(b.size.x, 0.1f),
			Mathf.Max(b.size.y, 0.1f),
			Mathf.Max(b.size.z, 0.07f)
		);
		PrefabRegistryHelper.RefreshInteractableBounds(target);
	}

	private static Bounds? TryComputeChildBounds(Transform targetSpace, Transform modelRoot, string childName) {
		Transform childTf = PrefabRegistryHelper.FindChildByNames(modelRoot, childName);
		MeshFilter mf = childTf != null ? childTf.GetComponent<MeshFilter>() : null;
		if (mf == null || mf.sharedMesh == null) {
			return null;
		}
		return PrefabRegistryHelper.TransformBounds(childTf, targetSpace, mf.sharedMesh.bounds);
	}

	private static Bounds? TryComputeCombinedModelBounds(Transform targetSpace, GameObject modelRoot) {
		MeshFilter[] filters = modelRoot.GetComponentsInChildren<MeshFilter>(includeInactive: true);
		Bounds combined = default;
		bool hasAny = false;
		for (int i = 0; i < filters.Length; i++) {
			MeshFilter mf = filters[i];
			if (mf == null || mf.sharedMesh == null) {
				continue;
			}
			Bounds b = PrefabRegistryHelper.TransformBounds(mf.transform, targetSpace, mf.sharedMesh.bounds);
			if (!hasAny) {
				combined = b;
				hasAny = true;
			} else {
				combined.Encapsulate(b);
			}
		}
		return hasAny ? combined : null;
	}

	private static MeshRenderer FindPrimaryBodyRenderer(MeshRenderer[] renderers) {
		for (int i = 0; i < renderers.Length; i++) {
			MeshRenderer mr = renderers[i];
			if (mr != null && !string.Equals(mr.gameObject.name, "Bulb", StringComparison.OrdinalIgnoreCase)) {
				return mr;
			}
		}
		return renderers.Length > 0 ? renderers[0] : null;
	}
}

/// <summary>
/// Configures light origins, disco-ball projectors, and emissive bulb bindings for custom <see cref="WallLight"/> prefabs.
/// </summary>
internal static class CustomLightSetupHelper {
	/// <summary>Moves <c>Light</c> and <c>terrainLight</c> to match the embedded model's <c>Light</c> empty marker.</summary>
	public static void RepositionLightOrigin(WallLight target, GameObject modelRoot) {
		Transform lightMarker = PrefabRegistryHelper.FindChildByNames(modelRoot.transform, "Light");
		if (lightMarker == null) {
			return;
		}

		Vector3 localPos = target.transform.InverseTransformPoint(lightMarker.position);
		if (target.Light != null) {
			target.Light.transform.localPosition = localPos;
		}
		if (target.terrainLight != null) {
			target.terrainLight.transform.localPosition = localPos;
		}
	}

	/// <summary>Applies disco-ball materials, centred fill lights, and animator component.</summary>
	public static void BindDiscoBall(WallLight target, GameObject modelRoot) {
		DiscoBallMaterials.ApplyToDiscoBall(target, modelRoot);
		Transform bulbTf = PrefabRegistryHelper.FindChildByNames(modelRoot.transform, "Bulb");
		MeshFilter bulbMf = bulbTf != null ? bulbTf.GetComponent<MeshFilter>() : null;
		if (bulbMf != null && bulbMf.sharedMesh != null) {
			DiscoBallLightProjector.ConfigureCenteredFillLights(target, bulbTf.TransformPoint(bulbMf.sharedMesh.bounds.center));
		}
		if (target.GetComponent<DiscoBallAnimator>() == null) {
			target.gameObject.AddComponent<DiscoBallAnimator>();
		}
	}

	/// <summary>
	/// Copies the source fixture's bulb material onto <c>Bulb</c>, points
	/// <see cref="Thing.PaintableMaterial"/> at that bulb material, and tags all other renderers
	/// <c>NotPaintable</c> so canopies, stems, and shades never turn emissive.
	/// </summary>
	public static void ConfigureBulbEmission(
		WallLight target,
		WallLight source,
		GameObject modelRoot,
		MeshRenderer[] renderers
	) {
		Transform dstBulb = PrefabRegistryHelper.FindChildByNames(modelRoot.transform, "Bulb");
		MeshRenderer dstMr = dstBulb != null ? dstBulb.GetComponent<MeshRenderer>() : null;
		if (dstMr == null) {
			return;
		}

		Transform srcBulb = PrefabRegistryHelper.FindChildByNames(source.transform, "Bulb");
		MeshRenderer srcMr = srcBulb != null ? srcBulb.GetComponent<MeshRenderer>() : null;
		if (srcMr == null || srcMr.sharedMaterials == null || srcMr.sharedMaterials.Length == 0) {
			return;
		}

		PrefabRegistryHelper.ApplySharedMaterials(target, dstMr, srcMr.sharedMaterials);
		if (srcMr.sharedMaterials[0] != null) {
			target.PaintableMaterial = srcMr.sharedMaterials[0];
		}

		if (renderers == null) {
			return;
		}
		for (int i = 0; i < renderers.Length; i++) {
			MeshRenderer mr = renderers[i];
			if (mr != null && mr != dstMr) {
				mr.gameObject.tag = "NotPaintable";
			}
		}
	}
}
