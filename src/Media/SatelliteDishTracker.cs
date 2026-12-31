// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networking;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects.Electrical;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Polls geostationary satellite dish lock state for streaming media engines
/// (<see cref="RadioPlaybackEngine"/> and <see cref="TvPlaybackEngine"/>).
/// </summary>
internal sealed class SatelliteDishTracker {
	private const float DishPollIntervalSeconds = 0.25f;

	private float _nextDishPollTime;

	public float SignalStrength { get; private set; }

	public float BestAngleErrorDeg { get; private set; } = 180f;

	public string BestDishName { get; private set; }

	public bool HasLock => SignalStrength >= GeostationarySatellite.LockedSignalThreshold;

	public void Reset() {
		SignalStrength = 0f;
		BestAngleErrorDeg = 180f;
		BestDishName = null;
		_nextDishPollTime = 0f;
	}

	public void Poll(CableNetwork net, bool powered) {
		if (!powered) {
			Reset();
			return;
		}
		if (Time.unscaledTime < _nextDishPollTime) {
			return;
		}
		_nextDishPollTime = Time.unscaledTime + DishPollIntervalSeconds;
		SignalStrength = GeostationarySatellite.EvaluateNetworkSignal(net, out SatelliteDish bestDish, out float angleErr);
		BestAngleErrorDeg = angleErr;
		BestDishName = bestDish != null ? bestDish.DisplayName : null;
	}

	public string FormatNoLockStatus(bool includeAngleError) {
		if (BestDishName == null) {
			return "No dish on network";
		}
		return includeAngleError ? $"No lock ({BestAngleErrorDeg:0.#} deg off)" : "No lock";
	}

	public static bool IsRemoteCustomBlocked(bool isPreset, bool allowRemoteCustomUrls) =>
		!isPreset && NetworkManager.IsClient && !NetworkManager.IsServer && !allowRemoteCustomUrls;
}
