// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CozyLiving;

/// <summary>
/// Live WorldSpace screen (Mode 0) for <see cref="JukeboxCircuitboard"/>.
/// </summary>
internal sealed class JukeboxLiveScreen {
	private JukeboxCircuitboard _owner;
	private TextMeshProUGUI _statusLabel;
	private ScreenGauge _progressGauge;
	private Button _playPauseBtn;
	private Button _shuffleBtn;
	private Button _repeatBtn;
	private TextMeshProUGUI _volumeLabel;
	private RectTransform _playlistContent;

	private int _lastPlaylistHash;
	private int _lastSelectedIndex = -2;

	/// <summary>Builds all live screen controls inside <paramref name="viewport"/>.</summary>
	public void Build(RectTransform viewport, JukeboxCircuitboard owner) {
		_owner = owner;
		GameObject page = ScreenBuilder.CreatePage(viewport, "JukeboxLive", spacing: 6f);
		(GameObject headerRow, _) = ScreenBuilder.CreateHeader(page.transform, "JUKEBOX");
		_statusLabel = MediaConfigHelper.CreateHeaderStatusLabel(headerRow.transform);

		_progressGauge = ScreenDisplayBuilder.CreateGauge(page.transform, 0f, ScreenVariant.Accent, thickness: 18f, initialLabel: "0:00 / 0:00");
		BuildTransportRow(page.transform);
		BuildOptionsAndVolumeRow(page.transform);
		(_, _playlistContent, _, _) = ScreenListBuilder.Create(page.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
	}

	/// <summary>Refreshes dynamic readouts, transport highlights, and playlist rows.</summary>
	public void Refresh(JukeboxState state, float elapsedSeconds, float durationSeconds, int linkedSpeakerCount, bool featureEnabled, string statusNote) {
		if (_statusLabel == null) {
			return;
		}

		UpdateReadouts(elapsedSeconds, durationSeconds, linkedSpeakerCount, featureEnabled, statusNote);
		UpdateButtonStates(state);
		RebuildPlaylistIfChanged(state);
	}

	private void BuildTransportRow(Transform parent) {
		GameObject row = ScreenBuilder.CreateRow(parent, "TransportRow", height: 32f, spacing: 5f);
		MediaConfigHelper.CreatePrevButton(row.transform, 32f, () => _owner.UiPrevious());
		_playPauseBtn = ScreenButtonBuilder.Create(row.transform, "PLAY", () => _owner.UiTogglePlayPause(), height: 32f, width: 92f, ScreenVariant.Neutral);
		ScreenButtonBuilder.Create(row.transform, "STOP", () => _owner.UiStop(), height: 32f, width: 68f, ScreenVariant.Neutral);
		MediaConfigHelper.CreateNextButton(row.transform, 32f, () => _owner.UiNext());
	}

	private void BuildOptionsAndVolumeRow(Transform parent) {
		GameObject row = ScreenBuilder.CreateRow(parent, "OptionsRow", height: 28f, spacing: 5f);
		_shuffleBtn = ScreenButtonBuilder.Create(row.transform, "SHUF", () => _owner.UiToggleShuffle(), height: 28f, width: 62f);
		_repeatBtn = ScreenButtonBuilder.Create(row.transform, "REP: ALL", () => _owner.UiCycleRepeat(), height: 28f, width: 88f);
		UiPrimitives.AddFlexSpacer(row.transform);
		MediaConfigHelper.CreateVolumeTag(row.transform, 28f);
		(_, _, _volumeLabel, _) = ScreenStepper.CreateInline(
			row.transform,
			"75%",
			() => _owner.UiAdjustVolume(-10),
			() => _owner.UiAdjustVolume(10),
			buttonWidth: 28f,
			height: 28f,
			fontSize: 13f,
			valueWidth: 38f
		);
	}

	private void UpdateReadouts(float elapsedSeconds, float durationSeconds, int linkedSpeakerCount, bool featureEnabled, string statusNote) {
		UiPrimitives.SetTextIfChanged(_statusLabel, ResolveStatus(linkedSpeakerCount, featureEnabled, statusNote));

		if (_progressGauge != null) {
			float ratio = durationSeconds > 0.1f ? Mathf.Clamp01(elapsedSeconds / durationSeconds) : 0f;
			_progressGauge.SetValue(ratio);
			string timeText = durationSeconds > 0.1f ? $"{FormatTime(elapsedSeconds)} / {FormatTime(durationSeconds)}" : FormatTime(elapsedSeconds);
			UiPrimitives.SetTextIfChanged(_progressGauge.Label, timeText);
		}
	}

	private void UpdateButtonStates(JukeboxState state) {
		bool playingActive = state.IsPlaying && !state.IsPaused;
		ScreenButtonBuilder.SetLabel(_playPauseBtn, playingActive ? "PAUSE" : "PLAY");
		ScreenButtonBuilder.SetVariant(_playPauseBtn, playingActive ? ScreenVariant.Accent : ScreenVariant.Neutral);
		ScreenButtonBuilder.SetVariant(_shuffleBtn, state.Shuffle ? ScreenVariant.Accent : ScreenVariant.Neutral);

		string repText = state.RepeatMode switch {
			JukeboxRepeatMode.Off => "REP: OFF",
			JukeboxRepeatMode.One => "REP: ONE",
			_ => "REP: ALL"
		};
		ScreenButtonBuilder.SetLabel(_repeatBtn, repText);
		ScreenButtonBuilder.SetVariant(_repeatBtn, state.RepeatMode == JukeboxRepeatMode.Off ? ScreenVariant.Neutral : ScreenVariant.Accent);
		UiPrimitives.SetTextIfChanged(_volumeLabel, $"{state.MasterVolume}%");
	}

	private void RebuildPlaylistIfChanged(JukeboxState state) {
		int hash = ComputePlaylistSignature(state);
		if (hash == _lastPlaylistHash && state.CurrentIndex == _lastSelectedIndex) {
			return;
		}
		_lastPlaylistHash = hash;
		_lastSelectedIndex = state.CurrentIndex;

		UiPrimitives.ClearChildren(_playlistContent);
		if (state.Playlist.Count == 0) {
			ScreenListBuilder.CreateEmptyState(_playlistContent, "Empty playlist.");
			return;
		}

		for (int i = 0; i < state.Playlist.Count; i++) {
			int idx = i;
			Button row = ScreenListBuilder.CreateItem(_playlistContent, $"{idx + 1}. {state.Playlist[idx].DisplayName}", () => _owner.UiSelectTrack(idx), height: 28f);
			ScreenListBuilder.SetItemSelected(row, idx == state.CurrentIndex);
		}
	}

	private static int ComputePlaylistSignature(JukeboxState state) {
		unchecked {
			int h = state.Playlist.Count * 397;
			for (int i = 0; i < state.Playlist.Count; i++) {
				h = (h * 31) ^ (state.Playlist[i].Hash?.GetHashCode() ?? 0);
			}
			return h;
		}
	}

	private static string ResolveStatus(int linkedSpeakerCount, bool featureEnabled, string statusNote) {
		if (!featureEnabled) return "Disabled";
		if (!string.IsNullOrEmpty(statusNote)) return statusNote;
		return linkedSpeakerCount == 0 ? "No speakers linked" : string.Empty;
	}

	private static string FormatTime(float seconds) => Stationeers.ModKit.UnitFormatting.FormatDuration(Mathf.Max(0f, seconds));
}
