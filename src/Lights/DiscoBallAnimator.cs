// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using Assets.Scripts;
using Assets.Scripts.Objects.Structures;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Rotates <c>StructureDiscoBall</c>'s faceted mirror sphere, updates its local room reflection
/// probe, drives jewel-like mirror-facet sparkles, and spins its <see cref="DiscoBallLightProjector"/>
/// while powered and on.
/// </summary>
internal sealed class DiscoBallAnimator : MonoBehaviour {
	private const float SpinDegreesPerSecond = 24f;
	private const float SparkleIntervalSeconds = 0.05f;
	private const float DecayPerStep = 0.76f;
	private const int IgnitionsPerStep = 28;
	private const int FacetCols = DiscoBallMaterials.FacetCols;
	private const int FacetRows = DiscoBallMaterials.FacetRows;
	private const int FacetCount = FacetCols * FacetRows;

	private static readonly int EmissionMapId = Shader.PropertyToID("_EmissionMap");
	private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

	private static readonly Color[] SparklePalette = {
		new(1.00f, 1.00f, 1.00f),
		new(0.92f, 0.97f, 1.00f),
		new(1.00f, 0.28f, 0.66f),
		new(0.18f, 0.92f, 1.00f),
		new(1.00f, 0.84f, 0.24f),
		new(0.72f, 0.36f, 1.00f)
	};

	private readonly DiscoBallLightProjector _projector = new();
	private readonly DiscoBallReflectionProbe _reflectionProbe = new();

	private WallLight _light;
	private Transform _bulbTransform;
	private MeshRenderer _bulbRenderer;
	private Vector3 _initialLocalPos;
	private Quaternion _initialLocalRot;
	private Vector3 _localPivot;
	private Vector3 _localAxis = Vector3.up;
	private float _spinAngle;

	private Material _instanceMaterial;
	private Texture2D _sparkleTex;
	private Color32[] _sparklePixels;
	private float[] _intensities;
	private byte[] _paletteIndices;
	private float _sparkleTimer;
	private bool _initialized;
	private bool _wasActive;
	private uint _rngState;

	private void Awake() {
		if (GameManager.IsBatchMode) {
			return;
		}
		_light = GetComponent<WallLight>();
		TryInitialize();
	}

	private void Update() {
		if (GameManager.IsBatchMode) {
			return;
		}
		if (!_initialized && !TryInitialize()) {
			return;
		}
		if (_light == null || _light.IsCursor || _bulbTransform == null || _instanceMaterial == null) {
			return;
		}

		EnsureMaterialBound();
		bool visible = !_light.IsOccluded;
		bool active = _light.Powered && _light.OnOff && visible;
		_projector.SetEnabled(active);
		_reflectionProbe.Tick(active, visible, Time.deltaTime);

		if (active) {
			SpinBallAndProjectors();
			UpdateSparkles();
		} else if (_wasActive) {
			ClearSparkles();
		}
		_wasActive = active;
	}

	private void OnDestroy() {
		if (_instanceMaterial != null) {
			Destroy(_instanceMaterial);
			_instanceMaterial = null;
		}
		if (_sparkleTex != null) {
			Destroy(_sparkleTex);
			_sparkleTex = null;
		}
	}

	private bool TryInitialize() {
		if (_initialized) {
			return true;
		}
		if (_light == null) {
			_light = GetComponent<WallLight>();
		}
		if (_light == null || _light.IsCursor) {
			return false;
		}

		// Search for the live Bulb renderer (skipping the empty stripped vanilla Bulb child).
		if (!TryFindLiveBulb(out Transform bulbTf, out MeshRenderer bulbMr, out MeshFilter bulbMf)) {
			return false;
		}

		_bulbTransform = bulbTf;
		_bulbRenderer = bulbMr;
		_initialLocalPos = bulbTf.localPosition;
		_initialLocalRot = bulbTf.localRotation;
		ComputePivotAndAxis(bulbTf, bulbMf);
		InitializeSparkleMaterial();

		Transform rigParent = bulbTf.parent != null ? bulbTf.parent : transform;
		int cullingMask = _light.Light != null ? _light.Light.cullingMask : ~0;
		_projector.Initialize(_light, rigParent, _localPivot, _localAxis, (NextRand() % 1000u) * 0.01f);
		_reflectionProbe.Initialize(rigParent, _localPivot, bulbMr, cullingMask);
		_initialized = _instanceMaterial != null;
		return _initialized;
	}

	private bool TryFindLiveBulb(out Transform bulbTf, out MeshRenderer bulbMr, out MeshFilter bulbMf) {
		MeshRenderer[] renderers = GetComponentsInChildren<MeshRenderer>(includeInactive: true);
		for (int i = 0; i < renderers.Length; i++) {
			MeshRenderer mr = renderers[i];
			if (mr == null || !string.Equals(mr.gameObject.name, "Bulb", StringComparison.OrdinalIgnoreCase)) {
				continue;
			}
			MeshFilter mf = mr.GetComponent<MeshFilter>();
			if (mf != null && mf.sharedMesh != null) {
				bulbTf = mr.transform;
				bulbMr = mr;
				bulbMf = mf;
				return true;
			}
		}

		bulbTf = null;
		bulbMr = null;
		bulbMf = null;
		return false;
	}

	private void ComputePivotAndAxis(Transform bulbTf, MeshFilter mf) {
		if (mf == null || mf.sharedMesh == null || bulbTf.parent == null) {
			return;
		}

		Vector3 meshCenter = mf.sharedMesh.bounds.center;
		_localPivot = bulbTf.parent.InverseTransformPoint(bulbTf.TransformPoint(meshCenter));
		Vector3 rawAxis = _localPivot.sqrMagnitude > 1e-4f ? _localPivot.normalized : Vector3.up;
		_localAxis = SnapNearCardinal(rawAxis);
	}

	private static Vector3 SnapNearCardinal(Vector3 v) {
		if (Mathf.Abs(v.x) >= 0.999f) {
			return new Vector3(Mathf.Sign(v.x), 0f, 0f);
		}
		if (Mathf.Abs(v.y) >= 0.999f) {
			return new Vector3(0f, Mathf.Sign(v.y), 0f);
		}
		if (Mathf.Abs(v.z) >= 0.999f) {
			return new Vector3(0f, 0f, Mathf.Sign(v.z));
		}
		return v;
	}

	private void InitializeSparkleMaterial() {
		Material baseMat = DiscoBallMaterials.GetBaseMirrorMaterial();
		if (baseMat == null || _bulbRenderer == null) {
			return;
		}

		_sparkleTex = new Texture2D(FacetCols, FacetRows, TextureFormat.RGBA32, mipChain: false) {
			name = "CozyDiscoBall_Sparkle",
			wrapMode = TextureWrapMode.Repeat,
			filterMode = FilterMode.Point,
			hideFlags = HideFlags.HideAndDontSave
		};

		_sparklePixels = new Color32[FacetCount];
		_intensities = new float[FacetCount];
		_paletteIndices = new byte[FacetCount];
		_rngState = (uint)(GetInstanceID() * 747796405) ^ 0x9E3779B9u;
		if (_rngState == 0u) {
			_rngState = 0x12345678u;
		}

		_instanceMaterial = new Material(baseMat) {
			name = "CozyDiscoBall_Instance",
			hideFlags = HideFlags.HideAndDontSave
		};
		Stationeers.PrefabKit.PrefabTextureHelper.SetEmission(
			_instanceMaterial,
			new Color(2.1f, 2.1f, 2.1f, 1f),
			_sparkleTex,
			emissiveIsBlack: false
		);

		ClearSparkles();
		_bulbRenderer.sharedMaterial = _instanceMaterial;
	}

	private void EnsureMaterialBound() {
		if (_bulbRenderer != null && _bulbRenderer.sharedMaterial != _instanceMaterial) {
			_bulbRenderer.sharedMaterial = _instanceMaterial;
		}
	}

	private void SpinBallAndProjectors() {
		float dt = Time.deltaTime;
		_spinAngle = (_spinAngle + SpinDegreesPerSecond * dt) % 360f;
		Quaternion delta = Quaternion.AngleAxis(_spinAngle, _localAxis);

		_bulbTransform.localPosition = _localPivot + delta * (_initialLocalPos - _localPivot);
		_bulbTransform.localRotation = delta * _initialLocalRot;
		_projector.UpdateSpinAndColor(_light, delta, _localAxis, dt);
	}

	private void UpdateSparkles() {
		_sparkleTimer += Time.deltaTime;
		if (_sparkleTimer < SparkleIntervalSeconds) {
			return;
		}
		_sparkleTimer = 0f;

		for (int i = 0; i < FacetCount; i++) {
			_intensities[i] *= DecayPerStep;
			if (_intensities[i] < 0.03f) {
				_intensities[i] = 0f;
			}
		}

		for (int k = 0; k < IgnitionsPerStep; k++) {
			int idx = (int)(NextRand() % (uint)FacetCount);
			_intensities[idx] = 0.65f + (NextRand() % 36u) * 0.01f;
			_paletteIndices[idx] = (byte)(NextRand() % (uint)SparklePalette.Length);
		}

		UploadSparkleTexture();
	}

	private void ClearSparkles() {
		for (int i = 0; i < FacetCount; i++) {
			_intensities[i] = 0f;
			_sparklePixels[i] = new Color32(0, 0, 0, 255);
		}
		_sparkleTex.SetPixels32(_sparklePixels);
		_sparkleTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
	}

	private void UploadSparkleTexture() {
		for (int i = 0; i < FacetCount; i++) {
			float flash = _intensities[i];
			if (flash <= 0f) {
				_sparklePixels[i] = new Color32(0, 0, 0, 255);
				continue;
			}

			Color c = SparklePalette[_paletteIndices[i]];
			_sparklePixels[i] = new Color32(
				(byte)Mathf.Clamp(Mathf.RoundToInt(c.r * flash * 255f), 0, 255),
				(byte)Mathf.Clamp(Mathf.RoundToInt(c.g * flash * 255f), 0, 255),
				(byte)Mathf.Clamp(Mathf.RoundToInt(c.b * flash * 255f), 0, 255),
				255
			);
		}

		_sparkleTex.SetPixels32(_sparklePixels);
		_sparkleTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
	}

	private uint NextRand() {
		uint x = _rngState;
		x ^= x << 13;
		x ^= x >> 17;
		x ^= x << 5;
		_rngState = x;
		return x;
	}
}
