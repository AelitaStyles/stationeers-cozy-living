// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects.Electrical;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CozyLiving;

/// <summary>
/// Data-Disk configuration screen (Mode 1) for <see cref="JukeboxCircuitboard"/>.
/// </summary>
internal sealed class JukeboxConfigScreen {
	private const int TabSpeakers = 0;
	private const int TabLibrary = 1;

	private JukeboxCircuitboard _owner;
	private ScreenTabBar _tabBar;
	private TextMeshProUGUI _hintLabel;
	private RectTransform _listContent;

	/// <summary>Builds the tabbed config UI inside <paramref name="viewport"/>.</summary>
	public void Build(RectTransform viewport, JukeboxCircuitboard owner) {
		_owner = owner;
		GameObject page = ScreenBuilder.CreatePage(viewport, "JukeboxConfig", spacing: 6f);
		(GameObject headerRow, _) = ScreenBuilder.CreateHeader(page.transform, "JUKEBOX");

		_tabBar = ScreenTabBar.Create(
			headerRow.transform,
			new[] { "SPEAKERS", "LIBRARY", "PLAYLIST" },
			onSelected: _ => Refresh(),
			height: 26f,
			tabWidth: 72f
		);

		_hintLabel = ScreenDisplayBuilder.CreateWrappedText(page.transform, string.Empty, ScreenTheme.TextMuted, 12f);
		UiPrimitives.SetFixedHeight(_hintLabel, 18f, flexibleWidth: 1f);

		(_, _listContent, _, _) = ScreenListBuilder.Create(page.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
	}

	/// <summary>Rebuilds the active config tab's contents from live network and library state.</summary>
	public void Refresh() {
		if (_listContent == null || _owner == null) {
			return;
		}
		UiPrimitives.ClearChildren(_listContent);

		int activeTab = _tabBar?.SelectedIndex ?? TabSpeakers;
		if (activeTab == TabSpeakers) PopulateSpeakersTab();
		else if (activeTab == TabLibrary) JukeboxLibraryTabBuilder.Populate(_owner, _hintLabel, _listContent, Refresh);
		else PopulatePlaylistTab();
	}

	private void PopulateSpeakersTab() {
		List<PassiveSpeaker> speakers = _owner.FindNetworkSpeakers();
		UiPrimitives.SetTextIfChanged(_hintLabel, $"{_owner.State.LinkedSpeakerIds.Count} linked");

		if (speakers.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(_listContent, "No speakers on network.", ScreenTheme.TextMuted, 13f);
			return;
		}

		for (int i = 0; i < speakers.Count; i++) {
			long id = speakers[i].ReferenceId;
			bool linked = _owner.State.LinkedSpeakerIds.Contains(id);
			Button item = ScreenListBuilder.CreateItem(_listContent, speakers[i].DisplayName, () => {
				_owner.UiToggleSpeaker(id);
				Refresh();
			}, height: 30f);
			ScreenListBuilder.SetItemSelected(item, linked);
		}
	}

	private void PopulatePlaylistTab() {
		JukeboxState state = _owner.State;
		UiPrimitives.SetTextIfChanged(_hintLabel, $"{state.Playlist.Count}/{JukeboxState.MaxPlaylistTracks} tracks");
		if (state.Playlist.Count == 0) {
			ScreenDisplayBuilder.CreateWrappedText(_listContent, "Playlist is empty.", ScreenTheme.TextMuted, 13f);
			return;
		}

		ScreenButtonBuilder.Create(_listContent, "CLEAR PLAYLIST", () => {
			_owner.UiClearPlaylist();
			Refresh();
		}, height: 28f, variant: ScreenVariant.Danger);

		for (int i = 0; i < state.Playlist.Count; i++) {
			int idx = i;
			ScreenListBuilder.CreateItem(_listContent, $"X  {idx + 1}. {state.Playlist[idx].DisplayName}", () => {
				_owner.UiRemoveTrackAt(idx);
				Refresh();
			}, height: 28f);
		}
	}
}

/// <summary>
/// Builds the Library tab contents for <see cref="JukeboxConfigScreen"/>.
/// </summary>
internal static class JukeboxLibraryTabBuilder {
	/// <summary>Populates server and local custom music groups into <paramref name="listContent"/>.</summary>
	public static void Populate(
		JukeboxCircuitboard owner,
		TextMeshProUGUI hintLabel,
		RectTransform listContent,
		Action refresh
	) {
		if (!JukeboxConfig.IsFeatureEnabled) {
			UiPrimitives.SetTextIfChanged(hintLabel, "Disabled by server.");
			return;
		}

		int maxMb = JukeboxConfig.EffectiveMaxUploadBytes / (1024 * 1024);
		string policyText = JukeboxConfig.CanLocalUserUpload
			? $"Max file size: {maxMb} MB"
			: "Uploads disabled";
		UiPrimitives.SetTextIfChanged(hintLabel, policyText);

		ScreenButtonBuilder.Create(listContent, "RESCAN", () => {
			JukeboxCircuitboard.UiRescanLibrary();
			refresh();
		}, height: 28f, variant: ScreenVariant.Neutral);

		PopulateTrackGroup(owner, listContent, refresh, "SERVER LIBRARY", JukeboxCircuitboard.GetServerTracks(), "+ ", isUpload: false);
		if (JukeboxConfig.CanLocalUserUpload) {
			PopulateTrackGroup(owner, listContent, refresh, "LOCAL MUSIC", JukeboxCircuitboard.GetLocalTracks(), "^ ", isUpload: true);
		}
	}

	private static void PopulateTrackGroup(
		JukeboxCircuitboard owner,
		RectTransform listContent,
		Action refresh,
		string heading,
		MusicTrackMetadata[] tracks,
		string prefix,
		bool isUpload
	) {
		ScreenBuilder.CreateSectionHeader(listContent, $"{heading} ({tracks.Length})");
		if (tracks.Length == 0) {
			string emptyMsg = isUpload
				? $"Place .ogg or .mp3 files in {JukeboxConfig.GetCustomMusicDirectory()}."
				: "No tracks in server library.";
			ScreenDisplayBuilder.CreateWrappedText(listContent, emptyMsg, ScreenTheme.TextMuted, 12f);
			return;
		}

		for (int i = 0; i < tracks.Length; i++) {
			MusicTrackMetadata track = tracks[i];
			Button btn = ScreenListBuilder.CreateItem(listContent, $"{prefix}{track.DisplayName}", () => {
				if (isUpload) owner.UiUploadAndAddLocalTrack(track);
				else owner.UiAddServerTrack(track);
				refresh();
			}, height: 28f);
			ScreenListBuilder.AttachRightTag(btn, FormatSize(track.ByteLength), selected: false);
		}
	}

	private static string FormatSize(int bytes) {
		float mb = bytes / (1024f * 1024f);
		return mb >= 1f ? $"{mb:0.0} MB" : $"{bytes / 1024} KB";
	}
}
