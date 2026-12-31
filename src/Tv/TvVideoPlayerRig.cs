// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Assets.Scripts;
using Stationeers.MediaKit;
using Stationeers.ModKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Streams HTTP/HTTPS video and audio using Cozy Living's embedded LGPL-2.1+ FFmpeg bridge
/// (<c>cozy_tv_bridge.dll</c>) on a background thread, triple-buffering decoded RGBA frames in
/// unmanaged memory for zero-copy <see cref="Texture2D.LoadRawTextureData(IntPtr, int)"/> uploads
/// on the Unity main thread and feeding resampled stereo PCM into a <see cref="PcmRingBuffer"/>.
/// </summary>
internal sealed class TvVideoPlayerRig {
	private const int MaxVideoWidth = 640;
	private const int MaxVideoHeight = 360;
	private const int DefaultAudioRate = 44100;
	private const int MinAudioRate = 8000;
	private const int MaxAudioRate = 192000;
	private const int AudioScratchFloats = 32768;
	private const int ErrorBufferBytes = 256;
	private const float MinUploadIntervalSeconds = 1f / 32f;
	private const float ErrorRetryCooldownSeconds = 10f;

	private sealed class DecodeSession {
		private readonly object _frameLock = new();
		private readonly object _handleLock = new();
		private readonly string _url;
		private readonly int _targetAudioRate;
		private volatile bool _stopRequested;
		private volatile bool _hasError;
		private volatile string _lastError;
		private volatile bool _hasFirstFrame;
		private volatile bool _frameDirty;
		private volatile bool _screenVisible = true;
		private IntPtr _nativeHandle;
		private volatile int _width;
		private volatile int _height;
		private int _frameBytes;
		private IntPtr _writePtr;
		private IntPtr _readyPtr;
		private IntPtr _uploadPtr;
		private bool _workerExited;
		private bool _ownerDetached;
		private volatile PcmRingBuffer _audioBuffer;
		private int _audioSampleRate;
		private int _audioChannels;

		public bool HasError => _hasError;
		public string LastError => _lastError;
		public bool HasFirstFrame => _hasFirstFrame;
		public int Width => _width;
		public int Height => _height;
		public PcmRingBuffer AudioBuffer => _audioBuffer;

		public DecodeSession(string url, int targetAudioRate) {
			_url = url;
			_targetAudioRate = ClampAudioRate(targetAudioRate);
		}

		~DecodeSession() {
			if (Environment.HasShutdownStarted) {
				return;
			}
			lock (_frameLock) {
				if (_workerExited) {
					FreeBuffer(ref _writePtr);
					FreeBuffer(ref _readyPtr);
					FreeBuffer(ref _uploadPtr);
				}
			}
		}

		public void SetScreenVisible(bool visible) => _screenVisible = visible;

		public void Start() {
			Thread worker = new(RunLoop) {
				IsBackground = true,
				Name = "CozyTvDecoder"
			};
			worker.Start();
		}

		public void DetachAndStop() {
			_stopRequested = true;
			lock (_handleLock) {
				if (_nativeHandle != IntPtr.Zero) {
					FfmpegNativeLoader.cozy_tv_request_abort(_nativeHandle);
				}
			}
			lock (_frameLock) {
				_ownerDetached = true;
				TryFreeFrameBuffersLocked();
			}
		}

		public bool TrySwapUploadBuffer(out IntPtr uploadPtr, out int frameBytes, out int width, out int height) {
			if (!_frameDirty) {
				uploadPtr = IntPtr.Zero;
				frameBytes = 0;
				width = _width;
				height = _height;
				return false;
			}
			lock (_frameLock) {
				if (!_frameDirty || _readyPtr == IntPtr.Zero || _uploadPtr == IntPtr.Zero) {
					uploadPtr = IntPtr.Zero;
					frameBytes = 0;
					width = _width;
					height = _height;
					return false;
				}
				(_readyPtr, _uploadPtr) = (_uploadPtr, _readyPtr);
				_frameDirty = false;
				uploadPtr = _uploadPtr;
				frameBytes = _frameBytes;
				width = _width;
				height = _height;
				return true;
			}
		}

		private void RunLoop() {
			try {
				RunNativeSession();
			} catch (Exception ex) {
				if (!_stopRequested) {
					Fail(ex.Message);
				}
			} finally {
				lock (_frameLock) {
					_workerExited = true;
					TryFreeFrameBuffersLocked();
				}
			}
		}

		private void RunNativeSession() {
			if (!FfmpegNativeLoader.EnsureLoaded()) {
				Fail("Native video decoder unavailable");
				return;
			}

			IntPtr handle = FfmpegNativeLoader.cozy_tv_create();
			if (handle == IntPtr.Zero) {
				if (!_stopRequested) {
					Fail("Could not allocate decoder context");
				}
				return;
			}

			lock (_handleLock) {
				_nativeHandle = handle;
				if (_stopRequested) {
					FfmpegNativeLoader.cozy_tv_request_abort(handle);
				}
			}

			try {
				if (_stopRequested) {
					return;
				}
				if (!FfmpegNativeLoader.OpenHandleUtf8(handle, _url, MaxVideoWidth, MaxVideoHeight, _targetAudioRate, out string openErr)) {
					if (!_stopRequested) {
						Fail(!string.IsNullOrEmpty(openErr) ? openErr : "Could not open stream");
					}
					return;
				}
				DecodeStream(handle);
			} finally {
				lock (_handleLock) {
					_nativeHandle = IntPtr.Zero;
				}
				FfmpegNativeLoader.cozy_tv_close(handle);
			}
		}

		private void DecodeStream(IntPtr handle) {
			if (FfmpegNativeLoader.cozy_tv_get_video_info(handle, out int w, out int h, out double fps) == 0 || w <= 0 || h <= 0) {
				Fail("Invalid video stream");
				return;
			}

			int frameBytes = w * h * 4;
			lock (_frameLock) {
				if (_ownerDetached) {
					return;
				}
				_width = w;
				_height = h;
				_frameBytes = frameBytes;
				_writePtr = Marshal.AllocHGlobal(frameBytes);
				_readyPtr = Marshal.AllocHGlobal(frameBytes);
				_uploadPtr = Marshal.AllocHGlobal(frameBytes);
			}

			if (FfmpegNativeLoader.cozy_tv_get_audio_info(handle, out int sr, out int ch) != 0 && sr > 0 && ch > 0) {
				_audioSampleRate = sr;
				_audioChannels = ch;
				_audioBuffer = new PcmRingBuffer(sr * ch * 3, (int)(sr * ch * 0.35f));
			}

			CozyLivingPlugin.Log?.LogInfo(
				$"TV stream opened ({_url}): {w}x{h} @ {fps:0.0} fps, audio={_audioSampleRate} Hz {_audioChannels} ch."
			);

			float[] audioScratch = new float[AudioScratchFloats];
			GCHandle audioPin = default;
			IntPtr errPtr = IntPtr.Zero;
			try {
				audioPin = GCHandle.Alloc(audioScratch, GCHandleType.Pinned);
				errPtr = Marshal.AllocHGlobal(ErrorBufferBytes);
				Marshal.WriteByte(errPtr, 0);
				double frameInterval = fps > 1.0 ? 1.0 / fps : 1.0 / 25.0;
				PumpFrames(handle, frameBytes, audioScratch, audioPin.AddrOfPinnedObject(), errPtr, frameInterval);
			} finally {
				if (audioPin.IsAllocated) audioPin.Free();
				if (errPtr != IntPtr.Zero) Marshal.FreeHGlobal(errPtr);
			}
		}

		private void PumpFrames(
			IntPtr handle,
			int frameBytes,
			float[] audioScratch,
			IntPtr audioPtr,
			IntPtr errPtr,
			double frameIntervalSec
		) {
			Stopwatch clock = Stopwatch.StartNew();
			double basePts = double.NaN;
			double fallbackPts = 0.0;
			bool skipNextScale = false;

			while (!_stopRequested) {
				bool wantScaledFrame = _screenVisible && !skipNextScale;
				IntPtr videoDst = wantScaledFrame ? _writePtr : IntPtr.Zero;
				int videoBytes = wantScaledFrame ? frameBytes : 0;

				int r = FfmpegNativeLoader.cozy_tv_read_step(
					handle,
					videoDst,
					videoBytes,
					out int gotVideo,
					out double videoPts,
					audioPtr,
					audioScratch.Length,
					out int audioFloats,
					errPtr,
					ErrorBufferBytes
				);

				if (r <= 0) {
					HandleReadExit(r, errPtr);
					return;
				}

				if (audioFloats > 0) {
					_audioBuffer?.Write(audioScratch, 0, audioFloats);
				}

				if (gotVideo != 0) {
					skipNextScale = PaceVideoFrame(clock, videoPts, frameIntervalSec, ref basePts, ref fallbackPts);
					if (wantScaledFrame) {
						SwapWriteBuffer();
					}
				}
			}
		}

		private void HandleReadExit(int stepResult, IntPtr errPtr) {
			if (_stopRequested) {
				return;
			}
			string nativeErr = stepResult < 0 ? FfmpegNativeLoader.ReadUtf8Error(errPtr, ErrorBufferBytes) : null;
			Fail(!string.IsNullOrEmpty(nativeErr) ? nativeErr : "Stream ended");
		}

		private bool PaceVideoFrame(
			Stopwatch clock,
			double videoPts,
			double frameIntervalSec,
			ref double basePts,
			ref double fallbackPts
		) {
			double pts = !double.IsNaN(videoPts) && !double.IsInfinity(videoPts) && videoPts >= 0.0
				? videoPts
				: fallbackPts;
			fallbackPts += frameIntervalSec;

			if (double.IsNaN(basePts)) {
				basePts = pts - clock.Elapsed.TotalSeconds;
				return false;
			}

			double targetWall = pts - basePts;
			double ahead = targetWall - clock.Elapsed.TotalSeconds;
			if (ahead < -1.5 || ahead > 2.0) {
				basePts = pts - clock.Elapsed.TotalSeconds;
				return false;
			}
			if (ahead < -0.05) {
				// Running slightly behind real time: skip sws_scale on the next catch-up frame.
				return true;
			}

			while (ahead > 0.004 && !_stopRequested) {
				int sleepMs = (int)Math.Min(10.0, ahead * 1000.0);
				Thread.Sleep(Math.Max(1, sleepMs));
				ahead = targetWall - clock.Elapsed.TotalSeconds;
			}
			return false;
		}

		private void SwapWriteBuffer() {
			lock (_frameLock) {
				(_writePtr, _readyPtr) = (_readyPtr, _writePtr);
				_frameDirty = true;
			}
			_hasFirstFrame = true;
		}

		private void TryFreeFrameBuffersLocked() {
			if (!_workerExited || !_ownerDetached) {
				return;
			}
			FreeBuffer(ref _writePtr);
			FreeBuffer(ref _readyPtr);
			FreeBuffer(ref _uploadPtr);
		}

		private static int ClampAudioRate(int rate) {
			if (rate <= 0) {
				return DefaultAudioRate;
			}
			return Math.Max(MinAudioRate, Math.Min(MaxAudioRate, rate));
		}

		private static void FreeBuffer(ref IntPtr ptr) {
			if (ptr != IntPtr.Zero) {
				Marshal.FreeHGlobal(ptr);
				ptr = IntPtr.Zero;
			}
		}

		private void Fail(string message) {
			_lastError = string.IsNullOrWhiteSpace(message) ? "Video stream error" : message;
			_hasError = true;
			CozyLivingPlugin.Log?.LogWarning($"TV decoder error ({_url}): {_lastError}");
		}
	}

	private DecodeSession _session;
	private string _activeUrl;
	private Texture2D _texture;
	private float _retryAfterTime;
	private float _nextUploadTime;

	/// <summary>Current decoded video <see cref="Texture"/>, or <c>null</c> when idle.</summary>
	public Texture TargetTexture => _texture;

	/// <summary><c>true</c> once at least one decoded video frame has been uploaded.</summary>
	public bool IsPlaying => _session != null && _session.HasFirstFrame && _texture != null && !_session.HasError;

	/// <summary><c>true</c> while connecting and decoding the first frame.</summary>
	public bool IsBuffering => _session != null && !_session.HasFirstFrame && !_session.HasError;

	/// <summary>Last error reported by the decoder, or <c>null</c>.</summary>
	public string LastError => _session != null && _session.HasError ? _session.LastError : null;

	/// <summary>Active PCM audio ring buffer for the current stream, or <c>null</c>.</summary>
	public PcmRingBuffer AudioBuffer => _session?.AudioBuffer;

	/// <summary>Natural aspect ratio of the active video (defaults to 16:9 before metadata arrives).</summary>
	public float VideoAspectRatio {
		get {
			if (_session != null && _session.Width > 0 && _session.Height > 0) {
				return (float)_session.Width / _session.Height;
			}
			return 16f / 9f;
		}
	}

	/// <summary>Ensures the native FFmpeg decoder is streaming <paramref name="url"/> and uploads any new frame while visible.</summary>
	public void EnsurePlaying(string url, bool screenVisible) {
		if (GameManager.IsBatchMode || string.IsNullOrWhiteSpace(url)) {
			Release();
			return;
		}

		bool sameUrl = string.Equals(_activeUrl, url, StringComparison.Ordinal);
		if (sameUrl && _session != null) {
			_session.SetScreenVisible(screenVisible);
			if (_session.HasError) {
				HandleRetryIfDue(url, screenVisible);
				return;
			}
			if (screenVisible) {
				UploadLatestFrame();
			}
			return;
		}

		StartStream(url, screenVisible);
	}

	/// <summary>Stops decoding, aborts any in-flight network call, and destroys the video texture.</summary>
	public void Release() {
		_activeUrl = null;
		_retryAfterTime = 0f;
		_nextUploadTime = 0f;

		if (_session != null) {
			_session.DetachAndStop();
			_session = null;
		}
		if (_texture != null) {
			Object.Destroy(_texture);
			_texture = null;
		}
	}

	private void StartStream(string url, bool screenVisible) {
		Release();
		_activeUrl = url;
		int mixerRate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : DefaultAudioRate;
		_session = new DecodeSession(url, mixerRate);
		_session.SetScreenVisible(screenVisible);
		_session.Start();
	}

	private void HandleRetryIfDue(string url, bool screenVisible) {
		if (_retryAfterTime <= 0f) {
			_retryAfterTime = Time.unscaledTime + ErrorRetryCooldownSeconds;
			return;
		}
		if (Time.unscaledTime >= _retryAfterTime) {
			StartStream(url, screenVisible);
		}
	}

	private void UploadLatestFrame() {
		float now = Time.unscaledTime;
		if (_texture != null && now < _nextUploadTime) {
			return;
		}
		if (_session == null || !_session.TrySwapUploadBuffer(out IntPtr uploadPtr, out int frameBytes, out int w, out int h)) {
			return;
		}
		if (w <= 0 || h <= 0 || uploadPtr == IntPtr.Zero || frameBytes <= 0) {
			return;
		}
		if (_texture == null || _texture.width != w || _texture.height != h) {
			if (_texture != null) {
				Object.Destroy(_texture);
			}
			_texture = new Texture2D(w, h, TextureFormat.RGBA32, mipChain: false) {
				filterMode = FilterMode.Bilinear,
				wrapMode = TextureWrapMode.Clamp
			};
		}
		_texture.LoadRawTextureData(uploadPtr, frameBytes);
		_texture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
		_nextUploadTime = now + MinUploadIntervalSeconds;
	}
}
