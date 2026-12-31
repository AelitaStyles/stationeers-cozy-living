// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using CozyLiving;
using Xunit;

namespace CozyLiving.Tests;

public sealed class JukeboxTests {
	private static readonly string HashA = new('a', 64);
	private static readonly string HashB = new('b', 64);
	private static readonly string HashC = new('c', 64);

	[Fact]
	public void ValidateAudioBytes_AcceptsValidOggAndMp3Headers() {
		byte[] ogg = new byte[512];
		ogg[0] = (byte)'O'; ogg[1] = (byte)'g'; ogg[2] = (byte)'g'; ogg[3] = (byte)'S';
		Assert.True(MusicFormatValidator.ValidateAudioBytes(ogg, ".ogg", 1024 * 1024, out string oggErr));
		Assert.Null(oggErr);

		byte[] mp3Id3 = new byte[512];
		mp3Id3[0] = (byte)'I'; mp3Id3[1] = (byte)'D'; mp3Id3[2] = (byte)'3';
		Assert.True(MusicFormatValidator.ValidateAudioBytes(mp3Id3, "MP3", 1024 * 1024, out string id3Err));
		Assert.Null(id3Err);

		byte[] mp3Sync = new byte[512];
		mp3Sync[0] = 0xFF; mp3Sync[1] = 0xFB;
		Assert.True(MusicFormatValidator.ValidateAudioBytes(mp3Sync, ".mp3", 1024 * 1024, out string syncErr));
		Assert.Null(syncErr);
	}

	[Fact]
	public void ValidateAudioBytes_RejectsBadHeaderWavAndOversized() {
		byte[] bad = new byte[512];
		Assert.False(MusicFormatValidator.ValidateAudioBytes(bad, ".ogg", 1024 * 1024, out _));
		Assert.False(MusicFormatValidator.ValidateAudioBytes(bad, ".wav", 1024 * 1024, out _));

		byte[] ogg = new byte[1024];
		ogg[0] = (byte)'O'; ogg[1] = (byte)'g'; ogg[2] = (byte)'g'; ogg[3] = (byte)'S';
		Assert.False(MusicFormatValidator.ValidateAudioBytes(ogg, ".ogg", 512, out _));
	}

	[Fact]
	public void SanitizeDisplayName_StripsExtensionDelimitersAndControlChars() {
		Assert.Equal("LoFi Mars", MusicFormatValidator.SanitizeDisplayName("LoFi|Mars.ogg"));
		Assert.Equal("Untitled Track", MusicFormatValidator.SanitizeDisplayName("   "));
	}

	[Fact]
	public void JukeboxState_RoundTripsSerializationWithLiveElapsed() {
		JukeboxState src = new();
		src.AddTrack(HashA, "Track Alpha");
		src.AddTrack(HashB, "Track Beta");
		src.ToggleSpeaker(101L);
		src.ToggleSpeaker(202L);
		src.RepeatMode = JukeboxRepeatMode.One;
		src.Shuffle = true;
		src.MasterVolume = 60;
		src.Play(nowUnscaled: 10f, index: 1);

		string payload = src.Serialize(nowUnscaled: 22.5f);
		JukeboxState dst = new();
		Assert.True(dst.Deserialize(payload, nowUnscaled: 100f));

		Assert.Equal(2, dst.Playlist.Count);
		Assert.Equal(HashB, dst.CurrentTrack?.Hash);
		Assert.Equal(1, dst.CurrentIndex);
		Assert.True(dst.IsPlaying);
		Assert.False(dst.IsPaused);
		Assert.Equal(JukeboxRepeatMode.One, dst.RepeatMode);
		Assert.True(dst.Shuffle);
		Assert.Equal(60, dst.MasterVolume);
		Assert.Equal(new[] { 101L, 202L }, dst.LinkedSpeakerIds);
		Assert.InRange(dst.ComputeElapsedSeconds(105f), 17.4f, 17.6f);
	}

	[Fact]
	public void JukeboxState_AdvanceNextRespectsRepeatModesAndShuffle() {
		JukeboxState state = new();
		state.AddTrack(HashA, "A");
		state.AddTrack(HashB, "B");
		state.AddTrack(HashC, "C");
		state.RepeatMode = JukeboxRepeatMode.Off;
		state.Play(0f, 2);

		Assert.False(state.AdvanceNext(10f, new Random(1), manualSkip: false));
		Assert.False(state.IsPlaying);

		state.RepeatMode = JukeboxRepeatMode.All;
		state.Play(0f, 2);
		Assert.True(state.AdvanceNext(10f, new Random(1), manualSkip: false));
		Assert.Equal(0, state.CurrentIndex);

		state.RepeatMode = JukeboxRepeatMode.One;
		state.Play(0f, 1);
		Assert.True(state.AdvanceNext(10f, new Random(1), manualSkip: false));
		Assert.Equal(1, state.CurrentIndex);

		state.RepeatMode = JukeboxRepeatMode.All;
		state.Shuffle = true;
		state.Play(0f, 1);
		Assert.True(state.AdvanceNext(10f, new Random(42), manualSkip: true));
		Assert.NotEqual(1, state.CurrentIndex);
	}

	[Fact]
	public void JukeboxState_PauseAndResumePreserveElapsedSeconds() {
		JukeboxState state = new();
		state.AddTrack(HashA, "A");
		state.Play(nowUnscaled: 5f, index: 0);
		state.Pause(nowUnscaled: 15f);

		Assert.True(state.IsPaused);
		Assert.InRange(state.ComputeElapsedSeconds(50f), 9.9f, 10.1f);

		state.Play(nowUnscaled: 50f);
		Assert.False(state.IsPaused);
		Assert.InRange(state.ComputeElapsedSeconds(55f), 14.9f, 15.1f);
	}

	[Fact]
	public void JukeboxState_RemoveActiveTrackStopsPlaybackAndResetsElapsed() {
		JukeboxState state = new();
		state.AddTrack(HashA, "A");
		state.AddTrack(HashB, "B");
		state.Play(nowUnscaled: 0f, index: 0);
		state.Pause(nowUnscaled: 42f);
		state.Play(nowUnscaled: 50f);

		Assert.True(state.RemoveTrackAt(0));
		Assert.Equal(0, state.CurrentIndex);
		Assert.Equal(HashB, state.CurrentTrack?.Hash);
		Assert.False(state.IsPlaying);
		Assert.Equal(0f, state.ComputeElapsedSeconds(60f));
	}
}
