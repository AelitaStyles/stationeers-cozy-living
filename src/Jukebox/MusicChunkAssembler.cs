// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Networking;
using Stationeers.ModKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Reassembles incoming 64 KB audio chunks, verifies SHA-256 digests, enforces per-client
/// upload rate limits, and stores completed tracks into <see cref="MusicDiskStore"/>.
/// </summary>
internal sealed class MusicChunkAssembler {
	private const int MaxPendingAssemblies = 8;

	private sealed class IncomingAssembly {
		public string Hash;
		public string Extension;
		public string DisplayName;
		public byte[] Buffer;
		public bool[] ReceivedChunks;
		public int ReceivedCount;
		public int TotalChunks;
		public bool IsUpload;
		public float LastActivityTime;
	}

	private readonly Dictionary<string, IncomingAssembly> _incoming = new(StringComparer.Ordinal);
	private SlidingWindowRateLimiter<long> _uploadLimiter;

	/// <summary>Returns <c>true</c> if <paramref name="hash"/> is currently being reassembled.</summary>
	public bool IsReceiving(string hash) => _incoming.ContainsKey(hash);

	/// <summary>Clears all pending assemblies and rate-limit windows.</summary>
	public void Clear() {
		_incoming.Clear();
		_uploadLimiter?.Clear();
	}

	/// <summary>Accepts one validated chunk and finalises the track when all chunks have arrived.</summary>
	public bool AcceptChunk(long senderId, MusicChunkDataMessage msg, out MusicTrackMetadata completedUpload) {
		completedUpload = default;
		int maxBytes = JukeboxConfig.EffectiveMaxUploadBytes;
		if (!IsChunkHeaderValid(msg, maxBytes)) {
			return false;
		}

		string key = msg.IsUpload ? $"{senderId}:{msg.Hash}" : msg.Hash;
		if (!_incoming.TryGetValue(key, out IncomingAssembly asm)) {
			asm = TryStartAssembly(senderId, msg);
			if (asm == null) {
				return false;
			}
			_incoming[key] = asm;
		}

		WriteChunkIntoAssembly(asm, msg);
		if (asm.ReceivedCount < asm.TotalChunks) {
			return false;
		}

		_incoming.Remove(key);
		return FinalizeAssembly(asm, out completedUpload);
	}

	private IncomingAssembly TryStartAssembly(long senderId, MusicChunkDataMessage msg) {
		if (_incoming.Count >= MaxPendingAssemblies) {
			PruneStaleAssemblies();
		}
		if (_incoming.Count >= MaxPendingAssemblies) {
			return null;
		}
		if (msg.IsUpload && !CheckAndRecordUploadRateLimit(senderId)) {
			return null;
		}

		return new IncomingAssembly {
			Hash = msg.Hash,
			Extension = MusicFormatValidator.NormalizeExtension(msg.Extension),
			DisplayName = MusicFormatValidator.SanitizeDisplayName(msg.DisplayName),
			Buffer = new byte[msg.TotalBytes],
			ReceivedChunks = new bool[msg.TotalChunks],
			TotalChunks = msg.TotalChunks,
			IsUpload = msg.IsUpload,
			LastActivityTime = Time.unscaledTime
		};
	}

	private static bool IsChunkHeaderValid(MusicChunkDataMessage msg, int maxBytes) {
		if (!MusicFormatValidator.IsValidSha256Hex(msg.Hash)
			|| !MusicFormatValidator.IsSupportedExtension(msg.Extension)
			|| msg.TotalBytes < MusicFormatValidator.MinAudioBytes
			|| msg.TotalBytes > maxBytes
			|| msg.TotalChunks <= 0
			|| msg.ChunkIndex < 0
			|| msg.ChunkIndex >= msg.TotalChunks
			|| msg.Data == null
			|| msg.Data.Length == 0) {
			return false;
		}

		int expectedChunks = (msg.TotalBytes + MusicChunkDataMessage.MaxChunkBytes - 1) / MusicChunkDataMessage.MaxChunkBytes;
		return msg.TotalChunks == expectedChunks;
	}

	private static void WriteChunkIntoAssembly(IncomingAssembly asm, MusicChunkDataMessage msg) {
		if (asm.ReceivedChunks[msg.ChunkIndex]) {
			return;
		}
		int offset = msg.ChunkIndex * MusicChunkDataMessage.MaxChunkBytes;
		if (offset + msg.Data.Length > asm.Buffer.Length) {
			return;
		}
		Buffer.BlockCopy(msg.Data, 0, asm.Buffer, offset, msg.Data.Length);
		asm.ReceivedChunks[msg.ChunkIndex] = true;
		asm.ReceivedCount++;
		asm.LastActivityTime = Time.unscaledTime;
	}

	private static bool FinalizeAssembly(IncomingAssembly asm, out MusicTrackMetadata completedUpload) {
		completedUpload = default;
		string actualHash = MusicFormatValidator.ComputeSha256Hex(asm.Buffer);
		if (!string.Equals(actualHash, asm.Hash, StringComparison.Ordinal)) {
			CozyLivingPlugin.Log?.LogWarning($"Rejected corrupted music transfer '{asm.DisplayName}' (hash mismatch).");
			return false;
		}

		MusicTrackSource src = asm.IsUpload ? MusicTrackSource.Uploaded : MusicTrackSource.ServerLibrary;
		if (!MusicDiskStore.TryStoreCachedBytes(asm.Buffer, asm.Extension, asm.DisplayName, src, out MusicTrackMetadata meta, out string err)) {
			CozyLivingPlugin.Log?.LogWarning($"Rejected music transfer '{asm.DisplayName}': {err}");
			return false;
		}

		if (asm.IsUpload && NetworkManager.IsServer) {
			MusicDiskStore.UpsertServerCatalogEntry(meta);
			completedUpload = meta;
			return true;
		}
		return false;
	}

	private bool CheckAndRecordUploadRateLimit(long senderId) {
		if (senderId <= 0) {
			return true;
		}
		int maxPerMinute = Math.Max(1, JukeboxConfig.MaxUploadsPerMinute);
		if (_uploadLimiter == null || _uploadLimiter.MaxEventsPerWindow != maxPerMinute) {
			_uploadLimiter = new SlidingWindowRateLimiter<long>(maxPerMinute, 60.0);
		}
		return _uploadLimiter.TryAcquire(senderId);
	}

	private void PruneStaleAssemblies() {
		float now = Time.unscaledTime;
		List<string> stale = new();
		foreach (KeyValuePair<string, IncomingAssembly> kvp in _incoming) {
			if (now - kvp.Value.LastActivityTime > 30f) {
				stale.Add(kvp.Key);
			}
		}
		for (int i = 0; i < stale.Count; i++) {
			_incoming.Remove(stale[i]);
		}
	}
}
