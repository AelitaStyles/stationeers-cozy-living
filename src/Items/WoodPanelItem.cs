// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Text;
using System.Xml.Serialization;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Util;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Stackable wood finishing panels (<c>ItemWoodPanels</c>) crafted on the Autolathe.
/// Scroll while held (or right-click) to choose Pine, Oak, or Dark Oak before finishing wood structures.
/// </summary>
public sealed class WoodPanelItem : Stackable, IScrollCycleItem {
	/// <summary>Currently selected wood finish applied when finishing wood structures.</summary>
	public WoodFinish SelectedFinish = WoodFinishCatalog.DefaultFinish;

	/// <summary>Display metadata for the currently selected wood finish.</summary>
	public WoodFinishSpec SelectedSpec => WoodFinishCatalog.GetSpec(SelectedFinish);

	/// <summary>Initialises renderer property dictionaries and applies the selected wood material.</summary>
	public override void Awake() {
		base.Awake();
		if (!GameManager.IsBatchMode) {
			PrefabRegistryHelper.EnsureRendererPropertyDictionaries(this);
			CozySurfaceMaterialApplier.ApplyWoodToPanels(this);
		}
	}

	/// <summary>Applies any pending network selection once the panel stack finishes loading on clients.</summary>
	public override void OnFinishedLoad() {
		base.OnFinishedLoad();
		if (WoodFinishStateRegistry.TryConsumePendingPanelSelection(ReferenceId, out WoodFinish pending)) {
			SetSelectedFinish(pending, broadcast: false);
		}
	}

	/// <summary>Clears any pending network selection when the panel stack is destroyed.</summary>
	public override void OnDestroy() {
		WoodFinishStateRegistry.RemovePanel(ReferenceId);
		base.OnDestroy();
	}

	/// <inheritdoc />
	public void OnScrollCycle(int delta) => CycleSelectedFinish(delta);

	/// <summary>Cycles the selected wood finish on secondary use (Shift reverses direction).</summary>
	public override DelayedActionInstance OnUseSecondary(bool doAction = false, float actionCompletedRatio = 1f) {
		if (!doAction) {
			return null;
		}

		bool reverse = !GameManager.IsBatchMode && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
		CycleSelectedFinish(reverse ? -1 : 1);
		return null;
	}

	/// <summary>Advances or reverses the selected wood finish by <paramref name="delta"/> steps.</summary>
	public void CycleSelectedFinish(int delta) {
		WoodFinish next = WoodFinishCatalog.Cycle(SelectedFinish, delta);
		SetSelectedFinish(next, broadcast: true);

		if (!GameManager.IsBatchMode && IsAudible()) {
			PlayPooledAudioSound(this, Defines.Sounds.SwitchOn, Vector3.zero, 0.35f);
		}
	}

	/// <summary>Updates the selected wood finish, refreshes visuals and slot text, and syncs to peers.</summary>
	public void SetSelectedFinish(WoodFinish finish, bool broadcast) {
		WoodFinish sanitized = WoodFinishCatalog.Sanitize((byte)finish);
		if (SelectedFinish == sanitized) {
			return;
		}

		SelectedFinish = sanitized;
		CozySurfaceMaterialApplier.ApplyWoodToPanels(this);
		ParentSlot?.RefreshQuantity();

		if (broadcast && (NetworkManager.IsServer || NetworkManager.IsClient)) {
			new WoodPanelSelectMessage(ReferenceId, (byte)SelectedFinish).SendToPeers();
		}
	}

	/// <summary>Returns the stack count alongside the short wood finish tag for inventory slots.</summary>
	public override string GetQuantityText() {
		return $"{Quantity} ({SelectedSpec.ShortTag})";
	}

	/// <summary>Appends the selected wood finish and cycling hint to the extended item description.</summary>
	public override StringBuilder GetExtendedText() {
		StringBuilder sb = base.GetExtendedText();
		WoodFinishSpec spec = SelectedSpec;
		sb.AppendLine($"Finish: <color={spec.HexColor}>{spec.Name}</color>");
		sb.AppendLine("Scroll to cycle.");
		return sb;
	}

	/// <summary>Appends the selected wood finish to the world-hover passive tooltip.</summary>
	public override PassiveTooltip GetPassiveTooltip(Collider hitCollider) {
		PassiveTooltip tooltip = base.GetPassiveTooltip(hitCollider);
		WoodFinishSpec spec = SelectedSpec;
		tooltip.Extended = $"<color={spec.HexColor}>{spec.Name}</color> (Scroll to cycle)";
		return tooltip;
	}

	/// <summary>Creates and populates the custom <see cref="WoodPanelSaveData"/> record.</summary>
	public override ThingSaveData SerializeSave() {
		ThingSaveData savedData = new WoodPanelSaveData();
		InitialiseSaveData(ref savedData);
		return savedData;
	}

	/// <summary>Writes the selected wood finish into <paramref name="savedData"/>.</summary>
	public override void InitialiseSaveData(ref ThingSaveData savedData) {
		base.InitialiseSaveData(ref savedData);
		if (savedData is WoodPanelSaveData panelData) {
			panelData.SelectedFinish = (byte)SelectedFinish;
		}
	}

	/// <summary>Restores the selected wood finish from saved world data and refreshes visuals.</summary>
	public override void DeserializeSave(ThingSaveData saveData) {
		base.DeserializeSave(saveData);
		if (saveData is WoodPanelSaveData panelData) {
			SelectedFinish = WoodFinishCatalog.Sanitize(panelData.SelectedFinish);
		} else {
			SelectedFinish = WoodFinishCatalog.DefaultFinish;
		}
		CozySurfaceMaterialApplier.ApplyWoodToPanels(this);
		ParentSlot?.RefreshQuantity();
	}

	/// <summary>Writes the selected wood finish to the late-join network stream.</summary>
	public override void SerializeOnJoin(RocketBinaryWriter writer) {
		base.SerializeOnJoin(writer);
		writer.WriteByte((byte)SelectedFinish);
	}

	public override void DeserializeOnJoin(RocketBinaryReader reader) {
		base.DeserializeOnJoin(reader);
		SelectedFinish = WoodFinishCatalog.Sanitize(reader.ReadByte());
		CozySurfaceMaterialApplier.ApplyWoodToPanels(this);
		ParentSlot?.RefreshQuantity();
	}
}

/// <summary>
/// XML save payload for <see cref="WoodPanelItem"/>, preserving the selected wood finish across saves.
/// Registered via <c>BoosterMod.AddSaveDataType&lt;WoodPanelSaveData&gt;()</c>.
/// </summary>
[XmlInclude(typeof(WoodPanelSaveData))]
public sealed class WoodPanelSaveData : StackableSaveData {
	[XmlElement]
	public byte SelectedFinish { get; set; } = (byte)WoodFinishCatalog.DefaultFinish;
}
