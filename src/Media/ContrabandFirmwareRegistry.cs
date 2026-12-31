// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using HarmonyLib;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using Stationeers.TradeKit;

namespace CozyLiving;

/// <summary>
/// Tracks per-printer contraband firmware unlock state across save/load and multiplayer via
/// <see cref="FabricatorFirmwareTracker{TFabricator}"/>, filters unauthorised media circuitboard
/// recipes on locked Electronics Printers, and drives the glitchy firmware-upload sequence.
/// </summary>
internal static class ContrabandFirmwareRegistry {
	/// <summary>Prefix stored in <c>ThingSaveData.States</c> for jailbroken Electronics Printers.</summary>
	public const string FirmwareStatePrefix = "CozyFirmware:";

	/// <summary>Duration of the glitchy firmware-upload sequence in seconds.</summary>
	public const float FlashDurationSeconds = 4.5f;

	private static readonly HashSet<string> ContrabandPrefabNames = new(StringComparer.Ordinal) {
		"CircuitboardJukebox",
		"CircuitboardRadio",
		"CircuitboardTv",
		DancefloorRegistrar.KitPrefabName,
		DiscoBallRegistrar.KitPrefabName
	};

	private static readonly FabricatorFirmwareTracker<ElectronicsPrinter> Tracker = new(FirmwareStatePrefix);

	/// <summary>Installs shared fabricator firmware-gating Harmony hooks for Electronics Printers.</summary>
	public static void RegisterPatches(Harmony harmony, ModLifecycle lifecycle) =>
		ContrabandFirmwarePatchSetup.Register(harmony, lifecycle, Tracker);

	/// <summary>Registers an additional Electronics Printer recipe prefab to be gated behind contraband firmware.</summary>
	public static void RegisterGatedRecipe(string prefabName) {
		if (!string.IsNullOrWhiteSpace(prefabName)) {
			ContrabandPrefabNames.Add(prefabName.Trim());
		}
	}

	/// <summary>Unregisters a previously added firmware-gated Electronics Printer recipe prefab.</summary>
	public static bool UnregisterGatedRecipe(string prefabName) =>
		!string.IsNullOrWhiteSpace(prefabName) && ContrabandPrefabNames.Remove(prefabName.Trim());

	/// <summary>Returns <c>true</c> if <paramref name="thing"/> is a contraband media circuitboard.</summary>
	public static bool IsContrabandRecipe(DynamicThing thing) =>
		thing != null && ContrabandPrefabNames.Contains(thing.PrefabName);

	/// <summary>Returns <c>true</c> if the given printer ReferenceId has contraband firmware installed.</summary>
	public static bool IsPrinterUnlocked(long referenceId) => Tracker.IsUnlocked(referenceId);

	/// <summary>Returns <c>true</c> if the given printer is currently mid-flash.</summary>
	public static bool IsPrinterFlashing(long referenceId) => Tracker.IsFlashing(referenceId);

	/// <summary>Clears all per-world unlock and flashing state on <c>WorldManager.ClearWorld</c>.</summary>
	public static void ClearSessionState() => Tracker.ClearSessionState();

	/// <summary>Disposes the assembly probe on plugin shutdown.</summary>
	public static void Shutdown() {
		ClearSessionState();
		DiegeticFirmwareUploadBridge.Shutdown();
	}

	/// <summary>Marks <paramref name="printer"/> as unlocked immediately (used on load/join/flash completion).</summary>
	public static void MarkUnlocked(ElectronicsPrinter printer) => Tracker.MarkUnlocked(printer);

	/// <summary>Records a pending unlock received from the multiplayer join prefix before the printer spawns.</summary>
	public static void SetPendingJoinUnlock(long referenceId) => Tracker.SetPendingUnlock(referenceId);

	/// <summary>Serialises all unlocked printer IDs into the LaunchPadBooster join prefix.</summary>
	public static void SerializeJoinSnapshot(RocketBinaryWriter writer) => Tracker.SerializeJoinSnapshot(writer);

	/// <summary>Deserialises unlocked printer IDs from the LaunchPadBooster join prefix.</summary>
	public static bool DeserializeJoinSnapshot(RocketBinaryReader reader) => Tracker.DeserializeJoinSnapshot(reader);

	/// <summary>Requests a firmware flash authoritatively on the host or via host message from a client.</summary>
	public static void RequestFirmwareFlash(ElectronicsPrinter printer) =>
		Tracker.RequestFlash(
			printer,
			static p => StartFirmwareFlash(p, broadcast: NetworkManager.IsServer),
			static p => new ContrabandPrinterFlashMessage(p.ReferenceId).SendToHost()
		);

	/// <summary>
	/// Starts the 4.5-second glitchy firmware-upload sequence on <paramref name="printer"/>,
	/// triggering the Delightful Diegetics screen overlay when installed and unlocking recipes on completion.
	/// </summary>
	public static void StartFirmwareFlash(ElectronicsPrinter printer, bool broadcast) {
		if (!printer.IsAlive()) {
			return;
		}
		long refId = printer.ReferenceId;
		Tracker.StartFlash(
			printer,
			FlashDurationSeconds,
			"UNLISTED FIRMWARE",
			verified: false,
			onBroadcast: broadcast ? () => new ContrabandPrinterFlashMessage(refId).SendToPeers() : null,
			onUnlocked: static p => CozyLivingPlugin.Log?.LogInfo($"Contraband firmware flashed onto Electronics Printer ({p.ReferenceId}).")
		);
	}
}

internal static class ContrabandFirmwarePatchSetup {
	internal static void Register(
		Harmony harmony,
		ModLifecycle lifecycle,
		FabricatorFirmwareTracker<ElectronicsPrinter> tracker
	) {
		FabricatorFirmwarePatchRegistrar.Register(new FabricatorFirmwarePatchBinding<ElectronicsPrinter> {
			Tracker = tracker,
			GetValidRecipes = static p => p._validDynamicThings,
			IsGatedRecipe = ContrabandFirmwareRegistry.IsContrabandRecipe,
			TryMatchDisk = TryMatchDisk,
			PowerPrompt = "Power on printer to flash firmware",
			OnRequestFlash = static (printer, _) => ContrabandFirmwareRegistry.RequestFirmwareFlash(printer)
		}, harmony, lifecycle);
	}

	private static bool TryMatchDisk(DynamicThing disk, out string actionMessage, out bool verified) {
		verified = false;
		if (disk != null && string.Equals(disk.PrefabName, ContrabandFirmwareDisk.PrefabName, StringComparison.Ordinal)) {
			actionMessage = "Flash Contraband Firmware";
			return true;
		}
		actionMessage = null;
		return false;
	}
}

/// <summary>
/// Multiplayer message notifying peers that a player initiated a contraband firmware flash
/// on a specific <see cref="ElectronicsPrinter"/>.
/// </summary>
public sealed class ContrabandPrinterFlashMessage : HeldDiskFabricatorFlashMessageBase<ElectronicsPrinter> {
	/// <inheritdoc />
	protected override float MaxRangeMeters => 8f;

	/// <inheritdoc />
	protected override bool RequirePowerOn => false;

	/// <summary>Parameterless constructor required by LaunchPadBooster.</summary>
	public ContrabandPrinterFlashMessage() { }

	/// <summary>Creates a flash sync message for <paramref name="printerRefId"/>.</summary>
	public ContrabandPrinterFlashMessage(long printerRefId) : base(printerRefId) { }

	/// <inheritdoc />
	protected override string GetRequiredDiskPrefab(bool verified) => ContrabandFirmwareDisk.PrefabName;

	/// <inheritdoc />
	protected override void OnPendingUnlock(long fabricatorId) =>
		ContrabandFirmwareRegistry.SetPendingJoinUnlock(fabricatorId);

	/// <inheritdoc />
	protected override void OnStartFlash(ElectronicsPrinter fabricator, bool verified, bool broadcast) =>
		ContrabandFirmwareRegistry.StartFirmwareFlash(fabricator, broadcast);
}
