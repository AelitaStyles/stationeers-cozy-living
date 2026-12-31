// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CozyLiving;

/// <summary>
/// Translucent click-to-toggle overlay toolbar and expandable channel drawer for <see cref="TvLiveScreen"/>.
/// </summary>
internal sealed class TvLiveOverlay {
	private static readonly Color OverlayBg = new(0.06f, 0.06f, 0.06f, 0.88f);
	private const float BottomBarHeight = 72f;

	private ITvLiveController _owner;
	private System.Action _onConfigClicked;
	private GameObject _root;
	private GameObject _channelDrawer;
	private RectTransform _channelListContent;
	private TextMeshProUGUI _channelLabel;
	private TextMeshProUGUI _statusLabel;
	private Button _playBtn;
	private TextMeshProUGUI _volumeLabel;

	private bool _pinned;
	private bool _drawerOpen;
	private int _lastChannelSignature;
	private string _lastSelectedId;

	/// <summary>Builds the translucent overlay toolbar and channel drawer inside <paramref name="stage"/>.</summary>
	public void Build(RectTransform stage, ITvLiveController owner, System.Action onConfigClicked = null) {
		_owner = owner;
		_onConfigClicked = onConfigClicked;
		_root = new GameObject("TvOverlay", typeof(RectTransform));
		RectTransform rootRt = _root.GetComponent<RectTransform>();
		rootRt.SetParent(stage, worldPositionStays: false);
		rootRt.anchorMin = Vector2.zero;
		rootRt.anchorMax = Vector2.one;
		rootRt.offsetMin = Vector2.zero;
		rootRt.offsetMax = Vector2.zero;

		BuildChannelDrawer(rootRt);
		BuildBottomBar(rootRt);
	}

	/// <summary>Toggles overlay visibility when the player clicks the TV screen.</summary>
	public void TogglePinned() {
		_pinned = !_pinned;
		if (!_pinned && _drawerOpen) {
			_drawerOpen = false;
			_channelDrawer?.SetActive(false);
		}
	}

	/// <summary>Updates overlay visibility, text labels, and channel drawer items.</summary>
	public void Refresh(TvState state, bool isVideoPlaying, float signal01, bool featureEnabled, string statusNote) {
		bool visible = ShouldShowOverlay(state.IsPlaying, isVideoPlaying, featureEnabled);
		if (_root != null && _root.activeSelf != visible) {
			_root.SetActive(visible);
		}
		if (!visible) {
			return;
		}

		TvChannelInfo selected = state.ResolveSelectedChannel();
		UiPrimitives.SetTextIfChanged(_channelLabel, selected.Name);
		UiPrimitives.SetTextIfChanged(_statusLabel, FormatStatus(state.IsPlaying, featureEnabled, signal01, statusNote));
		ScreenButtonBuilder.SetLabel(_playBtn, state.IsPlaying ? "STOP" : "PLAY");
		ScreenButtonBuilder.SetVariant(_playBtn, state.IsPlaying ? ScreenVariant.Accent : ScreenVariant.Neutral);
		UiPrimitives.SetTextIfChanged(_volumeLabel, $"{state.Volume}%");

		if (_drawerOpen) {
			RefreshChannelDrawer(state);
		}
	}

	private bool ShouldShowOverlay(bool isPlaying, bool isVideoPlaying, bool featureEnabled) =>
		_pinned || _drawerOpen || !isPlaying || !isVideoPlaying || !featureEnabled;

	private void BuildChannelDrawer(RectTransform overlayRoot) {
		_channelDrawer = new GameObject("TvChannelDrawer", typeof(RectTransform), typeof(Image));
		RectTransform rt = _channelDrawer.GetComponent<RectTransform>();
		rt.SetParent(overlayRoot, worldPositionStays: false);
		rt.anchorMin = new Vector2(0f, 0f);
		rt.anchorMax = new Vector2(1f, 1f);
		rt.offsetMin = new Vector2(8f, BottomBarHeight + 8f);
		rt.offsetMax = new Vector2(-8f, -8f);
		_channelDrawer.GetComponent<Image>().color = OverlayBg;

		GameObject inner = MediaConfigHelper.CreateStretchedColumn(rt, "ChannelListPage", spacing: 4f, padding: 8);
		ScreenBuilder.CreateHeader(inner.transform, "CHANNELS");
		(_, _channelListContent, _, _) = ScreenListBuilder.Create(inner.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		_channelDrawer.SetActive(false);
	}

	private void BuildBottomBar(RectTransform overlayRoot) {
		GameObject bar = new("TvBottomBar", typeof(RectTransform), typeof(Image));
		RectTransform rt = bar.GetComponent<RectTransform>();
		rt.SetParent(overlayRoot, worldPositionStays: false);
		rt.anchorMin = new Vector2(0f, 0f);
		rt.anchorMax = new Vector2(1f, 0f);
		rt.pivot = new Vector2(0.5f, 0f);
		rt.offsetMin = Vector2.zero;
		rt.offsetMax = new Vector2(0f, BottomBarHeight);
		bar.GetComponent<Image>().color = OverlayBg;

		GameObject inner = MediaConfigHelper.CreateStretchedColumn(rt, "TvBottomBarInner", spacing: 6f, padding: 8);

		GameObject infoRow = ScreenBuilder.CreateRow(inner.transform, "InfoRow", height: 20f, spacing: 8f);
		_channelLabel = MediaConfigHelper.CreateSingleLineTitle(infoRow.transform, "TV", 13f, 20f);

		_statusLabel = MediaConfigHelper.CreateHeaderStatusLabel(infoRow.transform);
		UiPrimitives.SetFixedHeight(_statusLabel, 20f, flexibleWidth: 0f);

		GameObject btnRow = ScreenBuilder.CreateRow(inner.transform, "ControlsRow", height: 30f, spacing: 4f);
		MediaConfigHelper.CreatePrevButton(btnRow.transform, 30f, () => _owner.UiStepChannel(-1));
		MediaConfigHelper.CreateNextButton(btnRow.transform, 30f, () => _owner.UiStepChannel(1));
		ScreenButtonBuilder.Create(btnRow.transform, "LIST", ToggleDrawer, height: 30f, width: 48f);
		if (_onConfigClicked != null) {
			ScreenButtonBuilder.Create(btnRow.transform, "CFG", () => _onConfigClicked?.Invoke(), height: 30f, width: 46f);
		}
		_playBtn = ScreenButtonBuilder.Create(btnRow.transform, "PLAY", () => _owner.UiTogglePlay(), height: 30f, width: 56f, variant: ScreenVariant.Neutral);

		UiPrimitives.AddFlexSpacer(btnRow.transform);
		(_, _, _volumeLabel, _) = ScreenStepper.CreateInline(
			btnRow.transform,
			"80%",
			() => _owner.UiAdjustVolume(-10),
			() => _owner.UiAdjustVolume(10),
			buttonWidth: 28f,
			height: 30f,
			fontSize: 12f,
			valueWidth: 36f
		);
	}

	private void RefreshChannelDrawer(TvState state) {
		List<TvChannelInfo> all = state.BuildAllChannels();
		int sig = ComputeChannelSignature(all);
		if (sig == _lastChannelSignature && state.SelectedChannelId == _lastSelectedId) {
			return;
		}
		_lastChannelSignature = sig;
		_lastSelectedId = state.SelectedChannelId;

		UiPrimitives.ClearChildren(_channelListContent);
		for (int i = 0; i < all.Count; i++) {
			TvChannelInfo ch = all[i];
			bool selected = ch.Id == state.SelectedChannelId;
			Button item = ScreenListBuilder.CreateItem(_channelListContent, ch.Name, () => {
				_owner.UiSelectChannel(ch.Id);
				_drawerOpen = false;
				_channelDrawer.SetActive(false);
			}, height: 28f);
			ScreenListBuilder.SetItemSelected(item, selected);
		}
	}

	private static int ComputeChannelSignature(List<TvChannelInfo> all) {
		unchecked {
			int h = all.Count * 397;
			for (int i = 0; i < all.Count; i++) {
				h = (h * 31) ^ (all[i].Url?.GetHashCode() ?? 0);
			}
			return h;
		}
	}

	private void ToggleDrawer() {
		_drawerOpen = !_drawerOpen;
		if (_channelDrawer != null) {
			_channelDrawer.SetActive(_drawerOpen);
		}
		if (_drawerOpen) {
			_pinned = true;
			_lastChannelSignature = 0;
			_lastSelectedId = null;
		}
	}

	private static string FormatStatus(bool isPlaying, bool featureEnabled, float signal01, string statusNote) {
		if (!featureEnabled) return "Disabled";
		int pct = Mathf.RoundToInt(signal01 * 100f);
		if (!string.IsNullOrWhiteSpace(statusNote)) return $"{statusNote} ({pct}%)";
		return isPlaying ? $"{pct}%" : "Standby";
	}
}
