// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CozyLiving;

/// <summary>
/// Live WorldSpace tuner screen (Mode 0) for <see cref="RadioCircuitboard"/>:
/// header with status readout, slim signal gauge, transport/volume row, and station list.
/// </summary>
internal sealed class RadioLiveScreen {
	private IRadioLiveController _owner;
	private TextMeshProUGUI _statusLabel;
	private ScreenGauge _signalGauge;
	private Button _powerBtn;
	private TextMeshProUGUI _volumeLabel;
	private RectTransform _stationListContent;

	private int _lastStationSignature;
	private int _lastSelectedIndex = -2;

	/// <summary>Builds all live tuner widgets inside <paramref name="viewport"/>.</summary>
	public void Build(RectTransform viewport, IRadioLiveController owner, System.Action onConfigClicked = null) {
		_owner = owner;
		GameObject page = ScreenBuilder.CreatePage(viewport, "RadioLive", spacing: 6f);
		(GameObject headerRow, _) = ScreenBuilder.CreateHeader(page.transform, "RADIO");
		_statusLabel = MediaConfigHelper.CreateHeaderStatusLabel(headerRow.transform);
		if (onConfigClicked != null) {
			ScreenButtonBuilder.CreateCompactButton(headerRow.transform, "CONFIG", onConfigClicked, width: 66f, height: 24f, fontSize: 10.5f);
		}

		_signalGauge = ScreenDisplayBuilder.CreateGauge(page.transform, 0f, ScreenVariant.Neutral, thickness: 18f, initialLabel: "NO LOCK (0%)");
		BuildControlsRow(page.transform);
		(_, _stationListContent, _, _) = ScreenListBuilder.Create(page.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
	}

	/// <summary>Refreshes signal gauge, status readout, controls, and station rows.</summary>
	public void Refresh(
		RadioState state,
		float signalStrength01,
		int linkedSpeakerCount,
		bool featureEnabled,
		string statusNote
	) {
		if (_statusLabel == null) {
			return;
		}

		UpdateReadouts(state, signalStrength01, linkedSpeakerCount, featureEnabled, statusNote);
		UpdateControls(state);
		RebuildStationListIfChanged(state);
	}

	private void BuildControlsRow(Transform parent) {
		GameObject row = ScreenBuilder.CreateRow(parent, "ControlsRow", height: 32f, spacing: 5f);
		MediaConfigHelper.CreatePrevButton(row.transform, 32f, () => _owner.UiStepStation(-1));
		_powerBtn = ScreenButtonBuilder.Create(row.transform, "PLAY", () => _owner.UiToggleTuner(), height: 32f, width: 72f, ScreenVariant.Neutral);
		MediaConfigHelper.CreateNextButton(row.transform, 32f, () => _owner.UiStepStation(1));
		UiPrimitives.AddFlexSpacer(row.transform);
		MediaConfigHelper.CreateVolumeTag(row.transform, 32f);
		(_, _, _volumeLabel, _) = ScreenStepper.CreateInline(
			row.transform,
			"75%",
			() => _owner.UiAdjustVolume(-10),
			() => _owner.UiAdjustVolume(10),
			buttonWidth: 28f,
			height: 32f,
			fontSize: 13f,
			valueWidth: 38f
		);
	}

	private void UpdateReadouts(RadioState state, float signal01, int speakerCount, bool featureEnabled, string statusNote) {
		UiPrimitives.SetTextIfChanged(_statusLabel, ResolveStatusText(speakerCount, featureEnabled, statusNote));

		if (_signalGauge != null) {
			int pct = Mathf.RoundToInt(signal01 * 100f);
			_signalGauge.SetValue(signal01);
			_signalGauge.SetVariant(ResolveSignalVariant(pct, state.IsTunedOn));
			string lockText = pct >= 25 ? $"SIGNAL {pct}%" : $"NO LOCK ({pct}%)";
			UiPrimitives.SetTextIfChanged(_signalGauge.Label, lockText);
		}
	}

	private static string ResolveStatusText(int speakerCount, bool featureEnabled, string statusNote) {
		if (!featureEnabled) return "Disabled";
		if (!string.IsNullOrEmpty(statusNote)) return statusNote;
		return speakerCount == 0 ? "No speakers linked" : string.Empty;
	}

	private static ScreenVariant ResolveSignalVariant(int pct, bool active) {
		if (!active) return ScreenVariant.Neutral;
		if (pct >= 60) return ScreenVariant.Accent;
		return pct >= 25 ? ScreenVariant.Warning : ScreenVariant.Danger;
	}

	private void UpdateControls(RadioState state) {
		ScreenButtonBuilder.SetLabel(_powerBtn, state.IsTunedOn ? "STOP" : "PLAY");
		ScreenButtonBuilder.SetVariant(_powerBtn, state.IsTunedOn ? ScreenVariant.Accent : ScreenVariant.Neutral);
		UiPrimitives.SetTextIfChanged(_volumeLabel, $"{state.MasterVolume}%");
	}

	private void RebuildStationListIfChanged(RadioState state) {
		int total = state.TotalStationCount;
		int sig = ComputeStationSignature(state, total);
		if (sig == _lastStationSignature && state.StationIndex == _lastSelectedIndex) {
			return;
		}
		_lastStationSignature = sig;
		_lastSelectedIndex = state.StationIndex;

		UiPrimitives.ClearChildren(_stationListContent);
		for (int i = 0; i < total; i++) {
			int idx = i;
			RadioStationInfo st = state.GetStationAt(idx);
			Button row = ScreenListBuilder.CreateItem(_stationListContent, st.Name, () => _owner.UiSelectStation(idx), height: 28f);
			ScreenListBuilder.SetItemSelected(row, idx == state.StationIndex);
			ScreenListBuilder.AttachRightTag(row, st.Tag, idx == state.StationIndex);
		}
	}

	private static int ComputeStationSignature(RadioState state, int total) {
		unchecked {
			int h = total * 397;
			for (int i = 0; i < state.CustomStations.Count; i++) {
				h = (h * 31) ^ (state.CustomStations[i].Url?.GetHashCode() ?? 0);
			}
			return h;
		}
	}
}
