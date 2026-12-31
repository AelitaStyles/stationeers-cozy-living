// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Appliances;
using Assets.Scripts.Objects.Structures;
using Stationeers.ModKit;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Modular kitchen/workshop counter based on <see cref="Bench"/>, adding twin hinged cupboard
/// doors (<c>Door_L</c>, <c>Door_R</c>), four internal cupboard storage slots, optional powerless
/// operation, and world-aligned seamless wood UVs on wood variants.
/// </summary>
public sealed class CozyCounter : Bench {
	/// <summary>First slot index belonging to the internal cupboard (slots 0 and 1 are the countertop appliance slots).</summary>
	internal const int CupboardFirstSlotIndex = 2;
	private const float DoorOpenAngleDeg = 95f;
	private const float DoorAnimSpeed = 2.2f;

	private Transform _doorLeftPivot;
	private Transform _doorRightPivot;
	private float _doorLeftOpenSign = 1f;
	private float _doorRightOpenSign = -1f;
	private float _doorProgress;
	private bool _cupboardOpen;
	private bool _isSingleSlot;
	private bool _worldUvsApplied;
	private Mesh _worldWoodMesh;

	/// <summary>True when this variant has a wood-panelled countertop.</summary>
	public bool IsWoodCounter => WoodFinishCatalog.ClassifyWoodSurface(PrefabName) != WoodSurfaceFamily.None;

	/// <summary>True when this variant has power connections for countertop appliances.</summary>
	public bool IsPoweredCounter => OpenEnds != null && OpenEnds.Count > 0;

	/// <summary>Caches door pivots and applies initial closed cupboard visibility.</summary>
	public override void Awake() {
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(this);
		base.Awake();
		_isSingleSlot = !HasInteractableAction(InteractableType.Slot2);
		CacheDoorPivots();
		ApplyCupboardState(isOpen: false, immediate: true);
		EnforceDisabledSecondSlot();
	}

	/// <summary>Applies world-aligned wood UVs once placed in the world and restores open/closed state.</summary>
	public override void OnFinishedLoad() {
		base.OnFinishedLoad();
		EnsureWorldWoodUvs();
		bool open = ReadOpenInteractableState();
		ApplyCupboardState(open, immediate: true);
		EnforceDisabledSecondSlot();
	}

	/// <summary>Reacts to door open/close toggles from local interaction or network sync.</summary>
	public override void OnInteractableUpdated(Interactable interactable) {
		base.OnInteractableUpdated(interactable);
		if (interactable != null && interactable.Action == InteractableType.Open) {
			ApplyCupboardState(interactable.State != 0, immediate: false);
		}
	}

	/// <summary>
	/// Keeps powerless counter cords hidden, detaches cupboard-stowed appliances from bench power,
	/// and hides newly inserted cupboard occupants if the cupboard is closed.
	/// </summary>
	public override void OnChildEnterInventory(DynamicThing newChild) {
		base.OnChildEnterInventory(newChild);
		if (newChild == null) {
			return;
		}

		if (IsCupboardOccupant(newChild)) {
			if (newChild is Appliance cupboardAppliance) {
				DetachCupboardAppliance(cupboardAppliance);
			}
			if (!_cupboardOpen) {
				newChild.SetVisibility(false);
			}
		}

		if (!IsPoweredCounter) {
			HidePowerlessCables();
		}
		EnforceDisabledSecondSlot();
	}

	/// <summary>Keeps powerless counter cords hidden when an appliance is removed.</summary>
	public override void OnChildExitInventory(DynamicThing previousChild) {
		base.OnChildExitInventory(previousChild);
		if (!IsPoweredCounter) {
			HidePowerlessCables();
		}
		EnforceDisabledSecondSlot();
	}

	/// <summary>Smoothly animates the cupboard doors and ensures world-aligned wood UVs on newly placed counters.</summary>
	private void Update() {
		if (GameManager.IsBatchMode) {
			return;
		}

		if (!_worldUvsApplied && !IsCursor && isActiveAndEnabled && gameObject.scene.IsValid()) {
			EnsureWorldWoodUvs();
		}

		float target = _cupboardOpen ? 1f : 0f;
		if (Mathf.Abs(_doorProgress - target) > 0.001f) {
			_doorProgress = Mathf.MoveTowards(_doorProgress, target, DoorAnimSpeed * Time.deltaTime);
			ApplyDoorRotations(_doorProgress);
		}
	}

	/// <summary>Releases any per-instance world-aligned wood mesh clone.</summary>
	public override void OnDestroy() {
		ThingLifetime.DestroyAsset(ref _worldWoodMesh);
		base.OnDestroy();
	}

	private void CacheDoorPivots() {
		_doorLeftPivot = PrefabRegistryHelper.FindChildByNames(transform, "Door_L_Pivot");
		_doorRightPivot = PrefabRegistryHelper.FindChildByNames(transform, "Door_R_Pivot");
		if (_doorLeftPivot != null) {
			_doorLeftOpenSign = _doorLeftPivot.localPosition.x >= 0f ? 1f : -1f;
		}
		if (_doorRightPivot != null) {
			_doorRightOpenSign = _doorRightPivot.localPosition.x >= 0f ? 1f : -1f;
		}
	}

	private bool ReadOpenInteractableState() {
		if (Interactables == null) {
			return false;
		}
		for (int i = 0; i < Interactables.Count; i++) {
			Interactable it = Interactables[i];
			if (it != null && it.Action == InteractableType.Open) {
				return it.State != 0;
			}
		}
		return false;
	}

	private void ApplyCupboardState(bool isOpen, bool immediate) {
		bool changed = isOpen != _cupboardOpen;
		_cupboardOpen = isOpen;
		SyncOpenInteractables(isOpen ? 1 : 0);
		SetCupboardSlotVisibility(isOpen);

		if (immediate) {
			_doorProgress = isOpen ? 1f : 0f;
			ApplyDoorRotations(_doorProgress);
		} else if (changed) {
			CozyCounterAudio.PlayDoorToggle(this, isOpen);
		}
	}

	private void SyncOpenInteractables(int state) {
		if (Interactables == null) {
			return;
		}
		for (int i = 0; i < Interactables.Count; i++) {
			Interactable it = Interactables[i];
			if (it != null && it.Action == InteractableType.Open && it.State != state) {
				it.State = state;
			}
		}
	}

	private void SetCupboardSlotVisibility(bool visible) {
		if (Slots == null) {
			return;
		}
		for (int i = CupboardFirstSlotIndex; i < Slots.Count; i++) {
			Slot slot = Slots[i];
			if (slot == null) {
				continue;
			}
			if (slot.Collider != null) {
				slot.Collider.enabled = visible;
			}
			DynamicThing occupant = slot.Get();
			if (occupant != null) {
				occupant.SetVisibility(visible);
			}
		}
	}

	private void DetachCupboardAppliance(Appliance appliance) {
		Appliances.Remove(appliance);
		appliance.ParentBench = null;
		if (GameManager.RunSimulation && appliance.Powered) {
			OnServer.Interact(appliance, InteractableType.Powered, 0);
		}
	}

	private void HidePowerlessCables() {
		if (cable1 != null && cable1.activeSelf) {
			cable1.SetActive(false);
		}
		if (cable2 != null && cable2.activeSelf) {
			cable2.SetActive(false);
		}
	}

	private void EnforceDisabledSecondSlot() {
		if (!_isSingleSlot) {
			return;
		}
		if (Slots != null && Slots.Count > 1 && Slots[1] != null) {
			Slots[1].IsInteractable = false;
		}
		if (cable2 != null && cable2.activeSelf) {
			cable2.SetActive(false);
		}
	}

	private bool HasInteractableAction(InteractableType action) {
		if (Interactables == null) {
			return false;
		}
		for (int i = 0; i < Interactables.Count; i++) {
			if (Interactables[i]?.Action == action) {
				return true;
			}
		}
		return false;
	}

	private bool IsCupboardOccupant(DynamicThing thing) {
		if (Slots == null) {
			return false;
		}
		for (int i = CupboardFirstSlotIndex; i < Slots.Count; i++) {
			if (Slots[i]?.Get() == thing) {
				return true;
			}
		}
		return false;
	}

	private void ApplyDoorRotations(float progress) {
		if (GameManager.IsBatchMode) {
			return;
		}
		float eased = progress * progress * (3f - 2f * progress);
		float angle = eased * DoorOpenAngleDeg;
		if (_doorLeftPivot != null) {
			_doorLeftPivot.localRotation = Quaternion.AngleAxis(_doorLeftOpenSign * angle, Vector3.up);
		}
		if (_doorRightPivot != null) {
			_doorRightPivot.localRotation = Quaternion.AngleAxis(_doorRightOpenSign * angle, Vector3.up);
		}
	}

	private void EnsureWorldWoodUvs() {
		if (_worldUvsApplied || GameManager.IsBatchMode) {
			return;
		}
		_worldUvsApplied = true;
		if (!IsWoodCounter) {
			return;
		}
		_worldWoodMesh = CounterStructureHelper.ApplyWorldWoodUvs(transform);
	}
}
