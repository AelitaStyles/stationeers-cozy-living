// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Reflection;
using Assets.Scripts.Objects.Structures;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Mesh-swapping, glass removal, and soft <c>DelightfulDiegetics</c> registration helpers for
/// Cozy Living's Windowless Composite Door.
/// </summary>
internal static class WindowlessDoorModelHelper {
	private const string DiegeticModelPath = "DoorsKit/StructureCompositeDoorWindowless_DelightfulDiegetics";
	private const string DiegeticDoorApiTypeName = "DelightfulDiegetics.Api.DiegeticDoorApi";

	private static readonly List<Mesh> TrackedMeshes = new();
	private static bool _diegeticRegistered;

	/// <summary>Removes the vanilla window glass pane and swaps both sliding panels to windowless meshes.</summary>
	public static void ApplyWindowlessPanels(Door target, GameObject customModel, string prefabName) {
		RemoveGlassPane(target);
		if (customModel == null || PrefabRegistryHelper.IsHeadless) {
			return;
		}

		SwapPanelMesh(target, customModel, prefabName, "InteriorDoor1");
		SwapPanelMesh(target, customModel, prefabName, "InteriorDoor2");
	}

	/// <summary>Softly registers the diegetic door override with Delightful Diegetics if installed.</summary>
	public static void TryRegisterDiegeticOverride(string prefabName, string frameNodeName) {
		if (_diegeticRegistered || !SoftModCompat.TryFindType(DiegeticDoorApiTypeName, out Type apiType)) {
			return;
		}

		MethodInfo registerMethod = apiType.GetMethod("RegisterDoorOverride", BindingFlags.Public | BindingFlags.Static);
		if (registerMethod == null) {
			return;
		}

		Func<GameObject> loader = static () => CozyAssetCatalog.LoadModel(DiegeticModelPath);
		registerMethod.Invoke(null, new object[] { prefabName, loader, frameNodeName, null, null, null });
		_diegeticRegistered = true;
		CozyLivingPlugin.Log?.LogInfo($"Registered diegetic door override for {prefabName} with Delightful Diegetics.");
	}

	/// <summary>Unregisters the soft Delightful Diegetics override on plugin shutdown.</summary>
	public static void TryUnregisterDiegeticOverride(string prefabName) {
		if (!_diegeticRegistered) {
			return;
		}
		_diegeticRegistered = false;

		if (!SoftModCompat.TryFindType(DiegeticDoorApiTypeName, out Type apiType)) {
			return;
		}

		MethodInfo unregisterMethod = apiType.GetMethod("UnregisterDoorOverride", BindingFlags.Public | BindingFlags.Static);
		unregisterMethod?.Invoke(null, new object[] { prefabName });
	}

	/// <summary>Releases tracked baked panel meshes on <c>Prefab.Clear</c>.</summary>
	public static void Reset() => PrefabCacheCleanup.DestroyAndClear(TrackedMeshes);

	private static void SwapPanelMesh(Door target, GameObject customModel, string prefabName, string panelName) {
		Transform targetPanel = target.transform.Find(panelName);
		Transform sourcePanel = PrefabRegistryHelper.FindChildByNames(customModel.transform, panelName);
		MeshFilter sourceMf = sourcePanel != null ? sourcePanel.GetComponent<MeshFilter>() : null;
		if (targetPanel == null || sourceMf == null || sourceMf.sharedMesh == null) {
			return;
		}

		Mesh baked = BakeY180Mesh(sourceMf.sharedMesh, $"{prefabName}_{panelName}");
		PrefabMeshOverrideHelper.SwapRendererMesh(target, targetPanel, baked);
	}

	private static void RemoveGlassPane(Door target) {
		Transform panel2 = target.transform.Find("InteriorDoor2");
		Transform glass = panel2 != null ? panel2.Find("Glass") : null;
		if (glass == null) {
			return;
		}

		MeshRenderer glassRenderer = glass.GetComponent<MeshRenderer>();
		if (glassRenderer != null && target.Renderers != null) {
			target.Renderers.RemoveAll(tr => tr == null || tr.GetRenderer() == glassRenderer);
		}
		Object.DestroyImmediate(glass.gameObject);
	}

	private static Mesh BakeY180Mesh(Mesh source, string meshName) {
		Mesh copy = Object.Instantiate(source);
		copy.name = meshName;
		copy.hideFlags = HideFlags.HideAndDontSave;

		Vector3[] verts = copy.vertices;
		for (int i = 0; i < verts.Length; i++) {
			verts[i] = new Vector3(-verts[i].x, verts[i].y, -verts[i].z);
		}
		copy.vertices = verts;

		Vector3[] normals = copy.normals;
		if (normals != null && normals.Length == verts.Length) {
			for (int i = 0; i < normals.Length; i++) {
				normals[i] = new Vector3(-normals[i].x, normals[i].y, -normals[i].z);
			}
			copy.normals = normals;
		}

		Vector4[] tangents = copy.tangents;
		if (tangents != null && tangents.Length == verts.Length) {
			for (int i = 0; i < tangents.Length; i++) {
				tangents[i] = new Vector4(-tangents[i].x, tangents[i].y, -tangents[i].z, tangents[i].w);
			}
			copy.tangents = tangents;
		}

		copy.RecalculateBounds();
		TrackedMeshes.Add(copy);
		return copy;
	}
}
