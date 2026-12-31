// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Builds and caches Stationeers <c>StandardInstanced</c> wood and paintable carpet materials
/// from embedded <c>.dds.gz</c> textures.
/// </summary>
internal static class CozySurfaceMaterials {
	private static readonly int GlossyReflectionsId = Shader.PropertyToID("_GlossyReflections");
	private static readonly int SpecularHighlightsId = Shader.PropertyToID("_SpecularHighlights");
	private static readonly Dictionary<(WoodSurfaceFamily, WoodFinish), Material> WoodCache = new();
	private static readonly MaterialVariantCache<int> CarpetTintCache = new();
	private static readonly MaterialVariantCache<int> TileTintCache = new();
	private static Material _baseCarpetMaterial;
	private static Material _baseTileMaterial;

	/// <summary>Returns the cached wood material for <paramref name="family"/> and <paramref name="finish"/>.</summary>
	public static Material GetWoodMaterial(WoodSurfaceFamily family, WoodFinish finish) {
		if (GameManager.IsBatchMode || family == WoodSurfaceFamily.None) {
			return null;
		}

		WoodSurfaceFamily textureGroup = family == WoodSurfaceFamily.Flooring
			? WoodSurfaceFamily.Flooring
			: WoodSurfaceFamily.Wall;
		WoodFinish sanitized = WoodFinishCatalog.Sanitize((byte)finish);
		var key = (textureGroup, sanitized);

		if (WoodCache.TryGetValue(key, out Material cached) && cached != null) {
			return cached;
		}

		string folder = textureGroup == WoodSurfaceFamily.Flooring ? "Textures/Flooring" : "Textures/Wall";
		string colourStem = sanitized switch {
			WoodFinish.Pine => "wood_colour_pine",
			WoodFinish.DarkOak => "wood_colour_dark_oak",
			_ => "wood_colour_oak"
		};

		Texture2D albedo = CozyAssetCatalog.LoadTexture($"{folder}/{colourStem}");
		float gloss = textureGroup == WoodSurfaceFamily.Flooring ? 0.16f : 0.12f;

		Material mat = PrefabSurfaceHelper.CreateSurfaceMaterial(
			$"{CozySurfaceMaterialApplier.WoodMaterialPrefix}{textureGroup}_{sanitized}",
			albedo,
			glossiness: gloss
		);
		if (mat != null) {
			WoodCache[key] = mat;
		}
		return mat;
	}

	/// <summary>Returns the cached carpet material tinted to <paramref name="swatch"/> (or neutral white if unpainted).</summary>
	public static Material GetCarpetMaterial(ColorSwatch swatch) =>
		GameManager.IsBatchMode
			? null
			: GetTintedSurfaceMaterial(EnsureBaseCarpetMaterial(), CarpetTintCache, CozySurfaceMaterialApplier.CarpetMaterialPrefix, swatch);

	/// <summary>Returns the cached tile material tinted to <paramref name="swatch"/> (or white ceramic if unpainted).</summary>
	public static Material GetTileMaterial(ColorSwatch swatch) =>
		GameManager.IsBatchMode
			? null
			: GetTintedSurfaceMaterial(EnsureBaseTileMaterial(), TileTintCache, CozySurfaceMaterialApplier.TileMaterialPrefix, swatch);

	private static Material GetTintedSurfaceMaterial(
		Material baseMat,
		MaterialVariantCache<int> cache,
		string prefix,
		ColorSwatch swatch
	) {
		if (baseMat == null || swatch == null || !swatch.IsSet) {
			return baseMat;
		}

		Color tint = swatch.Color;
		return cache.GetOrCreate(
			baseMat,
			swatch.Index,
			$"{prefix}{swatch.Index}",
			cloned => cloned.color = new Color(tint.r, tint.g, tint.b, 1f)
		);
	}

	/// <summary>Destroys all cached materials on <c>Prefab.Clear</c> or plugin shutdown.</summary>
	public static void Reset() {
		PrefabCacheCleanup.DestroyAndClear(WoodCache);
		CarpetTintCache.Clear();
		PrefabCacheCleanup.DestroyAndNull(ref _baseCarpetMaterial);
		TileTintCache.Clear();
		PrefabCacheCleanup.DestroyAndNull(ref _baseTileMaterial);
	}

	private static Material EnsureBaseTileMaterial() {
		if (_baseTileMaterial != null) {
			return _baseTileMaterial;
		}

		Texture2D albedo = CozyAssetCatalog.LoadTexture("Textures/Flooring/tiles_colour");
		_baseTileMaterial = PrefabSurfaceHelper.CreateSurfaceMaterial(
			$"{CozySurfaceMaterialApplier.TileMaterialPrefix}Base",
			albedo,
			glossiness: 0.28f
		);
		return _baseTileMaterial;
	}

	private static Material EnsureBaseCarpetMaterial() {
		if (_baseCarpetMaterial != null) {
			return _baseCarpetMaterial;
		}

		Texture2D albedo = CozyAssetCatalog.LoadTexture("Textures/Flooring/carpet_colour");
		_baseCarpetMaterial = PrefabSurfaceHelper.CreateSurfaceMaterial(
			$"{CozySurfaceMaterialApplier.CarpetMaterialPrefix}Base",
			albedo,
			glossiness: 0.02f
		);
		DisableSpecularSheen(_baseCarpetMaterial);
		return _baseCarpetMaterial;
	}

	private static void DisableSpecularSheen(Material mat) {
		if (mat == null) {
			return;
		}
		if (mat.HasProperty(GlossyReflectionsId)) {
			mat.SetFloat(GlossyReflectionsId, 0f);
		}
		if (mat.HasProperty(SpecularHighlightsId)) {
			mat.SetFloat(SpecularHighlightsId, 0f);
		}
		mat.EnableKeyword("_GLOSSYREFLECTIONS_OFF");
		mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
	}
}
