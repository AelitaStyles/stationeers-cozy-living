// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace CozyLiving;

/// <summary>
/// Synchronises a fitted or removed bulb temperature on a light fixture across multiplayer peers.
/// </summary>
public sealed class LightBulbSyncMessage : ThingByteSyncMessage {
	/// <summary>Bulb temperature (<see cref="BulbTemperature"/>) byte.</summary>
	public byte Temperature { get; set; }

	/// <inheritdoc />
	protected override byte RawValue {
		get => Temperature;
		set => Temperature = value;
	}

	/// <summary>Default constructor required by LaunchPadBooster deserialisation.</summary>
	public LightBulbSyncMessage() { }

	/// <summary>Creates a bulb temperature sync message for <paramref name="referenceId"/>.</summary>
	public LightBulbSyncMessage(long referenceId, byte temperature) {
		ReferenceId = referenceId;
		Temperature = temperature;
	}

	/// <inheritdoc />
	protected override byte ApplyAndSanitize(long referenceId, byte rawValue) {
		BulbTemperature sanitized = BulbTemperatureCatalog.Sanitize(rawValue);
		if (ThingLifetime.TryFindAlive(referenceId, out Thing thing)) {
			LightBulbStateRegistry.SetTemperature(thing, sanitized, broadcast: false);
		} else {
			LightBulbStateRegistry.SetStoredTemperature(referenceId, sanitized);
		}
		return (byte)sanitized;
	}

	/// <inheritdoc />
	protected override INetworkMessage CreateRelayMessage(long referenceId, byte sanitizedValue) =>
		new LightBulbSyncMessage(referenceId, sanitizedValue);
}

/// <summary>
/// Synchronises a <see cref="LightBulbPack"/>'s selected colour temperature across multiplayer peers.
/// </summary>
public sealed class BulbPackSelectMessage : ThingByteSyncMessage {
	/// <summary>Selected pack temperature (<see cref="BulbTemperature"/>) byte.</summary>
	public byte SelectedTemperature { get; set; }

	/// <inheritdoc />
	protected override byte RawValue {
		get => SelectedTemperature;
		set => SelectedTemperature = value;
	}

	/// <summary>Default constructor required by LaunchPadBooster deserialisation.</summary>
	public BulbPackSelectMessage() { }

	/// <summary>Creates a lamp pack selection sync message for <paramref name="referenceId"/>.</summary>
	public BulbPackSelectMessage(long referenceId, byte selectedTemperature) {
		ReferenceId = referenceId;
		SelectedTemperature = selectedTemperature;
	}

	/// <inheritdoc />
	protected override byte ApplyAndSanitize(long referenceId, byte rawValue) {
		BulbTemperature sanitized = BulbTemperatureCatalog.SanitizePackSelection(rawValue);
		if (ThingLifetime.TryFindAlive(referenceId, out LightBulbPack pack)) {
			pack.SetSelectedTemperature(sanitized, broadcast: false);
		} else {
			LightBulbStateRegistry.SetPendingPackSelection(referenceId, sanitized);
		}
		return (byte)sanitized;
	}

	/// <inheritdoc />
	protected override INetworkMessage CreateRelayMessage(long referenceId, byte sanitizedValue) =>
		new BulbPackSelectMessage(referenceId, sanitizedValue);
}

/// <summary>
/// Synchronises a <see cref="WallLightBattery"/>'s operating mode (Automatic vs Manual) across peers.
/// </summary>
public sealed class BatteryLightModeMessage : ThingByteSyncMessage {
	/// <summary>Battery light mode (<see cref="BatteryLightMode"/>) byte.</summary>
	public byte Mode { get; set; }

	/// <inheritdoc />
	protected override byte RawValue {
		get => Mode;
		set => Mode = value;
	}

	/// <summary>Default constructor required by LaunchPadBooster deserialisation.</summary>
	public BatteryLightModeMessage() { }

	/// <summary>Creates a battery light mode sync message for <paramref name="referenceId"/>.</summary>
	public BatteryLightModeMessage(long referenceId, byte mode) {
		ReferenceId = referenceId;
		Mode = mode;
	}

	/// <inheritdoc />
	protected override byte ApplyAndSanitize(long referenceId, byte rawValue) {
		BatteryLightMode sanitized = BatteryBackupLogic.Sanitize(rawValue);
		if (ThingLifetime.TryFindAlive(referenceId, out WallLightBattery batteryLight)) {
			LightBulbStateRegistry.SetBatteryMode(batteryLight, sanitized, broadcast: false);
		} else {
			LightBulbStateRegistry.SetStoredBatteryMode(referenceId, sanitized);
		}
		return (byte)sanitized;
	}

	/// <inheritdoc />
	protected override INetworkMessage CreateRelayMessage(long referenceId, byte sanitizedValue) =>
		new BatteryLightModeMessage(referenceId, sanitizedValue);
}
