// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using UnityEngine;
using UnityEngine.Rendering;

namespace CozyLiving;

/// <summary>
/// Manages a lightweight local real-time <see cref="ReflectionProbe"/> centred inside a placed
/// <c>StructureDiscoBall</c> so its angled chrome mirror facets reflect the actual surrounding room
/// instead of the exterior skybox.
/// </summary>
internal sealed class DiscoBallReflectionProbe {
	private const float RefreshIntervalSeconds = 3.5f;
	private const float ProbeNearClip = 0.25f;
	private const float ProbeFarClip = 25f;

	private ReflectionProbe _probe;
	private float _refreshTimer;
	private bool _hasRenderedOnce;

	/// <summary>Creates the local reflection probe and binds <paramref name="bulbRenderer"/> to sample it.</summary>
	public void Initialize(Transform parent, Vector3 localPivot, MeshRenderer bulbRenderer, int cullingMask) {
		if (GameManager.IsBatchMode || parent == null) {
			return;
		}

		GameObject go = new("DiscoBall_ReflectionProbe");
		go.transform.SetParent(parent, worldPositionStays: false);
		go.transform.localPosition = localPivot;
		go.transform.localRotation = Quaternion.identity;

		ReflectionProbe probe = go.AddComponent<ReflectionProbe>();
		probe.mode = ReflectionProbeMode.Realtime;
		probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
		probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
		probe.resolution = 128;
		probe.hdr = true;
		probe.intensity = 1.45f;
		probe.size = new Vector3(1.2f, 1.2f, 1.2f);
		probe.boxProjection = false;
		probe.nearClipPlane = ProbeNearClip;
		probe.farClipPlane = ProbeFarClip;
		probe.cullingMask = cullingMask;
		probe.importance = 10;

		if (bulbRenderer != null) {
			bulbRenderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
			bulbRenderer.probeAnchor = go.transform;
		}

		_probe = probe;
		_refreshTimer = 0f;
		_hasRenderedOnce = false;
	}

	/// <summary>Renders the reflection probe on first frame and periodically while visible and active.</summary>
	public void Tick(bool active, bool visible, float deltaTime) {
		if (_probe == null || !visible) {
			return;
		}

		if (!_hasRenderedOnce) {
			_probe.RenderProbe();
			_hasRenderedOnce = true;
			_refreshTimer = 0f;
			return;
		}

		if (!active) {
			return;
		}

		_refreshTimer += deltaTime;
		if (_refreshTimer >= RefreshIntervalSeconds) {
			_refreshTimer = 0f;
			_probe.RenderProbe();
		}
	}
}
