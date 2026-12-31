// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using HarmonyLib;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Improves the vanilla <see cref="FlashingLight"/> directly with configurable rotation speed
/// and painted glass dome tinting.
/// </summary>
[HarmonyPatch]
internal static class FlashingLightPatches {
	private const float VanillaDegreesPerSecond = 720f;
	private static readonly int ColorPropId = Shader.PropertyToID("_Color");

	private static readonly MaterialVariantCache<int> TintedGlassCache = new();
	private static readonly Dictionary<(int RendererId, int SlotIndex), Material> OriginalGlassBySlot = new();

	/// <summary>Destroys cached tinted glass materials on <c>Prefab.Clear</c> or plugin shutdown.</summary>
	public static void ResetMaterials() {
		TintedGlassCache.Clear();
		OriginalGlassBySlot.Clear();
	}

	/// <summary>Clears per-world renderer caches on <c>WorldManager.ClearWorld</c>.</summary>
	public static void ClearSessionState() {
		OriginalGlassBySlot.Clear();
	}

	/// <summary>Applies the configured rotation speed delta to active vanilla <see cref="FlashingLight"/> rotators.</summary>
	[HarmonyPatch(typeof(FlashingLight), nameof(FlashingLight.UpdateEachFrame))]
	[HarmonyPostfix]
	private static void FlashingLight_UpdateEachFrame_Postfix(FlashingLight __instance) {
		if (GameManager.IsBatchMode || __instance == null || __instance.rotator == null) {
			return;
		}
		if (__instance.IsOccluded || !__instance.OnOff || !__instance.Powered) {
			return;
		}

		float deltaSpeed = CozyLivingConfig.FlashingLightDegreesPerSecond - VanillaDegreesPerSecond;
		if (Mathf.Abs(deltaSpeed) > 0.01f) {
			__instance.rotator.Rotate(Vector3.forward, deltaSpeed * GameManager.DeltaTime);
		}
	}

	/// <summary>Re-tints the glass dome whenever a <see cref="FlashingLight"/> is painted.</summary>
	[HarmonyPatch(typeof(WallLight), nameof(WallLight.SetCustomColor), typeof(int), typeof(bool))]
	[HarmonyPostfix]
	private static void WallLight_SetCustomColor_Postfix(WallLight __instance) {
		if (__instance is FlashingLight flashingLight) {
			ApplyPaintedGlassTint(flashingLight);
		}
	}

	/// <summary>Applies painted glass dome tinting once a <see cref="FlashingLight"/> finishes loading.</summary>
	[HarmonyPatch(typeof(WallLight), nameof(WallLight.OnFinishedLoad))]
	[HarmonyPostfix]
	private static void WallLight_OnFinishedLoad_Postfix(WallLight __instance) {
		if (__instance is FlashingLight flashingLight) {
			ApplyPaintedGlassTint(flashingLight);
		}
	}

	/// <summary>Removes cached renderer slot entries when a <see cref="FlashingLight"/> is destroyed.</summary>
	[HarmonyPatch(typeof(WallLight), nameof(WallLight.OnDestroy))]
	[HarmonyPrefix]
	private static void WallLight_OnDestroy_Prefix(WallLight __instance) {
		if (GameManager.IsBatchMode || __instance is not FlashingLight flashingLight) {
			return;
		}

		foreach (MeshRenderer mr in flashingLight.GetComponentsInChildren<MeshRenderer>(includeInactive: true)) {
			if (mr == null) {
				continue;
			}
			int rendererId = mr.GetInstanceID();
			Material[] mats = mr.sharedMaterials;
			int count = mats != null ? mats.Length : 0;
			for (int i = 0; i < count; i++) {
				OriginalGlassBySlot.Remove((rendererId, i));
			}
		}
	}

	/// <summary>
	/// Tints transparent/glass submesh materials on a vanilla <see cref="FlashingLight"/>
	/// to match its painted <see cref="Thing.CustomColor"/> while preserving original glass alpha.
	/// </summary>
	internal static void ApplyPaintedGlassTint(FlashingLight light) {
		if (GameManager.IsBatchMode || light == null || !CozyLivingConfig.TintFlashingLightGlass) {
			return;
		}

		ColorSwatch swatch = light.CustomColor;
		bool hasSwatch = swatch != null && swatch.IsSet;
		int colorIndex = hasSwatch ? swatch.Index : -1;

		foreach (MeshRenderer mr in light.GetComponentsInChildren<MeshRenderer>(includeInactive: true)) {
			ApplyPaintedGlassTintToRenderer(light, mr, swatch, hasSwatch, colorIndex);
		}
	}

	/// <summary>Updates any transparent glass material slots on a single <see cref="MeshRenderer"/>.</summary>
	private static void ApplyPaintedGlassTintToRenderer(
		FlashingLight light,
		MeshRenderer mr,
		ColorSwatch swatch,
		bool hasSwatch,
		int colorIndex
	) {
		if (mr == null) {
			return;
		}

		Material[] mats = mr.sharedMaterials;
		if (mats == null || mats.Length == 0) {
			return;
		}

		bool changed = false;
		int rendererId = mr.GetInstanceID();

		for (int i = 0; i < mats.Length; i++) {
			if (TryUpdateGlassSlot(mats, rendererId, i, swatch, hasSwatch, colorIndex)) {
				changed = true;
			}
		}

		if (changed) {
			PrefabRegistryHelper.ApplySharedMaterials(light, mr, mats);
		}
	}

	/// <summary>Replaces a single glass material slot with its tinted or original variant if needed.</summary>
	private static bool TryUpdateGlassSlot(
		Material[] mats,
		int rendererId,
		int slotIndex,
		ColorSwatch swatch,
		bool hasSwatch,
		int colorIndex
	) {
		Material baseGlass = ResolveBaseGlassMaterial(rendererId, slotIndex, mats[slotIndex]);
		if (baseGlass == null) {
			return false;
		}

		Material desired = hasSwatch
			? GetOrCreateTintedGlass(baseGlass, swatch, colorIndex)
			: baseGlass;

		if (desired == null || mats[slotIndex] == desired) {
			return false;
		}

		mats[slotIndex] = desired;
		return true;
	}

	/// <summary>Looks up or caches the original untinted glass material for a renderer submesh slot.</summary>
	private static Material ResolveBaseGlassMaterial(int rendererId, int slotIndex, Material current) {
		if (current == null) {
			return null;
		}

		var slotKey = (rendererId, slotIndex);
		if (OriginalGlassBySlot.TryGetValue(slotKey, out Material baseGlass)) {
			return baseGlass;
		}

		if (!IsGlassMaterial(current)) {
			return null;
		}

		OriginalGlassBySlot[slotKey] = current;
		return current;
	}

	/// <summary>Returns true when <paramref name="mat"/> represents an untinted transparent glass dome material.</summary>
	private static bool IsGlassMaterial(Material mat) {
		if (mat == null) {
			return false;
		}

		string name = mat.name ?? string.Empty;
		if (name.StartsWith("CozyGlass_", StringComparison.Ordinal)) {
			return false;
		}

		if (name.IndexOf("Glass", StringComparison.OrdinalIgnoreCase) >= 0) {
			return true;
		}

		return mat.renderQueue >= 2500 && mat.HasProperty(ColorPropId);
	}

	/// <summary>Returns a cached tinted copy of <paramref name="baseGlass"/> matching <paramref name="swatch"/>.</summary>
	private static Material GetOrCreateTintedGlass(Material baseGlass, ColorSwatch swatch, int colorIndex) {
		return TintedGlassCache.GetOrCreate(
			baseGlass,
			colorIndex,
			$"CozyGlass_{baseGlass.name}_{colorIndex}",
			tinted => {
				if (tinted.HasProperty(ColorPropId)) {
					Color orig = tinted.GetColor(ColorPropId);
					Color paint = swatch.Color;
					// Preserve original glass transparency while tinting the dome hue.
					float alpha = Mathf.Clamp(orig.a > 0.01f ? orig.a : 0.45f, 0.25f, 0.85f);
					tinted.SetColor(ColorPropId, new Color(paint.r, paint.g, paint.b, alpha));
				}
			}
		);
	}
}
