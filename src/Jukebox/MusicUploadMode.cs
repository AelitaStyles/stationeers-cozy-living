// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

namespace CozyLiving;

/// <summary>
/// Server policy controlling Jukebox playback and client music uploads.
/// </summary>
public enum MusicUploadMode {
	/// <summary>Custom music playback, uploads, and downloads are disabled for everyone.</summary>
	Disabled = 0,

	/// <summary>Client uploads are disabled; players may only select tracks already in the server's CustomMusic folder.</summary>
	ServerOnly = 1,

	/// <summary>Only clients matching the whitelist (and the local host) may upload custom tracks; everyone may play server tracks.</summary>
	Whitelist = 2,

	/// <summary>Everyone except clients matching the blacklist may upload custom tracks.</summary>
	Blacklist = 3
}
