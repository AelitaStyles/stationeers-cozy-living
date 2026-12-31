// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Objects;
using HarmonyLib;
using Stationeers.ModKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Zero-dependency soft compatibility for third-party light mods:
/// <list type="bullet">
/// <item><description><c>LightPosts</c> (<c>Chipstix.LightPosts.StructureLightPole</c>): preserves pole paint while tinting <c>PostLights</c>, <c>PostLightFlares</c>, and <c>terrainLight1</c> with the fitted bulb temperature.</description></item>
/// <item><description><c>SpotlightsMod</c> (<c>spotlightsmod.StructureSpotlight</c>): recognises spotlights as bulb fixtures, tints <c>light</c>/<c>light2</c>/<c>light3</c>/<c>lodFlare</c>, and persists fitted bulbs inside <c>ThingSaveData.States</c> without replacing <c>SpotlightSaveData</c>.</description></item>
/// </list>
/// </summary>
internal static class LightModCompat {
	private static readonly SoftTypeProbe LightPoleProbe = new("Chipstix.LightPosts.StructureLightPole");
	private static readonly SoftTypeProbe SpotlightProbe = new("spotlightsmod.StructureSpotlight");

	private static bool _lightPoleFieldsBound;
	private static FieldInfo _postLightsField;
	private static FieldInfo _postLightFlaresField;
	private static FieldInfo _poleTerrainLightField;

	private static bool _spotlightFieldsBound;
	private static bool _spotlightPatched;
	private static FieldInfo _spotLight1Field;
	private static FieldInfo _spotLight2Field;
	private static FieldInfo _spotLight3Field;
	private static FieldInfo _spotLodFlareField;

	/// <summary>Attempts to apply optional runtime Harmony patches for loaded third-party light mods.</summary>
	public static void TryPatchLoadedMods(Harmony harmony) {
		if (harmony == null) {
			return;
		}

		TryPatchSpotlight(harmony);
	}

	/// <summary>Returns true when <paramref name="thing"/> is a <c>LightPosts</c> <c>StructureLightPole</c>.</summary>
	public static bool IsLightPole(Thing thing) {
		if (thing == null) {
			return false;
		}
		Type t = LightPoleProbe.ResolvedType;
		return t != null && t.IsInstanceOfType(thing);
	}

	/// <summary>Returns true when <paramref name="thing"/> is a <c>SpotlightsMod</c> <c>StructureSpotlight</c>.</summary>
	public static bool IsSpotlight(Thing thing) {
		if (thing == null) {
			return false;
		}
		Type t = SpotlightProbe.ResolvedType;
		if (t == null || !t.IsInstanceOfType(thing)) {
			return false;
		}

		// Lazily attach the SetLightsCustomColor postfix if SpotlightsMod loaded after CozyLiving.
		if (!_spotlightPatched && CozyLivingPlugin.HarmonyInstance != null) {
			TryPatchSpotlight(CozyLivingPlugin.HarmonyInstance);
		}
		return true;
	}

	/// <summary>
	/// Applies pure bulb Kelvin tint (<c>Color.white * BulbTint</c>) to a <c>StructureLightPole</c>
	/// so painted pole colours do not darken or colour-shift the streetlamp output.
	/// </summary>
	public static bool TryApplyLightPoleColors(Thing thing, BulbTemperature temp) {
		if (GameManager.IsBatchMode || !IsLightPole(thing)) {
			return false;
		}

		EnsureLightPoleFields(LightPoleProbe.ResolvedType);

		var (r, g, b) = BulbTemperatureCatalog.BlendLightColor(1f, 1f, 1f, temp);
		Color effectiveColor = new(r, g, b, 1f);

		ApplyThingLights(thing, effectiveColor);
		ApplyLightListField(_postLightsField, thing, effectiveColor);
		ApplyFlareListField(_postLightFlaresField, thing, effectiveColor);
		ApplyLightField(_poleTerrainLightField, thing, effectiveColor);

		return true;
	}

	/// <summary>
	/// Applies glass-filtered bulb Kelvin tint (<c>CustomColor.Light * BulbTint</c>) to a
	/// <c>SpotlightsMod</c> <c>StructureSpotlight</c>.
	/// </summary>
	public static bool TryApplySpotlightColors(Thing thing, BulbTemperature temp) {
		if (GameManager.IsBatchMode || !IsSpotlight(thing)) {
			return false;
		}

		EnsureSpotlightFields(SpotlightProbe.ResolvedType);

		Color glassColor = thing.CustomColor != null && thing.CustomColor.IsSet
			? thing.CustomColor.Light
			: Color.white;
		var (r, g, b) = BulbTemperatureCatalog.BlendLightColor(glassColor.r, glassColor.g, glassColor.b, temp);
		Color effectiveColor = new(r, g, b, glassColor.a);

		ApplyThingLights(thing, effectiveColor);

		ApplyLightField(_spotLight1Field, thing, effectiveColor);
		ApplyLightField(_spotLight2Field, thing, effectiveColor);
		ApplyLightField(_spotLight3Field, thing, effectiveColor);

		if (_spotLodFlareField?.GetValue(thing) is LensFlare flare && flare != null) {
			flare.color = effectiveColor;
		}

		return true;
	}

	/// <summary>Releases assembly probes and cached reflection metadata on plugin shutdown.</summary>
	public static void Dispose() {
		LightPoleProbe.Dispose();
		SpotlightProbe.Dispose();
		_lightPoleFieldsBound = false;
		_postLightsField = null;
		_postLightFlaresField = null;
		_poleTerrainLightField = null;
		_spotlightFieldsBound = false;
		_spotlightPatched = false;
		_spotLight1Field = null;
		_spotLight2Field = null;
		_spotLight3Field = null;
		_spotLodFlareField = null;
	}

	/// <summary>Attempts to patch <c>SpotlightsMod</c>'s <c>SetLightsCustomColor</c> once its assembly is loaded.</summary>
	private static void TryPatchSpotlight(Harmony harmony) {
		if (_spotlightPatched || !SpotlightProbe.TryGetType(out Type spotlightType)) {
			return;
		}

		_spotlightPatched = true;
		MethodInfo target = AccessTools.Method(spotlightType, "SetLightsCustomColor");
		bool patched = SoftModCompat.TryPatch(
			harmony,
			typeof(LightModCompat),
			target,
			postfix: nameof(Spotlight_SetLightsCustomColor_Postfix),
			logWarning: msg => CozyLivingPlugin.Log?.LogWarning(msg)
		);
		if (patched) {
			CozyLivingPlugin.Log?.LogInfo("Enabled soft compatibility for SpotlightsMod (StructureSpotlight).");
		}
	}

	/// <summary>Re-applies fitted bulb tinting after <c>SpotlightsMod</c> refreshes its light colours.</summary>
	private static void Spotlight_SetLightsCustomColor_Postfix(Thing __instance) {
		if (__instance == null) {
			return;
		}
		BulbTemperature temp = LightBulbStateRegistry.GetTemperature(__instance);
		if (temp != BulbTemperature.Default) {
			TryApplySpotlightColors(__instance, temp);
		}
	}

	/// <summary>Binds reflection field handles for <c>LightPosts</c>' <c>StructureLightPole</c>.</summary>
	private static void EnsureLightPoleFields(Type type) {
		if (_lightPoleFieldsBound || type == null) {
			return;
		}
		_lightPoleFieldsBound = true;
		_postLightsField = AccessTools.Field(type, "PostLights");
		_postLightFlaresField = AccessTools.Field(type, "PostLightFlares");
		_poleTerrainLightField = AccessTools.Field(type, "terrainLight1");
	}

	/// <summary>Binds reflection field handles for <c>SpotlightsMod</c>'s <c>StructureSpotlight</c>.</summary>
	private static void EnsureSpotlightFields(Type type) {
		if (_spotlightFieldsBound || type == null) {
			return;
		}
		_spotlightFieldsBound = true;
		_spotLight1Field = AccessTools.Field(type, "light");
		_spotLight2Field = AccessTools.Field(type, "light2");
		_spotLight3Field = AccessTools.Field(type, "light3");
		_spotLodFlareField = AccessTools.Field(type, "lodFlare");
	}

	/// <summary>Applies <paramref name="color"/> to all non-null <see cref="Light"/> elements in a reflected list field.</summary>
	private static void ApplyLightListField(FieldInfo field, Thing target, Color color) {
		if (field?.GetValue(target) is not List<Light> lights) {
			return;
		}
		foreach (Light light in lights.Where(l => l != null)) {
			light.color = color;
		}
	}

	/// <summary>Applies <paramref name="color"/> to all non-null <see cref="LensFlare"/> elements in a reflected list field.</summary>
	private static void ApplyFlareListField(FieldInfo field, Thing target, Color color) {
		if (field?.GetValue(target) is not List<LensFlare> flares) {
			return;
		}
		foreach (LensFlare flare in flares.Where(f => f != null)) {
			flare.color = color;
		}
	}

	/// <summary>Applies <paramref name="color"/> to all <see cref="Thing.Lights"/> entries on <paramref name="thing"/>.</summary>
	private static void ApplyThingLights(Thing thing, Color color) {
		if (thing.Lights == null) {
			return;
		}
		foreach (ThingLight tl in thing.Lights) {
			if (tl?.Light != null) {
				tl.Light.color = color;
			}
		}
	}

	/// <summary>Applies <paramref name="color"/> to a reflected Unity <see cref="Light"/> field if present.</summary>
	private static void ApplyLightField(FieldInfo field, Thing target, Color color) {
		if (field?.GetValue(target) is Light l && l != null) {
			l.color = color;
		}
	}
}
