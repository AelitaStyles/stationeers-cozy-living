// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Stationeers.ModKit;

namespace CozyLiving;

/// <summary>
/// Serialisable per-board state for <see cref="TvCircuitboard"/>: active channel,
/// playback flag, volume, linked <c>PassiveSpeaker</c> devices, and custom channel URLs.
/// </summary>
public sealed class TvState {
	/// <summary>Maximum number of custom TV channels stored per circuitboard.</summary>
	public const int MaxCustomChannels = 16;

	/// <summary>Maximum number of linked Passive Speakers per TV.</summary>
	public const int MaxLinkedSpeakers = 32;

	private const string PayloadHeader = "TV1";

	/// <summary>Whether the TV tuner is currently switched on.</summary>
	public bool IsPlaying { get; set; }

	/// <summary>Selected channel ID (preset ID or <c>custom:&lt;index&gt;</c>).</summary>
	public string SelectedChannelId { get; set; } = TvPresetCatalogue.Presets[0].Id;

	/// <summary>Master volume percentage (0..100).</summary>
	public int Volume { get; set; } = 80;

	/// <summary>Reference IDs of linked Passive Speakers on the console's data network.</summary>
	public List<long> LinkedSpeakerIds { get; set; } = new();

	/// <summary>User-added custom channels (Name + URL).</summary>
	public List<TvChannelInfo> CustomChannels { get; set; } = new();

	/// <summary>Toggles a <c>PassiveSpeaker</c> reference ID in <see cref="LinkedSpeakerIds"/>.</summary>
	public void ToggleSpeaker(long speakerRefId) {
		if (speakerRefId <= 0) {
			return;
		}
		int idx = LinkedSpeakerIds.IndexOf(speakerRefId);
		if (idx >= 0) {
			LinkedSpeakerIds.RemoveAt(idx);
		} else if (LinkedSpeakerIds.Count < MaxLinkedSpeakers) {
			LinkedSpeakerIds.Add(speakerRefId);
		}
	}

	/// <summary>Appends a custom channel if under <see cref="MaxCustomChannels"/>.</summary>
	public bool AddCustomChannel(string name, string url) {
		if (CustomChannels.Count >= MaxCustomChannels || string.IsNullOrWhiteSpace(url)) {
			return false;
		}
		int index = CustomChannels.Count;
		CustomChannels.Add(new TvChannelInfo($"custom:{index}", name, url, isPreset: false));
		return true;
	}

	/// <summary>Removes a custom channel by index and resets <see cref="SelectedChannelId"/> if it pointed at the removed entry.</summary>
	public bool RemoveCustomChannelAt(int index) {
		if (index < 0 || index >= CustomChannels.Count) {
			return false;
		}
		CustomChannels.RemoveAt(index);
		if (string.Equals(SelectedChannelId, $"custom:{index}", StringComparison.OrdinalIgnoreCase)) {
			SelectedChannelId = TvPresetCatalogue.Presets[0].Id;
		}
		return true;
	}

	/// <summary>Returns all available channels (built-in presets, local <c>CustomTv/*.m3u</c> packs, and custom channels).</summary>
	public List<TvChannelInfo> BuildAllChannels() {
		IReadOnlyList<TvChannelInfo> localPack = TvPresetCatalogue.GetLocalPackChannels();
		List<TvChannelInfo> list = new(TvPresetCatalogue.Presets.Count + localPack.Count + CustomChannels.Count);
		for (int i = 0; i < TvPresetCatalogue.Presets.Count; i++) {
			list.Add(TvPresetCatalogue.Presets[i]);
		}
		for (int i = 0; i < localPack.Count; i++) {
			list.Add(localPack[i]);
		}
		for (int i = 0; i < CustomChannels.Count; i++) {
			list.Add(new TvChannelInfo($"custom:{i}", CustomChannels[i].Name, CustomChannels[i].Url, isPreset: false));
		}
		return list;
	}

	/// <summary>Resolves the currently selected channel (falling back to the first preset).</summary>
	public TvChannelInfo ResolveSelectedChannel() {
		List<TvChannelInfo> all = BuildAllChannels();
		for (int i = 0; i < all.Count; i++) {
			if (string.Equals(all[i].Id, SelectedChannelId, StringComparison.OrdinalIgnoreCase)) {
				return all[i];
			}
		}
		return TvPresetCatalogue.Presets[0];
	}

	/// <summary>Returns the 1-based channel index of the selected channel for IC10 <c>Setting</c>.</summary>
	public int GetSelectedOneBasedIndex() {
		List<TvChannelInfo> all = BuildAllChannels();
		for (int i = 0; i < all.Count; i++) {
			if (string.Equals(all[i].Id, SelectedChannelId, StringComparison.OrdinalIgnoreCase)) {
				return i + 1;
			}
		}
		return 1;
	}

	/// <summary>Selects a channel by 1-based index (clamped to valid range).</summary>
	public void SelectByOneBasedIndex(int oneBasedIndex) {
		List<TvChannelInfo> all = BuildAllChannels();
		if (all.Count == 0) {
			return;
		}
		int idx = Math.Max(0, Math.Min(all.Count - 1, oneBasedIndex - 1));
		SelectedChannelId = all[idx].Id;
	}

	/// <summary>Steps to the previous or next channel with wraparound.</summary>
	public void StepChannel(int delta) {
		List<TvChannelInfo> all = BuildAllChannels();
		if (all.Count == 0) {
			return;
		}
		int current = GetSelectedOneBasedIndex() - 1;
		int next = ((current + delta) % all.Count + all.Count) % all.Count;
		SelectedChannelId = all[next].Id;
	}

	/// <summary>Serialises this state into a compact multi-line payload string.</summary>
	public string SerializeJson() {
		StringBuilder sb = new(256);
		sb.Append(PayloadHeader).Append('\n');
		sb.Append(IsPlaying ? 1 : 0).Append('|')
			.Append(Math.Max(0, Math.Min(100, Volume))).Append('|')
			.Append(string.Join(",", LinkedSpeakerIds)).Append('|')
			.Append((SelectedChannelId ?? TvPresetCatalogue.Presets[0].Id).Replace("|", string.Empty)).Append('\n');

		for (int i = 0; i < CustomChannels.Count && i < MaxCustomChannels; i++) {
			sb.Append(PayloadEncoding.Encode(CustomChannels[i].Name))
				.Append('|')
				.Append(PayloadEncoding.Encode(CustomChannels[i].Url))
				.Append('\n');
		}
		return sb.ToString();
	}

	/// <summary>Restores state from <paramref name="payload"/>, returning <c>false</c> when malformed.</summary>
	public bool DeserializeJson(string payload) {
		if (string.IsNullOrWhiteSpace(payload)) {
			return false;
		}
		string[] lines = payload.Replace("\r", string.Empty).Split('\n');
		if (lines.Length < 2 || !string.Equals(lines[0], PayloadHeader, StringComparison.Ordinal)) {
			return false;
		}
		ParseHeader(lines[1]);
		ParseCustomChannels(lines, 2);
		return true;
	}

	private void ParseHeader(string line) {
		string[] parts = line.Split('|');
		IsPlaying = ParseInt(parts, 0, 0) != 0;
		Volume = Math.Max(0, Math.Min(100, ParseInt(parts, 1, 80)));
		ParseLinkedSpeakers(parts.Length > 2 ? parts[2] : null);
		SelectedChannelId = parts.Length > 3 && !string.IsNullOrWhiteSpace(parts[3])
			? parts[3].Trim()
			: TvPresetCatalogue.Presets[0].Id;
	}

	private void ParseLinkedSpeakers(string raw) {
		LinkedSpeakerIds.Clear();
		if (string.IsNullOrWhiteSpace(raw)) {
			return;
		}
		string[] tokens = raw.Split(',');
		for (int i = 0; i < tokens.Length && LinkedSpeakerIds.Count < MaxLinkedSpeakers; i++) {
			if (long.TryParse(tokens[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long id)
				&& id > 0L
				&& !LinkedSpeakerIds.Contains(id)) {
				LinkedSpeakerIds.Add(id);
			}
		}
	}

	private void ParseCustomChannels(string[] lines, int startLine) {
		CustomChannels.Clear();
		for (int i = startLine; i < lines.Length && CustomChannels.Count < MaxCustomChannels; i++) {
			int sep = lines[i].IndexOf('|');
			if (sep <= 0) {
				continue;
			}
			string name = PayloadEncoding.Decode(lines[i].Substring(0, sep)).Trim();
			string url = PayloadEncoding.Decode(lines[i].Substring(sep + 1).Trim()).Trim();
			if (string.IsNullOrEmpty(url)) {
				continue;
			}
			string finalName = string.IsNullOrEmpty(name) ? $"Custom {CustomChannels.Count + 1}" : name;
			CustomChannels.Add(new TvChannelInfo($"custom:{CustomChannels.Count}", finalName, url, isPreset: false));
		}
	}

	private static int ParseInt(string[] parts, int index, int fallback) =>
		index < parts.Length && int.TryParse(parts[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
			? v
			: fallback;
}
