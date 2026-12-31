// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CozyLiving;

/// <summary>
/// Shared data-adapter types, UI helpers, and satellite dish telemetry formatters for media screens.
/// </summary>
internal static class MediaConfigHelper {
	/// <summary>Creates a stretched vertical-layout container filling <paramref name="parent"/>.</summary>
	public static GameObject CreateStretchedColumn(RectTransform parent, string name, float spacing, int padding) =>
		ScreenLayoutBuilder.CreateVerticalView(parent, name, new RectOffset(padding, padding, padding, padding), spacing);

	/// <summary>Adds a centred empty-state message inside a config scroll list.</summary>
	public static void AddEmptyListState(Transform listContent, string message) =>
		ScreenListBuilder.CreateEmptyState(listContent, message, minHeight: 64f);

	/// <summary>Creates a bold single-line ellipsised label inside a horizontal row.</summary>
	public static TextMeshProUGUI CreateSingleLineTitle(Transform row, string text, float fontSize, float height) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(row, text, fontSize, ScreenTheme.TextPrimary, FontStyles.Bold);
		label.enableWordWrapping = false;
		label.overflowMode = TextOverflowModes.Ellipsis;
		UiPrimitives.SetFixedHeight(label, height, flexibleWidth: 1f);
		return label;
	}

	/// <summary>Creates a right-aligned single-line status label inside a screen header row.</summary>
	public static TextMeshProUGUI CreateHeaderStatusLabel(Transform headerRow) {
		TextMeshProUGUI label = UiPrimitives.CreateLabel(headerRow, string.Empty, 12f, ScreenTheme.TextMuted);
		label.alignment = TextAlignmentOptions.MidlineRight;
		label.enableWordWrapping = false;
		label.overflowMode = TextOverflowModes.Ellipsis;
		UiPrimitives.SetFixedHeight(label, 28f, flexibleWidth: 1f);
		return label;
	}

	/// <summary>Creates a compact vector left-chevron button inside a transport row.</summary>
	public static void CreatePrevButton(Transform row, float size, Action onClick) =>
		ScreenButtonBuilder.CreateIconButton(row, "Prev", ScreenAssets.ChevronLeft, onClick, size: size);

	/// <summary>Creates a compact vector right-chevron button inside a transport row.</summary>
	public static void CreateNextButton(Transform row, float size, Action onClick) =>
		ScreenButtonBuilder.CreateIconButton(row, "Next", ScreenAssets.ChevronRight, onClick, size: size);

	/// <summary>Creates a right-aligned <c>VOL</c> tag for transport/volume rows.</summary>
	public static void CreateVolumeTag(Transform row, float height) {
		TextMeshProUGUI tag = UiPrimitives.CreateLabel(row, "VOL", 11f, ScreenTheme.TextMuted);
		tag.alignment = TextAlignmentOptions.MidlineRight;
		UiPrimitives.SetFixedSize(tag, 28f, height);
	}
	/// <summary>Row view-model representing a Passive Speaker on the hosting Console's data network.</summary>
	public readonly struct SpeakerRow {
		/// <summary>Speaker <c>ReferenceId</c>.</summary>
		public readonly long ReferenceId;

		/// <summary>Speaker display name.</summary>
		public readonly string DisplayName;

		/// <summary><c>true</c> when this speaker is currently linked to the circuitboard.</summary>
		public readonly bool Linked;

		/// <summary>Creates a speaker row view-model.</summary>
		public SpeakerRow(long referenceId, string displayName, bool linked) {
			ReferenceId = referenceId;
			DisplayName = displayName;
			Linked = linked;
		}
	}

	/// <summary>Returns the target callsign hint for the satellite config tab.</summary>
	public static string GetDishHint() =>
		$"Target: {GeostationarySatellite.Callsign}";

	/// <summary>Formats satellite alignment telemetry rows matching Stationeers Satellite Dish Horizontal/Vertical dials.</summary>
	public static (string Label, string Value)[] GetDishMetrics(string bestDishName, float signalStrength) => [
		("Horizontal", $"{GeostationarySatellite.AzimuthDegrees:0.#} deg"),
		("Vertical", $"{GeostationarySatellite.VerticalDegrees:0.#} deg"),
		("Cone", $"+/- {GeostationarySatellite.LockConeDegrees:0.#} deg"),
		("Dish", bestDishName ?? "None"),
		("Signal", $"{Mathf.RoundToInt(signalStrength * 100f)}%")
	];

	/// <summary>Derives a sanitised display label from <paramref name="url"/>'s host, or returns <paramref name="fallback"/>.</summary>
	public static string DeriveLabelFromUrl(string url, string fallback) {
		if (Uri.TryCreate(url, UriKind.Absolute, out Uri uri) && !string.IsNullOrEmpty(uri.Host)) {
			return MusicFormatValidator.SanitizeDisplayName(uri.Host);
		}
		return fallback;
	}
}
