// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Appliances;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using Stationeers.PrefabKit;
using UnityEngine;
using UnityEngine.Rendering;

namespace CozyLiving;

/// <summary>
/// Applies optical glass-filtered <see cref="Light.color"/> tinting, cached tinted emissive
/// diffuser materials, and lens-flare suppression to supported light fixtures.
/// </summary>
internal static class LightBulbVisualApplier {
	private static readonly int ColorPropId = Shader.PropertyToID("_Color");
	private static readonly int EmissionColorPropId = Shader.PropertyToID("_EmissionColor");
	private static readonly MaterialVariantCache<BulbTemperature> TintedEmissiveCache = new();

	/// <summary>Destroys cached tinted emissive materials on <c>Prefab.Clear</c> or plugin shutdown.</summary>
	public static void ResetMaterials() {
		TintedEmissiveCache.Clear();
	}

	/// <summary>Disables shadow casting on custom light fixture meshes so shades do not shadow their own point light.</summary>
	public static void DisableShadowCasting(MeshRenderer[] renderers) {
		if (renderers == null) {
			return;
		}
		for (int i = 0; i < renderers.Length; i++) {
			if (renderers[i] != null) {
				renderers[i].shadowCastingMode = ShadowCastingMode.Off;
			}
		}
	}

	/// <summary>
	/// Disables all Unity <see cref="LensFlare"/> components and <see cref="Light.flare"/> references
	/// beneath <paramref name="thing"/>.
	/// </summary>
	public static void SuppressLensFlares(Thing thing) {
		if (GameManager.IsBatchMode || thing == null) {
			return;
		}

		foreach (LensFlare flare in thing.GetComponentsInChildren<LensFlare>(includeInactive: true).Where(f => f != null)) {
			flare.enabled = false;
			flare.flare = null;
		}

		foreach (Light light in thing.GetComponentsInChildren<Light>(includeInactive: true).Where(l => l != null && l.flare != null)) {
			light.flare = null;
		}
	}

	/// <summary>
	/// Recomputes and applies both <see cref="Light.color"/> (multiplied by painted glass colour)
	/// and the fixture's emissive diffuser material.
	/// </summary>
	public static void ApplyVisuals(Thing thing, BulbTemperature temp) {
		if (GameManager.IsBatchMode || thing == null) {
			return;
		}

		ApplyLightColorsOnly(thing, temp);

		if (thing is WallLight wallLight) {
			bool isLit = wallLight.OnOff && wallLight.Powered;
			if (isLit && temp != BulbTemperature.Default) {
				ApplyEmissiveTint(wallLight, temp);
			} else {
				wallLight.SetCustomColor(isLit);
			}
		}
	}

	/// <summary>
	/// Applies the blended <c>CustomColor.Light * BulbTint</c> colour to all Unity <see cref="Light"/>
	/// components and lens flares on <paramref name="thing"/>.
	/// </summary>
	public static void ApplyLightColorsOnly(Thing thing, BulbTemperature temp) {
		if (GameManager.IsBatchMode || thing == null) {
			return;
		}

		SuppressLensFlares(thing);
		if (LightModCompat.TryApplyLightPoleColors(thing, temp)
			|| LightModCompat.TryApplySpotlightColors(thing, temp)) {
			return;
		}

		Color effectiveColor = ComputeEffectiveLightColor(thing, temp);
		ApplyThingLights(thing, effectiveColor);

		if (thing is WallLight wallLight) {
			ApplyWallLightComponents(wallLight, effectiveColor);
		} else if (NeedsFallbackChildLightTint(thing)) {
			ApplyChildLights(thing, effectiveColor);
		}
	}

	/// <summary>
	/// Swaps the active emissive diffuser material on <paramref name="thing"/> to a cached
	/// bulb-temperature-tinted copy of <c>CustomColor.Emissive</c>.
	/// </summary>
	public static void ApplyEmissiveTint(Thing thing, BulbTemperature temp) {
		if (GameManager.IsBatchMode || thing == null || temp == BulbTemperature.Default) {
			return;
		}

		Material baseEmissive = thing.CustomColor?.Emissive;
		if (thing._customMaterials == null || baseEmissive == null) {
			return;
		}

		Material tinted = GetOrCreateTintedEmissive(baseEmissive, temp);
		if (tinted == null) {
			return;
		}

		foreach (CustomColorMapping mapping in thing._customMaterials.Where(m => m?.ThingRenderer != null)) {
			ApplyEmissiveToMapping(mapping, tinted);
		}
	}

	/// <summary>Computes the blended <c>CustomColor.Light * BulbTint</c> colour for <paramref name="thing"/>.</summary>
	private static Color ComputeEffectiveLightColor(Thing thing, BulbTemperature temp) {
		Color glassColor = thing.CustomColor != null && thing.CustomColor.IsSet
			? thing.CustomColor.Light
			: Color.white;
		var (r, g, b) = BulbTemperatureCatalog.BlendLightColor(glassColor.r, glassColor.g, glassColor.b, temp);
		return new Color(r, g, b, glassColor.a);
	}

	/// <summary>Applies <paramref name="color"/> to all <see cref="Thing.Lights"/> entries on <paramref name="thing"/>.</summary>
	private static void ApplyThingLights(Thing thing, Color color) {
		if (thing.Lights == null) {
			return;
		}
		foreach (ThingLight thingLight in thing.Lights.Where(tl => tl?.Light != null)) {
			thingLight.Light.color = color;
		}
	}

	/// <summary>Applies <paramref name="color"/> to wall-light specific lights and LOD flares.</summary>
	private static void ApplyWallLightComponents(WallLight wallLight, Color color) {
		if (wallLight.Light != null) {
			wallLight.Light.color = color;
		}
		if (wallLight.terrainLight != null) {
			wallLight.terrainLight.color = color;
		}
		if (wallLight.lodFlares == null) {
			return;
		}
		foreach (LensFlare flare in wallLight.lodFlares.Where(f => f != null)) {
			flare.color = color;
		}
	}

	/// <summary>Returns true when a non-structure light has no populated <see cref="Thing.Lights"/> list and needs child light traversal.</summary>
	private static bool NeedsFallbackChildLightTint(Thing thing) {
		return (thing is DeskLamp || thing is Flashlight || thing is Headlamp)
			&& (thing.Lights == null || thing.Lights.Count == 0);
	}

	/// <summary>Applies <paramref name="color"/> to all child <see cref="Light"/> components under <paramref name="thing"/>.</summary>
	private static void ApplyChildLights(Thing thing, Color color) {
		foreach (Light childLight in thing.GetComponentsInChildren<Light>(includeInactive: true).Where(l => l != null)) {
			childLight.color = color;
		}
	}

	/// <summary>Applies <paramref name="tinted"/> to a paintable <see cref="CustomColorMapping"/>.</summary>
	private static void ApplyEmissiveToMapping(CustomColorMapping mapping, Material tinted) {
		GameObject rendererGo = mapping.ThingRenderer.GetRendererGameObject();
		if (rendererGo != null && !rendererGo.CompareTag("NotPaintable")) {
			mapping.SetEmissive(tinted);
		}
	}

	/// <summary>Returns a cached tinted copy of <paramref name="baseEmissive"/> for <paramref name="temp"/>.</summary>
	private static Material GetOrCreateTintedEmissive(Material baseEmissive, BulbTemperature temp) {
		BulbTemperatureSpec spec = BulbTemperatureCatalog.GetSpec(temp);
		return TintedEmissiveCache.GetOrCreate(
			baseEmissive,
			temp,
			$"{baseEmissive.name}_Cozy_{spec.ShortTag}",
			tinted => {
				if (tinted.HasProperty(ColorPropId)) {
					Color baseCol = tinted.GetColor(ColorPropId);
					tinted.SetColor(ColorPropId, new Color(baseCol.r * spec.R, baseCol.g * spec.G, baseCol.b * spec.B, baseCol.a));
				}
				if (tinted.HasProperty(EmissionColorPropId)) {
					Color baseEmit = tinted.GetColor(EmissionColorPropId);
					tinted.SetColor(
						EmissionColorPropId,
						new Color(baseEmit.r * spec.R, baseEmit.g * spec.G, baseEmit.b * spec.B, baseEmit.a)
					);
				}
			}
		);
	}
}
