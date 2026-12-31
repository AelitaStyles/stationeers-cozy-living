// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Stationeers.MediaKit;
using Stationeers.ModKit;
using Xunit;

namespace CozyLiving.Tests;

public sealed class RadioTests {
	[Fact]
	public void PresetCatalog_ContainsValidPublicHttpsStreams() {
		Assert.True(RadioPresetCatalogue.Presets.Length >= 20);

		HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < RadioPresetCatalogue.Presets.Length; i++) {
			RadioStationInfo st = RadioPresetCatalogue.Presets[i];
			Assert.True(names.Add(st.Name), $"Duplicate preset name: {st.Name}");
			Assert.True(st.IsPreset);
			Assert.StartsWith("https://", st.Url, StringComparison.OrdinalIgnoreCase);
			Assert.True(PublicUrlValidator.TryValidateUrl(st.Url, string.Empty, string.Empty, out _, out string err), err);
		}
	}

	[Fact]
	public void UrlValidator_BlocksPrivateLoopbackAndIpv4MappedIpv6Addresses() {
		Assert.False(PublicUrlValidator.TryValidateUrl("http://127.0.0.1/stream.mp3", "", "", out _, out _));
		Assert.False(PublicUrlValidator.TryValidateUrl("http://localhost:8000/stream.mp3", "", "", out _, out _));
		Assert.False(PublicUrlValidator.TryValidateUrl("http://192.168.1.10/stream.mp3", "", "", out _, out _));
		Assert.False(PublicUrlValidator.TryValidateUrl("http://10.0.0.5/stream.mp3", "", "", out _, out _));
		Assert.False(PublicUrlValidator.TryValidateUrl("http://[::ffff:127.0.0.1]/stream.mp3", "", "", out _, out _));
		Assert.False(PublicUrlValidator.TryValidateUrl("http://[::ffff:192.168.1.10]/stream.mp3", "", "", out _, out _));
		Assert.False(PublicUrlValidator.TryValidateUrl("file:///etc/passwd", "", "", out _, out _));
	}

	[Fact]
	public void UrlValidator_EnforcesDomainAllowAndBlockLists() {
		Assert.True(PublicUrlValidator.TryValidateUrl("https://ice2.somafm.com/groovesalad-128-mp3", "somafm.com", "", out _, out _));
		Assert.False(PublicUrlValidator.TryValidateUrl("https://example.com/stream.mp3", "somafm.com", "", out _, out _));
		Assert.False(PublicUrlValidator.TryValidateUrl("https://ice2.somafm.com/groovesalad-128-mp3", "", "somafm.com", out _, out _));
	}

	[Fact]
	public void UrlValidator_ExtractsFirstStreamFromM3uAndPls() {
		string m3u = "#EXTM3U\n#EXTINF:-1,Test\nhttps://example.com/live.mp3\n";
		Assert.Equal("https://example.com/live.mp3", PublicUrlValidator.ExtractFirstStreamFromPlaylist(m3u));

		string pls = "[playlist]\nNumberOfEntries=1\nFile1=https://example.com/radio.mp3\nTitle1=Test\n";
		Assert.Equal("https://example.com/radio.mp3", PublicUrlValidator.ExtractFirstStreamFromPlaylist(pls));
	}

	[Fact]
	public void RadioState_RoundTripsCustomStationsAndSpeakers() {
		RadioState original = new() {
			StationIndex = 2,
			IsTunedOn = true,
			MasterVolume = 60
		};
		original.ToggleSpeaker(123456L);
		original.AddCustomStation("My | Pipe\nStation", "https://example.com/stream.mp3");

		string payload = original.Serialize();
		RadioState restored = new();
		Assert.True(restored.Deserialize(payload));
		Assert.Equal(2, restored.StationIndex);
		Assert.True(restored.IsTunedOn);
		Assert.Equal(60, restored.MasterVolume);
		Assert.Single(restored.LinkedSpeakerIds);
		Assert.Equal(123456L, restored.LinkedSpeakerIds[0]);
		Assert.Single(restored.CustomStations);
		Assert.Equal("https://example.com/stream.mp3", restored.CustomStations[0].Url);
	}

	[Fact]
	public void PcmRingBuffer_SupportsMultipleIndependentVoiceCursorsAndWraparound() {
		PcmRingBuffer ring = new(capacitySamples: 4096, initialLeadSamples: 1024);
		float[] input = new float[5000];
		for (int i = 0; i < input.Length; i++) {
			input[i] = i + 1f;
		}
		ring.Write(input, 0, input.Length);

		long cursorA = -1;
		long cursorB = -1;
		float[] outA = new float[512];
		float[] outB = new float[512];
		ring.Read(ref cursorA, outA);
		ring.Read(ref cursorB, outB);

		Assert.Equal(cursorA, cursorB);
		Assert.Equal(outA, outB);
		Assert.Equal(5000 - 1024 + 1f, outA[0]);
		Assert.Equal(5000 - 1024 + 512f, outA[511]);
	}

	[Fact]
	public void PcmRingBuffer_SharedStereoBlockKeepsMultipleSpeakersInExactLockstep() {
		PcmRingBuffer ring = new(capacitySamples: 8192, initialLeadSamples: 2048);
		float[] input = new float[6000];
		for (int i = 0; i < input.Length; i++) {
			input[i] = i + 1f;
		}
		ring.Write(input, 0, input.Length);

		int blockA = 0;
		int blockB = 0;
		float[] outA = new float[512];
		float[] outB = new float[512];

		// Mix pass 1: both speakers read identical samples.
		ring.ReadSharedStereoBlock(ref blockA, outA, outputChannels: 2);
		ring.ReadSharedStereoBlock(ref blockB, outB, outputChannels: 2);
		Assert.Equal(outA, outB);
		Assert.Equal(blockA, blockB);

		// Mix pass 2: speaker A advances the shared block, speaker B + hot-added speaker C match it exactly.
		int blockC = 0;
		float[] outC = new float[512];
		ring.ReadSharedStereoBlock(ref blockA, outA, outputChannels: 2);
		ring.ReadSharedStereoBlock(ref blockB, outB, outputChannels: 2);
		ring.ReadSharedStereoBlock(ref blockC, outC, outputChannels: 2);
		Assert.Equal(outA, outB);
		Assert.Equal(outA, outC);
		Assert.Equal(6000 - 2048 + 512 + 1f, outA[0]);
	}
}
