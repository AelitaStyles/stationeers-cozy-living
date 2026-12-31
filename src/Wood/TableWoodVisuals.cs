// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Runtime.CompilerServices;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Standalone visual applier for Cozy Living wood tabletops (on vanilla <see cref="Table"/>s)
/// and wooden frames (on vanilla <see cref="Seat"/>s and <see cref="Bed"/>s) when Sprayer MkII
/// is not installed.
/// </summary>
internal static class TableWoodVisuals {
	private sealed class RendererBaseline {
		public Mesh OriginalMesh;
		public Material[] OriginalMaterials;
		public Mesh LastAppliedMesh;
	}

	private static readonly ConditionalWeakTable<MeshRenderer, RendererBaseline> Baselines = new();

	/// <summary>Applies wood furniture visuals when fitted, or restores the original mesh/materials when cleared.</summary>
	internal static void ApplyOrRestore(Thing furniture) {
		if (PrefabRegistryHelper.IsHeadless || !ThingLifetime.IsAlive(furniture) || furniture.IsCursor) {
			return;
		}
		if (!TableWoodStateRegistry.TryGetFinish(furniture, out WoodFinish finish)) {
			RestoreIfModified(furniture);
			return;
		}

		Material woodMat = CozySurfaceMaterials.GetWoodMaterial(WoodSurfaceFamily.Wall, finish);
		if (woodMat == null) {
			return;
		}

		bool isFrameWood = furniture is Seat;
		MeshRenderer[] renderers = furniture.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
		for (int i = 0; i < renderers.Length; i++) {
			ApplyToRenderer(furniture, renderers[i], woodMat, isFrameWood);
		}
	}

	private static void RestoreIfModified(Thing furniture) {
		MeshRenderer[] renderers = furniture.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
		bool restored = false;
		for (int i = 0; i < renderers.Length; i++) {
			MeshRenderer mr = renderers[i];
			if (mr == null || !Baselines.TryGetValue(mr, out RendererBaseline baseline)) {
				continue;
			}
			Baselines.Remove(mr);
			if (baseline.OriginalMesh != null) {
				PrefabMeshOverrideHelper.SwapRendererMesh(furniture, mr.transform, baseline.OriginalMesh);
			}
			if (baseline.OriginalMaterials != null) {
				PrefabRegistryHelper.ApplySharedMaterials(furniture, mr, baseline.OriginalMaterials, notifyRenderStateChanged: true);
			}
			restored = true;
		}

		if (restored && furniture.CustomColor != null && furniture.CustomColor.IsSet) {
			furniture.SetCustomColor(furniture.CustomColor);
		}
	}

	private static void ApplyToRenderer(Thing furniture, MeshRenderer mr, Material woodMat, bool isFrameWood) {
		if (!TryPrepareRenderer(furniture, mr, out MeshFilter mf, out RendererBaseline baseline)) {
			return;
		}

		if (isFrameWood && string.Equals(furniture.PrefabName, "StructureChair", StringComparison.Ordinal) && baseline.OriginalMaterials.Length >= 2) {
			ApplyClassicChairFrameWood(furniture, mr, mf, baseline, woodMat);
			return;
		}

		int splitMask = ComputePaintableMask(furniture, baseline.OriginalMaterials);
		if (splitMask == 0
			|| !TableWoodMeshLoader.TryResolveReadableMesh(furniture.PrefabName, mr.gameObject.name, baseline.OriginalMesh, out Mesh readable)) {
			return;
		}

		FurnitureZoneSplitMode mode = ResolveSplitMode(furniture, isFrameWood);
		SplitFurnitureMesh split = FurnitureZoneMeshSplitter.GetOrCreate(
			readable,
			splitMask,
			mode,
			remapSecondaryToSwatch: false,
			projectWoodUvs: !isFrameWood,
			projectSecondaryWoodUvs: isFrameWood
		);
		if (split == null || split.Mesh == null) {
			return;
		}

		if (mf.sharedMesh != split.Mesh) {
			PrefabMeshOverrideHelper.SwapRendererMesh(furniture, mr.transform, split.Mesh);
		}
		baseline.LastAppliedMesh = split.Mesh;

		Material vanillaPainted = furniture.CustomColor != null && furniture.CustomColor.IsSet ? furniture.CustomColor.Normal : null;
		Material[] mats = BuildMaterials(split, mode, baseline.OriginalMaterials, vanillaPainted, woodMat, isFrameWood);
		PrefabRegistryHelper.ApplySharedMaterials(furniture, mr, mats, notifyRenderStateChanged: true);
	}

	private static bool TryPrepareRenderer(
		Thing furniture,
		MeshRenderer mr,
		out MeshFilter mf,
		out RendererBaseline baseline
	) {
		mf = null;
		baseline = null;
		if (mr == null || ShouldSkipRenderer(furniture, mr)) {
			return false;
		}

		mf = mr.GetComponent<MeshFilter>();
		if (mf == null || mf.sharedMesh == null) {
			return false;
		}

		baseline = EnsureBaseline(furniture, mr, mf);
		return baseline != null && baseline.OriginalMaterials != null && baseline.OriginalMaterials.Length > 0;
	}

	private static void ApplyClassicChairFrameWood(
		Thing chair,
		MeshRenderer mr,
		MeshFilter mf,
		RendererBaseline baseline,
		Material woodMat
	) {
		Mesh targetMesh = baseline.OriginalMesh;
		if (targetMesh != null && targetMesh.isReadable) {
			SplitFurnitureMesh split = FurnitureZoneMeshSplitter.GetOrCreate(
				targetMesh,
				splitSubmeshMask: 1 << 1,
				FurnitureZoneSplitMode.WholeSubmeshSecondary,
				remapSecondaryToSwatch: false,
				projectWoodUvs: false,
				projectSecondaryWoodUvs: true
			);
			if (split?.Mesh != null) {
				targetMesh = split.Mesh;
			}
		}

		if (targetMesh != null && mf.sharedMesh != targetMesh) {
			PrefabMeshOverrideHelper.SwapRendererMesh(chair, mr.transform, targetMesh);
		}
		baseline.LastAppliedMesh = targetMesh;

		Material vanillaPainted = chair.CustomColor != null && chair.CustomColor.IsSet ? chair.CustomColor.Normal : null;
		var mats = (Material[])baseline.OriginalMaterials.Clone();
		if (vanillaPainted != null) {
			mats[0] = vanillaPainted;
		}
		mats[1] = woodMat;
		PrefabRegistryHelper.ApplySharedMaterials(chair, mr, mats, notifyRenderStateChanged: true);
	}

	private static FurnitureZoneSplitMode ResolveSplitMode(Thing furniture, bool isFrameWood) {
		if (furniture is Bed) {
			return FurnitureZoneSplitMode.BedFrame;
		}
		if (!isFrameWood && WoodFinishCatalog.IsRectangularVanillaTable(furniture.PrefabName)) {
			return FurnitureZoneSplitMode.RectangularTableWood;
		}
		return FurnitureZoneSplitMode.StandardSwatch;
	}

	private static Material[] BuildMaterials(
		SplitFurnitureMesh split,
		FurnitureZoneSplitMode mode,
		Material[] originalMaterials,
		Material vanillaPainted,
		Material woodMat,
		bool isFrameWood
	) {
		var mats = new Material[split.SourceSubmesh.Count];
		for (int i = 0; i < mats.Length; i++) {
			int srcIdx = split.SourceSubmesh[i];
			Material fallback = srcIdx < originalMaterials.Length ? originalMaterials[srcIdx] : null;
			mats[i] = ResolveSlotMaterial(split.Roles[i], mode, fallback, vanillaPainted, woodMat, isFrameWood);
		}
		return mats;
	}

	private static Material ResolveSlotMaterial(
		FurnitureZoneRole role,
		FurnitureZoneSplitMode mode,
		Material fallback,
		Material vanillaPainted,
		Material woodMat,
		bool isFrameWood
	) {
		if (isFrameWood) {
			if (role == FurnitureZoneRole.Secondary) {
				return woodMat;
			}
			return role == FurnitureZoneRole.Primary && vanillaPainted != null ? vanillaPainted : fallback;
		}

		if (role == FurnitureZoneRole.WoodTop
			|| (role == FurnitureZoneRole.Primary && mode != FurnitureZoneSplitMode.RectangularTableWood)) {
			return woodMat;
		}
		return role == FurnitureZoneRole.Primary && vanillaPainted != null ? vanillaPainted : fallback;
	}

	private static RendererBaseline EnsureBaseline(Thing furniture, MeshRenderer mr, MeshFilter mf) {
		Mesh currentMesh = mf.sharedMesh;
		if (Baselines.TryGetValue(mr, out RendererBaseline existing)) {
			if (currentMesh == existing.OriginalMesh || currentMesh == existing.LastAppliedMesh) {
				return existing;
			}
			Baselines.Remove(mr);
		}

		Material[] currentMats = mr.sharedMaterials;
		if (currentMats == null || currentMats.Length == 0) {
			return null;
		}

		var baseline = new RendererBaseline {
			OriginalMesh = currentMesh,
			OriginalMaterials = BuildUnpaintedBaseline(furniture, currentMats),
			LastAppliedMesh = currentMesh
		};
		Baselines.Add(mr, baseline);
		return baseline;
	}

	private static Material[] BuildUnpaintedBaseline(Thing furniture, Material[] currentMats) {
		Material paintableMat = furniture.PaintableMaterial;
		Material vanillaCustom = furniture.CustomColor != null && furniture.CustomColor.IsSet ? furniture.CustomColor.Normal : null;
		var result = (Material[])currentMats.Clone();
		if (paintableMat == null) {
			return result;
		}
		for (int i = 0; i < result.Length && i < 31; i++) {
			Material m = result[i];
			if (m != null && ((vanillaCustom != null && m == vanillaCustom) || IsTextureArrayMaterial(m))) {
				result[i] = paintableMat;
			}
		}
		return result;
	}

	private static int ComputePaintableMask(Thing furniture, Material[] mats) {
		Material paintableMat = furniture.PaintableMaterial;
		Material vanillaCustom = furniture.CustomColor != null && furniture.CustomColor.IsSet ? furniture.CustomColor.Normal : null;
		int mask = 0;
		for (int i = 0; i < mats.Length && i < 31; i++) {
			Material m = mats[i];
			if (m != null && !IsBeddingMaterial(m) && IsPaintableSlot(m, paintableMat, vanillaCustom)) {
				mask |= 1 << i;
			}
		}
		return mask;
	}

	private static bool IsPaintableSlot(Material mat, Material paintableMat, Material vanillaCustom) {
		if (mat == paintableMat || (vanillaCustom != null && mat == vanillaCustom) || IsTextureArrayMaterial(mat)) {
			return true;
		}
		string name = mat.name;
		return !string.IsNullOrEmpty(name)
			&& paintableMat != null
			&& name.StartsWith(paintableMat.name, StringComparison.OrdinalIgnoreCase);
	}

	private static bool IsBeddingMaterial(Material mat) =>
		mat != null && !string.IsNullOrEmpty(mat.name) && mat.name.StartsWith("Bedding", StringComparison.OrdinalIgnoreCase);

	private static bool IsTextureArrayMaterial(Material mat) =>
		mat != null && (mat == GameManager.GetTextureArrayColorMaterial() || mat.mainTexture is Texture2DArray);

	private static bool ShouldSkipRenderer(Thing furniture, MeshRenderer mr) {
		Transform current = mr.transform;
		while (current != null && current != furniture.transform) {
			string name = current.name;
			if (name.IndexOf("Switch", StringComparison.OrdinalIgnoreCase) >= 0
				|| name.IndexOf("Glass", StringComparison.OrdinalIgnoreCase) >= 0
				|| name.IndexOf("Window", StringComparison.OrdinalIgnoreCase) >= 0
				|| name.IndexOf("StatusLight", StringComparison.OrdinalIgnoreCase) >= 0
				|| name.IndexOf("Broken", StringComparison.OrdinalIgnoreCase) >= 0
				|| name.IndexOf("Destroyed", StringComparison.OrdinalIgnoreCase) >= 0) {
				return true;
			}
			current = current.parent;
		}
		return false;
	}
}
