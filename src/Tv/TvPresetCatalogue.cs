// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using Stationeers.MediaKit;
using Stationeers.ModKit;

namespace CozyLiving;

/// <summary>
/// Immutable descriptor for a built-in preset, local <c>.m3u</c> pack channel, or user-added custom TV channel.
/// </summary>
public readonly struct TvChannelInfo {
	/// <summary>Stable channel identifier (e.g. <c>space-live</c>, <c>pack:0</c>, or <c>custom:0</c>).</summary>
	public readonly string Id;

	/// <summary>Human-readable channel title shown on the TV overlay.</summary>
	public readonly string Name;

	/// <summary>Direct HTTP/HTTPS video stream URL (<c>.m3u8</c>, <c>.mp4</c>, or <c>.webm</c>).</summary>
	public readonly string Url;

	/// <summary><c>true</c> for built-in or local pack channels; <c>false</c> for remote-synced custom URLs.</summary>
	public readonly bool IsPreset;

	/// <summary>Creates a new TV channel descriptor.</summary>
	public TvChannelInfo(string id, string name, string url, bool isPreset) {
		Id = id ?? string.Empty;
		Name = name ?? string.Empty;
		Url = url ?? string.Empty;
		IsPreset = isPreset;
	}
}

/// <summary>
/// Built-in preset TV channels (live-verified official free-to-air / public-domain HTTPS HLS feeds)
/// plus an optional local <c>CustomTv/*.m3u</c> channel-pack loader for user-supplied playlists.
/// </summary>
public static class TvPresetCatalogue {
	/// <summary>Maximum number of channels loaded from local <c>CustomTv/*.m3u</c> playlist files.</summary>
	public const int MaxLocalPackChannels = 64;

	private static readonly object PackSync = new();
	private static readonly List<TvChannelInfo> CachedPackChannels = new();
	private static DateTime _lastDirWriteUtc = DateTime.MinValue;
	private static bool _packLoaded;

	/// <summary>All 8 built-in live-verified entertainment, space, cartoon, cooking, and documentary channels.</summary>
	public static readonly IReadOnlyList<TvChannelInfo> Presets = [
		new("space-live", "Space Live (Sen)", "https://linear-1224.frequency.stream/dist/lg-uk/1224/hls/master/playlist.m3u8", true),
		new("drwho-classic", "Doctor Who Classic", "https://bbc-classicdrwho-1-us.roku.wurl.tv/playlist.m3u8", true),
		new("bob-ross", "The Bob Ross Channel", "https://wurlcineverse.global.transmit.live/hls/678863ef58870f59fceabf94/v1/cinedigm_entertainment_corp_thebobrosschannel_1/vizio_us/latest/main/hls/playlist.m3u8", true),
		new("retrocrush", "RetroCrush", "https://linear-899.frequency.stream/dist/cineverse/899/hls/master/playlist.m3u8", true),
		new("metv-toons", "MeTV Toons", "https://sr-live-weigel1.akamaized.net/out/v1/0d1dbf29e64e47bc991796cc24fbeb97/index_2.m3u8", true),
		new("toon-time", "Toon Time", "https://playout.vidiyo.com/api/v1/streams/m9a4ueygv2dtetpxmjicauwey8mn3e0c/playlist/1080p.m3u8", true),
		new("cooking-panda", "Cooking Panda", "https://stream-us-east-1.getpublica.com/playlist.m3u8?network_id=46", true),
		new("doc-plus", "Documentary+", "https://ef79b15c8c7c46c7a9de9d33001dbd07.mediatailor.us-west-2.amazonaws.com/v1/master/ba62fe743df0fe93366eba3a257d792884136c7f/LINEAR-859-DOCUMENTARYPLUS-DOCUMENTARYPLUS/mt/documentaryplus/859/hls/master/playlist.m3u8", true)
	];

	/// <summary>Local <c>CustomTv</c> folder path alongside <c>CustomMusic</c> where users may drop <c>.m3u</c> channel packs.</summary>
	public static string GetCustomTvDirectory() =>
		Path.Combine(
			Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
			"My Games",
			"Stationeers",
			"CustomTv"
		);

	/// <summary>Returns cached channels parsed from any <c>*.m3u</c> files in <see cref="GetCustomTvDirectory"/>.</summary>
	public static IReadOnlyList<TvChannelInfo> GetLocalPackChannels() {
		lock (PackSync) {
			string dir = GetCustomTvDirectory();
			if (!Directory.Exists(dir)) {
				CachedPackChannels.Clear();
				_packLoaded = false;
				return CachedPackChannels;
			}

			DateTime writeUtc = Directory.GetLastWriteTimeUtc(dir);
			if (_packLoaded && writeUtc == _lastDirWriteUtc) {
				return CachedPackChannels;
			}

			ReloadPackChannelsLocked(dir, writeUtc);
			return CachedPackChannels;
		}
	}

	/// <summary>
	/// Parses standard <c>#EXTINF:-1,Channel Name</c> + URL entries from an M3U playlist body,
	/// validating each URL through <see cref="PublicUrlValidator"/> and capping at <see cref="MaxLocalPackChannels"/>.
	/// </summary>
	public static List<TvChannelInfo> ParseM3uChannels(string m3uText, string idPrefix = "pack") {
		List<TvChannelInfo> result = new();
		if (string.IsNullOrWhiteSpace(m3uText)) {
			return result;
		}

		string prefix = string.IsNullOrWhiteSpace(idPrefix) ? "pack" : idPrefix.Trim();
		string[] lines = m3uText.Replace("\r", string.Empty).Split('\n');
		string pendingTitle = null;

		for (int i = 0; i < lines.Length && result.Count < MaxLocalPackChannels; i++) {
			string line = lines[i].Trim();
			if (line.Length == 0) {
				continue;
			}
			if (line.StartsWith("#EXTINF", StringComparison.OrdinalIgnoreCase)) {
				pendingTitle = ExtractExtInfTitle(line);
				continue;
			}
			if (line.StartsWith("#", StringComparison.Ordinal)) {
				continue;
			}

			TryAppendM3uEntry(result, prefix, pendingTitle, line);
			pendingTitle = null;
		}

		return result;
	}

	private static void ReloadPackChannelsLocked(string dir, DateTime writeUtc) {
		CachedPackChannels.Clear();
		_lastDirWriteUtc = writeUtc;
		_packLoaded = true;

		try {
			string[] files = Directory.GetFiles(dir, "*.m3u", SearchOption.TopDirectoryOnly);
			Array.Sort(files, StringComparer.OrdinalIgnoreCase);

			for (int f = 0; f < files.Length && CachedPackChannels.Count < MaxLocalPackChannels; f++) {
				string text = File.ReadAllText(files[f]);
				List<TvChannelInfo> parsed = ParseM3uChannels(text, $"pack{f}");
				for (int c = 0; c < parsed.Count && CachedPackChannels.Count < MaxLocalPackChannels; c++) {
					CachedPackChannels.Add(parsed[c]);
				}
			}
		} catch (IOException) {
			CachedPackChannels.Clear();
		} catch (UnauthorizedAccessException) {
			CachedPackChannels.Clear();
		}
	}

	private static void TryAppendM3uEntry(List<TvChannelInfo> target, string prefix, string pendingTitle, string rawUrl) {
		if (!PublicUrlValidator.TryValidateUrl(rawUrl, string.Empty, string.Empty, out string cleanUrl, out _)) {
			return;
		}
		string name = !string.IsNullOrWhiteSpace(pendingTitle)
			? pendingTitle
			: $"Channel {target.Count + 1}";
		if (name.Length > 48) {
			name = name.Substring(0, 48).Trim();
		}
		target.Add(new TvChannelInfo($"{prefix}:{target.Count}", name, cleanUrl, isPreset: true));
	}

	private static string ExtractExtInfTitle(string extInfLine) {
		int comma = extInfLine.LastIndexOf(',');
		return comma >= 0 && comma + 1 < extInfLine.Length
			? extInfLine.Substring(comma + 1).Trim()
			: null;
	}
}
