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
/// DSP audio filter attached to each Radio speaker's stream voice so all linked Passive Speakers
/// read the exact same stereo block from <see cref="PcmRingBuffer"/> on every FMOD mix pass,
/// keeping multi-speaker arrays in sample-accurate lockstep.
/// </summary>
internal sealed class StreamPcmFilter : MonoBehaviour {
	private volatile PcmRingBuffer _ring;
	private volatile float _gain;
	private int _blockId;

	/// <summary>Binds or unbinds the active shared <see cref="PcmRingBuffer"/>.</summary>
	public void SetRing(PcmRingBuffer ring) {
		if (_ring != ring) {
			_blockId = 0;
			_ring = ring;
		}
	}

	/// <summary>Sets linear output gain (0..1) applied directly inside the DSP filter.</summary>
	public void SetGain(float gain) => _gain = Mathf.Clamp01(gain);

	private void OnAudioFilterRead(float[] data, int channels) {
		PcmRingBuffer ring = _ring;
		float gain = _gain;
		if (ring == null || gain <= 0.0001f) {
			System.Array.Clear(data, 0, data.Length);
			return;
		}
		ring.ReadSharedStereoBlock(ref _blockId, data, channels);
		if (gain < 0.9999f) {
			for (int i = 0; i < data.Length; i++) {
				data[i] *= gain;
			}
		}
	}
}

/// <summary>
/// Manages dual-layer 3D spatial voices (sample-locked DSP radio stream + procedural radio static)
/// on linked <see cref="PassiveSpeaker"/> devices, crossfading static with satellite lock quality
/// and applying Stationeers atmospheric attenuation and wall occlusion.
/// </summary>
internal sealed class StreamSpeakerRig {
	private sealed class StreamVoice {
		public PassiveSpeaker Speaker;
		public GameObject Host;
		public AudioSource StreamSource;
		public StreamPcmFilter StreamFilter;
		public AudioLowPassFilter StreamLowPass;
		public AudioSource StaticSource;
		public AudioLowPassFilter StaticLowPass;
		public float AcousticScale = 1f;
		public float TargetCutoff = SpeakerAcousticsHelper.DefaultCutoffHz;
	}

	private readonly Dictionary<long, StreamVoice> _voices = new();
	private readonly HashSet<long> _keepIds = new();
	private readonly List<long> _staleIds = new();
	private float _nextAcousticsTime;

	/// <summary>Updates all linked speakers with the live radio stream, static crossfade, and acoustics.</summary>
	public void SyncRadio(
		IReadOnlyList<PassiveSpeaker> activeSpeakers,
		RadioStreamManager.StreamSession session,
		bool tunerActive,
		bool hasLock,
		float signalStrength01,
		float masterVolume01
	) => SyncStream(activeSpeakers, hasLock ? session?.RingBuffer : null, tunerActive, hasLock, signalStrength01, masterVolume01);

	/// <summary>Updates all linked speakers with a sample-locked stereo PCM ring buffer, static crossfade, and acoustics.</summary>
	public void SyncStream(
		IReadOnlyList<PassiveSpeaker> activeSpeakers,
		PcmRingBuffer ring,
		bool tunerActive,
		bool hasLock,
		float signalStrength01,
		float masterVolume01
	) {
		if (GameManager.IsBatchMode) {
			return;
		}

		ReconcileVoices(activeSpeakers);

		bool updateAcoustics = Time.unscaledTime >= _nextAcousticsTime;
		if (updateAcoustics) {
			_nextAcousticsTime = Time.unscaledTime + SpeakerAcousticsHelper.AcousticsIntervalSeconds;
		}

		AudioClip staticClip = tunerActive ? RadioStreamManager.GetOrCreateStaticClip() : null;
		PcmRingBuffer activeRing = hasLock ? ring : null;
		AudioClip carrierClip = activeRing != null ? RadioStreamManager.GetOrCreateSilentCarrierClip() : null;
		Vector3 listenerPos = InventoryManager.ParentPosition;

		foreach (StreamVoice voice in _voices.Values) {
			UpdateVoiceAcousticsIfDue(voice, updateAcoustics, listenerPos);
			ApplyVoice(voice, activeRing, carrierClip, staticClip, tunerActive, hasLock, signalStrength01, masterVolume01);
		}
	}

	private static void UpdateVoiceAcousticsIfDue(StreamVoice voice, bool updateAcoustics, Vector3 listenerPos) {
		if (!updateAcoustics || !ThingLifetime.IsAlive(voice.Speaker)) {
			return;
		}
		SpeakerAcousticsHelper.Evaluate(
			voice.Speaker.WorldGrid,
			voice.Host.transform.position,
			listenerPos,
			out voice.AcousticScale,
			out voice.TargetCutoff
		);
	}

	/// <summary>Stops and destroys all managed speaker voices.</summary>
	public void ReleaseAll() {
		foreach (StreamVoice voice in _voices.Values) {
			DestroyVoice(voice);
		}
		_voices.Clear();
		_staleIds.Clear();
	}

	private void ReconcileVoices(IReadOnlyList<PassiveSpeaker> activeSpeakers) {
		_keepIds.Clear();
		for (int i = 0; i < activeSpeakers.Count; i++) {
			PassiveSpeaker spk = activeSpeakers[i];
			if (!ThingLifetime.IsAlive(spk)) {
				continue;
			}
			long id = spk.ReferenceId;
			_keepIds.Add(id);
			if (!_voices.ContainsKey(id)) {
				_voices[id] = CreateVoice(spk);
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

	private static StreamVoice CreateVoice(PassiveSpeaker speaker) {
		GameObject host = SpeakerAcousticsHelper.CreateVoiceHost(speaker, "CozyStreamVoice");

		// Isolate the DSP stream filter on its own child GameObject so OnAudioFilterRead never affects static playback.
		GameObject streamGo = new("StreamLayer");
		streamGo.transform.SetParent(host.transform, worldPositionStays: false);
		AudioSource streamSource = SpeakerAcousticsHelper.AddSpatialAudioSource(streamGo, loop: true);
		StreamPcmFilter streamFilter = streamGo.AddComponent<StreamPcmFilter>();
		AudioLowPassFilter streamLowPass = SpeakerAcousticsHelper.AddLowPassFilter(streamGo);

		GameObject staticGo = new("StaticLayer");
		staticGo.transform.SetParent(host.transform, worldPositionStays: false);
		AudioSource staticSource = SpeakerAcousticsHelper.AddSpatialAudioSource(staticGo, loop: true);
		AudioLowPassFilter staticLowPass = SpeakerAcousticsHelper.AddLowPassFilter(staticGo);

		return new StreamVoice {
			Speaker = speaker,
			Host = host,
			StreamSource = streamSource,
			StreamFilter = streamFilter,
			StreamLowPass = streamLowPass,
			StaticSource = staticSource,
			StaticLowPass = staticLowPass
		};
	}

	private static void ApplyVoice(
		StreamVoice voice,
		PcmRingBuffer ring,
		AudioClip carrierClip,
		AudioClip staticClip,
		bool tunerActive,
		bool hasLock,
		float signal01,
		float masterVolume01
	) {
		SpeakerAcousticsHelper.LerpLowPass(voice.StreamLowPass, voice.TargetCutoff);
		SpeakerAcousticsHelper.LerpLowPass(voice.StaticLowPass, voice.TargetCutoff);

		bool streamActive = hasLock && ring != null && carrierClip != null;
		float baseVol = Mathf.Clamp01(masterVolume01 * (voice.Speaker.SoundVolume / 100f) * voice.AcousticScale);
		float streamGain = streamActive ? baseVol * signal01 : 0f;
		voice.StreamFilter.SetRing(streamActive ? ring : null);
		voice.StreamFilter.SetGain(streamGain);
		SpeakerAcousticsHelper.ApplyAudioLayer(voice.StreamSource, carrierClip, streamActive, 1f);

		float staticGain = tunerActive ? Mathf.Clamp01(1f - signal01) * 0.55f : 0f;
		SpeakerAcousticsHelper.ApplyAudioLayer(voice.StaticSource, staticClip, tunerActive && staticGain > 0.01f, baseVol * staticGain);
	}

	private static void DestroyVoice(StreamVoice voice) {
		if (voice.StreamFilter != null) {
			voice.StreamFilter.SetRing(null);
			voice.StreamFilter.SetGain(0f);
		}
		if (voice.StreamSource != null && voice.StreamSource.isPlaying) {
			voice.StreamSource.Stop();
		}
		if (voice.StaticSource != null && voice.StaticSource.isPlaying) {
			voice.StaticSource.Stop();
		}
		if (voice.Host != null) {
			Object.Destroy(voice.Host);
		}
	}
}
