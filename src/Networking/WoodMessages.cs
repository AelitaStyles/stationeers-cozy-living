// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Objects;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace CozyLiving;

/// <summary>
/// Synchronises a <see cref="WoodPanelItem"/>'s selected wood finish across multiplayer peers.
/// </summary>
public sealed class WoodPanelSelectMessage : ThingByteSyncMessage {
	/// <summary>Selected <see cref="WoodFinish"/> byte.</summary>
	public byte SelectedFinish { get; set; }

	/// <inheritdoc />
	protected override byte RawValue {
		get => SelectedFinish;
		set => SelectedFinish = value;
	}

	/// <summary>Default constructor required by LaunchPadBooster deserialisation.</summary>
	public WoodPanelSelectMessage() { }

	/// <summary>Creates a wood panel finish sync message for <paramref name="referenceId"/>.</summary>
	public WoodPanelSelectMessage(long referenceId, byte selectedFinish) {
		ReferenceId = referenceId;
		SelectedFinish = selectedFinish;
	}

	/// <inheritdoc />
	protected override byte ApplyAndSanitize(long referenceId, byte rawValue) {
		WoodFinish sanitized = WoodFinishCatalog.Sanitize(rawValue);
		if (ThingLifetime.TryFindAlive(referenceId, out WoodPanelItem panels)) {
			panels.SetSelectedFinish(sanitized, broadcast: false);
		} else {
			WoodFinishStateRegistry.SetPendingPanelSelection(referenceId, sanitized);
		}
		return (byte)sanitized;
	}

	/// <inheritdoc />
	protected override INetworkMessage CreateRelayMessage(long referenceId, byte sanitizedValue) =>
		new WoodPanelSelectMessage(referenceId, sanitizedValue);
}

/// <summary>
/// Synchronises a wood structure's applied <see cref="WoodFinish"/> across multiplayer peers.
/// </summary>
public sealed class WoodFinishSyncMessage : ThingByteSyncMessage {
	/// <summary>Applied <see cref="WoodFinish"/> byte.</summary>
	public byte Finish { get; set; }

	/// <inheritdoc />
	protected override byte RawValue {
		get => Finish;
		set => Finish = value;
	}

	/// <summary>Default constructor required by LaunchPadBooster deserialisation.</summary>
	public WoodFinishSyncMessage() { }

	/// <summary>Creates a wood finish sync message for <paramref name="referenceId"/>.</summary>
	public WoodFinishSyncMessage(long referenceId, byte finish) {
		ReferenceId = referenceId;
		Finish = finish;
	}

	/// <inheritdoc />
	protected override byte ApplyAndSanitize(long referenceId, byte rawValue) {
		WoodFinish sanitized = WoodFinishCatalog.Sanitize(rawValue);
		WoodFinishStateRegistry.ApplyNetworkFinish(referenceId, sanitized);
		return (byte)sanitized;
	}

	/// <inheritdoc />
	protected override INetworkMessage CreateRelayMessage(long referenceId, byte sanitizedValue) =>
		new WoodFinishSyncMessage(referenceId, sanitizedValue);
}

/// <summary>
/// Synchronises a vanilla <c>Table</c>'s optional Cozy Living wood tabletop finish across multiplayer peers.
/// </summary>
public sealed class TableWoodSyncMessage : ThingByteSyncMessage {
	/// <summary>Raw tabletop finish byte (<see cref="TableWoodStateRegistry.NoWood"/> for unpainted vanilla).</summary>
	public byte RawFinish { get; set; } = TableWoodStateRegistry.NoWood;

	/// <inheritdoc />
	protected override byte RawValue {
		get => RawFinish;
		set => RawFinish = value;
	}

	/// <summary>Default constructor required by LaunchPadBooster deserialisation.</summary>
	public TableWoodSyncMessage() { }

	/// <summary>Creates a tabletop wood finish sync message for <paramref name="referenceId"/>.</summary>
	public TableWoodSyncMessage(long referenceId, byte rawFinish) {
		ReferenceId = referenceId;
		RawFinish = rawFinish;
	}

	/// <inheritdoc />
	protected override byte ApplyAndSanitize(long referenceId, byte rawValue) {
		byte sanitized = TableWoodStateRegistry.SanitizeRaw(rawValue);
		TableWoodStateRegistry.ApplyNetworkRaw(referenceId, sanitized);
		return sanitized;
	}

	/// <inheritdoc />
	protected override INetworkMessage CreateRelayMessage(long referenceId, byte sanitizedValue) =>
		new TableWoodSyncMessage(referenceId, sanitizedValue);
}
