// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Objects.Structures;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Manages the cached cubemap mirror-spot cookies and the three spinning point-light projectors
/// (warm party colour, cool party colour, and crisp silver-white mirror glints) centred inside
/// each active <c>StructureDiscoBall</c>.
/// </summary>
internal sealed class DiscoBallLightProjector {
	private const int WarmSpotCount = 110;
	private const int CoolSpotCount = 110;
	private const int WhiteSpotCount = 72;
	private const float CoolSpinDegreesPerSecond = -20f;
	private const float CoolTiltDegrees = 14f;
	private const float ColorCycleSeconds = 4.0f;

	private static readonly CubemapFace[] AllFaces = {
		CubemapFace.PositiveX,
		CubemapFace.NegativeX,
		CubemapFace.PositiveY,
		CubemapFace.NegativeY,
		CubemapFace.PositiveZ,
		CubemapFace.NegativeZ
	};

	private static readonly Color[] WarmPalette = {
		new(1.00f, 0.14f, 0.56f), // Hot Pink
		new(1.00f, 0.72f, 0.08f), // Disco Gold
		new(0.96f, 0.20f, 0.88f), // Electric Magenta
		new(1.00f, 0.34f, 0.12f)  // Coral Orange
	};

	private static readonly Color[] CoolPalette = {
		new(0.05f, 0.88f, 1.00f), // Electric Cyan
		new(0.58f, 0.20f, 1.00f), // Neon Violet
		new(0.18f, 0.96f, 0.48f), // Acid Mint
		new(0.16f, 0.44f, 1.00f)  // Electric Blue
	};

	private static Cubemap _warmCookie;
	private static Cubemap _coolCookie;
	private static Cubemap _whiteCookie;

	private Transform _warmTransform;
	private Light _warmLight;
	private Transform _coolTransform;
	private Light _coolLight;
	private Transform _whiteTransform;
	private Light _whiteLight;
	private Quaternion _cookieUpAlignment = Quaternion.identity;
	private float _coolSpinAngle;
	private float _colorClock;

	/// <summary>
	/// Recentres the vanilla <see cref="WallLight"/> fill lights to the middle of the hanging
	/// disco ball and softens them so projected coloured mirror-dot beams pop across the room.
	/// </summary>
	public static void ConfigureCenteredFillLights(WallLight target, Vector3 ballCenterWorld) {
		if (target == null) {
			return;
		}

		ConfigureSingleFillLight(target.Light, ballCenterWorld, maxIntensity: 0.45f, range: 6.5f);
		ConfigureSingleFillLight(target.terrainLight, ballCenterWorld, maxIntensity: 0.35f, range: 6.5f);
		if (target.Lights == null) {
			return;
		}
		for (int i = 0; i < target.Lights.Count; i++) {
			Light extra = target.Lights[i]?.Light;
			if (extra != null && extra != target.Light && extra != target.terrainLight) {
				ConfigureSingleFillLight(extra, ballCenterWorld, maxIntensity: 0.45f, range: 6.5f);
			}
		}
	}

	/// <summary>Destroys cached cubemap cookies on <c>Prefab.Clear</c>.</summary>
	public static void ResetCookies() {
		DestroyCookie(ref _warmCookie);
		DestroyCookie(ref _coolCookie);
		DestroyCookie(ref _whiteCookie);
	}

	/// <summary>Spawns the three cubemap point-light projectors centred at <paramref name="localPivot"/>.</summary>
	public void Initialize(
		WallLight owner,
		Transform parent,
		Vector3 localPivot,
		Vector3 localAxis,
		float initialColorPhase
	) {
		_cookieUpAlignment = Quaternion.FromToRotation(Vector3.up, -localAxis);
		_colorClock = initialColorPhase;
		int cullingMask = owner != null && owner.Light != null ? owner.Light.cullingMask : ~0;

		_warmLight = CreateProjectorLight(
			parent,
			localPivot,
			"DiscoBall_MirrorDotsWarm",
			GetOrBuildCookie(ref _warmCookie, "CozyDiscoBall_CookieWarm", WarmSpotCount, 0f, 0xD15C0001u),
			WarmPalette[0],
			intensity: 1.65f,
			range: 10.5f,
			cullingMask,
			out _warmTransform
		);

		_coolLight = CreateProjectorLight(
			parent,
			localPivot,
			"DiscoBall_MirrorDotsCool",
			GetOrBuildCookie(ref _coolCookie, "CozyDiscoBall_CookieCool", CoolSpotCount, 1.05f, 0xD15C0002u),
			CoolPalette[0],
			intensity: 1.65f,
			range: 10.5f,
			cullingMask,
			out _coolTransform
		);

		_whiteLight = CreateProjectorLight(
			parent,
			localPivot,
			"DiscoBall_MirrorDotsWhite",
			GetOrBuildCookie(ref _whiteCookie, "CozyDiscoBall_CookieWhite", WhiteSpotCount, 2.15f, 0xD15C0003u),
			new Color(0.95f, 0.97f, 1.00f),
			intensity: 1.25f,
			range: 10.5f,
			cullingMask,
			out _whiteTransform
		);
	}

	/// <summary>Enables or disables all projected dot lights.</summary>
	public void SetEnabled(bool active) {
		SetLightEnabled(_warmLight, active);
		SetLightEnabled(_coolLight, active);
		SetLightEnabled(_whiteLight, active);
	}

	/// <summary>Spins all dot projectors and updates the multi-colour party cycle or painted tint.</summary>
	public void UpdateSpinAndColor(WallLight owner, Quaternion primaryDelta, Vector3 localAxis, float deltaTime) {
		_coolSpinAngle = (_coolSpinAngle + CoolSpinDegreesPerSecond * deltaTime) % 360f;
		Quaternion alignedPrimary = primaryDelta * _cookieUpAlignment;

		if (_warmTransform != null) {
			_warmTransform.localRotation = alignedPrimary;
		}
		if (_whiteTransform != null) {
			_whiteTransform.localRotation = alignedPrimary;
		}
		if (_coolTransform != null) {
			Quaternion tilt = Quaternion.AngleAxis(CoolTiltDegrees, Vector3.right);
			_coolTransform.localRotation = Quaternion.AngleAxis(_coolSpinAngle, localAxis) * tilt * _cookieUpAlignment;
		}

		UpdateBeamColors(owner, deltaTime);
	}

	private void UpdateBeamColors(WallLight owner, float deltaTime) {
		if (TryGetSaturatedPaintColor(owner, out Color painted)) {
			if (_warmLight != null) {
				_warmLight.color = painted;
			}
			if (_coolLight != null) {
				_coolLight.color = Color.Lerp(painted, Color.white, 0.35f);
			}
			return;
		}

		_colorClock += deltaTime / ColorCycleSeconds;
		if (_warmLight != null) {
			_warmLight.color = SamplePalette(WarmPalette, _colorClock);
		}
		if (_coolLight != null) {
			_coolLight.color = SamplePalette(CoolPalette, _colorClock + 0.5f);
		}
	}

	private static bool TryGetSaturatedPaintColor(WallLight owner, out Color paintColor) {
		paintColor = Color.white;
		if (owner == null || owner.CustomColor == null || !owner.CustomColor.IsSet) {
			return false;
		}

		// Vanilla StructureLightRoundSmall defaults to neutral white CustomColor; only lock beams
		// to a single hue when the player explicitly spray-paints a coloured swatch.
		Color c = owner.CustomColor.Light;
		float maxC = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
		float minC = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
		if (maxC - minC <= 0.12f) {
			return false;
		}

		paintColor = c;
		return true;
	}

	private static Color SamplePalette(Color[] palette, float clock) {
		int count = palette.Length;
		int idxA = Mathf.FloorToInt(clock) % count;
		int idxB = (idxA + 1) % count;
		float blend = Mathf.SmoothStep(0f, 1f, clock - Mathf.Floor(clock));
		return Color.Lerp(palette[idxA], palette[idxB], blend);
	}

	private static void SetLightEnabled(Light light, bool active) {
		if (light != null && light.enabled != active) {
			light.enabled = active;
		}
	}

	private static void ConfigureSingleFillLight(Light light, Vector3 worldPos, float maxIntensity, float range) {
		if (light == null) {
			return;
		}
		light.transform.position = worldPos;
		light.type = LightType.Point;
		light.intensity = Mathf.Min(light.intensity, maxIntensity);
		light.range = Mathf.Min(light.range, range);
	}

	private static Light CreateProjectorLight(
		Transform parent,
		Vector3 localPivot,
		string childName,
		Cubemap cookie,
		Color color,
		float intensity,
		float range,
		int cullingMask,
		out Transform lightTransform
	) {
		GameObject go = new(childName);
		go.transform.SetParent(parent, worldPositionStays: false);
		go.transform.localPosition = localPivot;
		go.transform.localRotation = Quaternion.identity;

		Light point = go.AddComponent<Light>();
		point.type = LightType.Point;
		point.color = color;
		point.intensity = intensity;
		point.range = range;
		point.shadows = LightShadows.None;
		point.renderMode = LightRenderMode.Auto;
		point.cullingMask = cullingMask;
		point.cookie = cookie;
		point.enabled = false;

		lightTransform = go.transform;
		return point;
	}

	private static void DestroyCookie(ref Cubemap cookie) {
		if (cookie != null) {
			Object.Destroy(cookie);
			cookie = null;
		}
	}

	private static Cubemap GetOrBuildCookie(
		ref Cubemap cache,
		string name,
		int spotCount,
		float phaseOffsetRadians,
		uint seed
	) {
		if (GameManager.IsBatchMode) {
			return null;
		}
		if (cache == null) {
			cache = BuildCookieCubemap(name, spotCount, phaseOffsetRadians, seed);
		}
		return cache;
	}

	private static Cubemap BuildCookieCubemap(string name, int spotCount, float phaseOffsetRadians, uint seed) {
		int size = DiscoBallCookieBuilder.FaceSize;
		DiscoBallCookieBuilder.MirrorSpot[] spots = DiscoBallCookieBuilder.GenerateSpots(spotCount, phaseOffsetRadians, seed);
		Cubemap cubemap = new(size, TextureFormat.RGBA32, mipChain: false) {
			name = name,
			filterMode = FilterMode.Bilinear,
			wrapMode = TextureWrapMode.Clamp,
			hideFlags = HideFlags.HideAndDontSave
		};

		Color[] faceColors = new Color[size * size];
		for (int f = 0; f < AllFaces.Length; f++) {
			float[] intensities = DiscoBallCookieBuilder.RenderFace(f, size, spots);
			for (int i = 0; i < intensities.Length; i++) {
				float v = intensities[i];
				// Store intensity in RGBA (Unity Built-in point-light cookies sample Alpha).
				faceColors[i] = new Color(v, v, v, v);
			}
			cubemap.SetPixels(faceColors, AllFaces[f]);
		}

		cubemap.Apply(updateMipmaps: false, makeNoLongerReadable: true);
		return cubemap;
	}
}
