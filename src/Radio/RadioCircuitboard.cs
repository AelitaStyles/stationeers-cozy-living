// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Xml.Serialization;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Stationeers.MediaKit;
using Stationeers.ModKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Runtime controller for Cozy Living's Satellite Radio Circuitboard: owns tuned station state,
/// delegates geostationary dish lock and live audio streaming to <see cref="RadioPlaybackEngine"/>,
/// renders WorldSpace UI, and exposes thread-safe IC10 logic.
/// </summary>
public sealed class RadioCircuitboard : MediaCircuitboardBase, IRadioLiveController {
	private const float UiRefreshIntervalSeconds = 0.25f;

	private readonly RadioPlaybackEngine _engine = new();
	private readonly RadioLiveScreen _liveScreen = new();
	private readonly SatelliteMediaLogicMailbox _logic = new(minSetting: 0);
	private StreamConfigScreen _configScreen;

	private float _nextUiRefreshTime;

	/// <summary>Current Radio state (station index, custom URLs, linked speakers, power, volume).</summary>
	public RadioState State { get; } = new();

	/// <summary>Latest geostationary satellite lock signal strength (0..1).</summary>
	public float SignalStrength => _engine.SignalStrength;

	/// <summary>Name of the best-aimed powered dish on the network, or <c>null</c>.</summary>
	public string BestDishName => _engine.BestDishName;

	/// <inheritdoc />
	public override ThingSaveData CreateSaveData() => new RadioCircuitboardSaveData();

	/// <inheritdoc />
	public override void WriteSavePayload(ThingSaveData savedData) {
		if (savedData is RadioCircuitboardSaveData data) {
			data.RadioPayload = SerializePayload() ?? string.Empty;
		}
	}

	/// <inheritdoc />
	public override void ReadSavePayload(ThingSaveData saveData) {
		if (saveData is RadioCircuitboardSaveData data) {
			DeserializePayload(data.RadioPayload);
		}
	}

	/// <inheritdoc />
	public override bool CanReadLogic(LogicType logicType) => SatelliteMediaLogicMailbox.CanRead(logicType);

	/// <inheritdoc />
	public override bool CanWriteLogic(LogicType logicType) => SatelliteMediaLogicMailbox.CanWrite(logicType);

	/// <inheritdoc />
	public override double GetLogicValue(LogicType logicType) =>
		SatelliteMediaLogicMailbox.ReadValue(logicType, State.IsTunedOn, State.StationIndex, State.MasterVolume, _engine.SignalStrength);

	/// <inheritdoc />
	public override bool SetLogicValue(LogicType logicType, double value) => _logic.EnqueueWrite(logicType, value);

	/// <inheritdoc />
	public override string SerializePayload() => State.Serialize();

	/// <inheritdoc />
	public override void DeserializePayload(string payload) {
		State.Deserialize(payload, allowCustomStations: true);
		RefreshScreensAfterUpdate();
	}

	/// <summary>Applies a state payload received over the network (server enforces custom-URL policy and relays).</summary>
	public void ApplyNetworkPayload(string payload, long senderId) {
		bool allowCustom = !IsAuthoritativeHost
			|| RadioConfig.IsConnectionAllowedCustomUrls(senderId);

		if (!State.Deserialize(
			payload,
			allowCustom,
			RadioConfig.EffectiveAllowedDomains,
			RadioConfig.EffectiveBlockedDomains)) {
			return;
		}

		if (IsAuthoritativeHost) {
			BroadcastState(excludeClientId: senderId);
		}
		RefreshScreensAfterUpdate();
	}

	public void UiToggleTuner() {
		if (!RadioConfig.IsFeatureEnabled) return;
		State.IsTunedOn = !State.IsTunedOn;
		CommitAndBroadcast();
	}

	public void UiStepStation(int delta) {
		State.StepStation(delta);
		CommitAndBroadcast();
	}

	public void UiSelectStation(int index) {
		if (!RadioConfig.IsFeatureEnabled || index < 0 || index >= State.TotalStationCount) return;
		State.StationIndex = index;
		State.IsTunedOn = true;
		CommitAndBroadcast();
	}

	public void UiAdjustVolume(int delta) {
		State.MasterVolume = Mathf.Clamp(State.MasterVolume + delta, 0, 100);
		CommitAndBroadcast();
	}

	internal void UiToggleSpeaker(long speakerId) {
		State.ToggleSpeaker(speakerId);
		CommitAndBroadcast();
	}

	internal void UiAddCustomStation(string rawUrl) {
		if (!RadioConfig.CanLocalUserAddCustomUrls) {
			SetTransientStatus("Custom URLs disabled by server.", 5f);
			return;
		}

		if (!PublicUrlValidator.TryValidateUrl(
			rawUrl,
			RadioConfig.EffectiveAllowedDomains,
			RadioConfig.EffectiveBlockedDomains,
			out string normalized,
			out string error)) {
			SetTransientStatus(error ?? "Invalid URL.", 5f);
			return;
		}

		string label = MediaConfigHelper.DeriveLabelFromUrl(normalized, "Custom Radio");
		if (State.AddCustomStation(label, normalized)) {
			State.StationIndex = State.TotalStationCount - 1;
			CommitAndBroadcast();
		}
	}

	internal void UiRemoveCustomStation(int customIndex) {
		if (State.RemoveCustomStationAt(customIndex)) {
			CommitAndBroadcast();
		}
	}

	/// <inheritdoc />
	protected override void BuildMainScreen(RectTransform viewport) => _liveScreen.Build(viewport, this);

	/// <inheritdoc />
	protected override void BuildConfigScreen(RectTransform viewport) {
		_configScreen = RadioConfigHelper.CreateConfigScreen(this);
		_configScreen.Build(viewport);
	}

	/// <inheritdoc />
	protected override void OnBoardReady() {
		GeostationarySatellite.EnsureInitializedForWorld();
		RefreshScreensAfterUpdate();
	}

	/// <inheritdoc />
	protected override void OnModeChanged(bool isNormal) {
		if (!isNormal) _configScreen?.Refresh();
		else RefreshLiveScreen(null);
	}

	/// <inheritdoc />
	protected override void OnDestroy() {
		_engine.ReleaseAll();
		base.OnDestroy();
	}

	/// <inheritdoc />
	protected override void BroadcastState(long excludeClientId = -1) {
		if (Board != null) {
			RadioPlaybackEngine.BroadcastState(Board.ReferenceId, SerializePayload(), excludeClientId);
		}
	}

	/// <inheritdoc />
	protected override void RefreshLiveScreen(string statusNote) =>
		_liveScreen.Refresh(State, _engine.SignalStrength, _engine.ActiveSpeakerCount, RadioConfig.IsFeatureEnabled, statusNote);

	/// <inheritdoc />
	protected override void RefreshConfigScreen() => _configScreen?.Refresh();

	private void Update() {
		if (FlushLogicToState()) {
			CommitAndBroadcast();
		}

		string engineStatus = _engine.Tick(HostConsole, State);
		if (Time.unscaledTime >= _nextUiRefreshTime && IsScreenVisibleToPlayer()) {
			_nextUiRefreshTime = Time.unscaledTime + UiRefreshIntervalSeconds;
			RefreshLiveScreen(ResolveStatusNote(engineStatus));
		}
	}

	private bool FlushLogicToState() {
		if (!_logic.TryTakePending(out int onOff, out int idx, out int vol)) {
			return false;
		}
		bool changed = false;
		if (onOff >= 0) {
			bool nextOn = onOff > 0;
			if (State.IsTunedOn != nextOn) {
				State.IsTunedOn = nextOn;
				changed = true;
			}
		}
		if (idx >= 0 && idx < State.TotalStationCount && State.StationIndex != idx) {
			State.StationIndex = idx;
			changed = true;
		}
		if (vol >= 0 && State.MasterVolume != vol) {
			State.MasterVolume = vol;
			changed = true;
		}
		return changed;
	}
}

/// <summary>
/// Save data for Cozy Living's Radio Circuitboard, preserving tuned station, custom URLs,
/// linked speakers, and master volume across world reloads.
/// </summary>
[XmlInclude(typeof(RadioCircuitboardSaveData))]
public sealed class RadioCircuitboardSaveData : CircuitboardSaveData {
	/// <summary>Serialised <see cref="RadioState"/> payload.</summary>
	[XmlElement]
	public string RadioPayload { get; set; } = string.Empty;
}
