// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.MediaKit;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace CozyLiving;

/// <summary>
/// Synchronises a <see cref="TvCircuitboard"/>'s serialised state across multiplayer peers.
/// </summary>
public sealed class TvStateMessage : BoardPayloadMessageBase<TvCircuitboard> {
	/// <inheritdoc />
	protected override int MaxPayloadLength => 32768;

	/// <inheritdoc />
	protected override bool IsFeatureEnabled => TvConfig.IsFeatureEnabled;

	/// <summary>Default constructor required by LaunchPadBooster deserialisation.</summary>
	public TvStateMessage() { }

	/// <summary>Creates a TV state sync message.</summary>
	public TvStateMessage(long boardReferenceId, string payload) : base(boardReferenceId, payload) { }

	/// <inheritdoc />
	protected override void ApplyToBoard(TvCircuitboard board, string payload, long clientId) =>
		board.ApplyRemoteState(payload, clientId);
}

/// <summary>
/// Synchronises the host's TV policy and domain filters to joining clients.
/// </summary>
public sealed class TvPolicyMessage : StreamPolicyMessageBase {
	/// <summary>Default constructor required by LaunchPadBooster deserialisation.</summary>
	public TvPolicyMessage() { }

	/// <summary>Creates a TV policy message.</summary>
	public TvPolicyMessage(StreamPolicyMode mode, string allowedDomains, string blockedDomains)
		: base(mode, allowedDomains, blockedDomains) { }

	/// <inheritdoc />
	protected override void ApplyServerPolicy(StreamPolicyMode mode, string allowedDomains, string blockedDomains) =>
		TvConfig.ApplyServerPolicy(mode, allowedDomains, blockedDomains);
}
