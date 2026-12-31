// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Pipes;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Mesh, material, build-state kit rebinding, and cable-port conversion helpers for
/// <see cref="DancefloorRegistrar"/>.
/// </summary>
internal static class DancefloorModelHelper {
	private const string TileModelPath = "DancefloorKit/Dancefloor";
	private const string ConnectorModelPath = "DancefloorKit/DancefloorConnector";

	/// <summary>Configures a cloned dancefloor tile prefab's metadata, connections, and mesh.</summary>
	public static void ConfigureTile(DancefloorTile clone) {
		clone.PrefabName = DancefloorRegistrar.TilePrefabName;
		clone.PrefabHash = Animator.StringToHash(DancefloorRegistrar.TilePrefabName);
		clone.CustomName = "Dancefloor";
		StripLandingPadConnections(clone);
		ApplyDancefloorMesh(clone, TileModelPath, "Landingpad_BlankPiece");
		clone.ConfigureFloorFootprint();
	}

	/// <summary>Configures a cloned dancefloor connector prefab's metadata, power draw, cable port, and mesh.</summary>
	public static void ConfigureConnector(DancefloorConnector clone) {
		clone.PrefabName = DancefloorRegistrar.ConnectorPrefabName;
		clone.PrefabHash = Animator.StringToHash(DancefloorRegistrar.ConnectorPrefabName);
		clone.CustomName = "Dancefloor (Power Connector)";
		clone.UsedPower = 25f;
		StripSwitch(clone);
		ConvertConnectionsToPowerOnly(clone);
		ApplyDancefloorMesh(clone, ConnectorModelPath, "Landingpad_ThreshholdPiece");
		clone.ConfigureFloorFootprint();
	}

	private static void StripSwitch(Device device) {
		if (device.Interactables != null) {
			for (int i = device.Interactables.Count - 1; i >= 0; i--) {
				if (device.Interactables[i]?.Action == InteractableType.OnOff) {
					device.Interactables.RemoveAt(i);
				}
			}
		}

		// Re-sync cached interactable flags (HasOnOffState = false, HasPowerState = true) so
		// Thing.OnOff never dereferences the removed InteractOnOff during cable registration.
		device.CacheStates(cacheInteractables: true);

		Transform switchTf = PrefabRegistryHelper.FindChildByNames(device.transform, "SwitchOnOff");
		if (switchTf != null) {
			Object.DestroyImmediate(switchTf.gameObject);
		}
		PrefabRegistryHelper.RebuildThingRenderers(device, device.GetComponentsInChildren<MeshRenderer>(includeInactive: true));
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(device);
	}

	/// <summary>Removes <see cref="NetworkType.LandingPad"/> connections from a dancefloor tile.</summary>
	public static void StripLandingPadConnections(SmallGrid grid) {
		if (grid.OpenEnds == null) {
			return;
		}
		for (int i = grid.OpenEnds.Count - 1; i >= 0; i--) {
			if (grid.OpenEnds[i] == null || grid.OpenEnds[i].ConnectionType == NetworkType.LandingPad) {
				grid.OpenEnds.RemoveAt(i);
			}
		}
	}

	/// <summary>
	/// Strips <see cref="NetworkType.LandingPad"/> connections and converts the edge connector port
	/// from Data to <see cref="NetworkType.Power"/> (displaying the power lightning-bolt symbol).
	/// </summary>
	public static void ConvertConnectionsToPowerOnly(Device device) {
		if (device.OpenEnds == null) {
			return;
		}
		for (int i = device.OpenEnds.Count - 1; i >= 0; i--) {
			Connection conn = device.OpenEnds[i];
			if (conn == null || conn.ConnectionType == NetworkType.LandingPad) {
				device.OpenEnds.RemoveAt(i);
				continue;
			}
			conn.ConnectionType = NetworkType.Power;
			conn.ConnectionRole = ConnectionRole.None;
		}
	}

	/// <summary>Swaps the completed mesh and square/frame materials from the embedded GLB model.</summary>
	public static void ApplyDancefloorMesh(Structure target, string modelPath, string rootMeshName) {
		if (GameManager.IsBatchMode) {
			return;
		}
		// CozyAssetCatalog.LoadModel returns a cached template owned by EmbeddedAssetPack; never destroy it.
		GameObject loaded = CozyAssetCatalog.LoadModel(modelPath);
		if (loaded == null) {
			CozyLivingPlugin.Log?.LogWarning($"Could not load embedded model '{modelPath}' for {target.PrefabName}.");
			return;
		}

		MeshFilter srcFilter = FindNamedMeshFilter(loaded, rootMeshName);
		MeshRenderer srcRenderer = srcFilter != null ? srcFilter.GetComponent<MeshRenderer>() : null;
		MeshFilter dstFilter = target.GetComponent<MeshFilter>();
		MeshRenderer dstRenderer = target.GetComponent<MeshRenderer>();

		if (srcFilter?.sharedMesh == null || srcRenderer == null || dstFilter == null || dstRenderer == null) {
			return;
		}

		Mesh meshCopy = Object.Instantiate(srcFilter.sharedMesh);
		meshCopy.name = target.PrefabName;
		DancefloorMaterials.RotateMesh180Y(meshCopy);
		meshCopy.Optimize();
		dstFilter.sharedMesh = meshCopy;

		Material[] finalMats = BuildMaterialArray(dstRenderer.sharedMaterials, srcRenderer.sharedMaterials);
		PrefabRegistryHelper.ApplySharedMaterials(target, dstRenderer, finalMats);
		PrefabRegistryHelper.ClearVanillaBuildStateVisuals(
			target,
			primaryVisualizer: dstRenderer,
			preserveLinkedObjects: true,
			visualizerOnAllStates: true,
			clearBlueprint: true
		);
		PrefabRegistryHelper.BindBuildStateRenderers(target, dstRenderer);
	}

	private static MeshFilter FindNamedMeshFilter(GameObject root, string targetName) {
		MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(includeInactive: true);
		for (int i = 0; i < filters.Length; i++) {
			if (string.Equals(filters[i].name, targetName, StringComparison.OrdinalIgnoreCase)) {
				return filters[i];
			}
		}
		return filters.Length > 0 ? filters[0] : null;
	}

	private static Material[] BuildMaterialArray(Material[] vanillaMats, Material[] glbMats) {
		Material frameMat = vanillaMats != null && vanillaMats.Length > 0 ? vanillaMats[0] : null;
		Material accentMat = vanillaMats != null && vanillaMats.Length > 1 ? vanillaMats[1] : frameMat;
		Material blackGlass = DancefloorMaterials.GetBlackGlass();
		Material[] result = new Material[glbMats.Length];

		for (int i = 0; i < glbMats.Length; i++) {
			result[i] = ResolveSlotMaterial(i, glbMats[i], frameMat, accentMat, blackGlass);
		}
		return result;
	}

	private static Material ResolveSlotMaterial(int index, Material src, Material frameMat, Material accentMat, Material blackGlass) {
		string name = src != null ? src.name : string.Empty;
		if (name.StartsWith("Square_", StringComparison.OrdinalIgnoreCase)) {
			return new Material(blackGlass) { name = name };
		}
		if (index == 0 && frameMat != null) {
			return frameMat;
		}
		if (index == 1 && accentMat != null) {
			return accentMat;
		}
		return src != null ? Object.Instantiate(src) : frameMat;
	}
}
