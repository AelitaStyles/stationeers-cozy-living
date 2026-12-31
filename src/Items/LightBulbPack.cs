// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Text;
using System.Xml.Serialization;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Util;
using Objects.Items;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Consumable pack of replacement lightbulbs or fluorescent/LED tubes with selectable colour temperature.
/// Scroll while held (or right-click) to cycle the Kelvin preset; left-click on a compatible light fixture fits one lamp.
/// </summary>
public sealed class LightBulbPack : Consumable, IScrollCycleItem {
	/// <summary>Default number of lamps per freshly crafted pack.</summary>
	public const int DefaultPackCapacity = 10;

	/// <summary>Fixture form factor this pack fits (<see cref="LightFixtureKind.Bulb"/> or <see cref="LightFixtureKind.Tube"/>).</summary>
	public LightFixtureKind PackKind = LightFixtureKind.Bulb;

	/// <summary>Currently selected colour temperature preset for the next fitted lamp.</summary>
	public BulbTemperature SelectedTemperature = BulbTemperatureCatalog.DefaultPackSelection;

	/// <summary>Returns the specification for the currently selected colour temperature.</summary>
	public BulbTemperatureSpec SelectedSpec => BulbTemperatureCatalog.GetSpec(SelectedTemperature);

	/// <summary>Initialises renderer property dictionaries and applies the packaging label material.</summary>
	public override void Awake() {
		base.Awake();
		if (!GameManager.IsBatchMode) {
			PrefabRegistryHelper.EnsureRendererPropertyDictionaries(this);
			BulbPackLabelMaterials.ApplyToPack(this);
		}
	}

	/// <summary>Applies any pending network selection once the pack finishes loading on clients.</summary>
	public override void OnFinishedLoad() {
		base.OnFinishedLoad();
		LightBulbStateRegistry.ConsumePendingPackSelection(this);
	}

	/// <summary>Clears any pending network selection when the pack is destroyed.</summary>
	public override void OnDestroy() {
		LightBulbStateRegistry.RemovePack(ReferenceId);
		base.OnDestroy();
	}

	/// <summary>Cycles the selected colour temperature on secondary use (Shift reverses direction).</summary>
	public override DelayedActionInstance OnUseSecondary(bool doAction = false, float actionCompletedRatio = 1f) {
		if (!doAction) {
			return null;
		}

		bool reverse = !GameManager.IsBatchMode && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
		CycleSelectedTemperature(reverse ? -1 : 1);
		return null;
	}

	/// <inheritdoc />
	public void OnScrollCycle(int delta) => CycleSelectedTemperature(delta);

	/// <summary>
	/// Advances or reverses the pack's selected colour temperature by <paramref name="delta"/> steps,
	/// plays the click feedback locally, and syncs to multiplayer peers.
	/// </summary>
	public void CycleSelectedTemperature(int delta) {
		BulbTemperature next = BulbTemperatureCatalog.Cycle(SelectedTemperature, delta);
		SetSelectedTemperature(next, broadcast: true);

		if (!GameManager.IsBatchMode && IsAudible()) {
			PlayPooledAudioSound(this, Defines.Sounds.SwitchOn, Vector3.zero, 0.35f);
		}
	}

	/// <summary>
	/// Updates the pack's selected colour temperature, refreshes its inventory display,
	/// and optionally synchronises the change to multiplayer peers.
	/// </summary>
	public void SetSelectedTemperature(BulbTemperature temperature, bool broadcast) {
		BulbTemperature sanitized = BulbTemperatureCatalog.SanitizePackSelection((byte)temperature);
		if (SelectedTemperature == sanitized) {
			return;
		}

		SelectedTemperature = sanitized;
		BulbPackLabelMaterials.ApplyToPack(this);
		ParentSlot?.RefreshQuantity();

		if (broadcast && (NetworkManager.IsServer || NetworkManager.IsClient)) {
			new BulbPackSelectMessage(ReferenceId, (byte)SelectedTemperature).SendToPeers();
		}
	}

	/// <summary>Returns the remaining lamp count alongside the short Kelvin tag for inventory slots.</summary>
	public override string GetQuantityText() {
		int remaining = Mathf.CeilToInt(Quantity);
		return $"{remaining} ({SelectedSpec.ShortTag})";
	}

	/// <summary>Appends the selected colour temperature and cycling hint to the extended item description.</summary>
	public override StringBuilder GetExtendedText() {
		StringBuilder sb = base.GetExtendedText();
		BulbTemperatureSpec spec = SelectedSpec;
		sb.AppendLine($"Selected: <color={spec.HexColor}>{spec.DisplayLabel}</color>");
		sb.AppendLine("Scroll to cycle.");
		return sb;
	}

	/// <summary>Appends the selected colour temperature to the world-hover passive tooltip.</summary>
	public override PassiveTooltip GetPassiveTooltip(Collider hitCollider) {
		PassiveTooltip tooltip = base.GetPassiveTooltip(hitCollider);
		BulbTemperatureSpec spec = SelectedSpec;
		tooltip.Extended = $"<color={spec.HexColor}>{spec.DisplayLabel}</color> (Scroll to cycle)";
		return tooltip;
	}

	/// <summary>Creates and populates the custom <see cref="LightBulbPackSaveData"/> record.</summary>
	public override ThingSaveData SerializeSave() {
		ThingSaveData savedData = new LightBulbPackSaveData();
		InitialiseSaveData(ref savedData);
		return savedData;
	}

	/// <summary>Writes the selected colour temperature into <paramref name="savedData"/>.</summary>
	public override void InitialiseSaveData(ref ThingSaveData savedData) {
		base.InitialiseSaveData(ref savedData);
		if (savedData is LightBulbPackSaveData packData) {
			packData.SelectedTemperature = (byte)SelectedTemperature;
		}
	}

	/// <summary>Restores the selected colour temperature from saved world data and refreshes visuals.</summary>
	public override void DeserializeSave(ThingSaveData saveData) {
		base.DeserializeSave(saveData);
		if (saveData is LightBulbPackSaveData packData) {
			SelectedTemperature = BulbTemperatureCatalog.SanitizePackSelection(packData.SelectedTemperature);
		} else {
			SelectedTemperature = BulbTemperatureCatalog.DefaultPackSelection;
		}
		BulbPackLabelMaterials.ApplyToPack(this);
		ParentSlot?.RefreshQuantity();
	}

	/// <summary>Writes the selected colour temperature to the late-join network stream.</summary>
	public override void SerializeOnJoin(RocketBinaryWriter writer) {
		base.SerializeOnJoin(writer);
		writer.WriteByte((byte)SelectedTemperature);
	}

	public override void DeserializeOnJoin(RocketBinaryReader reader) {
		base.DeserializeOnJoin(reader);
		SelectedTemperature = BulbTemperatureCatalog.SanitizePackSelection(reader.ReadByte());
		BulbPackLabelMaterials.ApplyToPack(this);
		ParentSlot?.RefreshQuantity();
	}
}

/// <summary>
/// Persists a <see cref="LightBulbPack"/>'s remaining charge count and selected colour temperature.
/// Registered with <c>BoosterMod.AddSaveDataType&lt;LightBulbPackSaveData&gt;()</c> in <c>Awake()</c>.
/// </summary>
[XmlInclude(typeof(LightBulbPackSaveData))]
public sealed class LightBulbPackSaveData : ConsumableSaveData {
	/// <summary>Serialised <see cref="BulbTemperature"/> byte currently selected on the pack.</summary>
	[XmlElement]
	public byte SelectedTemperature { get; set; }
}
