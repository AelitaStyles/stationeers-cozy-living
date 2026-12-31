// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Shared cached materials for Cozy Living's illuminated dancefloor tiles:
/// a sleek glossy black-glass material when unpowered and an 8-colour emissive disco palette
/// when powered, avoiding per-frame material allocations across large dance floors.
/// </summary>
internal static class DancefloorMaterials {
	private static readonly Color[] PaletteColors = {
		new(1.00f, 0.16f, 0.52f, 1f), // Hot Pink
		new(0.00f, 0.88f, 1.00f, 1f), // Electric Cyan
		new(1.00f, 0.80f, 0.05f, 1f), // Disco Gold
		new(0.64f, 0.20f, 1.00f, 1f), // Neon Violet
		new(0.26f, 0.96f, 0.34f, 1f), // Acid Lime
		new(0.16f, 0.42f, 1.00f, 1f), // Electric Blue
		new(1.00f, 0.42f, 0.10f, 1f), // Coral Orange
		new(1.00f, 0.22f, 0.85f, 1f)  // Magenta Glow
	};

	private static Material _blackGlass;
	private static Material[] _discoPalette;

	/// <summary>Number of distinct emissive colours in the disco palette.</summary>
	public static int PaletteCount => PaletteColors.Length;

	/// <summary>Returns the glossy black-glass material shown when a dancefloor is unpowered.</summary>
	public static Material GetBlackGlass() {
		if (GameManager.IsBatchMode) {
			return null;
		}
		if (_blackGlass == null) {
			_blackGlass = PrefabMaterialHelper.CreateGlossyMaterial(
				"CozyDancefloor_BlackGlass",
				new Color(0.025f, 0.028f, 0.035f, 1f),
				metallic: 0.18f,
				glossiness: 0.94f,
				hideFlags: HideFlags.None
			);
		}
		return _blackGlass;
	}

	/// <summary>Returns the emissive disco material for <paramref name="index"/> (wrapped into palette bounds).</summary>
	public static Material GetDiscoColor(int index) {
		if (GameManager.IsBatchMode) {
			return null;
		}
		EnsurePalette();
		int wrapped = ((index % _discoPalette.Length) + _discoPalette.Length) % _discoPalette.Length;
		return _discoPalette[wrapped];
	}

	/// <summary>Rotates a cloned mesh's vertices and normals 180 degrees around Y to match Unity's forward axis.</summary>
	public static void RotateMesh180Y(Mesh mesh) {
		Vector3[] verts = mesh.vertices;
		for (int i = 0; i < verts.Length; i++) {
			verts[i] = new Vector3(-verts[i].x, verts[i].y, -verts[i].z);
		}
		mesh.vertices = verts;

		Vector3[] norms = mesh.normals;
		if (norms != null && norms.Length > 0) {
			for (int i = 0; i < norms.Length; i++) {
				norms[i] = new Vector3(-norms[i].x, norms[i].y, -norms[i].z);
			}
			mesh.normals = norms;
		}
		mesh.RecalculateBounds();
	}

	/// <summary>Destroys cached runtime materials on <c>Prefab.Clear</c> or plugin shutdown.</summary>
	public static void Reset() {
		if (_blackGlass != null) {
			Object.Destroy(_blackGlass);
			_blackGlass = null;
		}
		if (_discoPalette != null) {
			for (int i = 0; i < _discoPalette.Length; i++) {
				if (_discoPalette[i] != null) {
					Object.Destroy(_discoPalette[i]);
				}
			}
			_discoPalette = null;
		}
	}

	private static void EnsurePalette() {
		if (_discoPalette != null) {
			return;
		}
		_discoPalette = new Material[PaletteColors.Length];
		for (int i = 0; i < PaletteColors.Length; i++) {
			_discoPalette[i] = PrefabMaterialHelper.CreateEmissiveMaterial(
				$"CozyDancefloor_Disco_{i}",
				PaletteColors[i],
				emissionIntensity: 0.55f,
				metallic: 0.05f,
				glossiness: 0.86f,
				hideFlags: HideFlags.None
			);
		}
	}
}
