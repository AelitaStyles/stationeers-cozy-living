// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects.Structures;
using Stationeers.PrefabKit;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Builds and caches the faceted mirror-tile chrome mesh and clean cut-glass mirror material
/// for <c>StructureDiscoBall</c>'s rotating <c>Bulb</c>.
/// </summary>
internal static class DiscoBallMaterials {
	internal const int FacetCols = 64;
	internal const int FacetRows = 32;
	private const int TilePixels = 16;

	private static Mesh _bulbMesh;
	private static Texture2D _mirrorAlbedo;
	private static Material _baseMirrorMaterial;

	/// <summary>
	/// Applies the 1-facet-per-tile mirrored sphere mesh and chrome mirror material onto
	/// <c>StructureDiscoBall</c>'s <c>Bulb</c> child.
	/// </summary>
	public static void ApplyToDiscoBall(WallLight target, GameObject modelRoot) {
		if (GameManager.IsBatchMode || target == null || modelRoot == null) {
			return;
		}

		Transform bulbTf = PrefabRegistryHelper.FindChildByNames(modelRoot.transform, "Bulb");
		if (bulbTf == null) {
			return;
		}

		MeshFilter mf = bulbTf.GetComponent<MeshFilter>();
		if (mf != null && mf.sharedMesh != null) {
			ApplyFacetedSphereMesh(mf);
		}

		MeshRenderer mr = bulbTf.GetComponent<MeshRenderer>();
		Material mirror = GetBaseMirrorMaterial();
		if (mr != null && mirror != null) {
			mr.shadowCastingMode = ShadowCastingMode.Off;
			PrefabRegistryHelper.ApplySharedMaterials(target, mr, new[] { mirror });
		}
	}

	/// <summary>Returns the cached mirror-tile chrome base material for disco balls.</summary>
	public static Material GetBaseMirrorMaterial() {
		if (GameManager.IsBatchMode) {
			return null;
		}
		if (_baseMirrorMaterial != null) {
			return _baseMirrorMaterial;
		}

		// High metallic/smoothness paired with the per-ball local ReflectionProbe produces genuine
		// room reflections fractured across the individually tilted mirror facets.
		Material mat = PrefabMaterialHelper.CreateGlossyMaterial(
			"CozyDiscoBall_Mirror",
			Color.white,
			metallic: 0.90f,
			glossiness: 0.97f,
			albedo: GetMirrorAlbedoTexture(),
			useStationeersTemplate: true
		);
		if (mat != null) {
			mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
		}
		_baseMirrorMaterial = mat;
		return _baseMirrorMaterial;
	}

	/// <summary>Destroys cached disco-ball meshes, textures, and materials on <c>Prefab.Clear</c>.</summary>
	public static void Reset() {
		PrefabCacheCleanup.DestroyAndNull(ref _bulbMesh);
		PrefabCacheCleanup.DestroyAndNull(ref _baseMirrorMaterial);
		PrefabCacheCleanup.DestroyAndNull(ref _mirrorAlbedo);
	}

	private static void ApplyFacetedSphereMesh(MeshFilter filter) {
		Mesh src = filter.sharedMesh;
		Vector3[] srcVerts = src.vertices;
		if (srcVerts == null || srcVerts.Length == 0) {
			return;
		}

		DiscoVec3[] points = new DiscoVec3[srcVerts.Length];
		for (int i = 0; i < srcVerts.Length; i++) {
			Vector3 v = srcVerts[i];
			points[i] = new DiscoVec3(v.x, v.y, v.z);
		}

		DiscoBallMeshData built = DiscoBallMeshBuilder.Build(points, FacetCols, FacetRows);
		if (built.Positions.Length == 0) {
			return;
		}

		Mesh mesh = BuildUnityMesh(built);
		PrefabCacheCleanup.DestroyAndNull(ref _bulbMesh);
		_bulbMesh = mesh;
		filter.sharedMesh = mesh;
	}

	private static Mesh BuildUnityMesh(DiscoBallMeshData data) {
		Vector3[] vertices = new Vector3[data.Positions.Length];
		Vector3[] normals = new Vector3[data.Normals.Length];
		Vector2[] uvs = new Vector2[data.Uvs.Length];

		for (int i = 0; i < data.Positions.Length; i++) {
			DiscoVec3 p = data.Positions[i];
			DiscoVec3 n = data.Normals[i];
			DiscoVec2 uv = data.Uvs[i];
			vertices[i] = new Vector3(p.X, p.Y, p.Z);
			normals[i] = new Vector3(n.X, n.Y, n.Z);
			uvs[i] = new Vector2(uv.U, uv.V);
		}

		Mesh mesh = new() {
			name = "DiscoBallBulbMesh",
			hideFlags = HideFlags.HideAndDontSave,
			vertices = vertices,
			normals = normals,
			uv = uvs,
			triangles = data.Triangles
		};
		mesh.RecalculateTangents();
		mesh.RecalculateBounds();
		return mesh;
	}

	private static Texture2D GetMirrorAlbedoTexture() {
		if (_mirrorAlbedo != null) {
			return _mirrorAlbedo;
		}

		int width = FacetCols * TilePixels;
		int height = FacetRows * TilePixels;
		Texture2D tex = new(width, height, TextureFormat.RGBA32, mipChain: true) {
			name = "CozyDiscoBall_Albedo",
			wrapMode = TextureWrapMode.Repeat,
			filterMode = FilterMode.Bilinear,
			anisoLevel = 4,
			mipMapBias = -0.5f,
			hideFlags = HideFlags.HideAndDontSave
		};

		Color32[] pixels = new Color32[width * height];
		Color32 grout = new(22, 24, 28, 255);

		for (int row = 0; row < FacetRows; row++) {
			for (int col = 0; col < FacetCols; col++) {
				FillMirrorTile(pixels, width, col, row, grout);
			}
		}

		tex.SetPixels32(pixels);
		tex.Apply(updateMipmaps: true, makeNoLongerReadable: true);
		_mirrorAlbedo = tex;
		return _mirrorAlbedo;
	}

	private static void FillMirrorTile(Color32[] pixels, int width, int col, int row, Color32 grout) {
		// Clean flat silver mirror glass with subtle per-tile tint variance and crisp 1 px grout seams.
		uint hash = (uint)(col * 73856093 ^ row * 19349663) * 2654435761u;
		float tone = 0.84f + ((hash >> 24) / 255f) * 0.14f;
		Color32 glass = new(
			(byte)Mathf.RoundToInt(tone * 246f),
			(byte)Mathf.RoundToInt(tone * 249f),
			(byte)Mathf.RoundToInt(Mathf.Min(1f, tone * 1.01f) * 255f),
			255
		);
		Color32 edgeShade = new(
			(byte)Mathf.RoundToInt(tone * 170f),
			(byte)Mathf.RoundToInt(tone * 174f),
			(byte)Mathf.RoundToInt(tone * 182f),
			255
		);

		int x0 = col * TilePixels;
		int y0 = row * TilePixels;
		int last = TilePixels - 1;

		for (int py = 0; py < TilePixels; py++) {
			int rowOffset = (y0 + py) * width + x0;
			bool groutY = py == 0;
			bool edgeY = py == last;

			for (int px = 0; px < TilePixels; px++) {
				if (groutY || px == 0) {
					pixels[rowOffset + px] = grout;
				} else if (edgeY || px == last) {
					pixels[rowOffset + px] = edgeShade;
				} else {
					pixels[rowOffset + px] = glass;
				}
			}
		}
	}
}
