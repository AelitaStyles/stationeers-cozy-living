// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Stationeers.MediaKit;

namespace CozyLiving;

/// <summary>
/// Extracts and loads Cozy Living's embedded minimal LGPL-2.1+ FFmpeg 7.1.1 Windows x64 DLLs
/// and the MIT-licensed <c>cozy_tv_bridge.dll</c> shim via <see cref="NativeDllLoader"/>,
/// and exposes its flat C P/Invoke API.
/// </summary>
internal static class FfmpegNativeLoader {
	private const string ResourcePrefix = "CozyLiving.Native.win-x64.";
	private const string NativeFolderTag = "ffmpeg-7.1.1-r5";
	private const string BridgeDll = "cozy_tv_bridge.dll";
	private const string LicenseFileName = "LICENSE.FFmpeg.LGPLv2.1.txt";
	private const int OpenErrorBufferBytes = 256;

	private static readonly NativeCodecLoader CodecLoader = new(
		Assembly.GetExecutingAssembly(),
		ResourcePrefix,
		static () => Path.Combine(Path.GetTempPath(), "CozyLiving", "native", NativeFolderTag),
		new[] {
			"avutil-59.dll",
			"swresample-5.dll",
			"swscale-8.dll",
			"avcodec-61.dll",
			"avformat-61.dll",
			BridgeDll
		},
		gzipCompressed: true,
		sidecarLicenceFileName: LicenseFileName,
		onWarning: static msg => CozyLivingPlugin.Log?.LogWarning(msg),
		onLoaded: static () => CozyLivingPlugin.Log?.LogInfo($"Loaded native TV decoder libraries ({NativeFolderTag}).")
	);

	[DllImport(BridgeDll, CallingConvention = CallingConvention.Cdecl)]
	internal static extern IntPtr cozy_tv_create();

	[DllImport(BridgeDll, CallingConvention = CallingConvention.Cdecl)]
	internal static extern int cozy_tv_open_handle(
		IntPtr handle,
		[In] byte[] urlUtf8,
		int maxWidth,
		int maxHeight,
		int targetAudioRate,
		IntPtr errBuf,
		int errBufLen
	);

	[DllImport(BridgeDll, CallingConvention = CallingConvention.Cdecl)]
	internal static extern void cozy_tv_request_abort(IntPtr handle);

	[DllImport(BridgeDll, CallingConvention = CallingConvention.Cdecl)]
	internal static extern void cozy_tv_close(IntPtr handle);

	[DllImport(BridgeDll, CallingConvention = CallingConvention.Cdecl)]
	internal static extern int cozy_tv_get_video_info(
		IntPtr handle,
		out int width,
		out int height,
		out double fps
	);

	[DllImport(BridgeDll, CallingConvention = CallingConvention.Cdecl)]
	internal static extern int cozy_tv_get_audio_info(
		IntPtr handle,
		out int sampleRate,
		out int channels
	);

	[DllImport(BridgeDll, CallingConvention = CallingConvention.Cdecl)]
	internal static extern int cozy_tv_read_step(
		IntPtr handle,
		IntPtr videoRgbaBuf,
		int videoBufBytes,
		out int gotVideo,
		out double videoPts,
		IntPtr audioPcmBuf,
		int audioMaxFloats,
		out int audioFloats,
		IntPtr errBuf,
		int errBufLen
	);

	/// <summary>Opens a stream on a pre-allocated <paramref name="handle"/> using explicit UTF-8 URL encoding.</summary>
	internal static bool OpenHandleUtf8(
		IntPtr handle,
		string url,
		int maxWidth,
		int maxHeight,
		int targetAudioRate,
		out string error
	) {
		error = null;
		if (handle == IntPtr.Zero || string.IsNullOrWhiteSpace(url) || url.IndexOf('\0') >= 0) {
			error = "Invalid stream parameters";
			return false;
		}

		byte[] urlBytes = Encoding.UTF8.GetBytes(url + "\0");
		IntPtr errPtr = IntPtr.Zero;
		try {
			errPtr = Marshal.AllocHGlobal(OpenErrorBufferBytes);
			Marshal.WriteByte(errPtr, 0);
			int ok = cozy_tv_open_handle(handle, urlBytes, maxWidth, maxHeight, targetAudioRate, errPtr, OpenErrorBufferBytes);
			if (ok != 0) {
				return true;
			}
			error = ReadUtf8Error(errPtr, OpenErrorBufferBytes);
			return false;
		} finally {
			if (errPtr != IntPtr.Zero) {
				Marshal.FreeHGlobal(errPtr);
			}
		}
	}

	/// <summary>Reads a null-terminated UTF-8 error message from a bounded native scratch buffer.</summary>
	internal static string ReadUtf8Error(IntPtr errBuf, int maxBytes) {
		if (errBuf == IntPtr.Zero || maxBytes <= 0) {
			return null;
		}
		int len = 0;
		while (len < maxBytes && Marshal.ReadByte(errBuf, len) != 0) {
			len++;
		}
		if (len == 0) {
			return null;
		}
		byte[] bytes = new byte[len];
		Marshal.Copy(errBuf, bytes, 0, len);
		return Encoding.UTF8.GetString(bytes);
	}

	/// <summary>Extracts and loads the embedded native FFmpeg + bridge DLLs once per process.</summary>
	public static bool EnsureLoaded() => CodecLoader.EnsureLoaded();
}
