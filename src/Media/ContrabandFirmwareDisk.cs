// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Stationeers.PrefabKit;
using Stationeers.TradeKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Registers the <c>ItemContrabandFirmwareDisk</c> floppy prefab cloned from vanilla
/// <c>ItemDataDisk</c> with a standalone embedded red-label floppy mesh, sold by the
/// <c>Unregistered Vessel</c> smuggler and used to permanently jailbreak Electronics Printers.
/// </summary>
internal static class ContrabandFirmwareDisk {
	/// <summary>Prefab name of the reusable pirate firmware floppy disk.</summary>
	public const string PrefabName = "ItemContrabandFirmwareDisk";

	private const string SourceDiskPrefabName = "ItemDataDisk";
	private const string DisplayName = "Contraband Firmware Disk";
	private const string Description =
		"Reusable pirate firmware disk. Use on a powered Electronics Printer to unlock unlisted speakeasy media and lighting kits.\n"
		+ CozyStationpediaRegistrar.ContrabandGuideLink;

	private static bool _registered;

	/// <summary>Registers localisation and clones the contraband floppy prefab once prefabs load.</summary>
	public static void Register() {
		try {
			RegisterLocalizations();
			if (_registered) {
				return;
			}
			if (Prefab.Find<DataDisk>(PrefabName) != null) {
				_registered = true;
				return;
			}
			DataDisk source = Prefab.Find<DataDisk>(SourceDiskPrefabName);
			if (source == null) {
				CozyLivingPlugin.Log?.LogWarning($"Could not find {SourceDiskPrefabName}; skipping {PrefabName} registration.");
				return;
			}

			DataDisk clone = FirmwareDiskPrefabHelper.RegisterDisk(
				source,
				PrefabName,
				DisplayName,
				Description,
				ConfigureClonedDisk,
				craftable: true
			);
			if (clone == null) {
				CozyLivingPlugin.Log?.LogWarning($"Failed to clone {PrefabName} from {SourceDiskPrefabName}.");
				return;
			}

			_registered = true;
			CozyLivingPlugin.Log?.LogInfo($"Registered prefab: {PrefabName}.");
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogError($"Failed to register {PrefabName}: {ex}");
		}
	}

	/// <summary>Registers display name and Stationpedia description.</summary>
	public static void RegisterLocalizations() =>
		PrefabLocalization.RegisterThing(Animator.StringToHash(PrefabName), DisplayName, Description);

	/// <summary>Resets cached registration state on <c>Prefab.Clear</c>.</summary>
	public static void Reset() => _registered = false;

	private static void ConfigureClonedDisk(DataDisk disk) {
		disk.CustomName = DisplayName;
		if (GameManager.IsBatchMode) {
			return;
		}
		Mesh customMesh = CozyAssetCatalog.LoadMesh(PrefabName);
		if (customMesh == null) {
			return;
		}
		MeshFilter filter = disk.GetComponentInChildren<MeshFilter>(includeInactive: true);
		if (filter != null) {
			filter.sharedMesh = customMesh;
		}
	}
}
