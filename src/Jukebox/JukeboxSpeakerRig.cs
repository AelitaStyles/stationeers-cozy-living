// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Linq;
using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Objects.Electrical;
using Stationeers.MediaKit;
using Stationeers.ModKit;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Manages synchronised 3D spatial <see cref="AudioSource"/> and <see cref="AudioLowPassFilter"/>
/// voices on linked <see cref="PassiveSpeaker"/> devices.
/// </summary>
internal sealed class JukeboxSpeakerRig {
	private const float SyncDriftThresholdSeconds = 0.25f;

	private sealed class SpeakerVoice {
		public PassiveSpeaker Speaker;
		public GameObject Host;
		public AudioSource Source;
		public AudioLowPassFilter LowPass;
		public float AcousticScale = 1f;
		public float TargetCutoff = SpeakerAcousticsHelper.DefaultCutoffHz;
	}

	private readonly Dictionary<long, SpeakerVoice> _voices = new();
	private readonly HashSet<long> _keepIds = new();
	private readonly List<long> _staleIds = new();
	private float _nextAcousticsTime;

	/// <summary>Updates all linked speaker voices to match <paramref name="clip"/>, playback state, and live timestamp.</summary>
	public void SyncPlayback(
		IReadOnlyList<PassiveSpeaker> activeSpeakers,
		AudioClip clip,
		bool shouldPlay,
		float masterVolume01,
		float targetElapsedSeconds
	) {
		if (GameManager.IsBatchMode) {
			return;
		}

		ReconcileSpeakerVoices(activeSpeakers);

		bool updateAcoustics = Time.unscaledTime >= _nextAcousticsTime;
		if (updateAcoustics) {
			_nextAcousticsTime = Time.unscaledTime + SpeakerAcousticsHelper.AcousticsIntervalSeconds;
		}

		Vector3 listenerPos = InventoryManager.ParentPosition;
		foreach (SpeakerVoice voice in _voices.Values) {
			if (updateAcoustics && ThingLifetime.IsAlive(voice.Speaker)) {
				SpeakerAcousticsHelper.Evaluate(
					voice.Speaker.WorldGrid,
					voice.Host.transform.position,
					listenerPos,
					out voice.AcousticScale,
					out voice.TargetCutoff
				);
			}
			ApplyVoiceState(voice, clip, shouldPlay, masterVolume01, targetElapsedSeconds);
		}
	}

	/// <summary>Stops and destroys all managed audio voices.</summary>
	public void ReleaseAll() {
		foreach (SpeakerVoice voice in _voices.Values) {
			DestroyVoice(voice);
		}
		_voices.Clear();
		_staleIds.Clear();
	}

	private void ReconcileSpeakerVoices(IReadOnlyList<PassiveSpeaker> activeSpeakers) {
		_keepIds.Clear();
		for (int i = 0; i < activeSpeakers.Count; i++) {
			PassiveSpeaker speaker = activeSpeakers[i];
			if (!ThingLifetime.IsAlive(speaker)) {
				continue;
			}
			long id = speaker.ReferenceId;
			_keepIds.Add(id);
			if (!_voices.ContainsKey(id)) {
				_voices[id] = CreateVoice(speaker);
			}
		}

		_staleIds.Clear();
		_staleIds.AddRange(_voices.Keys.Where(id => !_keepIds.Contains(id) || !ThingLifetime.IsAlive(_voices[id].Speaker)));
		for (int i = 0; i < _staleIds.Count; i++) {
			long id = _staleIds[i];
			DestroyVoice(_voices[id]);
			_voices.Remove(id);
		}
	}

	private static SpeakerVoice CreateVoice(PassiveSpeaker speaker) {
		GameObject host = SpeakerAcousticsHelper.CreateVoiceHost(speaker, "CozyJukeboxVoice");
		return new SpeakerVoice {
			Speaker = speaker,
			Host = host,
			Source = SpeakerAcousticsHelper.AddSpatialAudioSource(host, loop: false),
			LowPass = SpeakerAcousticsHelper.AddLowPassFilter(host)
		};
	}

	private static void ApplyVoiceState(
		SpeakerVoice voice,
		AudioClip clip,
		bool shouldPlay,
		float masterVolume01,
		float targetElapsedSeconds
	) {
		AudioSource src = voice.Source;
		if (src == null) {
			return;
		}

		SpeakerAcousticsHelper.LerpLowPass(voice.LowPass, voice.TargetCutoff);

		if (!shouldPlay || clip == null || targetElapsedSeconds >= clip.length) {
			if (src.isPlaying) {
				src.Stop();
			}
			return;
		}

		float speakerVol = Mathf.Clamp01(voice.Speaker.SoundVolume / 100f);
		src.volume = Mathf.Clamp01(masterVolume01 * speakerVol * voice.AcousticScale);

		if (src.clip != clip) {
			src.clip = clip;
		}

		float clampedTime = Mathf.Clamp(targetElapsedSeconds, 0f, Mathf.Max(0f, clip.length - 0.05f));
		if (!src.isPlaying) {
			src.time = clampedTime;
			src.Play();
		} else if (Mathf.Abs(src.time - clampedTime) > SyncDriftThresholdSeconds) {
			src.time = clampedTime;
		}
	}

	private static void DestroyVoice(SpeakerVoice voice) {
		if (voice.Source != null && voice.Source.isPlaying) {
			voice.Source.Stop();
		}
		if (voice.Host != null) {
			Object.Destroy(voice.Host);
		}
	}
}
