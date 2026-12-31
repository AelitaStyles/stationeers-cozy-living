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
/// Coordinates geostationary satellite lock evaluation, range gating, native FFmpeg video decoding,
/// sample-locked multi-speaker audio routing, and multiplayer state broadcast for <see cref="TvCircuitboard"/>.
/// </summary>
internal sealed class TvPlaybackEngine {
	private readonly StreamSpeakerRig _speakerRig = new();
	private readonly TvVideoPlayerRig _videoRig = new();
	private readonly SatelliteDishTracker _dish = new();
	private readonly List<PassiveSpeaker> _activeSpeakers = new();

	public float SignalStrength => _dish.SignalStrength;

	public string BestDishName => _dish.BestDishName;

	public Texture VideoTexture => _videoRig.TargetTexture;

	public bool IsVideoPlaying => _videoRig.IsPlaying;

	public float VideoAspectRatio => _videoRig.VideoAspectRatio;

	public string Tick(ConsoleDevice console, TvState state, bool screenVisible = true) =>
		Tick(MediaHostContext.FromConsole(console), state, screenVisible);

	public string Tick(in MediaHostContext host, TvState state, bool screenVisible = true) {
		if (!CanRunTuner(host, state, out string blockedReason)) {
			_videoRig.Release();
			_speakerRig.ReleaseAll();
			return blockedReason;
		}

		_dish.Poll(host.DataNetwork, powered: true);
		bool hasLock = _dish.HasLock;
		MediaCircuitboardBase.ResolveLinkedSpeakers(host.DataNetwork, state.LinkedSpeakerIds, _activeSpeakers);

		if (GameManager.IsBatchMode || !SpeakerAcousticsHelper.IsListenerInRange(host.WorldPosition, _activeSpeakers)) {
			_videoRig.Release();
			_speakerRig.ReleaseAll();
			return "Standby";
		}

		TvChannelInfo channel = state.ResolveSelectedChannel();
		string streamStatus = UpdateVideoStream(channel, hasLock, screenVisible);

		bool videoPlaying = hasLock && _videoRig.IsPlaying;
		_speakerRig.SyncStream(
			_activeSpeakers,
			_videoRig.AudioBuffer,
			tunerActive: true,
			hasLock: videoPlaying,
			signalStrength01: videoPlaying ? 1f : _dish.SignalStrength,
			masterVolume01: state.Volume / 100f
		);

		return streamStatus;
	}

	public void ReleaseAll() {
		_videoRig.Release();
		_speakerRig.ReleaseAll();
	}

	public static void BroadcastState(long boardRefId, string payloadJson, long excludeClientId = -1) =>
		new TvStateMessage(boardRefId, payloadJson).SendToPeersExcept(excludeClientId);

	private bool CanRunTuner(in MediaHostContext host, TvState state, out string reason) {
		reason = null;
		if (!host.IsAliveAndPowered) {
			_dish.Reset();
			return false;
		}
		if (!TvConfig.IsFeatureEnabled) {
			reason = "Disabled";
			return false;
		}
		if (!state.IsPlaying) {
			_dish.Poll(host.DataNetwork, powered: true);
			return false;
		}
		return true;
	}

	private string UpdateVideoStream(TvChannelInfo channel, bool hasLock, bool screenVisible) {
		if (!hasLock) {
			_videoRig.Release();
			return _dish.FormatNoLockStatus(includeAngleError: false);
		}
		if (SatelliteDishTracker.IsRemoteCustomBlocked(channel.IsPreset, TvConfig.AllowRemoteCustomUrls)) {
			_videoRig.Release();
			return "Blocked by config";
		}

		_videoRig.EnsurePlaying(channel.Url, screenVisible);

		if (!string.IsNullOrEmpty(_videoRig.LastError)) {
			return "Stream error";
		}
		if (_videoRig.IsBuffering) {
			return "Tuning...";
		}
		return _videoRig.IsPlaying ? null : "Buffering...";
	}
}
