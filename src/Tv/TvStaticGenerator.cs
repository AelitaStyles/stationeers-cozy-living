// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using UnityEngine;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Generates a lightweight procedural monochrome CRT snow texture with subtle horizontal
/// scanlines, animated by shifting UV offsets so weak/lost TV reception costs near-zero CPU.
/// </summary>
internal static class TvStaticGenerator {
	private const int Width = 128;
	private const int Height = 96;

	private static Texture2D _snowTexture;

	/// <summary>Returns the shared procedural CRT snow texture, creating it lazily on demand.</summary>
	public static Texture2D GetOrCreateSnowTexture() {
		if (_snowTexture != null) {
			return _snowTexture;
		}

		Texture2D tex = new(Width, Height, TextureFormat.RGBA32, mipChain: false) {
			name = "CozyTvStaticSnow",
			wrapMode = TextureWrapMode.Repeat,
			filterMode = FilterMode.Point
		};

		Color32[] pixels = new Color32[Width * Height];
		uint rng = 0x5EED1234u;
		for (int y = 0; y < Height; y++) {
			float scanline = (y & 1) == 0 ? 1f : 0.72f;
			int row = y * Width;
			for (int x = 0; x < Width; x++) {
				rng ^= rng << 13;
				rng ^= rng >> 17;
				rng ^= rng << 5;
				byte shade = (byte)(35 + ((rng & 0xFF) * 205 / 255) * scanline);
				pixels[row + x] = new Color32(shade, shade, shade, 255);
			}
		}

		tex.SetPixels32(pixels);
		tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		_snowTexture = tex;
		return _snowTexture;
	}

	/// <summary>Computes a pseudo-random UV rect for the current animation frame (~24 fps).</summary>
	public static Rect ComputeAnimatedUvRect(float unscaledTime) {
		int frame = Mathf.FloorToInt(unscaledTime * 24f);
		float ox = ((frame * 37) % 100) * 0.01f;
		float oy = ((frame * 61) % 100) * 0.01f;
		return new Rect(ox, oy, 1f, 1f);
	}

	/// <summary>Destroys the cached snow texture on world teardown or shutdown.</summary>
	public static void Reset() {
		if (_snowTexture != null) {
			Object.Destroy(_snowTexture);
			_snowTexture = null;
		}
	}
}
