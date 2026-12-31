// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Networking;
using BepInEx.Configuration;
using Stationeers.MediaKit;
using Stationeers.ModKit.Networking;

namespace CozyLiving;

/// <summary>
/// Holds the shared <see cref="ServerPolicyConfig"/> instances for streaming media circuitboards.
/// </summary>
internal static class MediaStreamPolicyRegistry {
	private static readonly ServerPolicyConfig RadioStore = new(new ServerPolicyDescriptor {
		PluginGuid = CozyLivingPlugin.PluginGuid,
		Section = "Radio",
		ModeKey = "RadioMode",
		ModeDescription = "Radio policy: Disabled (off), PresetsOnly (built-in stations only), Whitelist, or Blacklist for custom URLs.",
		AllowRemoteKey = "AllowRemoteCustomRadioUrls",
		AllowRemoteDescription = "Client privacy setting: allow connecting to custom (non-preset) radio stream URLs set by other players in multiplayer.",
		AllowedDomainsDescription = "Optional comma-separated domain allowlist for custom radio URLs (e.g. somafm.com,radio.co). Empty allows any public domain.",
		BlockedDomainsDescription = "Optional comma-separated domain denylist for custom radio URLs.",
		AccessListSuffix = "radio"
	});

	private static readonly ServerPolicyConfig TvStore = new(new ServerPolicyDescriptor {
		PluginGuid = CozyLivingPlugin.PluginGuid,
		Section = "Tv",
		ModeKey = "TvMode",
		ModeDescription = "TV policy: Disabled (off), PresetsOnly (built-in channels only), Whitelist, or Blacklist for custom URLs.",
		AllowRemoteKey = "AllowRemoteCustomTvUrls",
		AllowRemoteDescription = "Client privacy setting: allow connecting to custom (non-preset) TV stream URLs set by other players in multiplayer.",
		AllowedDomainsDescription = "Optional comma-separated domain allowlist for custom TV URLs (e.g. votvbroadcast.com). Empty allows any public domain.",
		BlockedDomainsDescription = "Optional comma-separated domain denylist for custom TV URLs.",
		AccessListSuffix = "tv"
	});

	/// <summary>Resolves the <see cref="ServerPolicyConfig"/> store backing <paramref name="policyType"/>.</summary>
	public static ServerPolicyConfig Get(Type policyType) {
		if (policyType == typeof(RadioConfig)) {
			return RadioStore;
		}
		if (policyType == typeof(TvConfig)) {
			return TvStore;
		}
		throw new InvalidOperationException($"Unknown media stream policy type: {policyType?.FullName}");
	}

	/// <summary>Creates the host/SP <c>cozy-radio</c> admin console command.</summary>
	public static MediaAccessListCommand CreateRadioAccessCommand() => new(
		MediaAccessCommandDescriptor.FromServerPolicy(
			commandKey: "cozy-radio",
			displayName: "Cozy Radio",
			modeLabel: "RadioMode",
			policy: RadioStore,
			onPolicyChanged: BroadcastRadioPolicy,
			logDebug: static msg => CozyLivingPlugin.Log?.LogDebug(msg)
		)
	);

	/// <summary>Creates the host/SP <c>cozy-tv</c> admin console command.</summary>
	public static MediaAccessListCommand CreateTvAccessCommand() => new(
		MediaAccessCommandDescriptor.FromServerPolicy(
			commandKey: "cozy-tv",
			displayName: "Cozy TV",
			modeLabel: "TvMode",
			policy: TvStore,
			onPolicyChanged: BroadcastTvPolicy,
			logDebug: static msg => CozyLivingPlugin.Log?.LogDebug(msg)
		)
	);

	private static void BroadcastRadioPolicy() {
		if (!NetworkManager.IsServer) {
			return;
		}
		new RadioPolicyMessage(
			RadioStore.LocalMode,
			RadioStore.EffectiveAllowedDomains,
			RadioStore.EffectiveBlockedDomains
		).BroadcastToClients();
	}

	private static void BroadcastTvPolicy() {
		if (!NetworkManager.IsServer) {
			return;
		}
		new TvPolicyMessage(
			TvStore.LocalMode,
			TvStore.EffectiveAllowedDomains,
			TvStore.EffectiveBlockedDomains
		).BroadcastToClients();
	}
}

/// <summary>
/// Shared static facade forwarding BepInEx configuration and server-synced stream policy calls
/// for a concrete media policy type (<see cref="RadioConfig"/> or <see cref="TvConfig"/>).
/// </summary>
internal abstract class MediaStreamPolicy<TSelf> where TSelf : MediaStreamPolicy<TSelf> {
	private static ServerPolicyConfig Store => MediaStreamPolicyRegistry.Get(typeof(TSelf));

	public static ClientAccessList Whitelist => Store.Whitelist;

	public static ClientAccessList Blacklist => Store.Blacklist;

	public static StreamPolicyMode LocalMode => Store.LocalMode;

	public static StreamPolicyMode EffectiveMode => Store.EffectiveMode;

	public static bool IsFeatureEnabled => Store.IsFeatureEnabled;

	public static bool CanLocalUserAddCustomUrls => Store.CanLocalUserAddCustomUrls;

	public static bool AllowRemoteCustomUrls => Store.AllowRemoteCustomUrls;

	public static string EffectiveAllowedDomains => Store.EffectiveAllowedDomains;

	public static string EffectiveBlockedDomains => Store.EffectiveBlockedDomains;

	public static void Bind(ConfigFile config) =>
		Store.Bind(config, static msg => CozyLivingPlugin.Log?.LogWarning(msg));

	public static void ApplyServerPolicy(StreamPolicyMode mode, string allowedDomains, string blockedDomains) =>
		Store.ApplyServerPolicy(mode, allowedDomains, blockedDomains);

	public static void ClearSessionOverrides() => Store.ClearSessionOverrides();

	public static bool IsConnectionAllowedCustomUrls(long connectionId) =>
		Store.IsConnectionAllowedCustomUrls(connectionId);

	public static void Reset() => Store.Reset();
}

/// <summary>
/// BepInEx configuration and server-synced policy facade for the Radio Circuitboard.
/// </summary>
internal abstract class RadioConfig : MediaStreamPolicy<RadioConfig> { }

/// <summary>
/// BepInEx configuration and server-synced policy facade for the TV Circuitboard.
/// </summary>
internal abstract class TvConfig : MediaStreamPolicy<TvConfig> { }
