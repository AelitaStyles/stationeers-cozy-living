// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.IO;
using System.Net;
using Assets.Scripts;
using Assets.Scripts.Networking;
using BepInEx.Configuration;
using Stationeers.MediaKit;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace CozyLiving;

/// <summary>
/// BepInEx configuration and server-synced upload/playback policy for the Jukebox Circuitboard.
/// </summary>
internal static class JukeboxConfig {
	private const string Section = "Jukebox";
	private const int BytesPerMb = 1024 * 1024;

	private static ConfigFile _configFile;
	private static ConfigEntry<MusicUploadMode> _uploadMode;
	private static ConfigEntry<int> _maxUploadMb;
	private static ConfigEntry<int> _maxCacheMb;
	private static ConfigEntry<int> _maxUploadsPerMinute;
	private static ConfigEntry<string> _customMusicFolder;
	private static string _whitelistPath = string.Empty;
	private static string _blacklistPath = string.Empty;

	private static MusicUploadMode? _serverMode;
	private static int? _serverMaxUploadBytes;

	/// <summary>XML-backed whitelist for <see cref="MusicUploadMode.Whitelist"/>.</summary>
	public static ClientAccessList Whitelist { get; } = new();

	/// <summary>XML-backed blacklist for <see cref="MusicUploadMode.Blacklist"/>.</summary>
	public static ClientAccessList Blacklist { get; } = new();

	/// <summary>Local configured upload/playback policy mode.</summary>
	public static MusicUploadMode LocalMode => ConfigHelper.Read(_uploadMode, MusicUploadMode.Blacklist);

	/// <summary>Effective mode in the current session (server-authoritative when connected as a remote client).</summary>
	public static MusicUploadMode EffectiveMode =>
		NetworkRoles.IsRemoteClient && _serverMode.HasValue ? _serverMode.Value : LocalMode;

	/// <summary><c>true</c> when Jukebox playback is enabled under the active policy.</summary>
	public static bool IsFeatureEnabled => EffectiveMode != MusicUploadMode.Disabled;

	/// <summary><c>true</c> when the local user may upload tracks from their own <c>CustomMusic</c> folder.</summary>
	public static bool CanLocalUserUpload =>
		EffectiveMode != MusicUploadMode.Disabled && EffectiveMode != MusicUploadMode.ServerOnly;

	/// <summary>Local configured max file size in bytes.</summary>
	public static int LocalMaxUploadBytes =>
		Math.Max(1, ConfigHelper.Read(_maxUploadMb, 8)) * BytesPerMb;

	/// <summary>Effective max file size in bytes (server-authoritative for remote clients).</summary>
	public static int EffectiveMaxUploadBytes =>
		NetworkRoles.IsRemoteClient && _serverMaxUploadBytes.HasValue ? _serverMaxUploadBytes.Value : LocalMaxUploadBytes;

	/// <summary>Maximum disk cache size in megabytes for downloaded tracks.</summary>
	public static int MaxCacheMb => Math.Max(32, ConfigHelper.Read(_maxCacheMb, 256));

	/// <summary>Maximum client uploads per minute enforced by the server.</summary>
	public static int MaxUploadsPerMinute => Math.Max(1, ConfigHelper.Read(_maxUploadsPerMinute, 4));

	/// <summary>Local <c>CustomMusic</c> folder path (created on demand).</summary>
	public static string GetCustomMusicDirectory() {
		string configured = _customMusicFolder?.Value;
		string path = !string.IsNullOrWhiteSpace(configured) ? configured : GetDefaultCustomMusicDirectory();
		Directory.CreateDirectory(path);
		return path;
	}

	/// <summary>Content-addressed disk cache directory for downloaded multiplayer tracks.</summary>
	public static string GetCacheDirectory() {
		string path = Path.Combine(
			Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
			"My Games",
			"Stationeers",
			"CustomMusicCache"
		);
		Directory.CreateDirectory(path);
		return path;
	}

	/// <summary>Binds Jukebox config entries and loads whitelist/blacklist XML files.</summary>
	public static void Bind(ConfigFile config) {
		if (config == null) {
			return;
		}

		_configFile = config;
		_uploadMode = config.Bind(
			Section,
			"CustomMusicMode",
			MusicUploadMode.Blacklist,
			"Jukebox policy: Disabled (off), ServerOnly (play server CustomMusic only, no uploads), Whitelist, or Blacklist."
		);
		_maxUploadMb = config.Bind(
			Section,
			"MaxUploadMb",
			8,
			new ConfigDescription(
				"Maximum size in MB for a single .ogg/.mp3 music track.",
				new AcceptableValueRange<int>(1, 32)
			)
		);
		_maxCacheMb = config.Bind(
			Section,
			"MaxMusicCacheMb",
			256,
			new ConfigDescription(
				"Maximum disk cache size in MB for downloaded multiplayer music tracks.",
				new AcceptableValueRange<int>(32, 4096)
			)
		);
		_maxUploadsPerMinute = config.Bind(
			Section,
			"MaxUploadsPerMinute",
			4,
			new ConfigDescription(
				"Maximum custom music uploads per player per minute (server only).",
				new AcceptableValueRange<int>(1, 30)
			)
		);
		_customMusicFolder = config.Bind(
			Section,
			"CustomMusicFolder",
			GetDefaultCustomMusicDirectory(),
			"Local folder scanned for custom .ogg and .mp3 music files."
		);

		ServerPolicyConfig.LoadAccessListPair(
			config,
			CozyLivingPlugin.PluginGuid,
			"music",
			Whitelist,
			Blacklist,
			out _whitelistPath,
			out _blacklistPath,
			static msg => CozyLivingPlugin.Log?.LogWarning(msg)
		);
	}

	/// <summary>Updates the local upload mode and saves the BepInEx config.</summary>
	public static void SetLocalMode(MusicUploadMode mode) {
		if (_uploadMode == null) {
			return;
		}
		_uploadMode.Value = mode;
		_configFile?.Save();
	}

	/// <summary>Saves the Jukebox whitelist to disk.</summary>
	public static bool SaveWhitelist() =>
		Whitelist.Save(_whitelistPath, static msg => CozyLivingPlugin.Log?.LogWarning(msg));

	/// <summary>Saves the Jukebox blacklist to disk.</summary>
	public static bool SaveBlacklist() =>
		Blacklist.Save(_blacklistPath, static msg => CozyLivingPlugin.Log?.LogWarning(msg));

	/// <summary>Reloads both Jukebox access lists from disk.</summary>
	public static bool ReloadAccessLists() {
		Action<string> warn = static msg => CozyLivingPlugin.Log?.LogWarning(msg);
		return Whitelist.Load(_whitelistPath, createIfMissing: false, warn)
			&& Blacklist.Load(_blacklistPath, createIfMissing: false, warn);
	}

	/// <summary>Applies the server's active policy on a remote client.</summary>
	public static void ApplyServerPolicy(MusicUploadMode mode, int maxUploadBytes) {
		_serverMode = mode;
		_serverMaxUploadBytes = Math.Max(MusicFormatValidator.MinAudioBytes, maxUploadBytes);
	}

	/// <summary>Clears remote server overrides on world teardown.</summary>
	public static void ClearSessionOverrides() {
		_serverMode = null;
		_serverMaxUploadBytes = null;
	}

	/// <summary>Evaluates whether a client connection is permitted to upload custom tracks on the server.</summary>
	public static bool IsConnectionAllowedToUpload(long connectionId) {
		MusicUploadMode mode = LocalMode;
		if (mode == MusicUploadMode.Disabled || mode == MusicUploadMode.ServerOnly) {
			return false;
		}
		if (connectionId <= 0) {
			return true;
		}

		Client client = Client.Find(connectionId);
		if (client == null) {
			return false;
		}
		if (client.IsHost) {
			return true;
		}

		ClientIpResolver.TryGetClientIp(client, out IPAddress ip, static msg => CozyLivingPlugin.Log?.LogDebug(msg));
		return mode switch {
			MusicUploadMode.Whitelist => Whitelist.Matches(client.ClientId, ip),
			MusicUploadMode.Blacklist => !Blacklist.Matches(client.ClientId, ip),
			_ => false
		};
	}

	/// <summary>Clears cached config entry references on plugin shutdown.</summary>
	public static void Reset() {
		ClearSessionOverrides();
		_configFile = null;
		_whitelistPath = string.Empty;
		_blacklistPath = string.Empty;
		_uploadMode = null;
		_maxUploadMb = null;
		_maxCacheMb = null;
		_maxUploadsPerMinute = null;
		_customMusicFolder = null;
	}

	private static string GetDefaultCustomMusicDirectory() =>
		Path.Combine(
			Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
			"My Games",
			"Stationeers",
			"CustomMusic"
		);
}

/// <summary>Builds the host/SP <c>cozy-jukebox</c> console command for <see cref="JukeboxConfig"/>.</summary>
internal static class JukeboxAccessCommandFactory {
	/// <summary>Creates the <c>cozy-jukebox</c> access-list console command.</summary>
	public static MediaAccessListCommand Create() => new(new MediaAccessCommandDescriptor {
		CommandKey = "cozy-jukebox",
		DisplayName = "Cozy Jukebox",
		ModeLabel = "CustomMusicMode",
		Summary = "Manage custom Jukebox music permissions.",
		ModeNames = new[] { "disabled", "serveronly", "whitelist", "blacklist" },
		GetModeName = () => JukeboxConfig.LocalMode.ToString(),
		TrySetMode = raw => {
			if (!Enum.TryParse(raw, ignoreCase: true, out MusicUploadMode parsed)) {
				return null;
			}
			JukeboxConfig.SetLocalMode(parsed);
			return parsed.ToString();
		},
		IsListActive = isWhitelist => isWhitelist
			? JukeboxConfig.LocalMode == MusicUploadMode.Whitelist
			: JukeboxConfig.LocalMode == MusicUploadMode.Blacklist,
		Whitelist = JukeboxConfig.Whitelist,
		Blacklist = JukeboxConfig.Blacklist,
		SaveWhitelist = JukeboxConfig.SaveWhitelist,
		SaveBlacklist = JukeboxConfig.SaveBlacklist,
		ReloadLists = JukeboxConfig.ReloadAccessLists,
		OnPolicyChanged = BroadcastPolicy,
		LogDebug = static msg => CozyLivingPlugin.Log?.LogDebug(msg)
	});

	private static void BroadcastPolicy() {
		if (!NetworkManager.IsServer) {
			return;
		}
		new MusicCatalogMessage(
			JukeboxConfig.LocalMode,
			JukeboxConfig.LocalMaxUploadBytes,
			MusicDiskStore.SnapshotServerCatalog()
		).BroadcastToClients();
	}
}
