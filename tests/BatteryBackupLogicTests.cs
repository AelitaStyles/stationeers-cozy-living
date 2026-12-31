// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Xunit;

namespace CozyLiving.Tests;

/// <summary>
/// Unit tests for <see cref="BatteryBackupLogic"/> grid power detection and debounce state machine.
/// </summary>
public sealed class BatteryBackupLogicTests {
	/// <summary>Verifies grid power is healthy only with a connected network, positive potential, and no shortfall.</summary>
	[Fact]
	public void IsGridPowerHealthy_RequiresNetworkWithPotentialAndNoShortfall() {
		Assert.True(BatteryBackupLogic.IsGridPowerHealthy(true, 1000f, 0f));
		Assert.False(BatteryBackupLogic.IsGridPowerHealthy(false, 1000f, 0f));
		Assert.False(BatteryBackupLogic.IsGridPowerHealthy(true, 0f, 0f));
		Assert.False(BatteryBackupLogic.IsGridPowerHealthy(true, 1000f, 50f));
	}

	/// <summary>Verifies an off light turns on after the required consecutive blackout ticks.</summary>
	[Fact]
	public void EvaluateAutomaticState_TurnsOnAfterDebounceDuringBlackout() {
		byte ticks = 0;

		int? first = BatteryBackupLogic.EvaluateAutomaticState(
			isCurrentlyOn: false,
			hasGridPower: false,
			hasBatteryCharge: true,
			ref ticks
		);
		Assert.Null(first);
		Assert.Equal((byte)1, ticks);

		int? second = BatteryBackupLogic.EvaluateAutomaticState(
			isCurrentlyOn: false,
			hasGridPower: false,
			hasBatteryCharge: true,
			ref ticks
		);
		Assert.Equal(1, second);
		Assert.Equal((byte)0, ticks);
	}

	/// <summary>Verifies a single-tick blackout blip resets the debounce counter without toggling on.</summary>
	[Fact]
	public void EvaluateAutomaticState_IgnoresSingleTickPowerBlip() {
		byte ticks = 0;

		Assert.Null(BatteryBackupLogic.EvaluateAutomaticState(false, hasGridPower: false, hasBatteryCharge: true, ref ticks));
		Assert.Equal((byte)1, ticks);

		// Grid returns on next tick; debounce resets without turning on.
		Assert.Null(BatteryBackupLogic.EvaluateAutomaticState(false, hasGridPower: true, hasBatteryCharge: true, ref ticks));
		Assert.Equal((byte)0, ticks);
	}

	/// <summary>Verifies an active emergency light turns off after consecutive healthy grid ticks.</summary>
	[Fact]
	public void EvaluateAutomaticState_TurnsOffAfterDebounceWhenGridRestores() {
		byte ticks = 0;

		Assert.Null(BatteryBackupLogic.EvaluateAutomaticState(true, hasGridPower: true, hasBatteryCharge: true, ref ticks));
		Assert.Equal((byte)1, ticks);

		int? second = BatteryBackupLogic.EvaluateAutomaticState(true, hasGridPower: true, hasBatteryCharge: true, ref ticks);
		Assert.Equal(0, second);
		Assert.Equal((byte)0, ticks);
	}

	/// <summary>Verifies an empty battery prevents automatic turn-on during a blackout.</summary>
	[Fact]
	public void EvaluateAutomaticState_DoesNotTurnOnWithEmptyBattery() {
		byte ticks = 0;

		Assert.Null(BatteryBackupLogic.EvaluateAutomaticState(false, hasGridPower: false, hasBatteryCharge: false, ref ticks));
		Assert.Null(BatteryBackupLogic.EvaluateAutomaticState(false, hasGridPower: false, hasBatteryCharge: false, ref ticks));
		Assert.Equal((byte)0, ticks);
	}
}
