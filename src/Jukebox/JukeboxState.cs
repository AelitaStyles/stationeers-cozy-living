// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CozyLiving;

/// <summary>Repeat behaviour for a Jukebox playlist.</summary>
public enum JukeboxRepeatMode {
	/// <summary>Stop after the final track in the playlist.</summary>
	Off = 0,

	/// <summary>Wrap around to the start of the playlist after the final track.</summary>
	All = 1,

	/// <summary>Repeat the current track indefinitely.</summary>
	One = 2
}

/// <summary>Minimal track reference persisted inside a Jukebox playlist.</summary>
public readonly struct JukeboxTrackRef {
	/// <summary>64-character lowercase SHA-256 hex digest.</summary>
	public readonly string Hash;

	/// <summary>Sanitised track display name.</summary>
	public readonly string DisplayName;

	/// <summary>Creates a track reference.</summary>
	public JukeboxTrackRef(string hash, string displayName) {
		Hash = hash ?? string.Empty;
		DisplayName = MusicFormatValidator.SanitizeDisplayName(displayName);
	}
}

/// <summary>
/// Pure serialisable state and transport logic for a single Jukebox circuitboard.
/// </summary>
public sealed class JukeboxState {
	/// <summary>Maximum number of tracks allowed in a single Jukebox playlist.</summary>
	public const int MaxPlaylistTracks = 64;

	/// <summary>Maximum number of linked Passive Speakers per Jukebox.</summary>
	public const int MaxLinkedSpeakers = 32;

	private const string PayloadHeader = "JB1";

	/// <summary>Ordered playlist entries.</summary>
	public List<JukeboxTrackRef> Playlist { get; } = new();

	/// <summary>Linked <c>PassiveSpeaker</c> reference IDs on the same data network.</summary>
	public List<long> LinkedSpeakerIds { get; } = new();

	/// <summary>Index of the currently active track in <see cref="Playlist"/> (-1 if none).</summary>
	public int CurrentIndex { get; set; } = -1;

	/// <summary><c>true</c> while actively playing audio.</summary>
	public bool IsPlaying { get; set; }

	/// <summary><c>true</c> while paused mid-track.</summary>
	public bool IsPaused { get; set; }

	/// <summary>Active repeat mode.</summary>
	public JukeboxRepeatMode RepeatMode { get; set; } = JukeboxRepeatMode.All;

	/// <summary>Whether next-track selection picks a random track.</summary>
	public bool Shuffle { get; set; }

	/// <summary>Master volume percentage (0..100).</summary>
	public int MasterVolume { get; set; } = 75;

	/// <summary>Elapsed seconds into the current track at the last sync anchor.</summary>
	public float AnchorElapsedSeconds { get; set; }

	/// <summary>Unscaled local time when <see cref="AnchorElapsedSeconds"/> was recorded.</summary>
	public float AnchorLocalTime { get; set; }

	/// <summary>Returns the currently selected track reference, or <c>null</c> if the playlist is empty.</summary>
	public JukeboxTrackRef? CurrentTrack =>
		CurrentIndex >= 0 && CurrentIndex < Playlist.Count ? Playlist[CurrentIndex] : null;

	/// <summary>Computes the live elapsed playback position in seconds at <paramref name="nowUnscaled"/>.</summary>
	public float ComputeElapsedSeconds(float nowUnscaled) {
		if (!IsPlaying || IsPaused) {
			return Math.Max(0f, AnchorElapsedSeconds);
		}
		return Math.Max(0f, AnchorElapsedSeconds + Math.Max(0f, nowUnscaled - AnchorLocalTime));
	}

	/// <summary>Starts or resumes playback of <paramref name="index"/> (or current/first track if omitted).</summary>
	public bool Play(float nowUnscaled, int? index = null) {
		if (Playlist.Count == 0) {
			Stop();
			return false;
		}

		if (index.HasValue) {
			CurrentIndex = ClampTrackIndex(index.Value);
			AnchorElapsedSeconds = 0f;
			AnchorLocalTime = nowUnscaled;
			IsPlaying = true;
			IsPaused = false;
			return true;
		}

		if (CurrentIndex < 0 || CurrentIndex >= Playlist.Count) {
			CurrentIndex = 0;
			AnchorElapsedSeconds = 0f;
		}

		AnchorLocalTime = nowUnscaled;
		IsPlaying = true;
		IsPaused = false;
		return true;
	}

	/// <summary>Pauses playback while preserving the current elapsed timestamp.</summary>
	public void Pause(float nowUnscaled) {
		if (!IsPlaying || IsPaused) {
			return;
		}
		AnchorElapsedSeconds = ComputeElapsedSeconds(nowUnscaled);
		AnchorLocalTime = nowUnscaled;
		IsPaused = true;
	}

	/// <summary>Stops playback and resets elapsed time to zero.</summary>
	public void Stop() {
		IsPlaying = false;
		IsPaused = false;
		AnchorElapsedSeconds = 0f;
	}

	/// <summary>Advances to the next track respecting repeat and shuffle modes. Returns <c>true</c> if playback continues.</summary>
	public bool AdvanceNext(float nowUnscaled, Random rng, bool manualSkip = false) {
		if (Playlist.Count == 0) {
			Stop();
			return false;
		}
		if (ShouldRepeatCurrentTrack(manualSkip)) {
			return Play(nowUnscaled, CurrentIndex);
		}
		if (Shuffle && Playlist.Count > 1) {
			return Play(nowUnscaled, PickShuffledIndex(rng));
		}

		int candidate = CurrentIndex + 1;
		if (candidate >= Playlist.Count) {
			if (RepeatMode == JukeboxRepeatMode.Off && !manualSkip) {
				Stop();
				return false;
			}
			candidate = 0;
		}
		return Play(nowUnscaled, candidate);
	}

	private bool ShouldRepeatCurrentTrack(bool manualSkip) =>
		!manualSkip && RepeatMode == JukeboxRepeatMode.One && CurrentIndex >= 0 && CurrentIndex < Playlist.Count;

	/// <summary>Moves to the previous track (or restarts the current track if past 3 seconds).</summary>
	public bool AdvancePrevious(float nowUnscaled) {
		if (Playlist.Count == 0) {
			Stop();
			return false;
		}

		if (ComputeElapsedSeconds(nowUnscaled) > 3f && CurrentIndex >= 0 && CurrentIndex < Playlist.Count) {
			return Play(nowUnscaled, CurrentIndex);
		}

		int prev = CurrentIndex <= 0 ? Playlist.Count - 1 : CurrentIndex - 1;
		return Play(nowUnscaled, prev);
	}

	/// <summary>Appends a track to the playlist if under <see cref="MaxPlaylistTracks"/>.</summary>
	public bool AddTrack(string hash, string displayName) {
		if (Playlist.Count >= MaxPlaylistTracks || !MusicFormatValidator.IsValidSha256Hex(hash)) {
			return false;
		}
		Playlist.Add(new JukeboxTrackRef(hash, displayName));
		if (CurrentIndex < 0) {
			CurrentIndex = 0;
		}
		return true;
	}

	/// <summary>Removes the track at <paramref name="index"/> and keeps <see cref="CurrentIndex"/> valid.</summary>
	public bool RemoveTrackAt(int index) {
		if (index < 0 || index >= Playlist.Count) {
			return false;
		}
		bool removedCurrent = index == CurrentIndex;
		Playlist.RemoveAt(index);
		if (Playlist.Count == 0) {
			CurrentIndex = -1;
			Stop();
		} else if (removedCurrent) {
			if (CurrentIndex >= Playlist.Count) {
				CurrentIndex = Playlist.Count - 1;
			}
			Stop();
		} else if (CurrentIndex > index) {
			CurrentIndex--;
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

	/// <summary>Serialises the full state (including live elapsed time at <paramref name="nowUnscaled"/>) to a compact string.</summary>
	public string Serialize(float nowUnscaled) {
		StringBuilder sb = new(256);
		float elapsed = ComputeElapsedSeconds(nowUnscaled);
		sb.Append(PayloadHeader).Append('\n');
		sb.Append(CurrentIndex).Append('|')
			.Append(IsPlaying ? 1 : 0).Append('|')
			.Append(IsPaused ? 1 : 0).Append('|')
			.Append((int)RepeatMode).Append('|')
			.Append(Shuffle ? 1 : 0).Append('|')
			.Append(Math.Max(0, Math.Min(100, MasterVolume))).Append('|')
			.Append(elapsed.ToString("0.###", CultureInfo.InvariantCulture)).Append('\n');

		for (int i = 0; i < LinkedSpeakerIds.Count; i++) {
			if (i > 0) sb.Append(',');
			sb.Append(LinkedSpeakerIds[i]);
		}
		sb.Append('\n');

		for (int i = 0; i < Playlist.Count; i++) {
			sb.Append(Playlist[i].Hash).Append('|').Append(Playlist[i].DisplayName).Append('\n');
		}
		return sb.ToString();
	}

	/// <summary>Restores state from a payload produced by <see cref="Serialize"/>.</summary>
	public bool Deserialize(string payload, float nowUnscaled) {
		if (string.IsNullOrWhiteSpace(payload)) {
			return false;
		}

		string[] lines = payload.Replace("\r", string.Empty).Split('\n');
		if (lines.Length < 3 || !string.Equals(lines[0], PayloadHeader, StringComparison.Ordinal)) {
			return false;
		}

		ParseHeaderFields(lines[1], nowUnscaled);
		ParseSpeakers(lines[2]);
		ParsePlaylist(lines, 3);
		ClampCurrentIndexAfterLoad();
		return true;
	}

	private void ParseHeaderFields(string line, float nowUnscaled) {
		string[] parts = line.Split('|');
		CurrentIndex = ParseInt(parts, 0, -1);
		IsPlaying = ParseInt(parts, 1, 0) != 0;
		IsPaused = ParseInt(parts, 2, 0) != 0;
		int rep = ParseInt(parts, 3, (int)JukeboxRepeatMode.All);
		RepeatMode = rep >= 0 && rep <= (int)JukeboxRepeatMode.One ? (JukeboxRepeatMode)rep : JukeboxRepeatMode.All;
		Shuffle = ParseInt(parts, 4, 0) != 0;
		MasterVolume = Math.Max(0, Math.Min(100, ParseInt(parts, 5, 75)));
		AnchorElapsedSeconds = ParseFloat(parts, 6, 0f);
		AnchorLocalTime = nowUnscaled;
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

	private void ParsePlaylist(string[] lines, int startLine) {
		Playlist.Clear();
		for (int i = startLine; i < lines.Length && Playlist.Count < MaxPlaylistTracks; i++) {
			string line = lines[i];
			int sep = line.IndexOf('|');
			if (sep <= 0) {
				continue;
			}
			string hash = line.Substring(0, sep).Trim();
			string name = line.Substring(sep + 1);
			if (MusicFormatValidator.IsValidSha256Hex(hash)) {
				Playlist.Add(new JukeboxTrackRef(hash, name));
			}
		}
	}

	private void ClampCurrentIndexAfterLoad() {
		if (Playlist.Count == 0) {
			CurrentIndex = -1;
			Stop();
		} else if (CurrentIndex < 0 || CurrentIndex >= Playlist.Count) {
			CurrentIndex = 0;
		}
	}

	private int ClampTrackIndex(int index) =>
		Math.Max(0, Math.Min(Playlist.Count - 1, index));

	private int PickShuffledIndex(Random rng) {
		if (rng == null) {
			return (CurrentIndex + 1) % Playlist.Count;
		}
		int candidate = rng.Next(0, Playlist.Count);
		if (candidate == CurrentIndex) {
			candidate = (candidate + 1) % Playlist.Count;
		}
		return candidate;
	}

	private static int ParseInt(string[] parts, int index, int fallback) =>
		index < parts.Length && int.TryParse(parts[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
			? v
			: fallback;

	private static float ParseFloat(string[] parts, int index, float fallback) =>
		index < parts.Length && float.TryParse(parts[index], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && !float.IsNaN(v) && !float.IsInfinity(v)
			? Math.Max(0f, v)
			: fallback;
}
