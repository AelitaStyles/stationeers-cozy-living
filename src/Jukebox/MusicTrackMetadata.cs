// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

namespace CozyLiving;

/// <summary>Origin of a track known to the Jukebox library.</summary>
public enum MusicTrackSource {
	/// <summary>Scanned from the local client's <c>CustomMusic</c> folder (requires upload in multiplayer).</summary>
	Local = 0,

	/// <summary>Pre-installed on the server's <c>CustomMusic</c> folder (playable even in <see cref="MusicUploadMode.ServerOnly"/>).</summary>
	ServerLibrary = 1,

	/// <summary>Uploaded by a player and cached on the server/client.</summary>
	Uploaded = 2
}

/// <summary>Immutable descriptor for a single audio track in the Jukebox catalogue or playlist.</summary>
public readonly struct MusicTrackMetadata {
	/// <summary>Lowercase 64-character SHA-256 hex digest of the raw file bytes.</summary>
	public readonly string Hash;

	/// <summary>Sanitised human-readable track title.</summary>
	public readonly string DisplayName;

	/// <summary>Normalised lowercase extension (<c>.ogg</c> or <c>.mp3</c>).</summary>
	public readonly string Extension;

	/// <summary>Raw file size in bytes.</summary>
	public readonly int ByteLength;

	/// <summary>Where this track originated.</summary>
	public readonly MusicTrackSource Source;

	/// <summary>Creates a new track descriptor.</summary>
	public MusicTrackMetadata(
		string hash,
		string displayName,
		string extension,
		int byteLength,
		MusicTrackSource source
	) {
		Hash = hash ?? string.Empty;
		DisplayName = MusicFormatValidator.SanitizeDisplayName(displayName);
		Extension = MusicFormatValidator.NormalizeExtension(extension);
		ByteLength = byteLength;
		Source = source;
	}
}
