// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Threading;
using Assets.Scripts.Objects.Motherboards;
using Stationeers.ModKit;

namespace CozyLiving;

/// <summary>
/// Thread-safe IC10 logic adapter and atomic command mailbox shared by satellite media
/// circuitboards (<see cref="RadioCircuitboard"/> and <see cref="TvCircuitboard"/>).
/// </summary>
internal sealed class SatelliteMediaLogicMailbox {
	private readonly int _minSetting;
	private int _pendingActive = -1;
	private int _pendingSetting = -1;
	private int _pendingVolume = -1;

	public SatelliteMediaLogicMailbox(int minSetting) {
		_minSetting = minSetting;
	}

	public static bool CanRead(LogicType logicType) =>
		logicType == LogicType.Activate
		|| logicType == LogicType.Setting
		|| logicType == LogicType.Volume
		|| logicType == LogicType.SignalStrength;

	public static bool CanWrite(LogicType logicType) =>
		logicType == LogicType.Activate
		|| logicType == LogicType.Setting
		|| logicType == LogicType.Volume;

	public static double ReadValue(
		LogicType logicType,
		bool isActive,
		int settingValue,
		int volume,
		float signalStrength01,
		int signalDecimals = 0
	) => logicType switch {
		LogicType.Activate => isActive ? 1.0 : 0.0,
		LogicType.Setting => settingValue,
		LogicType.Volume => volume,
		LogicType.SignalStrength => Math.Round(signalStrength01 * 100.0, signalDecimals),
		_ => 0.0
	};

	public bool EnqueueWrite(LogicType logicType, double value) {
		if (double.IsNaN(value) || double.IsInfinity(value)) {
			return false;
		}
		int clamped = LogicValueHelper.ClampToInt(value);
		switch (logicType) {
			case LogicType.Activate:
				Volatile.Write(ref _pendingActive, value >= 0.5 ? 1 : 0);
				return true;
			case LogicType.Setting:
				Volatile.Write(ref _pendingSetting, Math.Max(_minSetting, clamped));
				return true;
			case LogicType.Volume:
				Volatile.Write(ref _pendingVolume, Math.Max(0, Math.Min(100, clamped)));
				return true;
			default:
				return false;
		}
	}

	public bool TryTakePending(out int active, out int setting, out int volume) {
		active = Interlocked.Exchange(ref _pendingActive, -1);
		setting = Interlocked.Exchange(ref _pendingSetting, -1);
		volume = Interlocked.Exchange(ref _pendingVolume, -1);
		return active >= 0 || setting >= 0 || volume >= 0;
	}
}
