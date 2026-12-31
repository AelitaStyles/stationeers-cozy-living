// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Caches matte packaging label materials for each selectable <see cref="BulbTemperature"/>,
/// applies them to the <c>LabelMaterial</c> submesh slot on <see cref="LightBulbPack"/> boxes,
/// and repairs inverted label submesh vertex normals.
/// </summary>
internal static class BulbPackLabelMaterials {
	/// <summary>Material slot index of the label on the pack model.</summary>
	public const int LabelMaterialSlotIndex = 1;

	/// <summary>Name of the label material in the bundle model.</summary>
	public const string LabelMaterialName = "LabelMaterial";

	private static readonly MaterialVariantCache<BulbTemperature> CachedMaterials = new();
	private static Material _fallbackTemplate;

	/// <summary>
	/// Swaps the <c>LabelMaterial</c> submesh slot on <paramref name="pack"/> to the cached
	/// label material for its currently selected colour temperature.
	/// </summary>
	public static void ApplyToPack(LightBulbPack pack) {
		if (GameManager.IsBatchMode || pack == null) {
			return;
		}

		Material labelMat = GetOrCreateMaterial(pack, pack.SelectedTemperature);
		if (labelMat == null) {
			return;
		}

		foreach (MeshRenderer mr in pack.GetComponentsInChildren<MeshRenderer>(includeInactive: true)) {
			ApplyMaterialToRenderer(pack, mr, labelMat);
		}
	}

	/// <summary>Destroys cached label textures, materials, and repaired meshes on <c>Prefab.Clear</c> or shutdown.</summary>
	public static void Reset() {
		CachedMaterials.Clear();
		if (_fallbackTemplate != null) {
			UnityEngine.Object.Destroy(_fallbackTemplate);
			_fallbackTemplate = null;
		}
		PrefabMeshNormalRepair.Reset();
	}

	/// <summary>Swaps the label slot material on a single <see cref="MeshRenderer"/> and its matching <see cref="ThingRenderer"/>.</summary>
	private static void ApplyMaterialToRenderer(LightBulbPack pack, MeshRenderer mr, Material labelMat) {
		if (mr == null) {
			return;
		}

		Material[] mats = mr.sharedMaterials;
		if (mats == null || mats.Length <= LabelMaterialSlotIndex) {
			return;
		}

		int targetIdx = FindLabelSlot(mats);
		if (targetIdx < 0 || mats[targetIdx] == labelMat) {
			return;
		}

		mats[targetIdx] = labelMat;
		PrefabRegistryHelper.ApplySharedMaterials(pack, mr, mats);
	}

	/// <summary>Finds the submesh material slot index corresponding to the box label.</summary>
	private static int FindLabelSlot(Material[] mats) {
		for (int i = 0; i < mats.Length; i++) {
			Material m = mats[i];
			if (m == null) {
				continue;
			}
			string name = m.name;
			if (name.IndexOf(LabelMaterialName, StringComparison.OrdinalIgnoreCase) >= 0
				|| name.StartsWith("CozyLabel_", StringComparison.Ordinal)) {
				return i;
			}
		}

		return mats.Length > LabelMaterialSlotIndex ? LabelMaterialSlotIndex : -1;
	}

	/// <summary>Returns a cached matte label material for <paramref name="temperature"/>, creating it on demand.</summary>
	private static Material GetOrCreateMaterial(LightBulbPack pack, BulbTemperature temperature) {
		BulbTemperature sanitized = BulbTemperatureCatalog.SanitizePackSelection((byte)temperature);
		Material template = BulbPackLabelTextureRenderer.ResolveTemplateMaterial(pack, ref _fallbackTemplate);
		if (template == null) {
			return null;
		}

		BulbTemperatureSpec spec = BulbTemperatureCatalog.GetSpec(sanitized);
		return CachedMaterials.GetOrCreateWithTexture(
			template,
			sanitized,
			$"CozyLabel_{spec.ShortTag}",
			mat => BulbPackLabelTextureRenderer.ConfigureLabelMaterial(mat, sanitized)
		);
	}
}
