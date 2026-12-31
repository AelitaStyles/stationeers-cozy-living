// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Stationeers.MediaKit;
using Stationeers.ModKit;

namespace CozyLiving;

/// <summary>
/// Pure serialisable state for a single Radio Circuitboard: tuned station index, custom URLs,
/// linked Passive Speakers, power toggle, and master volume.
/// </summary>
public sealed class RadioState {
	/// <summary>Maximum number of custom radio station URLs saved per Radio Circuitboard.</summary>
	public const int MaxCustomStations = 16;

	/// <summary>Maximum number of linked Passive Speakers per Radio.</summary>
	public const int MaxLinkedSpeakers = 32;

	private const string PayloadHeader = "RD1";

	/// <summary>User-added custom stations appended after <see cref="RadioPresetCatalogue.Presets"/>.</summary>
	public List<RadioStationInfo> CustomStations { get; } = new();

	/// <summary>Linked <c>PassiveSpeaker</c> reference IDs on the same data network.</summary>
	public List<long> LinkedSpeakerIds { get; } = new();

	/// <summary>Index across the combined station list (presets first, then custom stations).</summary>
	public int StationIndex { get; set; }

	/// <summary><c>true</c> while the radio tuner is switched on.</summary>
	public bool IsTunedOn { get; set; }

	/// <summary>Master volume percentage (0..100).</summary>
	public int MasterVolume { get; set; } = 75;

	/// <summary>Total number of stations (built-in presets + custom stations).</summary>
	public int TotalStationCount => RadioPresetCatalogue.Presets.Length + CustomStations.Count;

	/// <summary>Returns the currently selected station descriptor.</summary>
	public RadioStationInfo GetStationAt(int index) {
		int presetCount = RadioPresetCatalogue.Presets.Length;
		if (index >= 0 && index < presetCount) {
			return RadioPresetCatalogue.Presets[index];
		}
		int customIdx = index - presetCount;
		if (customIdx >= 0 && customIdx < CustomStations.Count) {
			return CustomStations[customIdx];
		}
		return RadioPresetCatalogue.Presets[0];
	}

	/// <summary>Returns the currently tuned station.</summary>
	public RadioStationInfo CurrentStation => GetStationAt(StationIndex);

	/// <summary>Steps to the next or previous station, wrapping around the combined list.</summary>
	public void StepStation(int delta) {
		int total = TotalStationCount;
		if (total <= 0) {
			StationIndex = 0;
			return;
		}
		int next = (StationIndex + delta) % total;
		StationIndex = next < 0 ? next + total : next;
	}

	/// <summary>Adds a custom station URL if under <see cref="MaxCustomStations"/>.</summary>
	public bool AddCustomStation(string name, string url) {
		if (CustomStations.Count >= MaxCustomStations || string.IsNullOrWhiteSpace(url)) {
			return false;
		}
		CustomStations.Add(new RadioStationInfo(name, "WEB", url, isPreset: false));
		return true;
	}

	/// <summary>Removes a custom station by its zero-based index inside <see cref="CustomStations"/>.</summary>
	public bool RemoveCustomStationAt(int customIndex) {
		if (customIndex < 0 || customIndex >= CustomStations.Count) {
			return false;
		}
		CustomStations.RemoveAt(customIndex);
		if (StationIndex >= TotalStationCount) {
			StationIndex = Math.Max(0, TotalStationCount - 1);
		}
		return true;
	}

	/// <summary>Toggles a <c>PassiveSpeaker</c> reference ID in <see cref="LinkedSpeakerIds"/>.</summary>
	public bool ToggleSpeaker(long referenceId) {
		if (referenceId <= 0) {
			return false;
		}
		int idx = LinkedSpeakerIds.IndexOf(referenceId);
		if (idx >= 0) {
			LinkedSpeakerIds.RemoveAt(idx);
			return false;
		}
		if (LinkedSpeakerIds.Count < MaxLinkedSpeakers) {
			LinkedSpeakerIds.Add(referenceId);
			return true;
		}
		return false;
	}

	/// <summary>Serialises the radio state into a compact multi-line payload string.</summary>
	public string Serialize() {
		StringBuilder sb = new(256);
		sb.Append(PayloadHeader).Append('\n');
		sb.Append(StationIndex).Append('|')
			.Append(IsTunedOn ? 1 : 0).Append('|')
			.Append(Math.Max(0, Math.Min(100, MasterVolume))).Append('\n');

		for (int i = 0; i < LinkedSpeakerIds.Count; i++) {
			if (i > 0) sb.Append(',');
			sb.Append(LinkedSpeakerIds[i]);
		}
		sb.Append('\n');

		for (int i = 0; i < CustomStations.Count; i++) {
			sb.Append(PayloadEncoding.Encode(CustomStations[i].Name))
				.Append('|')
				.Append(PayloadEncoding.Encode(CustomStations[i].Url))
				.Append('\n');
		}
		return sb.ToString();
	}

	/// <summary>Restores state from a payload produced by <see cref="Serialize"/>.</summary>
	public bool Deserialize(string payload, bool allowCustomStations = true, string allowedDomains = "", string blockedDomains = "") {
		if (string.IsNullOrWhiteSpace(payload)) {
			return false;
		}

		string[] lines = payload.Replace("\r", string.Empty).Split('\n');
		if (lines.Length < 3 || !string.Equals(lines[0], PayloadHeader, StringComparison.Ordinal)) {
			return false;
		}

		ParseHeader(lines[1]);
		ParseSpeakers(lines[2]);
		ParseCustomStations(lines, 3, allowCustomStations, allowedDomains, blockedDomains);

		if (StationIndex < 0 || StationIndex >= TotalStationCount) {
			StationIndex = 0;
		}
		return true;
	}

	private void ParseHeader(string line) {
		string[] parts = line.Split('|');
		StationIndex = ParseInt(parts, 0, 0);
		IsTunedOn = ParseInt(parts, 1, 0) != 0;
		MasterVolume = Math.Max(0, Math.Min(100, ParseInt(parts, 2, 75)));
	}

	private void ParseSpeakers(string line) {
		LinkedSpeakerIds.Clear();
		if (string.IsNullOrWhiteSpace(line)) {
			return;
		}
		string[] tokens = line.Split(',');
		for (int i = 0; i < tokens.Length && LinkedSpeakerIds.Count < MaxLinkedSpeakers; i++) {
			if (long.TryParse(tokens[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out long id)
				&& id > 0
				&& !LinkedSpeakerIds.Contains(id)) {
				LinkedSpeakerIds.Add(id);
			}
		}
	}

	private void ParseCustomStations(string[] lines, int startLine, bool allowCustom, string allowedDomains, string blockedDomains) {
		CustomStations.Clear();
		if (!allowCustom) {
			return;
		}
		for (int i = startLine; i < lines.Length && CustomStations.Count < MaxCustomStations; i++) {
			int sep = lines[i].IndexOf('|');
			if (sep <= 0) {
				continue;
			}
			string name = PayloadEncoding.Decode(lines[i].Substring(0, sep));
			string url = PayloadEncoding.Decode(lines[i].Substring(sep + 1).Trim()).Trim();
			if (PublicUrlValidator.TryValidateUrl(url, allowedDomains, blockedDomains, out string normalized, out _)) {
				CustomStations.Add(new RadioStationInfo(name, "WEB", normalized, isPreset: false));
			}
		}
	}

	private static int ParseInt(string[] parts, int index, int fallback) =>
		index < parts.Length && int.TryParse(parts[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
			? v
			: fallback;
}
