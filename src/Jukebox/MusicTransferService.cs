// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Manages rate-limited 64 KB chunked audio uploads (client -> server) and proximity-gated
/// downloads (server -> client), delegating reassembly to <see cref="MusicChunkAssembler"/>.
/// </summary>
internal sealed class MusicTransferService : MonoBehaviour {
	private const float ChunkSendIntervalSeconds = 0.04f;
	private const float RequestRetryCooldownSeconds = 15f;

	private static readonly SingletonHost<MusicTransferService> Host = new("CozyLiving_MusicTransferService");

	private sealed class OutgoingTransfer {
		public long TargetClientId;
		public string Hash;
		public string Extension;
		public string DisplayName;
		public byte[] Bytes;
		public int NextChunk;
		public int TotalChunks;
		public bool IsUpload;
	}

	private readonly Queue<OutgoingTransfer> _sendQueue = new();
	private readonly Dictionary<string, int> _queuedHashCounts = new(StringComparer.Ordinal);
	private readonly Dictionary<string, float> _requestedAt = new(StringComparer.Ordinal);
	private readonly MusicChunkAssembler _assembler = new();
	private float _nextSendTime;

	/// <summary>Ensures the transfer pump host exists.</summary>
	public static void EnsureInitialized() => Host.GetOrCreate();

	/// <summary>Broadcasts the server's active policy and track catalogue to all connected clients (or one client).</summary>
	public static void PushServerCatalog(long targetClientId = -1) {
		if (!NetworkManager.IsServer) {
			return;
		}

		MusicTrackMetadata[] local = MusicDiskStore.ScanLocalFolder().ToArray();
		for (int i = 0; i < local.Length; i++) {
			MusicDiskStore.UpsertServerCatalogEntry(new MusicTrackMetadata(
				local[i].Hash,
				local[i].DisplayName,
				local[i].Extension,
				local[i].ByteLength,
				MusicTrackSource.ServerLibrary
			));
		}

		MusicCatalogMessage msg = new(
			JukeboxConfig.LocalMode,
			JukeboxConfig.LocalMaxUploadBytes,
			MusicDiskStore.SnapshotServerCatalog()
		);
		if (targetClientId > 0) {
			msg.SendToClientId(targetClientId);
		} else {
			msg.SendToPeers();
		}
	}

	/// <summary>Requests a missing track from the server if not already cached or recently requested.</summary>
	public static void RequestTrackIfNeeded(string hash) {
		if (!JukeboxConfig.IsFeatureEnabled
			|| NetworkManager.IsServer
			|| !NetworkManager.IsClient
			|| !MusicFormatValidator.IsValidSha256Hex(hash)
			|| MusicDiskStore.TryGetFilePath(hash, out _, out _)) {
			return;
		}

		MusicTransferService inst = Host.GetOrCreate();
		float now = Time.unscaledTime;
		if (inst._requestedAt.TryGetValue(hash, out float prev) && now - prev < RequestRetryCooldownSeconds) {
			return;
		}
		inst._requestedAt[hash] = now;
		new MusicChunkRequestMessage(hash).SendToHost();
	}

	/// <summary>Queues a local track for chunked upload to the server (no-op in singleplayer/host).</summary>
	public static bool QueueUploadToServer(string hash, out string statusMessage) {
		statusMessage = null;
		if (!JukeboxConfig.CanLocalUserUpload) {
			statusMessage = "Uploads disabled by server.";
			return false;
		}
		if (!MusicDiskStore.TryReadTrackBytes(hash, out byte[] bytes, out string ext, out string name)) {
			statusMessage = "Track file missing.";
			return false;
		}
		if (!MusicFormatValidator.ValidateAudioBytes(bytes, ext, JukeboxConfig.EffectiveMaxUploadBytes, out statusMessage)) {
			return false;
		}

		if (NetworkManager.IsServer || !NetworkManager.IsClient) {
			MusicDiskStore.UpsertServerCatalogEntry(
				new MusicTrackMetadata(hash, name, ext, bytes.Length, MusicTrackSource.ServerLibrary)
			);
			return true;
		}

		Host.GetOrCreate().EnqueueOutgoing(targetClientId: -1, hash, ext, name, bytes, isUpload: true);
		statusMessage = $"Uploading {name}...";
		return true;
	}

	/// <summary>Returns <c>true</c> if <paramref name="hash"/> is currently being downloaded or uploaded.</summary>
	public static bool IsTransferActive(string hash) {
		MusicTransferService inst = Host.Instance;
		if (inst == null || string.IsNullOrEmpty(hash)) {
			return false;
		}
		return inst._assembler.IsReceiving(hash) || inst._queuedHashCounts.ContainsKey(hash);
	}

	/// <summary>Handles a client's chunk download request on the server.</summary>
	public static void HandleDownloadRequest(long clientId, string hash) {
		if (!NetworkManager.IsServer
			|| clientId <= 0
			|| !JukeboxConfig.IsFeatureEnabled
			|| !MusicFormatValidator.IsValidSha256Hex(hash)) {
			return;
		}

		if (MusicDiskStore.TryReadTrackBytes(hash, out byte[] bytes, out string ext, out string name)) {
			Host.GetOrCreate().EnqueueOutgoing(clientId, hash, ext, name, bytes, isUpload: false);
		}
	}

	/// <summary>Processes an incoming chunk on either server (upload) or client (download).</summary>
	public static void HandleIncomingChunk(long senderId, MusicChunkDataMessage msg) {
		if (msg == null || !JukeboxConfig.IsFeatureEnabled) {
			return;
		}
		if (msg.IsUpload) {
			if (!NetworkManager.IsServer || !JukeboxConfig.IsConnectionAllowedToUpload(senderId)) {
				return;
			}
		} else if (NetworkManager.IsServer) {
			return;
		}

		if (Host.GetOrCreate()._assembler.AcceptChunk(senderId, msg, out _)) {
			PushServerCatalog();
		}
	}

	/// <summary>Clears active transfer queues on world teardown.</summary>
	public static void ClearSessionState() {
		MusicTransferService inst = Host.Instance;
		if (inst == null) {
			return;
		}
		inst._sendQueue.Clear();
		inst._queuedHashCounts.Clear();
		inst._requestedAt.Clear();
		inst._assembler.Clear();
	}

	/// <summary>Destroys the service host on plugin unload.</summary>
	public static void Shutdown() {
		ClearSessionState();
		Host.Destroy();
	}

	private void OnDestroy() => Host.NotifyDestroyed(this);

	private void Update() {
		if (_sendQueue.Count == 0 || Time.unscaledTime < _nextSendTime) {
			return;
		}
		_nextSendTime = Time.unscaledTime + ChunkSendIntervalSeconds;
		PumpOneChunk();
	}

	private void EnqueueOutgoing(long targetClientId, string hash, string ext, string name, byte[] bytes, bool isUpload) {
		if (IsAlreadyQueued(targetClientId, hash, isUpload)) {
			return;
		}

		int chunkSize = MusicChunkDataMessage.MaxChunkBytes;
		int totalChunks = Math.Max(1, (bytes.Length + chunkSize - 1) / chunkSize);
		_queuedHashCounts[hash] = _queuedHashCounts.TryGetValue(hash, out int count) ? count + 1 : 1;
		_sendQueue.Enqueue(new OutgoingTransfer {
			TargetClientId = targetClientId,
			Hash = hash,
			Extension = ext,
			DisplayName = name,
			Bytes = bytes,
			NextChunk = 0,
			TotalChunks = totalChunks,
			IsUpload = isUpload
		});
	}

	private bool IsAlreadyQueued(long targetClientId, string hash, bool isUpload) {
		foreach (OutgoingTransfer existing in _sendQueue) {
			if (existing.IsUpload == isUpload
				&& existing.TargetClientId == targetClientId
				&& string.Equals(existing.Hash, hash, StringComparison.Ordinal)) {
				return true;
			}
		}
		return false;
	}

	private void PumpOneChunk() {
		OutgoingTransfer tx = _sendQueue.Peek();
		Client target = null;
		if (!tx.IsUpload) {
			target = Client.Find(tx.TargetClientId);
			if (target == null) {
				CompleteQueuedTransfer(tx.Hash);
				return;
			}
		}

		int chunkSize = MusicChunkDataMessage.MaxChunkBytes;
		int offset = tx.NextChunk * chunkSize;
		int length = Math.Min(chunkSize, tx.Bytes.Length - offset);
		byte[] slice = new byte[length];
		Buffer.BlockCopy(tx.Bytes, offset, slice, 0, length);

		MusicChunkDataMessage msg = new() {
			Hash = tx.Hash,
			Extension = tx.Extension,
			DisplayName = tx.DisplayName,
			TotalBytes = tx.Bytes.Length,
			ChunkIndex = tx.NextChunk,
			TotalChunks = tx.TotalChunks,
			IsUpload = tx.IsUpload,
			Data = slice
		};

		if (tx.IsUpload) {
			msg.SendToHost();
		} else {
			msg.SendToClient(target);
		}

		tx.NextChunk++;
		if (tx.NextChunk >= tx.TotalChunks) {
			CompleteQueuedTransfer(tx.Hash);
		}
	}

	private void CompleteQueuedTransfer(string hash) {
		_sendQueue.Dequeue();
		if (_queuedHashCounts.TryGetValue(hash, out int count) && count > 1) {
			_queuedHashCounts[hash] = count - 1;
		} else {
			_queuedHashCounts.Remove(hash);
		}
	}
}
