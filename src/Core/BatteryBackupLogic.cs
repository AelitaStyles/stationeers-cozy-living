// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

namespace CozyLiving;

/// <summary>
/// Operating mode for <see cref="Assets.Scripts.Objects.Structures.WallLightBattery"/>.
/// Exposed via <c>LogicType.Mode</c> (0 = Automatic Emergency Backup, 1 = Manual).
/// </summary>
public enum BatteryLightMode : byte {
	/// <summary>Automatically turns on during grid blackouts and off when grid power returns.</summary>
	Automatic = 0,

	/// <summary>Standard vanilla manual on/off behaviour.</summary>
	Manual = 1
}

/// <summary>
/// Pure C# grid-power detection and debounced state transitions for emergency battery lights.
/// Compiled directly into <c>tests/CozyLiving.Tests.csproj</c>.
/// </summary>
public static class BatteryBackupLogic {
	/// <summary>Consecutive power ticks required before toggling on/off to prevent transient flicker.</summary>
	public const byte DefaultDebounceTicks = 2;

	private const float PowerEpsilon = 0.01f;

	/// <summary>Clamps an arbitrary byte value to a valid <see cref="BatteryLightMode"/>.</summary>
	public static BatteryLightMode Sanitize(byte rawValue) {
		return rawValue == (byte)BatteryLightMode.Manual
			? BatteryLightMode.Manual
			: BatteryLightMode.Automatic;
	}

	/// <summary>Returns the human-readable mode label.</summary>
	public static string GetDisplayName(BatteryLightMode mode) {
		return mode == BatteryLightMode.Automatic ? "Emergency Backup" : "Manual";
	}

	/// <summary>
	/// Returns true when the connected cable network is supplying power without a shortfall/brownout.
	/// </summary>
	public static bool IsGridPowerHealthy(bool hasCableNetwork, float potentialLoad, float shortfallLoad) {
		return hasCableNetwork
			&& potentialLoad > PowerEpsilon
			&& shortfallLoad <= PowerEpsilon;
	}

	/// <summary>
	/// Evaluates whether an Automatic emergency light should toggle its <c>OnOff</c> state.
	/// Returns <c>1</c> to turn on, <c>0</c> to turn off, or <c>null</c> for no change.
	/// </summary>
	public static int? EvaluateAutomaticState(
		bool isCurrentlyOn,
		bool hasGridPower,
		bool hasBatteryCharge,
		ref byte transitionTicks,
		byte requiredTicks = DefaultDebounceTicks
	) {
		byte threshold = requiredTicks < 1 ? (byte)1 : requiredTicks;

		if (!hasGridPower) {
			if (!isCurrentlyOn && hasBatteryCharge) {
				transitionTicks++;
				if (transitionTicks >= threshold) {
					transitionTicks = 0;
					return 1;
				}
				return null;
			}

			transitionTicks = 0;
			return null;
		}

		if (isCurrentlyOn) {
			transitionTicks++;
			if (transitionTicks >= threshold) {
				transitionTicks = 0;
				return 0;
			}
			return null;
		}

		transitionTicks = 0;
		return null;
	}
}
