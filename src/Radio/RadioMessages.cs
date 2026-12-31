// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.MediaKit;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace CozyLiving;

/// <summary>
/// Synchronises a Radio Circuitboard's tuned station, custom URLs, linked speakers, and volume.
/// </summary>
public sealed class RadioStateMessage : BoardPayloadMessageBase<RadioCircuitboard> {
	/// <inheritdoc />
	protected override int MaxPayloadLength => 32768;

	/// <inheritdoc />
	protected override bool IsFeatureEnabled => RadioConfig.IsFeatureEnabled;

	/// <summary>Default constructor required by LaunchPadBooster deserialisation.</summary>
	public RadioStateMessage() { }

	/// <summary>Creates a radio state sync message.</summary>
	public RadioStateMessage(long referenceId, string payload) : base(referenceId, payload) { }

	/// <inheritdoc />
	protected override void ApplyToBoard(RadioCircuitboard board, string payload, long clientId) =>
		board.ApplyNetworkPayload(payload, clientId);
}

/// <summary>
/// Syncs the server's active <see cref="StreamPolicyMode"/> and domain filters to joining clients.
/// </summary>
public sealed class RadioPolicyMessage : StreamPolicyMessageBase {
	/// <summary>Default constructor required by LaunchPadBooster deserialisation.</summary>
	public RadioPolicyMessage() { }

	/// <summary>Creates a server radio policy message.</summary>
	public RadioPolicyMessage(StreamPolicyMode mode, string allowedDomains, string blockedDomains)
		: base(mode, allowedDomains, blockedDomains) { }

	/// <inheritdoc />
	protected override void ApplyServerPolicy(StreamPolicyMode mode, string allowedDomains, string blockedDomains) =>
		RadioConfig.ApplyServerPolicy(mode, allowedDomains, blockedDomains);
}
