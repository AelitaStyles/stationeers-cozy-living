// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Serialization;
using Assets.Scripts.Util;
using Stationeers.ModKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Loads embedded cupboard door audio clips (<c>Assets/Build/Audio/cupboard_open.wav</c> and
/// <c>cupboard_close.wav</c>) and plays spatialised 3D one-shots via <see cref="SpatialAudioHelper"/>,
/// falling back to vanilla corner-locker audio when commercial clips are absent.
/// </summary>
internal static class CozyCounterAudio {
	private static readonly Vector3 DoorSoundLocalOffset = new(0f, 0.35f, 0.25f);
	private const float BaseVolume = 0.65f;
	private const float MinDistanceMeters = 1.5f;
	private const float MaxDistanceMeters = 16f;
	private const float PitchMin = 0.96f;
	private const float PitchMax = 1.04f;
	private const string OpenClipPath = "Audio/cupboard_open";
	private const string CloseClipPath = "Audio/cupboard_close";

	private static bool _clipsLoaded;
	private static AudioClip _openClip;
	private static AudioClip _closeClip;

	/// <summary>Plays an open or close cupboard sound at <paramref name="counter"/>'s doors.</summary>
	public static void PlayDoorToggle(CozyCounter counter, bool isOpen) {
		if (GameManager.IsBatchMode
			|| counter == null
			|| counter.IsCursor
			|| counter.SuppressSound
			|| !XmlSaveLoad.IsReadyToPlayWorldAudio) {
			return;
		}

		EnsureClipsLoaded();
		AudioClip clip = isOpen ? _openClip : _closeClip;
		if (clip == null) {
			int fallbackHash = isOpen ? Defines.Sounds.CornerLockerOpenHash : Defines.Sounds.CornerLockerCloseHash;
			counter.PlayPooledAudioSound(fallbackHash, DoorSoundLocalOffset);
			return;
		}

		Vector3 soundPos = counter.transform.TransformPoint(DoorSoundLocalOffset);
		SpatialAudioHelper.PlayWorldOneShot(
			clip,
			soundPos,
			BaseVolume,
			MinDistanceMeters,
			MaxDistanceMeters,
			PitchMin,
			PitchMax,
			objectName: "CozyCounter_DoorSfx"
		);
	}

	/// <summary>Clears cached clip references before asset pack unload.</summary>
	public static void Shutdown() {
		_clipsLoaded = false;
		_openClip = null;
		_closeClip = null;
	}

	private static void EnsureClipsLoaded() {
		if (_clipsLoaded) {
			return;
		}
		_clipsLoaded = true;
		_openClip = CozyAssetCatalog.LoadAudioClip(OpenClipPath);
		_closeClip = CozyAssetCatalog.LoadAudioClip(CloseClipPath);
	}
}
