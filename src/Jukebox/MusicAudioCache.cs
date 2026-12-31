// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Asynchronously decodes cached <c>.ogg</c> and <c>.mp3</c> files into Unity <see cref="AudioClip"/>s
/// using Unity's built-in FMOD backend, keeping a small LRU pool in RAM.
/// </summary>
internal static class MusicAudioCache {
	private const int MaxCachedClips = 6;

	private sealed class ClipEntry {
		public AudioClip Clip;
		public float LastUsedTime;
	}

	private static readonly Dictionary<string, ClipEntry> Clips = new(StringComparer.Ordinal);
	private static readonly HashSet<string> LoadingHashes = new(StringComparer.Ordinal);
	private static readonly Dictionary<string, string> FailedHashes = new(StringComparer.Ordinal);
	private static int _generation;

	/// <summary>Returns a decoded <see cref="AudioClip"/> if already in RAM, updating its LRU timestamp.</summary>
	public static bool TryGetClip(string hash, out AudioClip clip) {
		clip = null;
		if (string.IsNullOrEmpty(hash) || !Clips.TryGetValue(hash, out ClipEntry entry)) {
			return false;
		}
		if (entry.Clip == null) {
			Clips.Remove(hash);
			return false;
		}
		entry.LastUsedTime = Time.unscaledTime;
		clip = entry.Clip;
		return true;
	}

	/// <summary>Returns a decode error message if <paramref name="hash"/> failed to decode, or <c>null</c>.</summary>
	public static string GetError(string hash) =>
		!string.IsNullOrEmpty(hash) && FailedHashes.TryGetValue(hash, out string err) ? err : null;

	/// <summary>Starts an async decode of <paramref name="hash"/> if its file is present on disk.</summary>
	public static void RequestDecodeIfOnDisk(string hash) {
		if (Assets.Scripts.GameManager.IsBatchMode
			|| string.IsNullOrEmpty(hash)
			|| Clips.ContainsKey(hash)
			|| LoadingHashes.Contains(hash)
			|| FailedHashes.ContainsKey(hash)) {
			return;
		}

		if (!MusicDiskStore.TryGetFilePath(hash, out string path, out string ext)) {
			return;
		}

		AudioType audioType = ext == ".mp3" ? AudioType.MPEG : AudioType.OGGVORBIS;
		LoadingHashes.Add(hash);
		StartDecodeRequest(hash, path, audioType);
	}

	/// <summary>Destroys all cached <see cref="AudioClip"/>s and clears state on world teardown or shutdown.</summary>
	public static void ClearAll() {
		_generation++;
		foreach (AudioClip clip in Clips.Values.Select(entry => entry.Clip).Where(clip => clip != null)) {
			Object.Destroy(clip);
		}
		Clips.Clear();
		LoadingHashes.Clear();
		FailedHashes.Clear();
	}

	private static void StartDecodeRequest(string hash, string filePath, AudioType audioType) {
		int requestGen = _generation;
		UnityWebRequest request = null;
		try {
			string uri = new Uri(filePath).AbsoluteUri;
			request = UnityWebRequestMultimedia.GetAudioClip(uri, audioType);
			UnityWebRequestAsyncOperation op = request.SendWebRequest();
			UnityWebRequest ownedRequest = request;
			request = null;
			op.completed += _ => FinishDecodeRequest(hash, filePath, ownedRequest, requestGen);
		} catch (Exception ex) {
			request?.Dispose();
			LoadingHashes.Remove(hash);
			FailedHashes[hash] = $"Decode error: {ex.Message}";
			CozyLivingPlugin.Log?.LogWarning($"Jukebox exception decoding '{filePath}': {ex.Message}");
		}
	}

	private static void FinishDecodeRequest(string hash, string filePath, UnityWebRequest request, int requestGen) {
		try {
			if (requestGen != _generation) {
				return;
			}
			if (request.result != UnityWebRequest.Result.Success) {
				FailedHashes[hash] = $"Decode failed: {request.error}";
				CozyLivingPlugin.Log?.LogWarning($"Jukebox failed to decode '{filePath}': {request.error}");
				return;
			}

			AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
			if (clip == null || clip.length <= 0.05f) {
				if (clip != null) {
					Object.Destroy(clip);
				}
				FailedHashes[hash] = "Invalid or empty audio clip.";
				return;
			}

			clip.name = $"CozyMusic_{hash.Substring(0, 8)}";
			StoreClipWithEviction(hash, clip);
		} catch (Exception ex) {
			if (requestGen == _generation) {
				FailedHashes[hash] = $"Decode error: {ex.Message}";
			}
			CozyLivingPlugin.Log?.LogWarning($"Jukebox exception finalising '{filePath}': {ex.Message}");
		} finally {
			request.Dispose();
			if (requestGen == _generation) {
				LoadingHashes.Remove(hash);
			}
		}
	}

	private static void StoreClipWithEviction(string hash, AudioClip clip) {
		while (Clips.Count >= MaxCachedClips) {
			string oldestKey = FindOldestKey();
			if (oldestKey == null) {
				break;
			}
			if (Clips.TryGetValue(oldestKey, out ClipEntry victim) && victim.Clip != null) {
				Object.Destroy(victim.Clip);
			}
			Clips.Remove(oldestKey);
		}

		Clips[hash] = new ClipEntry {
			Clip = clip,
			LastUsedTime = Time.unscaledTime
		};
	}

	private static string FindOldestKey() {
		string oldest = null;
		float oldestTime = float.MaxValue;
		foreach (KeyValuePair<string, ClipEntry> kvp in Clips) {
			if (kvp.Value.LastUsedTime < oldestTime) {
				oldestTime = kvp.Value.LastUsedTime;
				oldest = kvp.Key;
			}
		}
		return oldest;
	}
}
