// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;

namespace CozyLiving;

/// <summary>
/// Data-adapter binding <see cref="StreamConfigScreen"/> to <see cref="RadioCircuitboard"/>.
/// </summary>
internal static class RadioConfigHelper {
	/// <summary>Creates a <see cref="StreamConfigScreen"/> configured for <paramref name="owner"/>.</summary>
	public static StreamConfigScreen CreateConfigScreen(RadioCircuitboard owner) => new(new StreamConfigDescriptor {
		PageName = "RadioConfig",
		HeaderTitle = "RADIO",
		SpeakersTabLabel = "SPEAKERS",
		CustomDisabledHint = "Custom URLs disabled by server.",
		GetSpeakers = () => owner.BuildSpeakerRows(owner.State.LinkedSpeakerIds),
		OnSpeakerClicked = row => owner.UiToggleSpeaker(row.ReferenceId),
		GetDishMetrics = () => MediaConfigHelper.GetDishMetrics(owner.BestDishName, owner.SignalStrength),
		CanAddCustomUrls = () => RadioConfig.CanLocalUserAddCustomUrls,
		GetCustomHint = () => $"{owner.State.CustomStations.Count}/{RadioState.MaxCustomStations} custom",
		GetCustomNames = () => GetCustomStationNames(owner),
		AddUrlPromptTitle = "Add Radio URL",
		AddUrlPlaceholder = "https://example.com/stream.mp3",
		OnAddCustomUrl = owner.UiAddCustomStation,
		OnRemoveCustom = owner.UiRemoveCustomStation
	});

	private static List<string> GetCustomStationNames(RadioCircuitboard owner) {
		List<RadioStationInfo> list = owner.State.CustomStations;
		List<string> names = new(list.Count);
		for (int i = 0; i < list.Count; i++) {
			names.Add(list[i].Name);
		}
		return names;
	}
}
