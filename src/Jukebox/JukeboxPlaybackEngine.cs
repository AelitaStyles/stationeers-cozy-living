// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects.Electrical;
using Stationeers.MediaKit;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using UnityEngine;
using ConsoleDevice = Assets.Scripts.Objects.Electrical.Console;

namespace CozyLiving;

/// <summary>
/// Resolves linked <see cref="PassiveSpeaker"/>s on the console's data network, manages
/// proximity-gated audio decoding/streaming, and drives <see cref="JukeboxSpeakerRig"/>.
/// </summary>
internal sealed class JukeboxPlaybackEngine {
	private readonly JukeboxSpeakerRig _speakerRig = new();
	private readonly List<PassiveSpeaker> _activeSpeakers = new();

	/// <summary>Number of currently alive, networked linked speakers.</summary>
	public int ActiveSpeakerCount => _activeSpeakers.Count;

	/// <summary>Ticks speaker resolution, clip loading/streaming, and synchronised playback.</summary>
	public AudioClip Tick(
		ConsoleDevice console,
		JukeboxState state,
		out string statusNote,
		out bool trackFinished
	) {
		bool powered = IsConsolePowered(console);
		MediaCircuitboardBase.ResolveLinkedSpeakers(console?.DataCable?.CableNetwork, state.LinkedSpeakerIds, _activeSpeakers);

		float elapsed = state.ComputeElapsedSeconds(Time.unscaledTime);
		AudioClip clip = ResolveCurrentClip(console, state, powered, out statusNote);
		bool active = powered && state.IsPlaying && !state.IsPaused && clip != null;
		trackFinished = active && elapsed >= clip.length;

		_speakerRig.SyncPlayback(_activeSpeakers, clip, active && !trackFinished, state.MasterVolume / 100f, elapsed);
		return clip;
	}

	/// <summary>Broadcasts <paramref name="payload"/> for <paramref name="boardRefId"/> to peers.</summary>
	public static void BroadcastState(long boardRefId, string payload, long excludeClientId = -1) =>
		new JukeboxStateMessage(boardRefId, payload).SendToPeersExcept(excludeClientId);

	/// <summary>Rescans local <c>CustomMusic</c> and pushes the server catalogue when hosting.</summary>
	public static void RescanAndPushCatalog() {
		MusicDiskStore.ScanLocalFolder();
		MusicTransferService.PushServerCatalog();
	}

	/// <summary>Releases all managed speaker audio voices.</summary>
	public void ReleaseAll() => _speakerRig.ReleaseAll();

	private static bool IsConsolePowered(ConsoleDevice console) =>
		console != null && console.Powered && console.OnOff && JukeboxConfig.IsFeatureEnabled;

	private AudioClip ResolveCurrentClip(ConsoleDevice console, JukeboxState state, bool powered, out string statusNote) {
		statusNote = null;
		if (!powered || !state.CurrentTrack.HasValue || GameManager.IsBatchMode) {
			return null;
		}

		string hash = state.CurrentTrack.Value.Hash;
		if (MusicAudioCache.TryGetClip(hash, out AudioClip clip)) {
			return clip;
		}

		statusNote = RequestOrDescribeMissingClip(console, hash);
		return null;
	}

	private string RequestOrDescribeMissingClip(ConsoleDevice console, string hash) {
		string decodeErr = MusicAudioCache.GetError(hash);
		if (!string.IsNullOrEmpty(decodeErr)) {
			return decodeErr;
		}
		if (MusicDiskStore.TryGetFilePath(hash, out _, out _)) {
			MusicAudioCache.RequestDecodeIfOnDisk(hash);
			return "Loading...";
		}
		if (console != null && SpeakerAcousticsHelper.IsListenerInRange(console.Position, _activeSpeakers)) {
			MusicTransferService.RequestTrackIfNeeded(hash);
			return MusicTransferService.IsTransferActive(hash) ? "Downloading..." : "Waiting for server...";
		}
		return null;
	}
}
