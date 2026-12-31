// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CozyLiving;

/// <summary>
/// Configuration descriptor binding <see cref="StreamConfigScreen"/> to a satellite-backed
/// media circuitboard (Radio or TV).
/// </summary>
internal sealed class StreamConfigDescriptor {
	/// <summary>GameObject name for the root config page.</summary>
	public string PageName { get; set; }

	/// <summary>Header text displayed at the top of the config screen.</summary>
	public string HeaderTitle { get; set; }

	/// <summary>Label for the first (speakers) tab.</summary>
	public string SpeakersTabLabel { get; set; }

	/// <summary>Hint text shown when custom URLs are disabled by server policy.</summary>
	public string CustomDisabledHint { get; set; }

	/// <summary>Returns the current speaker rows and hint line.</summary>
	public Func<(List<MediaConfigHelper.SpeakerRow> Rows, string Hint)> GetSpeakers { get; set; }

	/// <summary>Invoked when a speaker row is clicked.</summary>
	public Action<MediaConfigHelper.SpeakerRow> OnSpeakerClicked { get; set; }

	/// <summary>Returns formatted satellite dish telemetry rows.</summary>
	public Func<(string Label, string Value)[]> GetDishMetrics { get; set; }

	/// <summary>Returns whether the local player may add custom stream URLs.</summary>
	public Func<bool> CanAddCustomUrls { get; set; }

	/// <summary>Returns the custom-URL tab hint line.</summary>
	public Func<string> GetCustomHint { get; set; }

	/// <summary>Returns display names of configured custom streams.</summary>
	public Func<List<string>> GetCustomNames { get; set; }

	/// <summary>Optional external prompt callback override (e.g. Bureaucracy host dialog). When null, uses built-in diegetic <see cref="ScreenDialogOverlay"/>.</summary>
	public Action<Action> PromptForCustomUrl { get; set; }

	/// <summary>Title for the built-in diegetic custom-URL prompt.</summary>
	public string AddUrlPromptTitle { get; set; } = "Add Stream URL";

	/// <summary>Placeholder hint for the built-in diegetic custom-URL prompt.</summary>
	public string AddUrlPlaceholder { get; set; } = "https://example.com/stream";

	/// <summary>Callback invoked when the user submits a custom URL via the built-in diegetic prompt.</summary>
	public Action<string> OnAddCustomUrl { get; set; }

	/// <summary>Removes a custom stream by zero-based index.</summary>
	public Action<int> OnRemoveCustom { get; set; }
}

/// <summary>
/// Shared Data-Disk configuration screen (Mode 1) for satellite-backed media circuitboards
/// (<see cref="RadioCircuitboard"/> and <see cref="TvCircuitboard"/>): tabs for Passive Speaker
/// linking, Geostationary Dish alignment readout, and Custom Stream URLs.
/// </summary>
internal sealed class StreamConfigScreen {
	private enum ConfigTab {
		Speakers = 0,
		Dish = 1,
		Custom = 2
	}

	private readonly StreamConfigDescriptor _descriptor;
	private ScreenTabBar _tabBar;
	private TextMeshProUGUI _hintLabel;
	private RectTransform _listContent;
	private ScreenDialogOverlay _dialog;

	/// <summary>Creates a tabbed stream config screen backed by <paramref name="descriptor"/>.</summary>
	public StreamConfigScreen(StreamConfigDescriptor descriptor) {
		_descriptor = descriptor;
	}

	/// <summary>Builds the tabbed config UI inside <paramref name="viewport"/>.</summary>
	public void Build(RectTransform viewport, Action onBackClicked = null) {
		(_tabBar, _hintLabel, _listContent, _dialog) = StreamConfigScreenBuilder.Build(
			viewport,
			_descriptor,
			onBackClicked,
			Refresh
		);
	}

	/// <summary>Rebuilds the active config tab's contents.</summary>
	public void Refresh() {
		if (_listContent == null) {
			return;
		}
		UiPrimitives.ClearChildren(_listContent);

		ConfigTab activeTab = (ConfigTab)(_tabBar?.SelectedIndex ?? 0);
		if (activeTab == ConfigTab.Speakers) {
			PopulateSpeakersTab();
		} else if (activeTab == ConfigTab.Dish) {
			PopulateDishTab();
		} else {
			PopulateCustomTab();
		}
	}

	private void PopulateSpeakersTab() {
		var (rows, hint) = _descriptor.GetSpeakers();
		UiPrimitives.SetTextIfChanged(_hintLabel, hint);

		if (rows.Count == 0) {
			MediaConfigHelper.AddEmptyListState(_listContent, "No speakers on network.");
			return;
		}

		for (int i = 0; i < rows.Count; i++) {
			MediaConfigHelper.SpeakerRow row = rows[i];
			Button item = ScreenListBuilder.CreateItem(_listContent, row.DisplayName, () => {
				_descriptor.OnSpeakerClicked(row);
				Refresh();
			}, height: 30f);
			ScreenListBuilder.SetItemSelected(item, row.Linked);
		}
	}

	private void PopulateDishTab() {
		UiPrimitives.SetTextIfChanged(_hintLabel, MediaConfigHelper.GetDishHint());
		(string Label, string Value)[] metrics = _descriptor.GetDishMetrics();
		for (int i = 0; i < metrics.Length; i++) {
			ScreenDisplayBuilder.CreateMetricRow(_listContent, metrics[i].Label, metrics[i].Value);
		}
	}

	private void PopulateCustomTab() {
		if (!_descriptor.CanAddCustomUrls()) {
			UiPrimitives.SetTextIfChanged(_hintLabel, _descriptor.CustomDisabledHint);
			return;
		}

		UiPrimitives.SetTextIfChanged(_hintLabel, _descriptor.GetCustomHint());
		ScreenButtonBuilder.Create(
			_listContent,
			"+ ADD URL",
			OnAddUrlClicked,
			height: 30f,
			variant: ScreenVariant.Accent
		);

		List<string> names = _descriptor.GetCustomNames();
		for (int i = 0; i < names.Count; i++) {
			int idx = i;
			ScreenListBuilder.CreateItem(_listContent, $"X  {names[idx]}", () => {
				_descriptor.OnRemoveCustom(idx);
				Refresh();
			}, height: 28f);
		}
	}

	private void OnAddUrlClicked() {
		if (_descriptor.PromptForCustomUrl != null) {
			_descriptor.PromptForCustomUrl(Refresh);
			return;
		}
		StreamConfigScreenBuilder.ShowAddUrlPrompt(_dialog, _descriptor, Refresh);
	}
}

/// <summary>Builds layout chrome and diegetic URL prompts for <see cref="StreamConfigScreen"/>.</summary>
internal static class StreamConfigScreenBuilder {
	public static (ScreenTabBar TabBar, TextMeshProUGUI HintLabel, RectTransform ListContent, ScreenDialogOverlay Dialog) Build(
		RectTransform viewport,
		StreamConfigDescriptor descriptor,
		Action onBackClicked,
		Action onRefresh
	) {
		GameObject page = ScreenBuilder.CreatePage(viewport, descriptor.PageName, spacing: 6f);
		(GameObject headerRow, _) = ScreenBuilder.CreateHeader(page.transform, descriptor.HeaderTitle);

		if (onBackClicked != null) {
			ScreenButtonBuilder.CreateCompactButton(headerRow.transform, "BACK", onBackClicked, width: 54f, height: 24f, fontSize: 10.5f, variant: ScreenVariant.Light);
		}

		ScreenTabBar tabBar = ScreenTabBar.Create(
			headerRow.transform,
			new[] { descriptor.SpeakersTabLabel, "DISH", "URLS" },
			onSelected: _ => onRefresh(),
			height: 26f,
			tabWidth: 72f
		);

		TextMeshProUGUI hintLabel = ScreenDisplayBuilder.CreateWrappedText(page.transform, string.Empty, ScreenTheme.TextMuted, 12f);
		UiPrimitives.SetFixedHeight(hintLabel, 18f, flexibleWidth: 1f);

		(_, RectTransform listContent, _, _) = ScreenListBuilder.Create(page.transform, height: -1f, showFrame: true, autoHideStepButtons: true);
		ScreenDialogOverlay dialog = ScreenDialogOverlay.Create(viewport);
		return (tabBar, hintLabel, listContent, dialog);
	}

	public static void ShowAddUrlPrompt(ScreenDialogOverlay dialog, StreamConfigDescriptor descriptor, Action onChanged) {
		dialog?.ShowPrompt(
			descriptor.AddUrlPromptTitle,
			descriptor.AddUrlPlaceholder,
			"https://",
			rawUrl => {
				descriptor.OnAddCustomUrl?.Invoke(rawUrl);
				onChanged?.Invoke();
			},
			confirmLabel: "ADD",
			characterLimit: Stationeers.MediaKit.PublicUrlValidator.MaxUrlLength
		);
	}
}
