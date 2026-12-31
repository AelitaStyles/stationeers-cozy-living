// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Objects;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Configures build-state kit rebinding, powerless stripping, and internal cupboard storage slots
/// for <see cref="CozyCounter"/> prefabs.
/// </summary>
internal static class CounterStructureHelper {
	private static readonly float[] CupboardSlotXs = { -0.375f, -0.125f, 0.125f, 0.375f };
	private static readonly float[] ShortCupboardSlotXs = { 0.125f, 0.375f };
	private static readonly InteractableType[] CupboardSlotActions = {
		InteractableType.Slot3,
		InteractableType.Slot4,
		InteractableType.Slot5,
		InteractableType.Slot6
	};

	/// <summary>Removes power ports, switch, and appliance cords from powerless counter variants.</summary>
	public static void StripPowerComponents(CozyCounter target) {
		target.UsedPower = 0f;
		target.OpenEnds?.Clear();
		target.switchOnOff = null;

		if (target.Interactables != null) {
			for (int i = target.Interactables.Count - 1; i >= 0; i--) {
				if (target.Interactables[i]?.Action == InteractableType.OnOff) {
					target.Interactables.RemoveAt(i);
				}
			}
		}

		DisableChildIfPresent(target.transform, "SwitchOnOff");
		DisableChildIfPresent(target.transform, "cord_L");
		DisableChildIfPresent(target.transform, "cord_R");
		DisableChildIfPresent(target.transform, "SphereColliderTriggerPowerConnection1");
		DisableChildIfPresent(target.transform, "SphereColliderTriggerDataConnection1");
	}

	/// <summary>Removes all vanilla bench top slots and slot interactables for decorative corner counters.</summary>
	public static void StripAllSlots(CozyCounter target) {
		target.Slots?.Clear();
		if (target.Interactables != null) {
			for (int i = target.Interactables.Count - 1; i >= 0; i--) {
				Interactable interactable = target.Interactables[i];
				if (interactable != null && (interactable.Action == InteractableType.Slot1 || interactable.Action == InteractableType.Slot2)) {
					target.Interactables.RemoveAt(i);
				}
			}
		}

		DisableChildIfPresent(target.transform, "Slot1");
		DisableChildIfPresent(target.transform, "Slot2");
	}

	/// <summary>
	/// Disables the second vanilla countertop appliance slot and cord on compact 1 m counters while
	/// retaining <c>Slots[1]</c> as a non-interactable placeholder so vanilla <see cref="Bench"/>
	/// indexing and <see cref="CozyCounter.CupboardFirstSlotIndex"/> remain invariant.
	/// </summary>
	public static void DisableSecondApplianceSlot(CozyCounter target) {
		if (target.Slots != null && target.Slots.Count > 1 && target.Slots[1] != null) {
			target.Slots[1].IsInteractable = false;
		}
		if (target.Interactables != null) {
			for (int i = target.Interactables.Count - 1; i >= 0; i--) {
				if (target.Interactables[i]?.Action == InteractableType.Slot2) {
					target.Interactables.RemoveAt(i);
				}
			}
		}

		DisableChildIfPresent(target.transform, "Slot2");
		DisableChildIfPresent(target.transform, "cord_R");
	}

	/// <summary>Shifts vanilla bench top slots, switch, and appliance cords to match wall-flush counter and end-piece offsets.</summary>
	public static void OffsetVanillaChildren(CozyCounter target, float deltaX, float frontDeltaZ, float cordDeltaZ) {
		OffsetChild(target.transform, "Slot1", deltaX, frontDeltaZ);
		OffsetChild(target.transform, "Slot2", deltaX, frontDeltaZ);
		OffsetChild(target.transform, "SwitchOnOff", deltaX, frontDeltaZ);
		OffsetChild(target.transform, "cord_L", deltaX, cordDeltaZ);
		OffsetChild(target.transform, "cord_R", deltaX, cordDeltaZ);
	}

	/// <summary>Shifts the wall-side cable connection one SmallGrid cell inward on compact and end counters so it stays inside the footprint.</summary>
	public static void OffsetEndConnectionPortX(CozyCounter target, CounterShape shape) {
		if (shape == CounterShape.RightEnd || shape == CounterShape.Short) {
			OffsetChild(target.transform, "SphereColliderTriggerDataConnection1", CounterModelHelper.EndConnectionShiftX, 0f);
		} else if (shape == CounterShape.LeftEnd) {
			OffsetChild(target.transform, "SphereColliderTriggerPowerConnection1", -CounterModelHelper.EndConnectionShiftX, 0f);
		}
	}

	private static void OffsetChild(Transform root, string name, float deltaX, float deltaZ) {
		Transform child = PrefabRegistryHelper.FindChildByNames(root, name);
		if (child != null) {
			child.localPosition += new Vector3(deltaX, 0f, deltaZ);
		}
	}

	/// <summary>Creates generic cupboard storage slots and matching interactables inside the counter.</summary>
	public static void AddCupboardSlots(CozyCounter target, float xOffset = 0f, bool isShort = false) {
		float[] xs = isShort ? ShortCupboardSlotXs : CupboardSlotXs;
		for (int i = 0; i < xs.Length; i++) {
			int slotNum = CozyCounter.CupboardFirstSlotIndex + i + 1;
			PrefabSlotHelper.AddStorageSlot(
				target,
				$"CupboardSlot{slotNum}",
				CupboardSlotActions[i],
				new Vector3(xs[i] + xOffset, 0.32f, 0.10f + CounterModelHelper.WallFlushOffsetZ),
				new Vector3(0.23f, 0.30f, 0.28f),
				Slot.Class.None,
				startInteractable: true
			);
		}
	}

	/// <summary>Wraps a counter door mesh in an outer-edge hinge pivot and attaches its open collider/interactable.</summary>
	public static void SetupDoorPivot(CozyCounter target, Transform modelRoot, string doorName, string pivotName) =>
		PrefabSlotHelper.WrapHingedDoor(target, modelRoot, doorName, pivotName);

	/// <summary>Fits the counter root <see cref="BoxCollider"/> width to <paramref name="bodyRenderer"/>.</summary>
	public static void UpdateRootBoxCollider(CozyCounter target, MeshRenderer bodyRenderer, CounterShape shape) {
		BoxCollider rootCol = target.GetComponent<BoxCollider>();
		MeshFilter mf = bodyRenderer.GetComponent<MeshFilter>();
		if (rootCol == null || mf == null || mf.sharedMesh == null) {
			return;
		}

		Bounds b = PrefabRegistryHelper.TransformBounds(bodyRenderer.transform, target.transform, mf.sharedMesh.bounds);
		float minX = b.min.x;
		float maxX = b.max.x;
		if (shape == CounterShape.RightEnd) {
			minX = Mathf.Max(minX, -0.365f);
		} else if (shape == CounterShape.LeftEnd) {
			maxX = Mathf.Min(maxX, 0.365f);
		}
		float centerX = 0.5f * (minX + maxX);
		float sizeX = Mathf.Min(maxX - minX, 1.46f);
		// Keep the solid root collider within vanilla Z depth (-0.295..-0.005) and clear of adjacent
		// flat walls, while leaving the front cupboard triggers unobstructed.
		rootCol.center = new Vector3(centerX, 0.315f, -0.15f);
		rootCol.size = new Vector3(sizeX, 0.63f, 0.29f);
	}

	/// <summary>
	/// Fits a decorative corner counter's root <see cref="BoxCollider"/> strictly inside its 2x2
	/// SmallGrid corner cells so it never blocks adjacent 13 cm walls or neighbouring straight counters.
	/// </summary>
	public static void UpdateCornerBoxCollider(CozyCounter target, Bounds cornerBounds) {
		BoxCollider rootCol = target.GetComponent<BoxCollider>();
		if (rootCol == null) {
			return;
		}
		rootCol.center = cornerBounds.center;
		rootCol.size = cornerBounds.size;
	}

	/// <summary>
	/// Registers <see cref="InteractableType.Open"/> door interactables on headless servers
	/// so the prefab's <c>Interactables</c> list matches clients in multiplayer.
	/// </summary>
	public static void AddHeadlessDoorOpenInteractables(CozyCounter target, bool isShort = false) {
		PrefabSlotHelper.AddHeadlessDoorOpenInteractable(target);
		if (!isShort) {
			PrefabSlotHelper.AddHeadlessDoorOpenInteractable(target);
		}
	}

	private const float CounterWoodTileMeters = 0.75f;

	/// <summary>Applies world-aligned wood UVs to a counter's body mesh and returns the cloned mesh.</summary>
	public static Mesh ApplyWorldWoodUvs(Transform counterTransform) =>
		PrefabSurfaceHelper.ApplyWorldAlignedUvs(counterTransform, "CozyCounterBody", IsWoodSlotName, CounterWoodTileMeters);

	private static bool IsWoodSlotName(string name) {
		if (string.IsNullOrEmpty(name)) {
			return false;
		}
		return name.StartsWith(CozySurfaceMaterialApplier.WoodMaterialPrefix, StringComparison.Ordinal)
			|| string.Equals(name, "Wood", StringComparison.OrdinalIgnoreCase);
	}

	private static void DisableChildIfPresent(Transform root, string name) {
		Transform child = PrefabRegistryHelper.FindChildByNames(root, name);
		if (child != null) {
			child.gameObject.SetActive(false);
		}
	}
}
