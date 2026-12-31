// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Threading;
using Assets.Scripts.Objects.Motherboards;
using Stationeers.ModKit;

namespace CozyLiving;

/// <summary>
/// Thread-safe IC10 logic adapter and atomic command mailbox for <see cref="JukeboxCircuitboard"/>.
/// </summary>
internal sealed class JukeboxLogicMailbox {
	private int _pendingPlayPause = -1;
	private int _pendingTrackIndex = -1;
	private int _pendingVolume = -1;
	private int _pendingMode = -1;

	/// <summary>Returns <c>true</c> for supported IC10 logic types.</summary>
	public static bool IsSupported(LogicType logicType) =>
		logicType == LogicType.Activate
		|| logicType == LogicType.Setting
		|| logicType == LogicType.Mode
		|| logicType == LogicType.Volume;

	/// <summary>Reads current Jukebox state for IC10.</summary>
	public static double ReadValue(JukeboxState state, LogicType logicType) => logicType switch {
		LogicType.Activate => (state.IsPlaying && !state.IsPaused) ? 1.0 : 0.0,
		LogicType.Setting => state.CurrentIndex,
		LogicType.Mode => (int)state.RepeatMode + (state.Shuffle ? 4 : 0),
		LogicType.Volume => state.MasterVolume,
		_ => 0.0
	};

	/// <summary>Queues a thread-safe IC10 write to be applied on the main thread.</summary>
	public bool EnqueueWrite(LogicType logicType, double value) {
		int clamped = LogicValueHelper.ClampToInt(value);
		switch (logicType) {
			case LogicType.Activate:
				Volatile.Write(ref _pendingPlayPause, clamped > 0 ? 1 : 0);
				return true;
			case LogicType.Setting:
				Volatile.Write(ref _pendingTrackIndex, Math.Max(0, clamped));
				return true;
			case LogicType.Mode:
				Volatile.Write(ref _pendingMode, Math.Max(0, clamped));
				return true;
			case LogicType.Volume:
				Volatile.Write(ref _pendingVolume, Math.Max(0, Math.Min(100, clamped)));
				return true;
			default:
				return false;
		}
	}

	/// <summary>Applies any pending IC10 writes to <paramref name="state"/> on the main thread.</summary>
	public bool FlushToState(JukeboxState state, float nowUnscaled) {
		bool changed = ApplyPlayPause(state, nowUnscaled);
		changed |= ApplyTrackIndex(state, nowUnscaled);
		changed |= ApplyVolume(state);
		changed |= ApplyMode(state);
		return changed;
	}

	private bool ApplyPlayPause(JukeboxState state, float nowUnscaled) {
		int val = Interlocked.Exchange(ref _pendingPlayPause, -1);
		if (val < 0) return false;
		bool wantPlaying = val > 0;
		bool isCurrentlyPlaying = state.IsPlaying && !state.IsPaused;
		if (wantPlaying == isCurrentlyPlaying) return false;
		if (wantPlaying) state.Play(nowUnscaled);
		else state.Pause(nowUnscaled);
		return true;
	}

	private bool ApplyTrackIndex(JukeboxState state, float nowUnscaled) {
		int val = Interlocked.Exchange(ref _pendingTrackIndex, -1);
		if (val < 0 || val >= state.Playlist.Count) return false;
		if (state.CurrentIndex == val && state.IsPlaying && !state.IsPaused) return false;
		state.Play(nowUnscaled, val);
		return true;
	}

	private bool ApplyVolume(JukeboxState state) {
		int val = Interlocked.Exchange(ref _pendingVolume, -1);
		if (val < 0 || state.MasterVolume == val) return false;
		state.MasterVolume = val;
		return true;
	}

	private bool ApplyMode(JukeboxState state) {
		int val = Interlocked.Exchange(ref _pendingMode, -1);
		if (val < 0) return false;
		JukeboxRepeatMode nextRepeat = (JukeboxRepeatMode)(val % 3);
		bool nextShuffle = (val & 4) != 0;
		if (state.RepeatMode == nextRepeat && state.Shuffle == nextShuffle) return false;
		state.RepeatMode = nextRepeat;
		state.Shuffle = nextShuffle;
		return true;
	}
}
