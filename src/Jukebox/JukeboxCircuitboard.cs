// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Xml.Serialization;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Runtime controller for Cozy Living's Jukebox Circuitboard: owns playlist/playback state,
/// delegates multi-speaker acoustics to <see cref="JukeboxPlaybackEngine"/>, renders WorldSpace
/// UI, and exposes thread-safe IC10 logic.
/// </summary>
public sealed class JukeboxCircuitboard : MediaCircuitboardBase {
	private const float UiRefreshIntervalSeconds = 0.25f;

	private readonly JukeboxPlaybackEngine _engine = new();
	private readonly JukeboxLiveScreen _liveScreen = new();
	private readonly JukeboxConfigScreen _configScreen = new();
	private readonly JukeboxLogicMailbox _logic = new();
	private readonly System.Random _rng = new();

	private float _nextUiRefreshTime;

	/// <summary>Current Jukebox state (playlist, linked speakers, transport, volume).</summary>
	public JukeboxState State { get; } = new();

	/// <inheritdoc />
	public override ThingSaveData CreateSaveData() => new JukeboxCircuitboardSaveData();

	/// <inheritdoc />
	public override void WriteSavePayload(ThingSaveData savedData) {
		if (savedData is JukeboxCircuitboardSaveData data) {
			data.JukeboxPayload = SerializePayload() ?? string.Empty;
		}
	}

	/// <inheritdoc />
	public override void ReadSavePayload(ThingSaveData saveData) {
		if (saveData is JukeboxCircuitboardSaveData data) {
			DeserializePayload(data.JukeboxPayload);
		}
	}

	/// <inheritdoc />
	public override bool CanReadLogic(LogicType logicType) => JukeboxLogicMailbox.IsSupported(logicType);

	/// <inheritdoc />
	public override bool CanWriteLogic(LogicType logicType) => JukeboxLogicMailbox.IsSupported(logicType);

	/// <inheritdoc />
	public override double GetLogicValue(LogicType logicType) => JukeboxLogicMailbox.ReadValue(State, logicType);

	/// <inheritdoc />
	public override bool SetLogicValue(LogicType logicType, double value) => _logic.EnqueueWrite(logicType, value);

	/// <inheritdoc />
	public override string SerializePayload() => State.Serialize(Time.unscaledTime);

	/// <inheritdoc />
	public override void DeserializePayload(string payload) {
		State.Deserialize(payload, Time.unscaledTime);
		RefreshScreensAfterUpdate();
	}

	/// <summary>Applies a state payload received over the network (server relays to peers).</summary>
	public void ApplyNetworkPayload(string payload, long senderId) {
		if (!State.Deserialize(payload, Time.unscaledTime)) {
			return;
		}
		if (IsAuthoritativeHost) {
			BroadcastState(excludeClientId: senderId);
		}
		RefreshScreensAfterUpdate();
	}

	internal void UiTogglePlayPause() {
		if (!JukeboxConfig.IsFeatureEnabled) return;
		if (State.IsPlaying && !State.IsPaused) State.Pause(Time.unscaledTime);
		else State.Play(Time.unscaledTime);
		CommitAndBroadcast();
	}

	internal void UiStop() {
		State.Stop();
		CommitAndBroadcast();
	}

	internal void UiNext() {
		State.AdvanceNext(Time.unscaledTime, _rng, manualSkip: true);
		CommitAndBroadcast();
	}

	internal void UiPrevious() {
		State.AdvancePrevious(Time.unscaledTime);
		CommitAndBroadcast();
	}

	internal void UiSelectTrack(int index) {
		if (!JukeboxConfig.IsFeatureEnabled) return;
		State.Play(Time.unscaledTime, index);
		CommitAndBroadcast();
	}

	internal void UiToggleShuffle() {
		State.Shuffle = !State.Shuffle;
		CommitAndBroadcast();
	}

	internal void UiCycleRepeat() {
		State.RepeatMode = (JukeboxRepeatMode)(((int)State.RepeatMode + 1) % 3);
		CommitAndBroadcast();
	}

	internal void UiAdjustVolume(int delta) {
		State.MasterVolume = Mathf.Clamp(State.MasterVolume + delta, 0, 100);
		CommitAndBroadcast();
	}

	internal void UiToggleSpeaker(long speakerId) {
		State.ToggleSpeaker(speakerId);
		CommitAndBroadcast();
	}

	internal void UiAddServerTrack(MusicTrackMetadata track) {
		if (State.AddTrack(track.Hash, track.DisplayName)) {
			CommitAndBroadcast();
		}
	}

	internal void UiUploadAndAddLocalTrack(MusicTrackMetadata track) {
		if (!MusicTransferService.QueueUploadToServer(track.Hash, out string status)) {
			SetTransientStatus(status ?? "Upload blocked.", 5f);
			return;
		}
		if (!string.IsNullOrEmpty(status)) {
			SetTransientStatus(status, 5f);
		}
		if (State.AddTrack(track.Hash, track.DisplayName)) {
			CommitAndBroadcast();
		}
	}

	internal void UiRemoveTrackAt(int index) {
		if (State.RemoveTrackAt(index)) {
			CommitAndBroadcast();
		}
	}

	internal static void UiRescanLibrary() => JukeboxPlaybackEngine.RescanAndPushCatalog();

	internal static MusicTrackMetadata[] GetServerTracks() => MusicDiskStore.SnapshotServerCatalog();

	internal static MusicTrackMetadata[] GetLocalTracks() => MusicDiskStore.SnapshotLocalLibrary();

	internal void UiClearPlaylist() {
		State.Playlist.Clear();
		State.CurrentIndex = -1;
		State.Stop();
		CommitAndBroadcast();
	}

	/// <inheritdoc />
	protected override void BuildMainScreen(RectTransform viewport) => _liveScreen.Build(viewport, this);

	/// <inheritdoc />
	protected override void BuildConfigScreen(RectTransform viewport) => _configScreen.Build(viewport, this);

	/// <inheritdoc />
	protected override void OnBoardReady() {
		MusicDiskStore.OnCatalogChanged -= HandleCatalogChanged;
		MusicDiskStore.OnCatalogChanged += HandleCatalogChanged;
		MusicTransferService.EnsureInitialized();
		RefreshScreensAfterUpdate();
	}

	/// <inheritdoc />
	protected override void OnModeChanged(bool isNormal) {
		if (!isNormal) {
			MusicDiskStore.ScanLocalFolder();
			_configScreen.Refresh();
		} else {
			RefreshLiveUi(null);
		}
	}

	/// <inheritdoc />
	protected override void OnDestroy() {
		MusicDiskStore.OnCatalogChanged -= HandleCatalogChanged;
		_engine.ReleaseAll();
		base.OnDestroy();
	}

	/// <inheritdoc />
	protected override void BroadcastState(long excludeClientId = -1) {
		if (Board != null) {
			JukeboxPlaybackEngine.BroadcastState(Board.ReferenceId, SerializePayload(), excludeClientId);
		}
	}

	/// <inheritdoc />
	protected override void RefreshLiveScreen(string statusNote) => RefreshLiveUi(null, statusNote);

	/// <inheritdoc />
	protected override void RefreshConfigScreen() => _configScreen.Refresh();

	private void Update() {
		if (_logic.FlushToState(State, Time.unscaledTime)) {
			CommitAndBroadcast();
		}

		AudioClip activeClip = _engine.Tick(HostConsole, State, out string engineStatus, out bool finished);
		if (finished) {
			HandleTrackFinished();
		}

		if (Time.unscaledTime >= _nextUiRefreshTime && IsScreenVisibleToPlayer()) {
			_nextUiRefreshTime = Time.unscaledTime + UiRefreshIntervalSeconds;
			RefreshLiveUi(activeClip, ResolveStatusNote(engineStatus));
		}
	}

	private void HandleTrackFinished() {
		if (!IsAuthoritativeHost) {
			return;
		}
		State.AdvanceNext(Time.unscaledTime, _rng, manualSkip: false);
		CommitAndBroadcast();
	}

	private void RefreshLiveUi(AudioClip activeClip, string statusNote = null) {
		float elapsed = State.ComputeElapsedSeconds(Time.unscaledTime);
		float duration = activeClip != null ? activeClip.length : 0f;
		_liveScreen.Refresh(State, elapsed, duration, _engine.ActiveSpeakerCount, JukeboxConfig.IsFeatureEnabled, statusNote);
	}

	private void HandleCatalogChanged() {
		if (!IsNormalMode && ScreensBuilt) {
			_configScreen.Refresh();
		}
	}
}

/// <summary>
/// Save data for Cozy Living's Jukebox Circuitboard, preserving playlist, linked speakers,
/// volume, repeat/shuffle settings, and playback state across world reloads.
/// </summary>
[XmlInclude(typeof(JukeboxCircuitboardSaveData))]
public sealed class JukeboxCircuitboardSaveData : CircuitboardSaveData {
	/// <summary>Serialised <see cref="JukeboxState"/> payload.</summary>
	[XmlElement]
	public string JukeboxPayload { get; set; } = string.Empty;
}
