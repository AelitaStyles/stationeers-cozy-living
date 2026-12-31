// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace CozyLiving;

/// <summary>
/// Pure validation, content hashing, and display-name sanitisation for <c>.ogg</c> and <c>.mp3</c>
/// Jukebox audio files.
/// </summary>
public static class MusicFormatValidator {
	/// <summary>Minimum valid audio file size in bytes (256 bytes).</summary>
	public const int MinAudioBytes = 256;

	/// <summary>Maximum allowed display name length.</summary>
	public const int MaxDisplayNameLength = 64;

	/// <summary>Returns <c>true</c> when <paramref name="extension"/> is <c>.ogg</c> or <c>.mp3</c>.</summary>
	public static bool IsSupportedExtension(string extension) {
		if (string.IsNullOrWhiteSpace(extension)) {
			return false;
		}
		string ext = NormalizeExtension(extension);
		return ext == ".ogg" || ext == ".mp3";
	}

	/// <summary>Normalises an extension string to lowercase with a leading dot.</summary>
	public static string NormalizeExtension(string extension) {
		if (string.IsNullOrWhiteSpace(extension)) {
			return string.Empty;
		}
		string trimmed = extension.Trim().ToLowerInvariant();
		return trimmed.StartsWith(".", StringComparison.Ordinal) ? trimmed : "." + trimmed;
	}

	/// <summary>
	/// Validates that <paramref name="data"/> is within [<see cref="MinAudioBytes"/>, <paramref name="maxBytes"/>]
	/// and matches either an Ogg Vorbis (<c>OggS</c>) or MP3 (<c>ID3</c> / MPEG frame sync) header.
	/// </summary>
	public static bool ValidateAudioBytes(byte[] data, string extension, int maxBytes, out string error) {
		error = null;
		if (data == null || data.Length < MinAudioBytes) {
			error = "Audio file is empty or too small.";
			return false;
		}
		if (data.Length > maxBytes) {
			error = $"Audio file exceeds limit ({maxBytes / (1024 * 1024)} MB).";
			return false;
		}

		string ext = NormalizeExtension(extension);
		if (ext == ".ogg") {
			if (HasOggHeader(data)) {
				return true;
			}
			error = "Invalid OGG header.";
			return false;
		}

		if (ext == ".mp3") {
			if (HasMp3Header(data)) {
				return true;
			}
			error = "Invalid MP3 header.";
			return false;
		}

		error = "Unsupported audio format (use .ogg or .mp3).";
		return false;
	}

	/// <summary>Computes the lowercase 64-character SHA-256 hex digest of <paramref name="data"/>.</summary>
	public static string ComputeSha256Hex(byte[] data) {
		if (data == null || data.Length == 0) {
			return string.Empty;
		}
		using SHA256 sha = SHA256.Create();
		byte[] hash = sha.ComputeHash(data);
		StringBuilder sb = new(hash.Length * 2);
		for (int i = 0; i < hash.Length; i++) {
			sb.Append(hash[i].ToString("x2"));
		}
		return sb.ToString();
	}

	/// <summary>Returns <c>true</c> when <paramref name="hash"/> is a valid 64-char lowercase hex SHA-256 digest.</summary>
	public static bool IsValidSha256Hex(string hash) {
		if (string.IsNullOrEmpty(hash) || hash.Length != 64) {
			return false;
		}
		for (int i = 0; i < hash.Length; i++) {
			char c = hash[i];
			bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
			if (!hex) {
				return false;
			}
		}
		return true;
	}

	/// <summary>Sanitises a filename or user track label into a safe single-line display name.</summary>
	public static string SanitizeDisplayName(string rawName) {
		if (string.IsNullOrWhiteSpace(rawName)) {
			return "Untitled Track";
		}

		string baseName = Path.GetFileNameWithoutExtension(rawName.Trim());
		if (string.IsNullOrWhiteSpace(baseName)) {
			return "Untitled Track";
		}

		StringBuilder sb = new(Math.Min(baseName.Length, MaxDisplayNameLength));
		for (int i = 0; i < baseName.Length && sb.Length < MaxDisplayNameLength; i++) {
			char c = baseName[i];
			sb.Append(IsInvalidDisplayChar(c) ? ' ' : c);
		}

		string cleaned = sb.ToString().Trim();
		return string.IsNullOrEmpty(cleaned) ? "Untitled Track" : cleaned;
	}

	private static bool IsInvalidDisplayChar(char c) =>
		c == '|' || c == '\r' || c == '\n' || c == '\t' || char.IsControl(c);

	private static bool HasOggHeader(byte[] data) =>
		data.Length >= 4
		&& data[0] == (byte)'O'
		&& data[1] == (byte)'g'
		&& data[2] == (byte)'g'
		&& data[3] == (byte)'S';

	private static bool HasMp3Header(byte[] data) {
		if (data.Length < 3) {
			return false;
		}
		// ID3v2 tag header
		if (data[0] == (byte)'I' && data[1] == (byte)'D' && data[2] == (byte)'3') {
			return true;
		}
		// Raw MPEG audio frame sync (11 set bits: 0xFF followed by 0xE0..0xFF)
		return data[0] == 0xFF && (data[1] & 0xE0) == 0xE0;
	}
}
