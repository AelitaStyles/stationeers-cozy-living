// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Assets.Scripts;
using Cysharp.Threading.Tasks;
using Stationeers.MediaKit;
using Stationeers.ModKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Manages live HTTP/HTTPS internet radio streaming (MP3, AAC, HLS, Ogg Vorbis, Opus) via Cozy Living's
/// embedded LGPL-2.1+ FFmpeg bridge (<c>cozy_tv_bridge.dll</c>) on a background thread, writing resampled
/// stereo float PCM into a shared <see cref="PcmRingBuffer"/> that feeds per-speaker Unity
/// <see cref="AudioClip"/> instances via <c>PCMReaderCallback</c>.
/// </summary>
internal static class RadioStreamManager {
	private const float IdleStreamTimeoutSeconds = 10f;
	private const int StaticSampleRate = 22050;
	private const float StaticDurationSeconds = 2f;
	private const int DefaultAudioRate = 44100;
	private const int MinAudioRate = 8000;
	private const int MaxAudioRate = 192000;
	private const int AudioScratchFloats = 32768;
	private const int RingBufferSeconds = 4;
	private const float PrebufferSeconds = 0.35f;
	private const double MaxLeadAheadSeconds = 1.5;

	/// <summary>Active background FFmpeg audio decode session shared across any linked Passive Speakers.</summary>
	public sealed class StreamSession : IDisposable {
		private readonly object _handleLock = new();
		private readonly int _targetSampleRate;
		private IntPtr _nativeHandle;
		private PcmRingBuffer _ring;
		private volatile bool _isReady;
		private volatile bool _disposed;
		private volatile string _error;
		private volatile string _status = "Connecting...";

		/// <summary>Decoded PCM sample rate in Hz (matches Unity's mixer output rate).</summary>
		public int SampleRate { get; private set; }

		/// <summary>Decoded PCM channel count (always 2 stereo).</summary>
		public int Channels { get; private set; } = 2;

		/// <summary><c>true</c> once the radio stream is connected and pre-buffered.</summary>
		public bool IsReady => _isReady && !_disposed;

		/// <summary>Shared stereo PCM ring buffer once <see cref="IsReady"/> is <c>true</c>, or <c>null</c>.</summary>
		public PcmRingBuffer RingBuffer => _isReady && !_disposed ? _ring : null;

		/// <summary>Last connection or decode error, or <c>null</c>.</summary>
		public string Error => _error;

		/// <summary>Current user-facing status string.</summary>
		public string Status => _status;

		/// <summary>Last unscaled game time this session was polled.</summary>
		public float LastUsedTime { get; set; }

		internal bool IsDisposed => _disposed;

		internal StreamSession(float now, int targetSampleRate) {
			LastUsedTime = now;
			_targetSampleRate = targetSampleRate > 0
				? Math.Max(MinAudioRate, Math.Min(MaxAudioRate, targetSampleRate))
				: DefaultAudioRate;
			SampleRate = _targetSampleRate;
		}

		internal void SetError(string msg) => _error = msg;
		internal void SetStatus(string msg) => _status = msg;

		internal void StartDecode(string streamUrl) {
			_status = "Connecting...";
			Thread worker = new(() => DecodeLoop(streamUrl)) {
				IsBackground = true,
				Name = "CozyRadioDecoder"
			};
			worker.Start();
		}

		/// <summary>Aborts the background FFmpeg stream and releases resources.</summary>
		public void Dispose() {
			if (_disposed) {
				return;
			}
			_disposed = true;
			lock (_handleLock) {
				if (_nativeHandle != IntPtr.Zero) {
					FfmpegNativeLoader.cozy_tv_request_abort(_nativeHandle);
				}
			}
		}

		private void DecodeLoop(string streamUrl) {
			IntPtr handle = IntPtr.Zero;
			try {
				handle = CreateRegisteredHandle(streamUrl);
				if (handle == IntPtr.Zero || _disposed) {
					return;
				}
				if (!FfmpegNativeLoader.OpenHandleUtf8(handle, streamUrl, 0, 0, _targetSampleRate, out string openErr)) {
					if (!_disposed) {
						Fail(streamUrl, !string.IsNullOrEmpty(openErr) ? openErr : "Stream unavailable");
					}
					return;
				}
				RunAudioPump(handle, streamUrl);
			} catch (Exception ex) {
				if (!_disposed) {
					Fail(streamUrl, ex.Message);
				}
			} finally {
				CloseRegisteredHandle(handle);
			}
		}

		private IntPtr CreateRegisteredHandle(string streamUrl) {
			if (!FfmpegNativeLoader.EnsureLoaded()) {
				Fail(streamUrl, "Native audio decoder unavailable");
				return IntPtr.Zero;
			}
			IntPtr handle = FfmpegNativeLoader.cozy_tv_create();
			if (handle == IntPtr.Zero) {
				if (!_disposed) {
					Fail(streamUrl, "Could not allocate decoder context");
				}
				return IntPtr.Zero;
			}
			lock (_handleLock) {
				_nativeHandle = handle;
				if (_disposed) {
					FfmpegNativeLoader.cozy_tv_request_abort(handle);
				}
			}
			return handle;
		}

		private void CloseRegisteredHandle(IntPtr handle) {
			if (handle == IntPtr.Zero) {
				return;
			}
			lock (_handleLock) {
				_nativeHandle = IntPtr.Zero;
			}
			FfmpegNativeLoader.cozy_tv_close(handle);
		}

		private void RunAudioPump(IntPtr handle, string streamUrl) {
			if (FfmpegNativeLoader.cozy_tv_get_audio_info(handle, out int sr, out int ch) == 0 || sr <= 0 || ch <= 0) {
				Fail(streamUrl, "No audio stream found");
				return;
			}

			SampleRate = sr;
			Channels = ch;
			int floatsPerSecond = sr * ch;
			int prebufferSamples = (int)(floatsPerSecond * PrebufferSeconds);
			_ring = new PcmRingBuffer(floatsPerSecond * RingBufferSeconds, prebufferSamples);
			_status = "Buffering...";

			float[] audioScratch = new float[AudioScratchFloats];
			GCHandle audioPin = default;
			IntPtr errPtr = IntPtr.Zero;
			try {
				audioPin = GCHandle.Alloc(audioScratch, GCHandleType.Pinned);
				errPtr = Marshal.AllocHGlobal(256);
				Marshal.WriteByte(errPtr, 0);
				PumpAudioLoop(handle, streamUrl, audioScratch, audioPin.AddrOfPinnedObject(), errPtr, prebufferSamples, floatsPerSecond);
			} finally {
				if (audioPin.IsAllocated) audioPin.Free();
				if (errPtr != IntPtr.Zero) Marshal.FreeHGlobal(errPtr);
			}
		}

		private void PumpAudioLoop(
			IntPtr handle,
			string streamUrl,
			float[] audioScratch,
			IntPtr audioPtr,
			IntPtr errPtr,
			int prebufferSamples,
			int floatsPerSecond
		) {
			Stopwatch clock = Stopwatch.StartNew();
			long totalFloatsWritten = 0;
			double anchorOffsetSec = 0.0;

			while (!_disposed) {
				int r = FfmpegNativeLoader.cozy_tv_read_step(
					handle,
					IntPtr.Zero,
					0,
					out _,
					out _,
					audioPtr,
					audioScratch.Length,
					out int audioFloats,
					errPtr,
					256
				);

				if (r <= 0) {
					ReportStreamEnded(streamUrl, r, errPtr);
					return;
				}

				if (audioFloats > 0) {
					_ring.Write(audioScratch, 0, audioFloats);
					totalFloatsWritten += audioFloats;
					MarkReadyIfPrebuffered(prebufferSamples);
					PaceAudioBurst(clock, totalFloatsWritten, floatsPerSecond, ref anchorOffsetSec);
				}
			}
		}

		private void ReportStreamEnded(string streamUrl, int readResult, IntPtr errPtr) {
			if (_disposed) return;
			string errMsg = readResult < 0 ? FfmpegNativeLoader.ReadUtf8Error(errPtr, 256) : null;
			Fail(streamUrl, !string.IsNullOrEmpty(errMsg) ? errMsg : "Stream ended");
		}

		private void MarkReadyIfPrebuffered(int prebufferSamples) {
			if (!_isReady && _ring.WritePosition >= prebufferSamples) {
				_isReady = true;
				_status = string.Empty;
			}
		}

		private void PaceAudioBurst(Stopwatch clock, long totalFloatsWritten, int floatsPerSecond, ref double anchorOffsetSec) {
			double audioSec = (double)totalFloatsWritten / floatsPerSecond;
			double elapsed = clock.Elapsed.TotalSeconds;
			double ahead = (audioSec - anchorOffsetSec) - elapsed;
			if (ahead < -1.0) {
				anchorOffsetSec = audioSec - elapsed;
				return;
			}
			while (ahead > MaxLeadAheadSeconds && !_disposed) {
				Thread.Sleep(15);
				ahead = (audioSec - anchorOffsetSec) - clock.Elapsed.TotalSeconds;
			}
		}

		private void Fail(string streamUrl, string message) {
			_error = "Stream unavailable";
			CozyLivingPlugin.Log?.LogWarning($"Radio stream failed ({streamUrl}): {message}");
		}
	}

	private static readonly Dictionary<string, StreamSession> Sessions = new(StringComparer.OrdinalIgnoreCase);
	private static readonly List<string> StaleKeys = new();
	private static AudioClip _staticClip;
	private static AudioClip _silentCarrierClip;

	/// <summary>Returns a shared looping silent carrier clip that keeps 3D <see cref="AudioSource"/> DSP filters active.</summary>
	public static AudioClip GetOrCreateSilentCarrierClip() {
		if (_silentCarrierClip != null || GameManager.IsBatchMode) {
			return _silentCarrierClip;
		}
		int rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : DefaultAudioRate;
		_silentCarrierClip = AudioClip.Create("CozyRadioCarrier", rate, 2, rate, stream: false);
		return _silentCarrierClip;
	}

	/// <summary>Returns a shared looping band-limited procedural radio static clip.</summary>
	public static AudioClip GetOrCreateStaticClip() {
		if (_staticClip != null || GameManager.IsBatchMode) {
			return _staticClip;
		}

		int sampleCount = Mathf.RoundToInt(StaticSampleRate * StaticDurationSeconds);
		float[] samples = new float[sampleCount];
		uint rng = 0x5A17C3E1u;
		float lp = 0f;
		float hp = 0f;
		for (int i = 0; i < sampleCount; i++) {
			rng ^= rng << 13;
			rng ^= rng >> 17;
			rng ^= rng << 5;
			float white = ((rng & 0xFFFFu) / 32768f) - 1f;
			lp += 0.28f * (white - lp);
			hp += 0.04f * (lp - hp);
			samples[i] = (lp - hp) * 0.35f;
		}

		_staticClip = AudioClip.Create("CozyRadioStatic", sampleCount, 1, StaticSampleRate, stream: false);
		_staticClip.SetData(samples, 0);
		return _staticClip;
	}

	/// <summary>
	/// Acquires or advances a live radio decode session for <paramref name="url"/>, returning the
	/// session once ready for speaker voices to attach.
	/// </summary>
	public static StreamSession AcquireSession(string url, out string statusText) {
		statusText = null;
		if (GameManager.IsBatchMode || string.IsNullOrWhiteSpace(url)) {
			return null;
		}

		PruneIdleSessions();
		if (!Sessions.TryGetValue(url, out StreamSession session)) {
			session = StartSession(url);
			Sessions[url] = session;
		}

		session.LastUsedTime = Time.unscaledTime;
		statusText = !string.IsNullOrEmpty(session.Error) ? session.Error : session.Status;
		return session.IsReady ? session : null;
	}

	/// <summary>Disposes all active radio streams and the procedural static clip on world teardown or shutdown.</summary>
	public static void ClearAll() {
		foreach (StreamSession session in Sessions.Values) {
			session.Dispose();
		}
		Sessions.Clear();

		if (_staticClip != null) {
			Object.Destroy(_staticClip);
			_staticClip = null;
		}
		if (_silentCarrierClip != null) {
			Object.Destroy(_silentCarrierClip);
			_silentCarrierClip = null;
		}
	}

	private static StreamSession StartSession(string url) {
		int mixerRate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : DefaultAudioRate;
		StreamSession session = new(Time.unscaledTime, mixerRate);
		if (PublicUrlValidator.IsPlaylistUrl(url)) {
			StartPlaylistFetch(session, url);
		} else {
			session.StartDecode(url);
		}
		return session;
	}

	private static void StartPlaylistFetch(StreamSession session, string playlistUrl) {
		session.SetStatus("Connecting...");
		ResolvePlaylistAsync(session, playlistUrl).Forget();
	}

	private static async UniTaskVoid ResolvePlaylistAsync(StreamSession session, string playlistUrl) {
		var (ok, body, downloadErr) = await SafeHttpDownloader.DownloadTextAsync(
			playlistUrl,
			maxBytes: 64 * 1024,
			timeoutSeconds: 8,
			allowedDomains: RadioConfig.EffectiveAllowedDomains,
			blockedDomains: RadioConfig.EffectiveBlockedDomains
		);
		if (session.IsDisposed) {
			return;
		}
		if (!ok) {
			session.SetError(downloadErr ?? "Playlist error");
			return;
		}

		string resolved = PublicUrlValidator.ExtractFirstStreamFromPlaylist(body);
		if (string.IsNullOrEmpty(resolved)) {
			session.SetError("No stream in playlist");
			return;
		}
		if (!PublicUrlValidator.TryValidateUrl(
			resolved,
			RadioConfig.EffectiveAllowedDomains,
			RadioConfig.EffectiveBlockedDomains,
			out string safeUrl,
			out string err)) {
			session.SetError(err ?? "Invalid playlist URL");
			return;
		}
		session.StartDecode(safeUrl);
	}

	private static void PruneIdleSessions() {
		float now = Time.unscaledTime;
		StaleKeys.Clear();
		foreach (KeyValuePair<string, StreamSession> kvp in Sessions) {
			if (now - kvp.Value.LastUsedTime > IdleStreamTimeoutSeconds) {
				StaleKeys.Add(kvp.Key);
			}
		}
		for (int i = 0; i < StaleKeys.Count; i++) {
			Sessions[StaleKeys[i]].Dispose();
			Sessions.Remove(StaleKeys[i]);
		}
		StaleKeys.Clear();
	}
}
