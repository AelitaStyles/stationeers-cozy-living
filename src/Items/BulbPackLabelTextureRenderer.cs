// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Procedurally renders and caches <c>348x128</c> packaging label textures for each selectable
/// <see cref="BulbTemperature"/> using a crisp 5x7 bitmap font.
/// </summary>
internal static class BulbPackLabelTextureRenderer {
	/// <summary>Label texture width in pixels.</summary>
	public const int LabelWidth = 348;

	/// <summary>Label texture height in pixels.</summary>
	public const int LabelHeight = 128;

	private static readonly Color32 PaperBg = new(245, 243, 238, 255);
	private static readonly Color32 BorderColor = new(34, 34, 34, 255);
	private static readonly Color32 TitleColor = new(24, 24, 24, 255);
	private static readonly Color32 SubtitleColor = new(56, 56, 56, 255);

	// 5x7 uppercase + digit bitmap glyphs (row 0 = top, bit 4 = leftmost pixel).
	private static readonly Dictionary<char, byte[]> Font5x7 = new() {
		['0'] = new byte[] { 0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E },
		['1'] = new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E },
		['2'] = new byte[] { 0x0E, 0x11, 0x01, 0x02, 0x04, 0x08, 0x1F },
		['3'] = new byte[] { 0x1F, 0x02, 0x04, 0x02, 0x01, 0x11, 0x0E },
		['4'] = new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 },
		['5'] = new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E },
		['6'] = new byte[] { 0x06, 0x08, 0x10, 0x1E, 0x11, 0x11, 0x0E },
		['7'] = new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08 },
		['8'] = new byte[] { 0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E },
		['9'] = new byte[] { 0x0E, 0x11, 0x11, 0x0F, 0x01, 0x02, 0x0C },
		['A'] = new byte[] { 0x0E, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 },
		['C'] = new byte[] { 0x0E, 0x11, 0x10, 0x10, 0x10, 0x11, 0x0E },
		['D'] = new byte[] { 0x1C, 0x12, 0x11, 0x11, 0x11, 0x12, 0x1C },
		['E'] = new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F },
		['F'] = new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10 },
		['G'] = new byte[] { 0x0E, 0x11, 0x10, 0x17, 0x11, 0x11, 0x0F },
		['H'] = new byte[] { 0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 },
		['I'] = new byte[] { 0x0E, 0x04, 0x04, 0x04, 0x04, 0x04, 0x0E },
		['K'] = new byte[] { 0x11, 0x12, 0x14, 0x18, 0x14, 0x12, 0x11 },
		['L'] = new byte[] { 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x1F },
		['M'] = new byte[] { 0x11, 0x1B, 0x15, 0x15, 0x11, 0x11, 0x11 },
		['N'] = new byte[] { 0x11, 0x19, 0x15, 0x13, 0x11, 0x11, 0x11 },
		['O'] = new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E },
		['R'] = new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11 },
		['S'] = new byte[] { 0x0F, 0x10, 0x10, 0x0E, 0x01, 0x01, 0x1E },
		['T'] = new byte[] { 0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04 },
		['U'] = new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E },
		['W'] = new byte[] { 0x11, 0x11, 0x11, 0x15, 0x15, 0x1B, 0x11 },
		['Y'] = new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x04, 0x04, 0x04 },
		[' '] = new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }
	};

	/// <summary>Resolves the template material used as the base for matte label variants.</summary>
	public static Material ResolveTemplateMaterial(LightBulbPack pack, ref Material ownedFallbackTemplate) {
		SprayCan can = Prefab.Find<SprayCan>("ItemSprayCanWhite");
		Material template = can != null ? can.PaintMaterial : null;
		if (template != null) {
			return template;
		}

		if (ownedFallbackTemplate == null) {
			Shader shader = PrefabMaterialHelper.ResolveStationeersShader(pack);
			if (shader != null) {
				ownedFallbackTemplate = new Material(shader) {
					name = "CozyLabel_FallbackTemplate",
					hideFlags = HideFlags.HideAndDontSave
				};
			}
		}
		return ownedFallbackTemplate;
	}

	/// <summary>Creates a fresh <c>348x128</c> procedural label texture for <paramref name="temperature"/>.</summary>
	public static Texture2D CreateTexture(BulbTemperature temperature) {
		BulbTemperatureSpec spec = BulbTemperatureCatalog.GetSpec(temperature);
		Color32[] pixels = RenderLabelPixels(spec);

		Texture2D tex = new(LabelWidth, LabelHeight, TextureFormat.RGBA32, mipChain: true) {
			name = $"CozyLabelTex_{spec.ShortTag}",
			filterMode = FilterMode.Bilinear,
			wrapMode = TextureWrapMode.Clamp,
			anisoLevel = 4,
			hideFlags = HideFlags.HideAndDontSave
		};
		tex.SetPixels32(pixels);
		tex.Apply(updateMipmaps: true, makeNoLongerReadable: true);
		return tex;
	}

	/// <summary>Configures a cloned label <see cref="Material"/> with a matte paper finish and returns its newly created texture.</summary>
	public static Texture2D ConfigureLabelMaterial(Material mat, BulbTemperature temperature) {
		Texture2D tex = CreateTexture(temperature);
		if (mat == null || tex == null) {
			return tex;
		}

		mat.mainTexture = tex;
		mat.mainTextureOffset = Vector2.zero;
		mat.mainTextureScale = Vector2.one;
		mat.color = Color.white;
		mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
		PrefabMaterialHelper.ConfigureMatteMaterial(mat, glossiness: 0.12f, metallic: 0f, clearMapsAndKeywords: true);
		return tex;
	}

	/// <summary>Renders the border, Kelvin swatch panel, and centred bitmap typography into a fresh pixel buffer.</summary>
	private static Color32[] RenderLabelPixels(BulbTemperatureSpec spec) {
		Color32[] pixels = new Color32[LabelWidth * LabelHeight];
		FillRect(pixels, 0, 0, LabelWidth, LabelHeight, PaperBg);

		// Outer matte border.
		FillRect(pixels, 0, 0, LabelWidth, 4, BorderColor);
		FillRect(pixels, 0, LabelHeight - 4, LabelWidth, 4, BorderColor);
		FillRect(pixels, 0, 0, 4, LabelHeight, BorderColor);
		FillRect(pixels, LabelWidth - 4, 0, 4, LabelHeight, BorderColor);

		// Left Kelvin colour swatch panel + divider.
		Color32 swatchColor = new(
			(byte)Mathf.RoundToInt(spec.R * 255f),
			(byte)Mathf.RoundToInt(spec.G * 255f),
			(byte)Mathf.RoundToInt(spec.B * 255f),
			255
		);
		FillRect(pixels, 8, 8, 64, LabelHeight - 16, swatchColor);
		FillRect(pixels, 74, 8, 3, LabelHeight - 16, BorderColor);

		// Right text area (x = 84..340, width = 256).
		string title = spec.ShortTag.ToUpperInvariant();
		string subtitle = GetShortSubtitle(spec.Id);

		DrawTextCentered(pixels, title, areaX: 84, areaWidth: 256, topY: 18, scale: 7, TitleColor);
		DrawTextCentered(pixels, subtitle, areaX: 84, areaWidth: 256, topY: 82, scale: 3, SubtitleColor);

		return pixels;
	}

	/// <summary>Returns the compact uppercase subtitle printed beneath the Kelvin rating on the box label.</summary>
	private static string GetShortSubtitle(BulbTemperature temperature) {
		return temperature switch {
			BulbTemperature.Candlelight2200K => "CANDLELIGHT",
			BulbTemperature.WarmWhite2700K => "WARM WHITE",
			BulbTemperature.SoftWhite3000K => "SOFT WHITE",
			BulbTemperature.NeutralWhite4000K => "NEUTRAL",
			BulbTemperature.CoolWhite5000K => "COOL WHITE",
			BulbTemperature.ColdDaylight6500K => "DAYLIGHT",
			_ => "WHITE"
		};
	}

	/// <summary>Draws uppercase 5x7 bitmap text horizontally centred inside the specified pixel region.</summary>
	private static void DrawTextCentered(
		Color32[] pixels,
		string text,
		int areaX,
		int areaWidth,
		int topY,
		int scale,
		Color32 color
	) {
		if (string.IsNullOrEmpty(text)) {
			return;
		}

		int charStep = 6 * scale;
		int totalWidth = text.Length * charStep - scale;
		int startX = areaX + (areaWidth - totalWidth) / 2;

		for (int i = 0; i < text.Length; i++) {
			if (Font5x7.TryGetValue(text[i], out byte[] rows)) {
				DrawGlyph(pixels, rows, startX + i * charStep, topY, scale, color);
			}
		}
	}

	/// <summary>Draws a single 5x7 bitmap glyph at <paramref name="originX"/>, <paramref name="topY"/>.</summary>
	private static void DrawGlyph(Color32[] pixels, byte[] rows, int originX, int topY, int scale, Color32 color) {
		for (int row = 0; row < 7; row++) {
			byte bits = rows[row];
			for (int col = 0; col < 5; col++) {
				if ((bits & (1 << (4 - col))) != 0) {
					FillRect(pixels, originX + col * scale, topY + row * scale, scale, scale, color);
				}
			}
		}
	}

	/// <summary>Fills a clamped rectangle in the label pixel buffer, compensating for the 180-degree rotated UV island.</summary>
	private static void FillRect(Color32[] pixels, int x, int topY, int width, int height, Color32 color) {
		int x0 = Mathf.Clamp(x, 0, LabelWidth);
		int x1 = Mathf.Clamp(x + width, 0, LabelWidth);
		int y0 = Mathf.Clamp(topY, 0, LabelHeight);
		int y1 = Mathf.Clamp(topY + height, 0, LabelHeight);

		for (int y = y0; y < y1; y++) {
			// The box UV island is rotated 180 degrees relative to Unity's bottom-left texture origin,
			// so map logical (x, topY) directly to (LabelWidth - 1 - x, y).
			int rowOffset = y * LabelWidth;
			for (int px = x0; px < x1; px++) {
				pixels[rowOffset + (LabelWidth - 1 - px)] = color;
			}
		}
	}
}
