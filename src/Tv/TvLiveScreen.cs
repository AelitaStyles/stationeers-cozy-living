// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;

namespace CozyLiving;

/// <summary>
/// Full-screen live television surface (Mode 0) for <see cref="TvCircuitboard"/>:
/// letterboxed video surface, procedural CRT snow overlay on weak/lost reception,
/// and a click target that toggles <see cref="TvLiveOverlay"/>.
/// </summary>
internal sealed class TvLiveScreen {
	private readonly TvLiveOverlay _overlay = new();
	private RectTransform _stage;
	private RectTransform _videoRect;
	private RawImage _videoImage;
	private RawImage _snowImage;
	private Texture _lastVideoTexture;
	private bool _lastShowVideo;
	private float _lastVideoAspect = -1f;
	private float _lastStageWidth = -1f;
	private float _lastStageHeight = -1f;
	private float _lastSnowAlpha = -1f;

	/// <summary>Builds the full-screen TV canvas, snow layer, click target, and overlay controls.</summary>
	public void Build(RectTransform viewport, ITvLiveController owner, System.Action onConfigClicked = null) {
		_stage = CreateStage(viewport);

		Image bg = CreateStretchedPanel(_stage, "TvBackdrop", Color.black);
		bg.raycastTarget = false;

		BuildVideoSurface(_stage);
		BuildSnowLayer(_stage);
		BuildClickCatcher(_stage);
		_overlay.Build(_stage, owner, onConfigClicked);
	}

	/// <summary>Updates video texture, letterbox anchors, animated CRT snow, and overlay controls.</summary>
	public void Refresh(
		TvState state,
		Texture videoTexture,
		bool isVideoPlaying,
		float aspectRatio,
		float signalStrength01,
		bool featureEnabled,
		string statusNote
	) {
		if (_videoImage == null || state == null) {
			return;
		}

		bool showVideo = state.IsPlaying && featureEnabled && isVideoPlaying && videoTexture != null;
		UpdateVideoSurface(videoTexture, showVideo, aspectRatio);
		UpdateSnowLayer(state.IsPlaying && featureEnabled, showVideo);
		_overlay.Refresh(state, isVideoPlaying, signalStrength01, featureEnabled, statusNote);
	}

	private static RectTransform CreateStage(RectTransform viewport) {
		GameObject stage = new("TvStage", typeof(RectTransform), typeof(LayoutElement));
		RectTransform rt = stage.GetComponent<RectTransform>();
		rt.SetParent(viewport, worldPositionStays: false);
		UiPrimitives.StretchFull(rt);
		LayoutElement le = stage.GetComponent<LayoutElement>();
		le.minWidth = 0f;
		le.minHeight = 0f;
		le.flexibleWidth = 1f;
		le.flexibleHeight = 1f;
		return rt;
	}

	private void BuildVideoSurface(RectTransform stage) {
		GameObject videoGo = new("TvVideoSurface", typeof(RectTransform), typeof(RawImage));
		_videoRect = videoGo.GetComponent<RectTransform>();
		StretchToParent(_videoRect, stage);

		_videoImage = videoGo.GetComponent<RawImage>();
		_videoImage.color = Color.black;
		_videoImage.uvRect = new Rect(0f, 1f, 1f, -1f);
		_videoImage.raycastTarget = false;
	}

	private void BuildSnowLayer(RectTransform stage) {
		GameObject snowGo = new("TvSnowOverlay", typeof(RectTransform), typeof(RawImage));
		StretchToParent(snowGo.GetComponent<RectTransform>(), stage);

		_snowImage = snowGo.GetComponent<RawImage>();
		_snowImage.texture = TvStaticGenerator.GetOrCreateSnowTexture();
		_snowImage.color = new Color(1f, 1f, 1f, 0f);
		_snowImage.raycastTarget = false;
	}

	private void BuildClickCatcher(RectTransform stage) {
		GameObject catcher = new("TvClickToggle", typeof(RectTransform), typeof(Image), typeof(Button));
		StretchToParent(catcher.GetComponent<RectTransform>(), stage);

		Image img = catcher.GetComponent<Image>();
		img.color = Color.clear;
		img.raycastTarget = true;

		Button btn = catcher.GetComponent<Button>();
		btn.transition = Selectable.Transition.None;
		btn.onClick.AddListener(_overlay.TogglePinned);
	}

	private void UpdateVideoSurface(Texture videoTexture, bool showVideo, float aspectRatio) {
		Texture desiredTex = showVideo ? videoTexture : null;
		if (_lastVideoTexture != desiredTex) {
			_lastVideoTexture = desiredTex;
			_videoImage.texture = desiredTex;
		}
		if (_lastShowVideo != showVideo) {
			_lastShowVideo = showVideo;
			_videoImage.color = showVideo ? Color.white : Color.black;
		}
		ApplyLetterboxAnchors(aspectRatio > 0.1f ? aspectRatio : 16f / 9f);
	}

	private void ApplyLetterboxAnchors(float videoAspect) {
		if (_stage == null || _videoRect == null) {
			return;
		}
		Rect r = _stage.rect;
		if (r.width <= 1f || r.height <= 1f) {
			return;
		}
		if (Mathf.Abs(videoAspect - _lastVideoAspect) < 0.002f
			&& Mathf.Abs(r.width - _lastStageWidth) < 0.5f
			&& Mathf.Abs(r.height - _lastStageHeight) < 0.5f) {
			return;
		}
		_lastVideoAspect = videoAspect;
		_lastStageWidth = r.width;
		_lastStageHeight = r.height;

		float stageAspect = r.width / r.height;
		if (videoAspect > stageAspect) {
			float h = Mathf.Clamp01(stageAspect / videoAspect);
			float pad = (1f - h) * 0.5f;
			_videoRect.anchorMin = new Vector2(0f, pad);
			_videoRect.anchorMax = new Vector2(1f, 1f - pad);
		} else {
			float w = Mathf.Clamp01(videoAspect / stageAspect);
			float pad = (1f - w) * 0.5f;
			_videoRect.anchorMin = new Vector2(pad, 0f);
			_videoRect.anchorMax = new Vector2(1f - pad, 1f);
		}
		_videoRect.offsetMin = Vector2.zero;
		_videoRect.offsetMax = Vector2.zero;
	}

	private void UpdateSnowLayer(bool tunerActive, bool showVideo) {
		float snowAlpha = tunerActive && !showVideo ? 0.85f : 0f;
		if (Mathf.Abs(snowAlpha - _lastSnowAlpha) > 0.005f) {
			_lastSnowAlpha = snowAlpha;
			_snowImage.color = new Color(1f, 1f, 1f, snowAlpha);
		}
		if (snowAlpha > 0.01f) {
			_snowImage.uvRect = TvStaticGenerator.ComputeAnimatedUvRect(Time.unscaledTime);
		}
	}

	private static Image CreateStretchedPanel(RectTransform parent, string name, Color color) {
		GameObject go = new(name, typeof(RectTransform), typeof(Image));
		StretchToParent(go.GetComponent<RectTransform>(), parent);
		Image img = go.GetComponent<Image>();
		img.color = color;
		return img;
	}

	private static void StretchToParent(RectTransform rt, RectTransform parent) {
		rt.SetParent(parent, worldPositionStays: false);
		rt.anchorMin = Vector2.zero;
		rt.anchorMax = Vector2.one;
		rt.offsetMin = Vector2.zero;
		rt.offsetMax = Vector2.zero;
	}
}
