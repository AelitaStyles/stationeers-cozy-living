// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts.Networking;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;

namespace CozyLiving;

/// <summary>
/// Synchronises a Jukebox circuitboard's full playlist, linked speakers, and playback state.
/// </summary>
public sealed class JukeboxStateMessage : BoardPayloadMessageBase<JukeboxCircuitboard> {
	/// <inheritdoc />
	protected override int MaxPayloadLength => 65536;

	/// <inheritdoc />
	protected override bool IsFeatureEnabled => JukeboxConfig.IsFeatureEnabled;

	/// <summary>Default constructor required by LaunchPadBooster deserialisation.</summary>
	public JukeboxStateMessage() { }

	/// <summary>Creates a state sync message for <paramref name="referenceId"/>.</summary>
	public JukeboxStateMessage(long referenceId, string payload) : base(referenceId, payload) { }

	/// <inheritdoc />
	protected override void ApplyToBoard(JukeboxCircuitboard board, string payload, long clientId) =>
		board.ApplyNetworkPayload(payload, clientId);
}

/// <summary>
/// Pushes the server's active <see cref="MusicUploadMode"/>, max file size, and available track catalogue to clients.
/// </summary>
public sealed class MusicCatalogMessage : INetworkMessage {
	private const int MaxCatalogEntries = 512;

	/// <summary>Server's active upload/playback policy.</summary>
	public byte Mode { get; set; }

	/// <summary>Server's maximum file size in bytes.</summary>
	public int MaxUploadBytes { get; set; }

	/// <summary>Tracks available on the server.</summary>
	public MusicTrackMetadata[] Tracks { get; set; } = Array.Empty<MusicTrackMetadata>();

	/// <summary>Default constructor required by LaunchPadBooster deserialisation.</summary>
	public MusicCatalogMessage() { }

	/// <summary>Creates a server catalogue and policy broadcast.</summary>
	public MusicCatalogMessage(MusicUploadMode mode, int maxUploadBytes, MusicTrackMetadata[] tracks) {
		Mode = (byte)mode;
		MaxUploadBytes = maxUploadBytes;
		Tracks = tracks ?? Array.Empty<MusicTrackMetadata>();
	}

	/// <summary>Writes policy and track descriptors to the network stream.</summary>
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteByte(Mode);
		writer.WriteInt32(MaxUploadBytes);
		int count = Math.Min(Tracks?.Length ?? 0, MaxCatalogEntries);
		writer.WriteInt32(count);
		for (int i = 0; i < count; i++) {
			MusicTrackMetadata t = Tracks[i];
			writer.WriteString(t.Hash);
			writer.WriteString(t.DisplayName);
			writer.WriteString(t.Extension);
			writer.WriteInt32(t.ByteLength);
			writer.WriteByte((byte)t.Source);
		}
	}

	/// <summary>Reads policy and track descriptors from the network stream.</summary>
	public void Deserialize(RocketBinaryReader reader) {
		Mode = reader.ReadByte();
		MaxUploadBytes = reader.ReadInt32();
		int count = reader.ReadInt32();
		if (count <= 0 || count > MaxCatalogEntries) {
			Tracks = Array.Empty<MusicTrackMetadata>();
			return;
		}

		MusicTrackMetadata[] list = new MusicTrackMetadata[count];
		for (int i = 0; i < count; i++) {
			string hash = reader.ReadString() ?? string.Empty;
			string name = reader.ReadString() ?? string.Empty;
			string ext = reader.ReadString() ?? string.Empty;
			int size = reader.ReadInt32();
			MusicTrackSource src = (MusicTrackSource)Math.Min(reader.ReadByte(), (byte)MusicTrackSource.Uploaded);
			list[i] = new MusicTrackMetadata(hash, name, ext, size, src);
		}
		Tracks = list;
	}

	/// <summary>Applies the received policy and server catalogue on remote clients.</summary>
	public void Process(long clientId) {
		if (NetworkManager.IsServer) {
			return;
		}
		MusicUploadMode mode = Mode <= (byte)MusicUploadMode.Blacklist
			? (MusicUploadMode)Mode
			: MusicUploadMode.Disabled;
		JukeboxConfig.ApplyServerPolicy(mode, MaxUploadBytes);
		MusicDiskStore.ApplyServerCatalog(Tracks);
	}
}

/// <summary>
/// Client-to-server request to stream a track by SHA-256 hash in 64 KB chunks.
/// </summary>
public sealed class MusicChunkRequestMessage : INetworkMessage {
	/// <summary>Requested 64-char SHA-256 track hash.</summary>
	public string Hash { get; set; } = string.Empty;

	/// <summary>Default constructor required by LaunchPadBooster deserialisation.</summary>
	public MusicChunkRequestMessage() { }

	/// <summary>Creates a track download request.</summary>
	public MusicChunkRequestMessage(string hash) {
		Hash = hash ?? string.Empty;
	}

	/// <summary>Writes the requested track hash.</summary>
	public void Serialize(RocketBinaryWriter writer) => writer.WriteString(Hash ?? string.Empty);

	/// <summary>Reads the requested track hash.</summary>
	public void Deserialize(RocketBinaryReader reader) => Hash = reader.ReadString() ?? string.Empty;

	/// <summary>Queues a rate-limited chunked send back to <paramref name="clientId"/> on the server.</summary>
	public void Process(long clientId) {
		if (!NetworkManager.IsServer || !JukeboxConfig.IsFeatureEnabled) {
			return;
		}
		MusicTransferService.HandleDownloadRequest(clientId, Hash);
	}
}

/// <summary>
/// Transfers one 64 KB chunk of an audio file (either client-to-server upload or server-to-client download).
/// </summary>
public sealed class MusicChunkDataMessage : INetworkMessage {
	/// <summary>Maximum bytes carried per chunk message (64 KB, safely under LaunchPadBooster's 1 MB cap).</summary>
	public const int MaxChunkBytes = 64 * 1024;

	/// <summary>Expected 64-char SHA-256 digest of the complete file.</summary>
	public string Hash { get; set; } = string.Empty;

	/// <summary>File extension (<c>.ogg</c> or <c>.mp3</c>).</summary>
	public string Extension { get; set; } = string.Empty;

	/// <summary>Sanitised track display name.</summary>
	public string DisplayName { get; set; } = string.Empty;

	/// <summary>Total raw file length in bytes.</summary>
	public int TotalBytes { get; set; }

	/// <summary>Zero-based index of this chunk.</summary>
	public int ChunkIndex { get; set; }

	/// <summary>Total number of chunks for this file.</summary>
	public int TotalChunks { get; set; }

	/// <summary><c>true</c> for client-to-server uploads; <c>false</c> for server-to-client downloads.</summary>
	public bool IsUpload { get; set; }

	/// <summary>Raw chunk payload bytes.</summary>
	public byte[] Data { get; set; } = Array.Empty<byte>();

	/// <summary>Default constructor required by LaunchPadBooster deserialisation.</summary>
	public MusicChunkDataMessage() { }

	/// <summary>Writes chunk metadata and bounded byte payload.</summary>
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteString(Hash ?? string.Empty);
		writer.WriteString(Extension ?? string.Empty);
		writer.WriteString(DisplayName ?? string.Empty);
		writer.WriteInt32(TotalBytes);
		writer.WriteInt32(ChunkIndex);
		writer.WriteInt32(TotalChunks);
		writer.WriteBoolean(IsUpload);
		BinaryIoHelper.WriteByteArray(writer, Data);
	}

	/// <summary>Reads chunk metadata and bounded byte payload.</summary>
	public void Deserialize(RocketBinaryReader reader) {
		Hash = reader.ReadString() ?? string.Empty;
		Extension = reader.ReadString() ?? string.Empty;
		DisplayName = reader.ReadString() ?? string.Empty;
		TotalBytes = reader.ReadInt32();
		ChunkIndex = reader.ReadInt32();
		TotalChunks = reader.ReadInt32();
		IsUpload = reader.ReadBoolean();
		Data = BinaryIoHelper.ReadByteArray(reader, MaxChunkBytes);
	}

	/// <summary>Passes the received chunk to <see cref="MusicTransferService"/> for reassembly.</summary>
	public void Process(long clientId) {
		MusicTransferService.HandleIncomingChunk(clientId, this);
	}
}
