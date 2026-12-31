// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Entities;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using Assets.Scripts.Util;
using Stationeers.ModKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Executes lamp fitting, screwdriver removal, lamp refunding, and battery backup mode toggling
/// for supported light fixtures.
/// </summary>
internal static class LightInteractionActions {
	private static readonly int FitCompleteSoundHash = Animator.StringToHash("ScrewdriverFinished");

	/// <summary>Dispatches lamp fitting, screwdriver removal, and battery backup mode toggling for a light interaction.</summary>
	public static bool TryHandleLightAttack(
		Thing target,
		in Attack attack,
		bool doAction,
		out Thing.DelayedActionInstance result
	) {
		result = null;
		DynamicThing sourceItem = attack.SourceItem;
		if (sourceItem == null) {
			return false;
		}

		LightFixtureKind fixtureKind = LightBulbStateRegistry.ClassifyLightThing(target);
		if (fixtureKind == LightFixtureKind.None) {
			return false;
		}

		if (sourceItem is LightBulbPack pack) {
			result = HandlePackFit(target, fixtureKind, pack, doAction);
			return true;
		}

		if (sourceItem is Screwdriver) {
			return TryHandleScrewdriverAttack(target, fixtureKind, attack, doAction, out result);
		}

		return false;
	}

	/// <summary>Spawns a single-charge lamp pack in the world set to <paramref name="selectedTemp"/>.</summary>
	public static void SpawnRefundPack(Vector3 position, LightFixtureKind kind, BulbTemperature selectedTemp) {
		string prefabName = LightFixtureClassifier.GetPackPrefabName(kind);
		if (string.IsNullOrEmpty(prefabName)) {
			return;
		}

		LightBulbPack prefab = Prefab.Find<LightBulbPack>(prefabName);
		if (prefab == null) {
			return;
		}

		LightBulbPack spawned = Thing.Create<LightBulbPack>(prefab, position, Quaternion.identity);
		if (spawned != null) {
			spawned.SetQuantity(1f);
			spawned.SetSelectedTemperature(selectedTemp, broadcast: true);
		}
	}

	/// <summary>Handles screwdriver attacks to remove a fitted lamp or toggle battery backup mode.</summary>
	private static bool TryHandleScrewdriverAttack(
		Thing target,
		LightFixtureKind fixtureKind,
		in Attack attack,
		bool doAction,
		out Thing.DelayedActionInstance result
	) {
		BulbTemperature currentTemp = LightBulbStateRegistry.GetTemperature(target);
		if (currentTemp != BulbTemperature.Default) {
			Thing actor = attack.ActiveHand?.Parent;
			result = HandleScrewdriverRemove(target, fixtureKind, currentTemp, actor, attack.OtherHand, doAction);
			return true;
		}

		if (target is WallLightBattery batteryLight) {
			result = HandleBatteryModeToggle(batteryLight, doAction);
			return true;
		}

		result = null;
		return false;
	}

	/// <summary>Validates and executes fitting a lamp from <paramref name="pack"/> into <paramref name="target"/>.</summary>
	private static Thing.DelayedActionInstance HandlePackFit(
		Thing target,
		LightFixtureKind fixtureKind,
		LightBulbPack pack,
		bool doAction
	) {
		string lampLabel = LightFixtureClassifier.GetLampDisplayName(fixtureKind);
		if (pack.PackKind != fixtureKind) {
			return InteractionHelper.DelayedActionFailure("Fit", $"Requires {lampLabel}");
		}

		if (pack.IsEmpty) {
			return InteractionHelper.DelayedActionFailure("Fit", "Pack is empty");
		}

		BulbTemperature currentTemp = LightBulbStateRegistry.GetTemperature(target);
		if (currentTemp == pack.SelectedTemperature) {
			return InteractionHelper.DelayedActionFailure("Fit", "Already fitted");
		}

		BulbTemperatureSpec spec = pack.SelectedSpec;
		var action = new Thing.DelayedActionInstance {
			Duration = 0.35f,
			ActionMessage = $"Fit {spec.Name} ({spec.Kelvin} K)",
			ActionSoundHash = Defines.Sounds.SwitchOn,
			ActionCompleteSoundHash = FitCompleteSoundHash
		};

		if (doAction && GameManager.RunSimulation) {
			// Swapping an already-fitted custom lamp with the same pack type is net-zero (old lamp goes back in the pack).
			if (currentTemp == BulbTemperature.Default) {
				pack.Quantity -= pack.UseAmount;
			}
			LightBulbStateRegistry.SetTemperature(target, pack.SelectedTemperature, broadcast: true);
		}

		return action;
	}

	/// <summary>Removes a fitted custom lamp with a screwdriver and refunds it to the player or world.</summary>
	private static Thing.DelayedActionInstance HandleScrewdriverRemove(
		Thing target,
		LightFixtureKind fixtureKind,
		BulbTemperature currentTemp,
		Thing actor,
		Slot otherHand,
		bool doAction
	) {
		BulbTemperatureSpec spec = BulbTemperatureCatalog.GetSpec(currentTemp);
		string lampLabel = LightFixtureClassifier.GetLampDisplayName(fixtureKind);

		var action = new Thing.DelayedActionInstance {
			Duration = 0.35f,
			ActionMessage = $"Remove {spec.Name} {lampLabel}",
			ActionCompleteSoundHash = FitCompleteSoundHash
		};

		if (doAction && GameManager.RunSimulation) {
			LightBulbStateRegistry.SetTemperature(target, BulbTemperature.Default, broadcast: true);
			RefundLampToPlayerOrWorld(actor, otherHand, target, fixtureKind, currentTemp);
		}

		return action;
	}

	/// <summary>Returns a removed lamp to a compatible pack with space in the actor's inventory, or spawns a single-lamp pack.</summary>
	private static void RefundLampToPlayerOrWorld(
		Thing actor,
		Slot otherHand,
		Thing fixture,
		LightFixtureKind kind,
		BulbTemperature removedTemp
	) {
		LightBulbPack targetPack = InteractionHelper.FindInSlotTree<LightBulbPack>(otherHand, p => p.PackKind == kind && p.HasRoom);
		if (targetPack == null && actor is Human human) {
			targetPack = InteractionHelper.FindInSlotTree<LightBulbPack>(human, p => p.PackKind == kind && p.HasRoom);
		}

		if (targetPack != null) {
			targetPack.Quantity += 1f;
			return;
		}

		Vector3 spawnPos = actor != null
			? actor.Position + Vector3.up * 0.6f
			: fixture.Position + Vector3.up * 0.1f;
		SpawnRefundPack(spawnPos, kind, removedTemp);
	}

	/// <summary>Toggles a <see cref="WallLightBattery"/> between Emergency Backup and Manual operating modes.</summary>
	private static Thing.DelayedActionInstance HandleBatteryModeToggle(
		WallLightBattery batteryLight,
		bool doAction
	) {
		BatteryLightMode current = LightBulbStateRegistry.GetBatteryMode(batteryLight);
		BatteryLightMode next = current == BatteryLightMode.Automatic
			? BatteryLightMode.Manual
			: BatteryLightMode.Automatic;

		var action = new Thing.DelayedActionInstance {
			Duration = 0.25f,
			ActionMessage = $"Switch to {BatteryBackupLogic.GetDisplayName(next)}",
			ActionCompleteSoundHash = FitCompleteSoundHash
		};

		if (doAction && GameManager.RunSimulation) {
			LightBulbStateRegistry.SetBatteryMode(batteryLight, next, broadcast: true);
		}

		return action;
	}
}
