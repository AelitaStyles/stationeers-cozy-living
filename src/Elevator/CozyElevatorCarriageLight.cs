// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Stationeers.PrefabKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Drives the ceiling interior light and emissive diffuser on Cozy Living's
/// Enclosed Elevator carriage based on elevator shaft network power.
/// </summary>
public sealed class CozyElevatorCarriageLight : MonoBehaviour {
	private static Material _bulbOnMaterial;

	/// <summary>Warm interior ceiling point light.</summary>
	public Light InteriorLight;
	/// <summary>Renderer for the ceiling diffuser mesh.</summary>
	public MeshRenderer BulbRenderer;
	/// <summary>Unlit diffuser material applied when the shaft is unpowered.</summary>
	public Material BulbOffMaterial;
	/// <summary>Emissive diffuser material applied when the shaft is powered.</summary>
	public Material BulbOnMaterial;

	private ElevatorCarrage _carriage;
	private bool _hasState;
	private bool _isLit;

	/// <summary>Wires the warm interior point light and emissive diffuser onto <paramref name="target"/>.</summary>
	public static void Attach(ElevatorCarrage target, GameObject modelRoot) {
		Transform lightMarker = PrefabRegistryHelper.FindChildByNames(modelRoot.transform, "Light");
		MeshRenderer bulbMr = PrefabRegistryHelper.FindRendererByChildNames(modelRoot.transform, "Bulb");

		Light pointLight = null;
		if (lightMarker != null) {
			pointLight = lightMarker.gameObject.AddComponent<Light>();
			pointLight.type = LightType.Point;
			pointLight.range = 4.5f;
			pointLight.intensity = 1.15f;
			pointLight.shadows = LightShadows.None;
			pointLight.flare = null;
			BulbTemperatureSpec warmSpec = BulbTemperatureCatalog.GetSpec(BulbTemperature.SoftWhite3000K);
			pointLight.color = new Color(warmSpec.R, warmSpec.G, warmSpec.B, 1f);
			pointLight.enabled = false;
		}

		Material offMat = bulbMr != null ? bulbMr.sharedMaterial : null;
		CozyElevatorCarriageLight controller = target.gameObject.AddComponent<CozyElevatorCarriageLight>();
		controller.InteriorLight = pointLight;
		controller.BulbRenderer = bulbMr;
		controller.BulbOffMaterial = offMat;
		controller.BulbOnMaterial = GetOrCreateBulbOnMaterial(offMat);
	}

	/// <summary>Destroys the cached carriage bulb emissive material on <c>Prefab.Clear</c> or shutdown.</summary>
	public static void Reset() {
		if (_bulbOnMaterial != null) {
			Object.Destroy(_bulbOnMaterial);
			_bulbOnMaterial = null;
		}
	}

	private static Material GetOrCreateBulbOnMaterial(Material baseMat) {
		if (_bulbOnMaterial != null) {
			return _bulbOnMaterial;
		}

		Material mat = baseMat != null
			? new Material(baseMat)
			: new Material(PrefabMaterialHelper.ResolveStationeersShader());
		BulbTemperatureSpec spec = BulbTemperatureCatalog.GetSpec(BulbTemperature.SoftWhite3000K);
		Color emit = new(spec.R * 1.6f, spec.G * 1.6f, spec.B * 1.6f, 1f);

		mat.name = "CozyElevatorBulb_On";
		mat.enableInstancing = true;
		mat.hideFlags = HideFlags.HideAndDontSave;
		PrefabTextureHelper.SetEmission(mat, emit, emissiveIsBlack: false);
		_bulbOnMaterial = mat;
		return mat;
	}

	private void Awake() {
		_carriage = GetComponent<ElevatorCarrage>();
		if (GameManager.IsBatchMode) {
			enabled = false;
		}
	}

	private void Update() {
		if (_carriage == null) {
			return;
		}

		bool powered = _carriage.ShaftNetwork != null && _carriage.ShaftNetwork.Powered;
		if (_hasState && _isLit == powered) {
			return;
		}

		_hasState = true;
		_isLit = powered;
		ApplyLightState(powered);
	}

	private void ApplyLightState(bool lit) {
		if (InteriorLight != null) {
			InteriorLight.enabled = lit;
		}

		if (BulbRenderer != null) {
			Material targetMat = lit ? BulbOnMaterial : BulbOffMaterial;
			if (targetMat != null) {
				BulbRenderer.sharedMaterial = targetMat;
			}
		}
	}
}
