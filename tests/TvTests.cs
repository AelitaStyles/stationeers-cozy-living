// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Stationeers.MediaKit;
using Stationeers.ModKit;
using Xunit;

namespace CozyLiving.Tests;

public sealed class TvTests {
	[Fact]
	public void PresetCatalog_ContainsVerifiedHttpsChannels() {
		Assert.Equal(8, TvPresetCatalogue.Presets.Count);

		HashSet<string> ids = new(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < TvPresetCatalogue.Presets.Count; i++) {
			TvChannelInfo ch = TvPresetCatalogue.Presets[i];
			Assert.True(ids.Add(ch.Id), $"Duplicate preset ID: {ch.Id}");
			Assert.True(ch.IsPreset);
			Assert.StartsWith("https://", ch.Url, StringComparison.Ordinal);
			Assert.True(PublicUrlValidator.TryValidateUrl(ch.Url, string.Empty, string.Empty, out _, out string err), err);
		}
	}

	[Fact]
	public void ParseM3uChannels_ExtractsNamedStreamsAndSkipsPrivateUrls() {
		const string sample = """
			#EXTM3U
			#EXTINF:-1,Community Broadcast
			https://tv.votvbroadcast.com/votv_sfw.mp4
			#EXTINF:-1,Local Private Blocked
			http://127.0.0.1:8080/secret.m3u8
			https://example.com/live/stream.m3u8
			""";

		List<TvChannelInfo> channels = TvPresetCatalogue.ParseM3uChannels(sample, "pack0");
		Assert.Equal(2, channels.Count);
		Assert.Equal("Community Broadcast", channels[0].Name);
		Assert.Equal("https://tv.votvbroadcast.com/votv_sfw.mp4", channels[0].Url);
		Assert.Equal("pack0:0", channels[0].Id);
		Assert.True(channels[0].IsPreset);
		Assert.Equal("Channel 2", channels[1].Name);
		Assert.Equal("https://example.com/live/stream.m3u8", channels[1].Url);
	}

	[Fact]
	public void TvState_RoundTripsAllFieldsAndCustomChannels() {
		TvState original = new() {
			IsPlaying = true,
			Volume = 65,
			SelectedChannelId = "custom:0"
		};
		original.ToggleSpeaker(987654321L);
		original.ToggleSpeaker(123456789L);
		original.CustomChannels.Add(new TvChannelInfo("custom:0", "Archive Apollo", "https://archive.org/download/apollo11/moon.mp4", false));

		string payload = original.SerializeJson();
		TvState restored = new();
		Assert.True(restored.DeserializeJson(payload));
		Assert.False(restored.DeserializeJson("INVALID_HEADER\n1|2"));

		Assert.True(restored.IsPlaying);
		Assert.Equal(65, restored.Volume);
		Assert.Equal(2, restored.LinkedSpeakerIds.Count);
		Assert.Equal(987654321L, restored.LinkedSpeakerIds[0]);
		Assert.Equal(123456789L, restored.LinkedSpeakerIds[1]);
		Assert.Equal("custom:0", restored.SelectedChannelId);
		Assert.Single(restored.CustomChannels);
		Assert.Equal("Archive Apollo", restored.CustomChannels[0].Name);
		Assert.Equal("https://archive.org/download/apollo11/moon.mp4", restored.CustomChannels[0].Url);
	}

	[Fact]
	public void TvState_StepChannelWrapsAroundBothDirections() {
		TvState state = new();
		Assert.Equal(1, state.GetSelectedOneBasedIndex());

		state.StepChannel(-1);
		Assert.Equal(TvPresetCatalogue.Presets.Count, state.GetSelectedOneBasedIndex());

		state.StepChannel(1);
		Assert.Equal(1, state.GetSelectedOneBasedIndex());
	}

	[Fact]
	public void TvState_SelectByOneBasedIndexClampsToValidBounds() {
		TvState state = new();
		state.SelectByOneBasedIndex(999);
		Assert.Equal(TvPresetCatalogue.Presets.Count, state.GetSelectedOneBasedIndex());

		state.SelectByOneBasedIndex(-5);
		Assert.Equal(1, state.GetSelectedOneBasedIndex());
	}

	[Fact]
	public void TvState_EnforcesMaxLinkedSpeakersAndCleanCustomRemoval() {
		TvState state = new();
		for (long id = 1; id <= TvState.MaxLinkedSpeakers + 10; id++) {
			state.ToggleSpeaker(id);
		}
		Assert.Equal(TvState.MaxLinkedSpeakers, state.LinkedSpeakerIds.Count);

		Assert.True(state.AddCustomChannel("Stream A", "https://example.com/a.m3u8"));
		state.SelectedChannelId = "custom:0";
		Assert.True(state.RemoveCustomChannelAt(0));
		Assert.Equal(TvPresetCatalogue.Presets[0].Id, state.SelectedChannelId);
		Assert.Empty(state.CustomChannels);
	}
}
