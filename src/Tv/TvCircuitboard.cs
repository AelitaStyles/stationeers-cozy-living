// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Xml.Serialization;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Runtime controller attached to <c>CircuitboardTv</c>. Coordinates geostationary satellite
/// dish lock, 480p video playback, multi-speaker audio routing, Live/Config screens,
/// IC10 logic hooks, and multiplayer state synchronisation.
/// </summary>
public sealed class TvCircuitboard : MediaCircuitboardBase, ITvLiveController {
	private const float UiRefreshIntervalSeconds = 0.12f;

	private readonly TvPlaybackEngine _engine = new();
	private readonly SatelliteMediaLogicMailbox _logic = new(minSetting: 1);
	private readonly TvLiveScreen _liveScreen = new();
	private StreamConfigScreen _configScreen;

	private float _nextUiRefreshTime;

	/// <summary>Current persisted TV state.</summary>
	public TvState State { get; } = new();

	/// <summary>Latest satellite signal strength (0..1).</summary>
	public float SignalStrength => _engine.SignalStrength;

	/// <summary>Name of the closest-aligned powered satellite dish, or <c>null</c>.</summary>
	public string BestDishName => _engine.BestDishName;

	/// <inheritdoc />
	protected override bool MainFullBleed => true;

	/// <inheritdoc />
	public override ThingSaveData CreateSaveData() => new TvCircuitboardSaveData();

	/// <inheritdoc />
	public override void WriteSavePayload(ThingSaveData savedData) {
		if (savedData is TvCircuitboardSaveData data) {
			data.TvPayload = SerializePayload() ?? string.Empty;
		}
	}

	/// <inheritdoc />
	public override void ReadSavePayload(ThingSaveData saveData) {
		if (saveData is TvCircuitboardSaveData data) {
			DeserializePayload(data.TvPayload);
		}
	}

	/// <inheritdoc />
	public override bool CanReadLogic(LogicType logicType) => SatelliteMediaLogicMailbox.CanRead(logicType);

	/// <inheritdoc />
	public override bool CanWriteLogic(LogicType logicType) => SatelliteMediaLogicMailbox.CanWrite(logicType);

	/// <inheritdoc />
	public override double GetLogicValue(LogicType logicType) =>
		SatelliteMediaLogicMailbox.ReadValue(
			logicType,
			State.IsPlaying,
			State.GetSelectedOneBasedIndex(),
			State.Volume,
			_engine.SignalStrength,
			signalDecimals: 1
		);

	/// <inheritdoc />
	public override bool SetLogicValue(LogicType logicType, double value) => _logic.EnqueueWrite(logicType, value);

	/// <inheritdoc />
	public override string SerializePayload() => State.SerializeJson();

	/// <inheritdoc />
	public override void DeserializePayload(string payload) {
		State.DeserializeJson(payload);
		RefreshScreensAfterUpdate();
	}

	/// <summary>Applies a remote multiplayer state update after server policy validation.</summary>
	public void ApplyRemoteState(string payloadJson, long senderClientId) {
		if (NetworkManager.IsServer) {
			TvState incoming = new();
			if (!incoming.DeserializeJson(payloadJson)) {
				return;
			}
			if (incoming.CustomChannels.Count > 0 && !TvConfig.IsConnectionAllowedCustomUrls(senderClientId)) {
				incoming.CustomChannels.Clear();
			}
			TvConfigHelper.SanitizeCustomChannels(incoming);
			State.DeserializeJson(incoming.SerializeJson());
			BroadcastState(excludeClientId: senderClientId);
		} else if (!State.DeserializeJson(payloadJson)) {
			return;
		}
		RefreshScreensAfterUpdate();
	}

	/// <summary>Toggles TV playback from the Live screen.</summary>
	public void UiTogglePlay() {
		if (!TvConfig.IsFeatureEnabled) {
			return;
		}
		State.IsPlaying = !State.IsPlaying;
		CommitAndBroadcast();
	}

	/// <summary>Steps to the previous or next channel from the Live screen.</summary>
	public void UiStepChannel(int delta) {
		State.StepChannel(delta);
		CommitAndBroadcast();
	}

	/// <summary>Selects a channel from the Live screen channel drawer.</summary>
	public void UiSelectChannel(string channelId) {
		if (!TvConfig.IsFeatureEnabled) {
			return;
		}
		State.SelectedChannelId = channelId;
		State.IsPlaying = true;
		CommitAndBroadcast();
	}

	/// <summary>Adjusts master TV volume by <paramref name="delta"/> percentage points.</summary>
	public void UiAdjustVolume(int delta) {
		State.Volume = Mathf.Clamp(State.Volume + delta, 0, 100);
		CommitAndBroadcast();
	}

	/// <summary>Toggles a linked <see cref="PassiveSpeaker"/> from the Config screen.</summary>
	public void UiToggleSpeaker(long speakerRefId) {
		State.ToggleSpeaker(speakerRefId);
		CommitAndBroadcast();
	}

	/// <summary>Validates and adds a custom video stream URL from the Config modal.</summary>
	public void UiAddCustomChannel(string rawUrl) {
		if (!TvConfig.CanLocalUserAddCustomUrls) {
			SetTransientStatus("Custom URLs disabled by server.", 4f);
			return;
		}
		if (State.CustomChannels.Count >= TvState.MaxCustomChannels) {
			SetTransientStatus("Custom channel list is full.", 4f);
			return;
		}
		if (!TvConfigHelper.TryValidateCustomUrl(rawUrl, out string clean, out string label, out string error)) {
			SetTransientStatus(error ?? "Invalid URL.", 4f);
			return;
		}
		if (State.AddCustomChannel(label, clean)) {
			CommitAndBroadcast();
		}
	}

	/// <summary>Removes a custom TV channel by index.</summary>
	public void UiRemoveCustomChannel(int index) {
		if (State.RemoveCustomChannelAt(index)) {
			CommitAndBroadcast();
		}
	}

	/// <inheritdoc />
	protected override void BuildMainScreen(RectTransform viewport) => _liveScreen.Build(viewport, this);

	/// <inheritdoc />
	protected override void BuildConfigScreen(RectTransform viewport) {
		_configScreen = TvConfigHelper.CreateConfigScreen(this);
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
			TvPlaybackEngine.BroadcastState(Board.ReferenceId, SerializePayload(), excludeClientId);
		}
	}

	/// <inheritdoc />
	protected override void RefreshLiveScreen(string statusNote) =>
		_liveScreen.Refresh(
			State,
			_engine.VideoTexture,
			_engine.IsVideoPlaying,
			_engine.VideoAspectRatio,
			_engine.SignalStrength,
			TvConfig.IsFeatureEnabled,
			statusNote
		);

	/// <inheritdoc />
	protected override void RefreshConfigScreen() => _configScreen?.Refresh();

	private void Update() {
		if (FlushLogicToState()) {
			CommitAndBroadcast();
		}

		bool screenVisible = IsScreenVisibleToPlayer();
		string engineStatus = _engine.Tick(HostConsole, State, screenVisible);
		if (Time.unscaledTime >= _nextUiRefreshTime && screenVisible) {
			_nextUiRefreshTime = Time.unscaledTime + UiRefreshIntervalSeconds;
			RefreshLiveScreen(ResolveStatusNote(engineStatus));
		}
	}

	private bool FlushLogicToState() {
		if (!_logic.TryTakePending(out int play, out int chIdx, out int vol)) {
			return false;
		}
		bool changed = false;
		if (play >= 0) {
			bool next = play == 1;
			if (State.IsPlaying != next) {
				State.IsPlaying = next;
				changed = true;
			}
		}
		if (chIdx >= 1) {
			string before = State.SelectedChannelId;
			State.SelectByOneBasedIndex(chIdx);
			if (!string.Equals(before, State.SelectedChannelId, StringComparison.Ordinal)) {
				changed = true;
			}
		}
		if (vol >= 0 && State.Volume != vol) {
			State.Volume = vol;
			changed = true;
		}
		return changed;
	}
}

/// <summary>
/// Custom <see cref="CircuitboardSaveData"/> persisting <see cref="TvCircuitboard"/> channel selection,
/// playback state, linked speaker, and custom channel URLs.
/// </summary>
[XmlInclude(typeof(TvCircuitboardSaveData))]
public sealed class TvCircuitboardSaveData : CircuitboardSaveData {
	/// <summary>Serialised <see cref="TvState"/> payload.</summary>
	[XmlElement]
	public string TvPayload { get; set; } = string.Empty;
}
