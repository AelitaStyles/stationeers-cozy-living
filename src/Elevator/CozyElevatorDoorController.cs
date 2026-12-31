// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Smoothly slides the two inner glass doors on Cozy Living's Enclosed Elevator levels
/// and carriage between their closed and open positions, toggling door colliders as they clear.
/// </summary>
public sealed class CozyElevatorDoorController : MonoBehaviour {
	private const float SlideSpeed = 1.8f;
	private const float PassableThreshold = 0.75f;

	/// <summary>Transform of the left sliding door leaf.</summary>
	public Transform DoorLeft;
	/// <summary>Transform of the right sliding door leaf.</summary>
	public Transform DoorRight;
	/// <summary>Local position of the left door leaf when fully closed.</summary>
	public Vector3 ClosedPosLeft;
	/// <summary>Local position of the left door leaf when fully open.</summary>
	public Vector3 OpenPosLeft;
	/// <summary>Local position of the right door leaf when fully closed.</summary>
	public Vector3 ClosedPosRight;
	/// <summary>Local position of the right door leaf when fully open.</summary>
	public Vector3 OpenPosRight;
	/// <summary>Blocking collider for the left door leaf.</summary>
	public Collider DoorColliderLeft;
	/// <summary>Blocking collider for the right door leaf.</summary>
	public Collider DoorColliderRight;

	private ElevatorLevel _level;
	private ElevatorCarrage _carriage;
	private float _progress;
	private bool _initialised;

	private void Awake() {
		_level = GetComponent<ElevatorLevel>();
		_carriage = GetComponent<ElevatorCarrage>();
		if (!GameManager.IsBatchMode) {
			PrefabRegistryHelper.EnsureRendererPropertyDictionaries((Thing)_level ?? _carriage);
		}
		ResolveDoorColliders();
	}

	private void ResolveDoorColliders() {
		if (DoorColliderLeft == null && DoorLeft != null) {
			DoorColliderLeft = DoorLeft.GetComponent<Collider>();
		}
		if (DoorColliderRight == null && DoorRight != null) {
			DoorColliderRight = DoorRight.GetComponent<Collider>();
		}
	}

	private void Update() {
		bool shouldBeOpen = EvaluateTargetOpen();
		float target = shouldBeOpen ? 1f : 0f;

		if (!_initialised) {
			_initialised = true;
			_progress = target;
			ApplyDoorPose();
			return;
		}

		if (Mathf.Approximately(_progress, target)) {
			return;
		}

		_progress = Mathf.MoveTowards(_progress, target, SlideSpeed * Time.deltaTime);
		ApplyDoorPose();
	}

	private bool EvaluateTargetOpen() {
		if (_level != null) {
			return _level.IsOpen;
		}
		if (_carriage != null) {
			return _carriage.CurrentShaft is ElevatorLevel currentLevel
				&& currentLevel.IsOpen
				&& _carriage.ElevatorMode == ElevatorMode.Stationary;
		}
		return false;
	}

	private void ApplyDoorPose() {
		float eased = Mathf.SmoothStep(0f, 1f, _progress);
		if (DoorLeft != null) {
			DoorLeft.localPosition = Vector3.Lerp(ClosedPosLeft, OpenPosLeft, eased);
		}
		if (DoorRight != null) {
			DoorRight.localPosition = Vector3.Lerp(ClosedPosRight, OpenPosRight, eased);
		}

		bool solid = _progress < PassableThreshold;
		if (DoorColliderLeft != null) {
			DoorColliderLeft.enabled = solid;
		}
		if (DoorColliderRight != null) {
			DoorColliderRight.enabled = solid;
		}
	}
}
