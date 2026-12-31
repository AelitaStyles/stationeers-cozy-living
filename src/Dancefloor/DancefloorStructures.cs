// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.GridSystem;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Pipes;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Configures floor-only SmallGrid footprints and BigGrid frame-blocking checks for dancefloor tiles.
/// </summary>
internal static class DancefloorGridHelper {
	/// <summary>
	/// Strips the vanilla landing pad's 3 m vertical airspace reservation (<c>BoundsGridAddHeight</c>)
	/// and BigGrid centre registration (<c>DualRegister</c>) so dancefloor tiles only occupy their
	/// bottom floor-slab SmallCells and never block ceiling/wall mounting or overhead lights.
	/// </summary>
	public static void ConfigureFloorFootprint(SmallGrid clone) {
		MeshFilter mf = clone.GetComponent<MeshFilter>();
		if (mf != null && mf.sharedMesh != null) {
			clone.Bounds = mf.sharedMesh.bounds;
		}
		clone.BoundsGridAddHeight = 0f;
		// Preserve vanilla's -0.1 m bottom bias so BoundsGridRatio (0.7) still maps the slab into
		// the floor-plane SmallCell (Y = 0) rather than floating one SmallCell up (Y = +0.5 m),
		// which otherwise prevents cables from matching the connector's FacingGrid.
		clone.BoundsGridAddBottom = -0.1f;
		clone.DualRegister = false;
		clone.SmallCollisionType = SmallGridBlock.Covers;
		clone.SelectionDisplay = SelectionHighlightMethod.Bounds;
		clone.GridBounds = new GridBounds(clone);
	}

	/// <summary>
	/// Rejects dancefloor placement inside a solid BigGrid structure (such as a frame) when
	/// <see cref="SmallGrid.DualRegister"/> is disabled.
	/// </summary>
	public static CanConstructInfo CheckBigGridBlocked(SmallGrid tile) {
		Structure blocking = tile.GridController.Get<Structure>(tile.ThingTransformPosition, StructureElement.Center);
		if (blocking != null && blocking.StructureCollisionType == CollisionType.BlockGrid) {
			return CanConstructInfo.InvalidPlacement(GameStrings.GridBlockedByStructure.AsString(blocking.DisplayName));
		}
		return CanConstructInfo.ValidPlacement;
	}
}

/// <summary>
/// Drives the 4 illuminated square material slots (<c>Square_00</c>.. <c>Square_11</c>) on a
/// dancefloor mesh: glossy black glass while unpowered, and staggered random disco colours
/// while powered. Zero per-frame allocations.
/// </summary>
internal sealed class DancefloorSquareAnimator {
	private MeshRenderer _renderer;
	private int[] _squareSlots;
	private Material[] _materialBuffer;
	private readonly List<Material> _liveMaterialsBuffer = new();
	private int[] _currentColorIndex;
	private float[] _nextStepTime;
	private uint _rng;
	private bool _powered;
	private bool _initialized;

	/// <summary>Binds the animator to the completed mesh renderer on <paramref name="owner"/>.</summary>
	public void Initialize(Component owner, long seedId) {
		if (GameManager.IsBatchMode || owner == null) {
			return;
		}
		Reseed(seedId != 0L ? seedId : owner.GetInstanceID());

		if (!TryFindSquareRenderer(owner, out _renderer, out _squareSlots)) {
			return;
		}

		Material[] current = _renderer.sharedMaterials;
		_materialBuffer = new Material[current.Length];
		System.Array.Copy(current, _materialBuffer, current.Length);

		int count = _squareSlots.Length;
		_currentColorIndex = new int[count];
		_nextStepTime = new float[count];
		for (int i = 0; i < count; i++) {
			_currentColorIndex[i] = -1;
		}

		_initialized = true;
		ApplyUnpowered();
	}

	/// <summary>Re-seeds the per-tile PRNG once a stable <c>ReferenceId</c> is assigned so tiles never step in lockstep.</summary>
	public void Reseed(long seedId) {
		uint mixed = (uint)(seedId ^ (seedId >> 32)) ^ 0x51F15E2Du;
		_rng = mixed != 0u ? mixed : 0xD15C0123u;
	}

	/// <summary>Switches between unpowered black glass and powered random disco sequencing.</summary>
	public void SetPowered(bool powered) {
		if (!_initialized || _powered == powered) {
			return;
		}
		_powered = powered;
		if (!powered) {
			ApplyUnpowered();
			return;
		}

		float now = Time.unscaledTime;
		for (int i = 0; i < _squareSlots.Length; i++) {
			_currentColorIndex[i] = PickNextColor(_currentColorIndex[i]);
			_materialBuffer[_squareSlots[i]] = DancefloorMaterials.GetDiscoColor(_currentColorIndex[i]);
			_nextStepTime[i] = now + NextStepDelay();
		}
		CommitMaterials();
	}

	/// <summary>Advances staggered per-square colour transitions while powered.</summary>
	public void Tick() {
		if (!_initialized || !_powered || _renderer == null) {
			return;
		}

		float now = Time.unscaledTime;
		bool changed = false;
		for (int i = 0; i < _squareSlots.Length; i++) {
			if (now < _nextStepTime[i]) {
				continue;
			}
			_currentColorIndex[i] = PickNextColor(_currentColorIndex[i]);
			_materialBuffer[_squareSlots[i]] = DancefloorMaterials.GetDiscoColor(_currentColorIndex[i]);
			_nextStepTime[i] = now + NextStepDelay();
			changed = true;
		}
		if (changed) {
			CommitMaterials();
		}
	}

	private void ApplyUnpowered() {
		Material blackGlass = DancefloorMaterials.GetBlackGlass();
		if (blackGlass == null) {
			return;
		}
		for (int i = 0; i < _squareSlots.Length; i++) {
			_materialBuffer[_squareSlots[i]] = blackGlass;
		}
		CommitMaterials();
	}

	private void CommitMaterials() {
		if (_renderer == null) {
			return;
		}
		// Keep frame material(s) synced with any spray-paint changes applied to non-square slots
		// without allocating a fresh Material[] array on every tick.
		_liveMaterialsBuffer.Clear();
		_renderer.GetSharedMaterials(_liveMaterialsBuffer);
		int count = Mathf.Min(_liveMaterialsBuffer.Count, _materialBuffer.Length);
		for (int i = 0; i < count; i++) {
			if (!IsSquareSlot(i)) {
				_materialBuffer[i] = _liveMaterialsBuffer[i];
			}
		}
		_renderer.sharedMaterials = _materialBuffer;
	}

	private bool IsSquareSlot(int slotIndex) {
		for (int i = 0; i < _squareSlots.Length; i++) {
			if (_squareSlots[i] == slotIndex) {
				return true;
			}
		}
		return false;
	}

	private int PickNextColor(int previous) {
		int count = DancefloorMaterials.PaletteCount;
		int candidate = (int)(NextUint() % (uint)count);
		if (candidate == previous && count > 1) {
			candidate = (candidate + 1) % count;
		}
		return candidate;
	}

	private float NextStepDelay() => 0.45f + ((NextUint() & 0xFFu) / 255f) * 0.45f;

	private uint NextUint() {
		_rng ^= _rng << 13;
		_rng ^= _rng >> 17;
		_rng ^= _rng << 5;
		return _rng;
	}

	private static bool TryFindSquareRenderer(Component owner, out MeshRenderer found, out int[] slots) {
		found = null;
		slots = null;
		MeshRenderer[] renderers = owner.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
		List<int> indices = new(4);
		for (int r = 0; r < renderers.Length; r++) {
			Material[] mats = renderers[r].sharedMaterials;
			if (mats == null) {
				continue;
			}
			indices.Clear();
			for (int m = 0; m < mats.Length; m++) {
				if (mats[m] != null && mats[m].name.StartsWith("Square_", System.StringComparison.OrdinalIgnoreCase)) {
					indices.Add(m);
				}
			}
			if (indices.Count > 0) {
				found = renderers[r];
				slots = indices.ToArray();
				return true;
			}
		}
		return false;
	}
}

/// <summary>
/// Modular 2 m × 2 m illuminated dancefloor tile (4 independent disco squares).
/// Receives power from any adjacent <see cref="DancefloorConnector"/> or energised
/// <see cref="DancefloorTile"/> via <see cref="DancefloorPowerGrid"/>.
/// </summary>
public sealed class DancefloorTile : SmallGrid, IDancefloorPiece {
	private readonly DancefloorSquareAnimator _animator = new();

	/// <inheritdoc />
	public Vector3 WorldPosition => Position;

	/// <inheritdoc />
	public bool IsFloorBuilt => BuildStates == null || CurrentBuildStateIndex >= BuildStates.Count - 1;

	/// <inheritdoc />
	public bool IsActivePowerSource => false;

	/// <summary>Applies the floor-only SmallGrid footprint and bounds.</summary>
	internal void ConfigureFloorFootprint() => DancefloorGridHelper.ConfigureFloorFootprint(this);

	/// <inheritdoc />
	public override CanConstructInfo CanConstruct() {
		CanConstructInfo baseResult = base.CanConstruct();
		return !baseResult.CanConstruct ? baseResult : DancefloorGridHelper.CheckBigGridBlocked(this);
	}

	/// <inheritdoc />
	public override void Awake() {
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(this);
		base.Awake();
		_animator.Initialize(this, ReferenceId);
	}

	/// <inheritdoc />
	public override void OnFinishedLoad() {
		base.OnFinishedLoad();
		if (ReferenceId != 0L) {
			_animator.Reseed(ReferenceId);
		}
		if (!IsCursor) {
			DancefloorPowerGrid.Register(this);
		}
	}

	/// <inheritdoc />
	public override void OnRegistered(Assets.Scripts.GridSystem.Cell cell) {
		base.OnRegistered(cell);
		if (ReferenceId != 0L) {
			_animator.Reseed(ReferenceId);
		}
		if (!IsCursor) {
			DancefloorPowerGrid.Register(this);
		}
	}

	/// <inheritdoc />
	public override void OnDeregistered() {
		DancefloorPowerGrid.Unregister(this);
		base.OnDeregistered();
	}

	/// <inheritdoc />
	public override void OnDestroy() {
		DancefloorPowerGrid.Unregister(this);
		base.OnDestroy();
	}

	/// <inheritdoc />
	public override void OnBuildStateUpdated(int newState, int previousState) {
		base.OnBuildStateUpdated(newState, previousState);
		DancefloorPowerGrid.MarkDirty();
	}

	/// <inheritdoc />
	public void SetFloorPowered(bool powered) => _animator.SetPowered(powered && IsFloorBuilt);

	private void Update() {
		if (!IsOccluded && !IsCursor) {
			_animator.Tick();
		}
	}
}

/// <summary>
/// Powered edge dancefloor tile with a power cable connector and On/Off switch that energises
/// itself and all contiguous <see cref="DancefloorTile"/> pieces via <see cref="DancefloorPowerGrid"/>.
/// </summary>
public sealed class DancefloorConnector : Device, IDancefloorPiece {
	private readonly DancefloorSquareAnimator _animator = new();
	private bool _lastSourceActive;

	/// <inheritdoc />
	public Vector3 WorldPosition => Position;

	/// <inheritdoc />
	public bool IsFloorBuilt => BuildStates == null || CurrentBuildStateIndex >= BuildStates.Count - 1;

	/// <inheritdoc />
	public bool IsActivePowerSource => IsFloorBuilt && Powered;

	/// <summary>Draws power whenever built and connected to a cable network (no manual switch).</summary>
	public override float GetUsedPower(Assets.Scripts.Networks.CableNetwork cableNetwork) {
		if (!IsFloorBuilt || PowerCable == null || PowerCable.CableNetwork != cableNetwork) {
			return -1f;
		}
		return UsedPower;
	}

	/// <summary>Applies the floor-only SmallGrid footprint and bounds.</summary>
	internal void ConfigureFloorFootprint() => DancefloorGridHelper.ConfigureFloorFootprint(this);

	/// <inheritdoc />
	public override CanConstructInfo CanConstruct() {
		CanConstructInfo baseResult = base.CanConstruct();
		return !baseResult.CanConstruct ? baseResult : DancefloorGridHelper.CheckBigGridBlocked(this);
	}

	/// <inheritdoc />
	public override void Awake() {
		PrefabRegistryHelper.EnsureRendererPropertyDictionaries(this);
		base.Awake();
		_animator.Initialize(this, ReferenceId);
	}

	/// <inheritdoc />
	public override void OnFinishedLoad() {
		base.OnFinishedLoad();
		if (ReferenceId != 0L) {
			_animator.Reseed(ReferenceId);
		}
		if (!IsCursor) {
			DancefloorPowerGrid.Register(this);
		}
	}

	/// <inheritdoc />
	public override void OnRegistered(Assets.Scripts.GridSystem.Cell cell) {
		base.OnRegistered(cell);
		if (ReferenceId != 0L) {
			_animator.Reseed(ReferenceId);
		}
		if (!IsCursor) {
			DancefloorPowerGrid.Register(this);
		}
	}

	/// <inheritdoc />
	public override void OnDeregistered() {
		DancefloorPowerGrid.Unregister(this);
		base.OnDeregistered();
	}

	/// <inheritdoc />
	public override void OnDestroy() {
		DancefloorPowerGrid.Unregister(this);
		base.OnDestroy();
	}

	/// <inheritdoc />
	public override void OnBuildStateUpdated(int newState, int previousState) {
		base.OnBuildStateUpdated(newState, previousState);
		DancefloorPowerGrid.MarkDirty();
	}

	/// <inheritdoc />
	public override void OnPowerTick() {
		base.OnPowerTick();
		CheckSourceStateChanged();
	}

	/// <inheritdoc />
	public override void OnInteractableUpdated(Interactable interactable) {
		base.OnInteractableUpdated(interactable);
		if (interactable != null && (interactable.Action == InteractableType.OnOff || interactable.Action == InteractableType.Powered)) {
			DancefloorPowerGrid.MarkDirty();
		}
	}

	/// <inheritdoc />
	public void SetFloorPowered(bool powered) => _animator.SetPowered(powered && IsFloorBuilt);

	private void Update() {
		// Poll power state on the main thread as well so multiplayer clients react when Device.Powered syncs.
		CheckSourceStateChanged();
		if (!IsOccluded && !IsCursor) {
			_animator.Tick();
		}
	}

	private void CheckSourceStateChanged() {
		bool active = IsActivePowerSource;
		if (active != _lastSourceActive) {
			_lastSourceActive = active;
			DancefloorPowerGrid.MarkDirty();
		}
	}
}
