// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using HarmonyLib;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// 13 cm decorative flat-wall corner joint cap based on <see cref="WallPillar"/>.
/// Uses <see cref="SmallGridBlock.None"/> and skips claiming <see cref="SmallCell.Other"/> so it can
/// sit in the shared 50 cm corner <see cref="SmallCell"/> alongside meeting <c>Wall (Flat Corner *)</c>
/// bars without blocking them, while still preventing duplicate joints in the same 13 cm octant.
/// </summary>
public sealed class WallCornerJoint : WallPillar {
	private const float DuplicateCenterRadiusSq = 0.05f * 0.05f;
	private static readonly HashSet<WallCornerJoint> ActiveJoints = new();

	/// <inheritdoc />
	public override CanConstructInfo CanConstruct() {
		Vector3 targetCenter = ThingTransformPosition + ThingTransformRotation * Bounds.center;
		WallCornerJoint blocking = FindOccupyingJoint(targetCenter, exclude: this);
		if (blocking != null) {
			return CanConstructInfo.InvalidPlacement(
				GameStrings.PlacementBlockedBySmallGrid.AsString(blocking.DisplayName)
			);
		}
		return CanConstructInfo.ValidPlacement;
	}

	/// <inheritdoc />
	public override void OnFinishedLoad() {
		base.OnFinishedLoad();
		if (!IsCursor) {
			ActiveJoints.Add(this);
		}
	}

	/// <inheritdoc />
	public override void OnRegistered(Cell cell) {
		base.OnRegistered(cell);
		if (!IsCursor) {
			ActiveJoints.Add(this);
		}
	}

	/// <inheritdoc />
	public override void OnDeregistered() {
		ActiveJoints.Remove(this);
		base.OnDeregistered();
	}

	/// <inheritdoc />
	public override void OnDestroy() {
		ActiveJoints.Remove(this);
		base.OnDestroy();
	}

	/// <summary>Clears tracked corner joints on <c>WorldManager.ClearWorld</c>.</summary>
	internal static void ClearSessionState() => ActiveJoints.Clear();

	private static WallCornerJoint FindOccupyingJoint(Vector3 worldCenter, WallCornerJoint exclude) {
		foreach (WallCornerJoint joint in ActiveJoints) {
			if (joint == null || joint == exclude || joint.IsCursor) {
				continue;
			}
			if ((joint.CenterPosition - worldCenter).sqrMagnitude < DuplicateCenterRadiusSq) {
				return joint;
			}
		}
		return null;
	}
}

/// <summary>
/// Prevents <see cref="WallCornerJoint"/> from overwriting <see cref="SmallCell.Other"/> when
/// placed in the same 50 cm corner cell as an existing <c>Wall (Flat Corner *)</c> bar.
/// </summary>
[HarmonyPatch]
internal static class WallCornerJointCellPatches {
	[HarmonyPatch(typeof(SmallCell), nameof(SmallCell.Add))]
	[HarmonyPrefix]
	private static bool SmallCell_Add_Prefix(SmallGrid smallGridObjectGrid) =>
		smallGridObjectGrid is not WallCornerJoint;
}
