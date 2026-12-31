// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects.Electrical;
using Stationeers.MediaKit;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using ConsoleDevice = Assets.Scripts.Objects.Electrical.Console;

namespace CozyLiving;

/// <summary>
/// Evaluates geostationary satellite dish lock, resolves linked <see cref="PassiveSpeaker"/>s,
/// acquires live HTTP audio streams, and drives <see cref="StreamSpeakerRig"/>.
/// </summary>
internal sealed class RadioPlaybackEngine {
	private readonly StreamSpeakerRig _speakerRig = new();
	private readonly SatelliteDishTracker _dish = new();
	private readonly List<PassiveSpeaker> _activeSpeakers = new();

	public int ActiveSpeakerCount => _activeSpeakers.Count;

	public float SignalStrength => _dish.SignalStrength;

	public string BestDishName => _dish.BestDishName;

	public static void BroadcastState(long boardRefId, string payload, long excludeClientId = -1) =>
		new RadioStateMessage(boardRefId, payload).SendToPeersExcept(excludeClientId);

	public string Tick(ConsoleDevice console, RadioState state) =>
		Tick(MediaHostContext.FromConsole(console), state);

	public string Tick(in MediaHostContext host, RadioState state) {
		bool powered = host.IsAliveAndPowered && RadioConfig.IsFeatureEnabled;
		CableNetwork net = host.DataNetwork;

		MediaCircuitboardBase.ResolveLinkedSpeakers(net, state.LinkedSpeakerIds, _activeSpeakers);
		_dish.Poll(net, powered);

		bool tunerActive = powered && state.IsTunedOn;
		bool hasLock = tunerActive && _dish.HasLock;
		RadioStreamManager.StreamSession session = AcquireStreamIfLocked(host, state, tunerActive, hasLock, out string statusNote);
		_speakerRig.SyncRadio(_activeSpeakers, session, tunerActive, hasLock, _dish.SignalStrength, state.MasterVolume / 100f);
		return statusNote;
	}

	public void ReleaseAll() => _speakerRig.ReleaseAll();

	private RadioStreamManager.StreamSession AcquireStreamIfLocked(in MediaHostContext host, RadioState state, bool tunerActive, bool hasLock, out string statusNote) {
		statusNote = null;
		if (!tunerActive || GameManager.IsBatchMode) {
			return null;
		}
		if (!hasLock) {
			statusNote = _dish.FormatNoLockStatus(includeAngleError: true);
			return null;
		}

		RadioStationInfo station = state.CurrentStation;
		if (SatelliteDishTracker.IsRemoteCustomBlocked(station.IsPreset, RadioConfig.AllowRemoteCustomUrls)) {
			statusNote = "Blocked by config";
			return null;
		}
		if (!host.IsAliveAndPowered || !SpeakerAcousticsHelper.IsListenerInRange(host.WorldPosition, _activeSpeakers)) {
			statusNote = "Standby";
			return null;
		}

		return RadioStreamManager.AcquireSession(station.Url, out statusNote);
	}
}
