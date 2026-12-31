// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Loads and caches embedded readable table meshes (<c>Assets/Build/Tables/&lt;PrefabName&gt;.glb.gz</c>)
/// for standalone Cozy Living wood tabletops when Sprayer MkII is not installed.
/// </summary>
internal static class TableWoodMeshLoader {
	private static readonly Dictionary<string, Dictionary<string, Mesh>> LoadedByPrefab = new(StringComparer.Ordinal);
	private static readonly HashSet<string> MissingPrefabs = new(StringComparer.Ordinal);

	/// <summary>Clears cached embedded table meshes and zone-split caches on <c>Prefab.Clear</c> or shutdown.</summary>
	internal static void Reset() {
		LoadedByPrefab.Clear();
		MissingPrefabs.Clear();
		FurnitureZoneMeshSplitter.Reset();
	}

	/// <summary>Resolves a readable mesh for <paramref name="nodeName"/> on <paramref name="prefabName"/>.</summary>
	internal static bool TryResolveReadableMesh(string prefabName, string nodeName, Mesh originalMesh, out Mesh readable) =>
		ReadableMeshResolver.TryResolveReadableMesh(
			originalMesh,
			() => TryGetEmbeddedTableMesh(prefabName, nodeName, out Mesh loaded) ? loaded : null,
			out readable
		);

	private static bool TryGetEmbeddedTableMesh(string prefabName, string nodeName, out Mesh mesh) {
		mesh = null;
		if (string.IsNullOrEmpty(prefabName) || MissingPrefabs.Contains(prefabName)) {
			return false;
		}

		if (!LoadedByPrefab.TryGetValue(prefabName, out Dictionary<string, Mesh> byNode)) {
			byNode = LoadBundleMeshes(prefabName);
			if (byNode.Count == 0) {
				MissingPrefabs.Add(prefabName);
				return false;
			}
			LoadedByPrefab[prefabName] = byNode;
		}

		if (!string.IsNullOrEmpty(nodeName) && byNode.TryGetValue(nodeName, out mesh) && mesh != null) {
			return true;
		}

		if (byNode.Count == 1) {
			using Dictionary<string, Mesh>.ValueCollection.Enumerator en = byNode.Values.GetEnumerator();
			if (en.MoveNext() && en.Current != null) {
				mesh = en.Current;
				return true;
			}
		}
		return false;
	}

	private static Dictionary<string, Mesh> LoadBundleMeshes(string prefabName) {
		var map = new Dictionary<string, Mesh>(StringComparer.Ordinal);
		GameObject root = CozyAssetCatalog.LoadModel("Furniture/" + prefabName);
		if (root == null) {
			return map;
		}
		foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true)) {
			if (mf != null && mf.sharedMesh != null && !map.ContainsKey(mf.gameObject.name)) {
				map[mf.gameObject.name] = mf.sharedMesh;
			}
		}
		return map;
	}
}
