// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Stationeers.MediaKit;

namespace CozyLiving;

/// <summary>
/// Data-adapter and URL validation helper binding <see cref="StreamConfigScreen"/> to <see cref="TvCircuitboard"/>.
/// </summary>
internal static class TvConfigHelper {
	/// <summary>Creates a <see cref="StreamConfigScreen"/> configured for <paramref name="owner"/>.</summary>
	public static StreamConfigScreen CreateConfigScreen(TvCircuitboard owner) => new(new StreamConfigDescriptor {
		PageName = "TvConfig",
		HeaderTitle = "TV",
		SpeakersTabLabel = "SPEAKERS",
		CustomDisabledHint = "Custom URLs disabled by server.",
		GetSpeakers = () => owner.BuildSpeakerRows(owner.State.LinkedSpeakerIds),
		OnSpeakerClicked = row => owner.UiToggleSpeaker(row.ReferenceId),
		GetDishMetrics = () => MediaConfigHelper.GetDishMetrics(owner.BestDishName, owner.SignalStrength),
		CanAddCustomUrls = () => TvConfig.CanLocalUserAddCustomUrls,
		GetCustomHint = () => $"{owner.State.CustomChannels.Count}/{TvState.MaxCustomChannels} custom",
		GetCustomNames = () => GetCustomChannelNames(owner),
		AddUrlPromptTitle = "Add TV URL",
		AddUrlPlaceholder = "https://example.com/stream.mp4",
		OnAddCustomUrl = owner.UiAddCustomChannel,
		OnRemoveCustom = owner.UiRemoveCustomChannel
	});

	/// <summary>Validates a user-entered TV stream URL against active server domain policies and derives a display label.</summary>
	public static bool TryValidateCustomUrl(string rawUrl, out string cleanUrl, out string label, out string error) {
		label = null;
		if (!PublicUrlValidator.TryValidateUrl(rawUrl, TvConfig.EffectiveAllowedDomains, TvConfig.EffectiveBlockedDomains, out cleanUrl, out error)) {
			return false;
		}
		label = MediaConfigHelper.DeriveLabelFromUrl(cleanUrl, "Custom TV");
		return true;
	}

	/// <summary>Strips any custom TV channels that violate the active server domain allowlist or denylist.</summary>
	public static void SanitizeCustomChannels(TvState target) {
		for (int i = target.CustomChannels.Count - 1; i >= 0; i--) {
			if (!PublicUrlValidator.TryValidateUrl(
				target.CustomChannels[i].Url,
				TvConfig.EffectiveAllowedDomains,
				TvConfig.EffectiveBlockedDomains,
				out _,
				out _
			)) {
				target.CustomChannels.RemoveAt(i);
			}
		}
	}

	private static List<string> GetCustomChannelNames(TvCircuitboard owner) {
		List<TvChannelInfo> list = owner.State.CustomChannels;
		List<string> names = new(list.Count);
		for (int i = 0; i < list.Count; i++) {
			names.Add(list[i].Name);
		}
		return names;
	}
}
