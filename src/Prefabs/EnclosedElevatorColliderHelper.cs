// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Builds static <see cref="BoxCollider"/>s for Cozy Living's Enclosed Elevator levels
/// (fixed front door-frame pillars) and carriage (side walls, back wall, roof, and front door pillars).
/// </summary>
internal static class EnclosedElevatorColliderHelper {
	private const string CarriageCollidersName = "CozyEnclosureColliders";

	/// <summary>
	/// Adds fixed front door-frame pillar colliders directly on <paramref name="target"/>
	/// (matching vanilla's root housing colliders) without blocking the call button trigger at <c>Z = 2.18</c>.
	/// </summary>
	public static void AttachLevelFrameColliders(ElevatorLevel target) {
		if (target == null) {
			return;
		}

		BoxCollider leftPillar = AddBox(target.gameObject, new Vector3(-0.779f, 0.000f, 1.990f), new Vector3(0.442f, 2.000f, 0.280f));
		BoxCollider rightPillar = AddBox(target.gameObject, new Vector3(0.778f, 0.000f, 1.990f), new Vector3(0.444f, 2.000f, 0.280f));
		RegisterWithBuildStates(target, leftPillar, rightPillar);
	}

	/// <summary>
	/// Adds solid wall, roof, and front door-frame colliders for the enclosed carriage cab
	/// while staying within the vanilla floor footprint, clear of the rear button triggers,
	/// and silencing <see cref="DynamicThing.OnCollisionEnter"/> impact clanks.
	/// </summary>
	public static void AttachCarriageEnclosureColliders(ElevatorCarrage target) {
		if (target == null) {
			return;
		}

		// Vanilla ElevatorCarrage is a DynamicThing; Thing.OnFinishedThingSync() resets SuppressSound,
		// so raise ImpactForceThreshhold to infinity to silence item-impact clanks when players bump the cab.
		target.ImpactForceThreshhold = float.PositiveInfinity;

		GameObject host = GetOrCreateColliderHost(target.transform, CarriageCollidersName, target.gameObject.layer);
		// Left and right cab walls
		AddBox(host, new Vector3(-0.825f, 0.498f, -0.031f), new Vector3(0.060f, 1.996f, 1.646f));
		AddBox(host, new Vector3(0.825f, 0.498f, -0.031f), new Vector3(0.060f, 1.996f, 1.646f));
		// Full-height back wall (clear of button triggers at Z = -0.567)
		AddBox(host, new Vector3(0.000f, 0.498f, -0.777f), new Vector3(1.710f, 1.996f, 0.154f));
		// Roof and front header
		AddBox(host, new Vector3(0.000f, 1.432f, 0.001f), new Vector3(1.710f, 0.129f, 1.709f));
		// Front left and right door-frame pillars
		AddBox(host, new Vector3(-0.707f, 0.498f, 0.799f), new Vector3(0.297f, 1.739f, 0.113f));
		AddBox(host, new Vector3(0.707f, 0.498f, 0.799f), new Vector3(0.297f, 1.739f, 0.113f));
	}

	private static void RegisterWithBuildStates(Structure target, params Collider[] colliders) {
		if (target.BuildStates == null) {
			return;
		}

		for (int i = 0; i < target.BuildStates.Count; i++) {
			BuildState state = target.BuildStates[i];
			if (state?.Colliders == null || state.Colliders.Count == 0) {
				continue;
			}
			for (int c = 0; c < colliders.Length; c++) {
				if (colliders[c] != null && !state.Colliders.Contains(colliders[c])) {
					state.Colliders.Add(colliders[c]);
				}
			}
		}
	}

	private static GameObject GetOrCreateColliderHost(Transform parent, string name, int layer) {
		Transform existing = parent.Find(name);
		if (existing != null) {
			Object.DestroyImmediate(existing.gameObject);
		}

		GameObject host = new(name);
		host.layer = layer;
		host.transform.SetParent(parent, worldPositionStays: false);
		host.transform.localPosition = Vector3.zero;
		host.transform.localRotation = Quaternion.identity;
		host.transform.localScale = Vector3.one;
		return host;
	}

	private static BoxCollider AddBox(GameObject host, Vector3 center, Vector3 size) {
		BoxCollider box = host.AddComponent<BoxCollider>();
		box.center = center;
		box.size = size;
		box.isTrigger = false;
		box.enabled = true;
		return box;
	}
}
