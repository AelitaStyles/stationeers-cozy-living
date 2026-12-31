// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Stationeers.MediaKit;

namespace CozyLiving;

/// <summary>
/// Manages local <c>CustomMusic</c> scanning, the server-advertised catalogue, and the
/// content-addressed <c>CustomMusicCache</c> disk store with LRU eviction.
/// </summary>
internal static class MusicDiskStore {
	private static readonly string[] ManagedCacheExtensions = { ".ogg", ".mp3" };
	private static readonly ContentAddressedDiskCache DiskCache = new(
		JukeboxConfig.GetCacheDirectory,
		useAccessTimeForLru: false
	);
	private static readonly object Sync = new();
	private static readonly Dictionary<string, string> HashToPath = new(StringComparer.Ordinal);
	private static readonly Dictionary<string, MusicTrackMetadata> LocalLibrary = new(StringComparer.Ordinal);
	private static readonly Dictionary<string, MusicTrackMetadata> ServerCatalog = new(StringComparer.Ordinal);

	/// <summary>Raised on the main thread when the server music catalogue updates.</summary>
	public static event Action OnCatalogChanged;

	/// <summary>Scans the local <c>CustomMusic</c> directory for valid <c>.ogg</c>/<c>.mp3</c> files.</summary>
	public static List<MusicTrackMetadata> ScanLocalFolder() {
		string folder = JukeboxConfig.GetCustomMusicDirectory();
		int maxBytes = JukeboxConfig.EffectiveMaxUploadBytes;
		List<MusicTrackMetadata> scanned = new();

		string[] files;
		try {
			files = Directory.GetFiles(folder, "*.*", SearchOption.TopDirectoryOnly);
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogWarning($"Failed to scan CustomMusic folder '{folder}': {ex.Message}");
			return scanned;
		}

		Array.Sort(files, StringComparer.OrdinalIgnoreCase);
		lock (Sync) {
			LocalLibrary.Clear();
			for (int i = 0; i < files.Length; i++) {
				TryIndexLocalFile(files[i], maxBytes, scanned);
			}
		}

		return scanned;
	}

	/// <summary>Returns a snapshot of the local <c>CustomMusic</c> tracks.</summary>
	public static MusicTrackMetadata[] SnapshotLocalLibrary() {
		lock (Sync) {
			return LocalLibrary.Values.OrderBy(t => t.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();
		}
	}

	/// <summary>Returns a snapshot of tracks advertised by the server (or local library when hosting/SP).</summary>
	public static MusicTrackMetadata[] SnapshotServerCatalog() {
		lock (Sync) {
			if (ServerCatalog.Count > 0) {
				return ServerCatalog.Values.OrderBy(t => t.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();
			}
			return LocalLibrary.Values.OrderBy(t => t.DisplayName, StringComparer.OrdinalIgnoreCase).ToArray();
		}
	}

	/// <summary>Replaces the client's view of the server music catalogue.</summary>
	public static void ApplyServerCatalog(MusicTrackMetadata[] tracks) {
		lock (Sync) {
			ServerCatalog.Clear();
			if (tracks != null) {
				for (int i = 0; i < tracks.Length; i++) {
					if (MusicFormatValidator.IsValidSha256Hex(tracks[i].Hash)) {
						ServerCatalog[tracks[i].Hash] = tracks[i];
					}
				}
			}
		}
		OnCatalogChanged?.Invoke();
	}

	/// <summary>Adds or updates a single entry in the server catalogue (e.g. after a client upload).</summary>
	public static void UpsertServerCatalogEntry(MusicTrackMetadata meta) {
		if (!MusicFormatValidator.IsValidSha256Hex(meta.Hash)) {
			return;
		}
		lock (Sync) {
			ServerCatalog[meta.Hash] = meta;
		}
		OnCatalogChanged?.Invoke();
	}

	/// <summary>Returns <c>true</c> if <paramref name="hash"/> exists in the local folder or disk cache.</summary>
	public static bool TryGetFilePath(string hash, out string filePath, out string extension) {
		filePath = null;
		extension = null;
		if (!MusicFormatValidator.IsValidSha256Hex(hash)) {
			return false;
		}

		lock (Sync) {
			if (HashToPath.TryGetValue(hash, out string known) && File.Exists(known)) {
				filePath = known;
				extension = MusicFormatValidator.NormalizeExtension(Path.GetExtension(known));
				return true;
			}
		}

		string cacheDir = JukeboxConfig.GetCacheDirectory();
		if (TryProbeCacheFile(cacheDir, hash, ".ogg", out filePath)) {
			extension = ".ogg";
			return true;
		}
		if (TryProbeCacheFile(cacheDir, hash, ".mp3", out filePath)) {
			extension = ".mp3";
			return true;
		}

		return false;
	}

	/// <summary>Reads the raw bytes of a cached or local track by <paramref name="hash"/>.</summary>
	public static bool TryReadTrackBytes(string hash, out byte[] bytes, out string extension, out string displayName) {
		bytes = null;
		extension = null;
		displayName = "Track";
		if (!TryGetFilePath(hash, out string path, out extension)) {
			return false;
		}

		try {
			bytes = File.ReadAllBytes(path);
			lock (Sync) {
				if (ServerCatalog.TryGetValue(hash, out MusicTrackMetadata srv)) {
					displayName = srv.DisplayName;
				} else if (LocalLibrary.TryGetValue(hash, out MusicTrackMetadata loc)) {
					displayName = loc.DisplayName;
				} else {
					displayName = MusicFormatValidator.SanitizeDisplayName(Path.GetFileName(path));
				}
			}
			return true;
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogWarning($"Failed to read music file '{path}': {ex.Message}");
			return false;
		}
	}

	/// <summary>Validates and writes raw audio bytes into <c>CustomMusicCache</c>, evicting old entries if needed.</summary>
	public static bool TryStoreCachedBytes(
		byte[] bytes,
		string extension,
		string displayName,
		MusicTrackSource source,
		out MusicTrackMetadata metadata,
		out string error
	) {
		metadata = default;
		string ext = MusicFormatValidator.NormalizeExtension(extension);
		if (!MusicFormatValidator.ValidateAudioBytes(bytes, ext, JukeboxConfig.EffectiveMaxUploadBytes, out error)) {
			return false;
		}

		string hash = MusicFormatValidator.ComputeSha256Hex(bytes);
		long maxCacheBytes = (long)JukeboxConfig.MaxCacheMb * 1024L * 1024L;
		if (!DiskCache.TryWriteBlob(
			hash,
			ext,
			bytes,
			maxCacheBytes,
			ManagedCacheExtensions,
			out string destPath,
			out error,
			onEvictedHash: static stem => {
				lock (Sync) {
					HashToPath.Remove(stem);
				}
			},
			onWarning: static msg => CozyLivingPlugin.Log?.LogWarning(msg)
		)) {
			return false;
		}

		lock (Sync) {
			HashToPath[hash] = destPath;
		}

		metadata = new MusicTrackMetadata(hash, displayName, ext, bytes.Length, source);
		return true;
	}

	/// <summary>Clears session-specific server catalogue state on <c>WorldManager.ClearWorld</c>.</summary>
	public static void ClearSessionState() {
		lock (Sync) {
			ServerCatalog.Clear();
		}
	}

	private static void TryIndexLocalFile(string filePath, int maxBytes, List<MusicTrackMetadata> output) {
		string ext = MusicFormatValidator.NormalizeExtension(Path.GetExtension(filePath));
		if (!MusicFormatValidator.IsSupportedExtension(ext)) {
			return;
		}

		try {
			FileInfo info = new(filePath);
			if (info.Length < MusicFormatValidator.MinAudioBytes || info.Length > maxBytes) {
				return;
			}
			byte[] bytes = File.ReadAllBytes(filePath);
			if (!MusicFormatValidator.ValidateAudioBytes(bytes, ext, maxBytes, out _)) {
				return;
			}

			string hash = MusicFormatValidator.ComputeSha256Hex(bytes);
			string title = MusicFormatValidator.SanitizeDisplayName(info.Name);
			MusicTrackMetadata meta = new(hash, title, ext, bytes.Length, MusicTrackSource.Local);
			HashToPath[hash] = filePath;
			LocalLibrary[hash] = meta;
			output.Add(meta);
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogWarning($"Skipping unreadable music file '{filePath}': {ex.Message}");
		}
	}

	private static bool TryProbeCacheFile(string cacheDir, string hash, string ext, out string path) {
		path = Path.Combine(cacheDir, hash + ext);
		if (!File.Exists(path)) {
			return false;
		}
		lock (Sync) {
			HashToPath[hash] = path;
		}
		return true;
	}
}
