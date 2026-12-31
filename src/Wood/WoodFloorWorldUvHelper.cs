// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Reprojects wood flooring surface UVs into world space so rotated edge, corner, and inner-corner
/// tiles keep the herringbone grain aligned in a single direction across seams, while sharing cached
/// meshes per orientation so GPU instancing and <see cref="RenderBatch"/> batching stay intact.
/// </summary>
internal static class WoodFloorWorldUvHelper {
	private static readonly Dictionary<WoodFloorUvKey, Mesh> MeshCache = new();
	private static readonly Dictionary<Mesh, Mesh> AlignedToOriginal = new();

	/// <summary>Applies cached world-aligned wood UVs when <paramref name="thing"/> is a placed wood floor.</summary>
	public static void ApplyIfWoodFloor(Thing thing) {
		if (GameManager.IsBatchMode || thing is not Wall wall || wall.IsCursor) {
			return;
		}
		if (WoodFinishCatalog.ClassifyWoodSurface(wall.PrefabName) != WoodSurfaceFamily.Flooring) {
			return;
		}

		if (!TryFindWoodFloorMesh(wall, out MeshFilter filter, out MeshRenderer renderer, out int subMeshMask)) {
			return;
		}

		Mesh current = filter.sharedMesh;
		Mesh original = AlignedToOriginal.TryGetValue(current, out Mesh mappedOriginal) && mappedOriginal != null
			? mappedOriginal
			: current;
		if (original == null || !original.isReadable) {
			return;
		}

		WoodFloorUvKey key = BuildKey(original, subMeshMask, filter.transform);
		Mesh aligned = GetOrCreateMesh(original, filter.transform, key);
		if (aligned == null) {
			return;
		}

		ApplyAlignedMesh(wall, filter, renderer, aligned);
	}

	/// <summary>Destroys all cached world-aligned floor meshes on <c>Prefab.Clear</c> or shutdown.</summary>
	public static void Reset() {
		AlignedToOriginal.Clear();
		PrefabCacheCleanup.DestroyAndClear(MeshCache);
	}

	private static bool TryFindWoodFloorMesh(
		Wall wall,
		out MeshFilter filter,
		out MeshRenderer renderer,
		out int subMeshMask
	) {
		// Wall._wallMesh and Wall._originalMesh are private non-serialized fields in vanilla, so
		// instantiated clones leave them null. Scan active/inactive MeshRenderers instead of looking
		// up by child name (the stripped vanilla WallFlat GameObject precedes the GLB model child).
		MeshRenderer[] renderers = wall.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
		for (int i = 0; i < renderers.Length; i++) {
			MeshRenderer mr = renderers[i];
			MeshFilter mf = mr != null ? mr.GetComponent<MeshFilter>() : null;
			if (mf == null || mf.sharedMesh == null) {
				continue;
			}
			int mask = CollectWoodSubMeshMask(mf.sharedMesh, mr.sharedMaterials);
			if (mask != 0) {
				filter = mf;
				renderer = mr;
				subMeshMask = mask;
				return true;
			}
		}

		filter = null;
		renderer = null;
		subMeshMask = 0;
		return false;
	}

	private static void ApplyAlignedMesh(Wall wall, MeshFilter filter, MeshRenderer renderer, Mesh aligned) {
		ThingRenderer thingRenderer = FindThingRenderer(wall, filter, renderer);
		bool meshChanged = filter.sharedMesh != aligned
			|| (thingRenderer != null && thingRenderer.SharedMesh != aligned);

		if (meshChanged) {
			bool batched = wall.structureRenderMode == StructureRenderMode.Batched
				&& thingRenderer != null
				&& wall.CurrentBuildState?.RendererInstance == thingRenderer;
			if (batched) {
				RenderBatch.Deregister(thingRenderer);
			}

			filter.sharedMesh = aligned;
			if (thingRenderer != null) {
				thingRenderer.SharedMesh = aligned;
			}

			if (batched) {
				RenderBatch.Register(thingRenderer);
			}
		}

		RefreshRocketRenderer(filter, aligned);
	}

	private static ThingRenderer FindThingRenderer(Wall wall, MeshFilter filter, MeshRenderer renderer) {
		if (wall.Renderers == null) {
			return null;
		}
		for (int i = 0; i < wall.Renderers.Count; i++) {
			ThingRenderer tr = wall.Renderers[i];
			if (tr != null && (tr.UnityRenderer == renderer || tr.MeshFilter == filter)) {
				return tr;
			}
		}
		return null;
	}

	private static int CollectWoodSubMeshMask(Mesh mesh, Material[] materials) {
		if (materials == null || materials.Length == 0) {
			return 0;
		}
		int count = Math.Min(Math.Min(mesh.subMeshCount, materials.Length), 31);
		int mask = 0;
		for (int s = 0; s < count; s++) {
			string matName = CleanMaterialName(materials[s]);
			if (IsWoodFloorSlot(matName)) {
				mask |= 1 << s;
			}
		}
		return mask;
	}

	private static string CleanMaterialName(Material mat) {
		if (mat == null || string.IsNullOrEmpty(mat.name)) {
			return string.Empty;
		}
		return mat.name.Replace(" (Instance)", string.Empty).Trim();
	}

	private static bool IsWoodFloorSlot(string name) =>
		string.Equals(name, "Material", StringComparison.OrdinalIgnoreCase)
		|| name.StartsWith(CozySurfaceMaterialApplier.WoodMaterialPrefix, StringComparison.Ordinal);

	private static WoodFloorUvKey BuildKey(Mesh original, int subMeshMask, Transform tf) {
		Vector3 bx = tf.TransformVector(Vector3.right);
		Vector3 by = tf.TransformVector(Vector3.up);
		Vector3 bz = tf.TransformVector(Vector3.forward);
		Vector3 pos = tf.position;

		return new WoodFloorUvKey(
			original.GetInstanceID(),
			subMeshMask,
			new QuantizedVec3(WoodFloorUvMath.QuantizeAxis(bx.x), WoodFloorUvMath.QuantizeAxis(bx.y), WoodFloorUvMath.QuantizeAxis(bx.z)),
			new QuantizedVec3(WoodFloorUvMath.QuantizeAxis(by.x), WoodFloorUvMath.QuantizeAxis(by.y), WoodFloorUvMath.QuantizeAxis(by.z)),
			new QuantizedVec3(WoodFloorUvMath.QuantizeAxis(bz.x), WoodFloorUvMath.QuantizeAxis(bz.y), WoodFloorUvMath.QuantizeAxis(bz.z)),
			new QuantizedVec3(
				WoodFloorUvMath.QuantizeTileFrac(pos.x, WoodFloorUvMath.FloorTileMeters),
				WoodFloorUvMath.QuantizeTileFrac(pos.y, WoodFloorUvMath.FloorTileMeters),
				WoodFloorUvMath.QuantizeTileFrac(pos.z, WoodFloorUvMath.FloorTileMeters)
			)
		);
	}

	private static Mesh GetOrCreateMesh(Mesh original, Transform tf, WoodFloorUvKey key) {
		if (MeshCache.TryGetValue(key, out Mesh cached) && cached != null) {
			return cached;
		}

		bool[] targetVerts = CollectTargetVertices(original, key.SubMeshMask);
		if (targetVerts == null) {
			return null;
		}

		Mesh clone = Object.Instantiate(original);
		clone.name = $"{original.name}_WorldFloorUv";
		ReprojectVertices(clone, tf, key.FracOrigin, targetVerts);
		MeshCache[key] = clone;
		AlignedToOriginal[clone] = original;
		return clone;
	}

	private static bool[] CollectTargetVertices(Mesh mesh, int subMeshMask) {
		bool[] marked = null;
		int count = Math.Min(mesh.subMeshCount, 31);
		for (int s = 0; s < count; s++) {
			if ((subMeshMask & (1 << s)) == 0) {
				continue;
			}
			marked ??= new bool[mesh.vertexCount];
			int[] tris = mesh.GetTriangles(s);
			for (int i = 0; i < tris.Length; i++) {
				int vi = tris[i];
				if (vi >= 0 && vi < marked.Length) {
					marked[vi] = true;
				}
			}
		}
		return marked;
	}

	private static void ReprojectVertices(Mesh clone, Transform tf, QuantizedVec3 fracOrigin, bool[] targetVerts) {
		Vector3[] verts = clone.vertices;
		Vector3[] normals = clone.normals;
		Vector2[] uvs = clone.uv;
		if (uvs == null || uvs.Length != verts.Length) {
			uvs = new Vector2[verts.Length];
		}

		float tileMeters = WoodFloorUvMath.FloorTileMeters;
		Vector3 origin = new(
			WoodFloorUvMath.UnquantizeTileFrac(fracOrigin.X, tileMeters),
			WoodFloorUvMath.UnquantizeTileFrac(fracOrigin.Y, tileMeters),
			WoodFloorUvMath.UnquantizeTileFrac(fracOrigin.Z, tileMeters)
		);

		for (int i = 0; i < verts.Length; i++) {
			if (!targetVerts[i]) {
				continue;
			}
			Vector3 worldOffset = origin + tf.TransformVector(verts[i]);
			Vector3 worldNorm = normals != null && i < normals.Length
				? tf.TransformDirection(normals[i])
				: Vector3.up;
			WoodFloorUvMath.ProjectWorldUv(
				worldOffset.x,
				worldOffset.y,
				worldOffset.z,
				worldNorm.x,
				worldNorm.y,
				worldNorm.z,
				tileMeters,
				out float u,
				out float v
			);
			uvs[i] = new Vector2(u, v);
		}
		clone.uv = uvs;
	}

	private static void RefreshRocketRenderer(MeshFilter filter, Mesh aligned) {
		RocketRendererInstance rri = filter.GetComponent<RocketRendererInstance>();
		if (rri != null && rri.mesh != aligned) {
			rri.Refresh();
		}
	}
}
