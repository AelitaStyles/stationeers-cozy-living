// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Networking;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using LaunchPadBooster.Networking;
using Stationeers.MediaKit;
using Stationeers.ModKit;
using Stationeers.ModKit.Networking;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// LaunchPadBooster network message synchronising an external PC media host's Radio or TV state.
/// </summary>
public sealed class CozyExternalMediaSyncMessage : INetworkMessage {
	private const int MaxPayloadLength = 32768;

	/// <summary>Host identifier (<c>PcMotherboard.ReferenceId</c>).</summary>
	public long HostId { get; set; }

	/// <summary>Media kind: <c>0</c> = Radio, <c>1</c> = TV.</summary>
	public byte Kind { get; set; }

	/// <summary>Serialised <see cref="RadioState"/> or <see cref="TvState"/> payload.</summary>
	public string Payload { get; set; } = string.Empty;

	/// <summary>Default constructor required by LaunchPadBooster deserialisation.</summary>
	public CozyExternalMediaSyncMessage() { }

	/// <summary>Creates an external media state sync message.</summary>
	public CozyExternalMediaSyncMessage(long hostId, byte kind, string payload) {
		HostId = hostId;
		Kind = kind;
		Payload = payload ?? string.Empty;
	}

	/// <inheritdoc />
	public void Serialize(RocketBinaryWriter writer) {
		writer.WriteInt64(HostId);
		writer.WriteByte(Kind);
		string safe = Payload ?? string.Empty;
		if (safe.Length > MaxPayloadLength) {
			safe = safe.Substring(0, MaxPayloadLength);
		}
		writer.WriteString(safe);
	}

	/// <inheritdoc />
	public void Deserialize(RocketBinaryReader reader) {
		HostId = reader.ReadInt64();
		Kind = reader.ReadByte();
		Payload = reader.ReadString() ?? string.Empty;
		if (Payload.Length > MaxPayloadLength) {
			Payload = Payload.Substring(0, MaxPayloadLength);
		}
	}

	/// <inheritdoc />
	public void Process(long clientId) {
		if (HostId == 0L || string.IsNullOrEmpty(Payload)) {
			return;
		}
		if (Kind == 0 && !RadioConfig.IsFeatureEnabled) {
			return;
		}
		if (Kind == 1 && !TvConfig.IsFeatureEnabled) {
			return;
		}
		CozyExternalMediaRegistry.ApplyRemoteState(HostId, Kind, Payload, clientId);
	}
}

/// <summary>
/// Manages satellite Radio and TV playback engines for an external desktop <see cref="Computer"/>
/// (such as Bureaucracy's Modified PC Motherboard) with geostationary relay enforcement,
/// wired <see cref="PassiveSpeaker"/> routing, mutual audio exclusion, and multiplayer sync.
/// </summary>
internal sealed class CozyExternalMediaHost : IRadioLiveController, ITvLiveController {
	internal const byte KindRadio = 0;
	internal const byte KindTv = 1;

	private readonly RadioPlaybackEngine _radioEngine = new();
	private readonly TvPlaybackEngine _tvEngine = new();

	private string _radioEngineStatus;
	private string _tvEngineStatus;
	private string _radioTransient;
	private float _radioTransientUntil;
	private string _tvTransient;
	private float _tvTransientUntil;

	public long HostId { get; }

	public event Action StateChanged;

	public Thing HostDevice { get; set; }

	public RadioState RadioState { get; } = new();

	public TvState TvState { get; } = new();

	public float RadioSignalStrength => _radioEngine.SignalStrength;

	public int RadioActiveSpeakerCount => _radioEngine.ActiveSpeakerCount;

	public string RadioBestDishName => _radioEngine.BestDishName;

	public float TvSignalStrength => _tvEngine.SignalStrength;

	public string TvBestDishName => _tvEngine.BestDishName;

	public Texture TvVideoTexture => _tvEngine.VideoTexture;

	public bool IsTvVideoPlaying => _tvEngine.IsVideoPlaying;

	public float TvVideoAspectRatio => _tvEngine.VideoAspectRatio;

	public string EffectiveRadioStatus => Time.unscaledTime < _radioTransientUntil ? _radioTransient : _radioEngineStatus;

	public string EffectiveTvStatus => Time.unscaledTime < _tvTransientUntil ? _tvTransient : _tvEngineStatus;

	public CozyExternalMediaHost(long hostId, Thing hostDevice) {
		HostId = hostId;
		HostDevice = hostDevice;
		GeostationarySatellite.EnsureInitializedForWorld();
	}

	public CableNetwork GetDataNetwork() => MediaHostContext.FromThing(HostDevice).DataNetwork;

	public void Tick() {
		MediaHostContext host = MediaHostContext.FromThing(HostDevice);
		_radioEngineStatus = _radioEngine.Tick(host, RadioState);
		_tvEngineStatus = _tvEngine.Tick(host, TvState);
	}

	public void ReleaseAll() {
		_radioEngine.ReleaseAll();
		_tvEngine.ReleaseAll();
	}

	public string ExportRadioSnapshot() => RadioState.Serialize();

	public bool ImportRadioSnapshot(string payload) =>
		!string.IsNullOrEmpty(payload) && RadioState.Deserialize(payload, allowCustomStations: true);

	public string ExportTvSnapshot() => TvState.SerializeJson();

	public bool ImportTvSnapshot(string payload) =>
		!string.IsNullOrEmpty(payload) && TvState.DeserializeJson(payload);

	public void ApplyRemoteState(byte kind, string payload, long senderId) {
		if (kind == KindRadio) {
			ApplyRemoteRadio(payload, senderId);
		} else if (kind == KindTv) {
			ApplyRemoteTv(payload, senderId);
		}
	}

	public void UiToggleTuner() {
		if (!RadioConfig.IsFeatureEnabled) return;
		RadioState.IsTunedOn = !RadioState.IsTunedOn;
		if (RadioState.IsTunedOn && TvState.IsPlaying) {
			TvState.IsPlaying = false;
			BroadcastTv();
		}
		BroadcastRadio();
	}

	public void UiStepStation(int delta) {
		RadioState.StepStation(delta);
		BroadcastRadio();
	}

	public void UiSelectStation(int index) {
		if (!RadioConfig.IsFeatureEnabled || index < 0 || index >= RadioState.TotalStationCount) return;
		RadioState.StationIndex = index;
		RadioState.IsTunedOn = true;
		if (TvState.IsPlaying) {
			TvState.IsPlaying = false;
			BroadcastTv();
		}
		BroadcastRadio();
	}

	public void UiAdjustVolume(int delta) {
		RadioState.MasterVolume = Mathf.Clamp(RadioState.MasterVolume + delta, 0, 100);
		BroadcastRadio();
	}

	void ITvLiveController.UiAdjustVolume(int delta) => UiAdjustTvVolume(delta);

	public void UiAdjustTvVolume(int delta) {
		TvState.Volume = Mathf.Clamp(TvState.Volume + delta, 0, 100);
		BroadcastTv();
	}

	public void UiTogglePlay() {
		if (!TvConfig.IsFeatureEnabled) return;
		TvState.IsPlaying = !TvState.IsPlaying;
		if (TvState.IsPlaying && RadioState.IsTunedOn) {
			RadioState.IsTunedOn = false;
			BroadcastRadio();
		}
		BroadcastTv();
	}

	public void UiStepChannel(int delta) {
		TvState.StepChannel(delta);
		BroadcastTv();
	}

	public void UiSelectChannel(string channelId) {
		if (!TvConfig.IsFeatureEnabled) return;
		TvState.SelectedChannelId = channelId;
		TvState.IsPlaying = true;
		if (RadioState.IsTunedOn) {
			RadioState.IsTunedOn = false;
			BroadcastRadio();
		}
		BroadcastTv();
	}

	public void UiToggleRadioSpeaker(long speakerId) {
		RadioState.ToggleSpeaker(speakerId);
		BroadcastRadio();
	}

	public void UiToggleTvSpeaker(long speakerId) {
		TvState.ToggleSpeaker(speakerId);
		BroadcastTv();
	}

	public void UiAddCustomRadioStation(string rawUrl) {
		if (!RadioConfig.CanLocalUserAddCustomUrls) {
			SetRadioTransient("Custom URLs disabled by server.", 5f);
			return;
		}
		if (!PublicUrlValidator.TryValidateUrl(
			rawUrl, RadioConfig.EffectiveAllowedDomains, RadioConfig.EffectiveBlockedDomains, out string clean, out string err)) {
			SetRadioTransient(err ?? "Invalid URL.", 5f);
			return;
		}
		string label = MediaConfigHelper.DeriveLabelFromUrl(clean, "Custom Radio");
		if (RadioState.AddCustomStation(label, clean)) {
			RadioState.StationIndex = RadioState.TotalStationCount - 1;
			BroadcastRadio();
		}
	}

	public void UiRemoveCustomRadioStation(int index) {
		if (RadioState.RemoveCustomStationAt(index)) {
			BroadcastRadio();
		}
	}

	public void UiAddCustomTvChannel(string rawUrl) {
		if (!TvConfig.CanLocalUserAddCustomUrls) {
			SetTvTransient("Custom URLs disabled by server.", 4f);
			return;
		}
		if (TvState.CustomChannels.Count >= TvState.MaxCustomChannels) {
			SetTvTransient("Custom channel list is full.", 4f);
			return;
		}
		if (!TvConfigHelper.TryValidateCustomUrl(rawUrl, out string clean, out string label, out string err)) {
			SetTvTransient(err ?? "Invalid URL.", 4f);
			return;
		}
		if (TvState.AddCustomChannel(label, clean)) {
			BroadcastTv();
		}
	}

	public void UiRemoveCustomTvChannel(int index) {
		if (TvState.RemoveCustomChannelAt(index)) {
			BroadcastTv();
		}
	}

	private void ApplyRemoteRadio(string payload, long senderId) {
		if (NetworkManager.IsServer && !CozyExternalMediaRegistry.IsSenderInRange(HostDevice, senderId)) {
			return;
		}
		bool allowCustom = !MediaCircuitboardBase.IsAuthoritativeHost
			|| RadioConfig.IsConnectionAllowedCustomUrls(senderId);
		if (!RadioState.Deserialize(payload, allowCustom, RadioConfig.EffectiveAllowedDomains, RadioConfig.EffectiveBlockedDomains)) {
			return;
		}
		if (MediaCircuitboardBase.IsAuthoritativeHost) {
			BroadcastRadio(excludeClientId: senderId);
		}
		StateChanged?.Invoke();
	}

	private void ApplyRemoteTv(string payload, long senderId) {
		if (NetworkManager.IsServer) {
			if (!CozyExternalMediaRegistry.IsSenderInRange(HostDevice, senderId)) {
				return;
			}
			TvState incoming = new();
			if (!incoming.DeserializeJson(payload)) return;
			if (incoming.CustomChannels.Count > 0 && !TvConfig.IsConnectionAllowedCustomUrls(senderId)) {
				incoming.CustomChannels.Clear();
			}
			TvConfigHelper.SanitizeCustomChannels(incoming);
			TvState.DeserializeJson(incoming.SerializeJson());
			BroadcastTv(excludeClientId: senderId);
		} else {
			TvState.DeserializeJson(payload);
		}
		StateChanged?.Invoke();
	}

	private void BroadcastRadio(long excludeClientId = -1) {
		new CozyExternalMediaSyncMessage(HostId, KindRadio, RadioState.Serialize()).SendToPeersExcept(excludeClientId);
		StateChanged?.Invoke();
	}

	private void BroadcastTv(long excludeClientId = -1) {
		new CozyExternalMediaSyncMessage(HostId, KindTv, TvState.SerializeJson()).SendToPeersExcept(excludeClientId);
		StateChanged?.Invoke();
	}

	private void SetRadioTransient(string msg, float seconds) {
		_radioTransient = msg;
		_radioTransientUntil = Time.unscaledTime + seconds;
		StateChanged?.Invoke();
	}

	private void SetTvTransient(string msg, float seconds) {
		_tvTransient = msg;
		_tvTransientUntil = Time.unscaledTime + seconds;
		StateChanged?.Invoke();
	}
}

/// <summary>Tracks and ticks all active <see cref="CozyExternalMediaHost"/> instances.</summary>
internal static class CozyExternalMediaRegistry {
	private static readonly Dictionary<long, CozyExternalMediaHost> Hosts = new();
	private static readonly List<CozyExternalMediaHost> TickList = new();
	private static bool _dirty;

	public static CozyExternalMediaHost Register(long hostId, Thing hostDevice) {
		if (hostId == 0L) return null;
		if (Hosts.TryGetValue(hostId, out CozyExternalMediaHost existing)) {
			existing.HostDevice = hostDevice;
			return existing;
		}
		CozyExternalMediaHost created = new(hostId, hostDevice);
		Hosts[hostId] = created;
		_dirty = true;
		return created;
	}

	public static void Unregister(long hostId) {
		if (Hosts.TryGetValue(hostId, out CozyExternalMediaHost host)) {
			host.ReleaseAll();
			Hosts.Remove(hostId);
			_dirty = true;
		}
	}

	public static bool TryGet(long hostId, out CozyExternalMediaHost host) =>
		Hosts.TryGetValue(hostId, out host);

	public static void ApplyRemoteState(long hostId, byte kind, string payload, long senderId) {
		if (Hosts.TryGetValue(hostId, out CozyExternalMediaHost host)) {
			host.ApplyRemoteState(kind, payload, senderId);
		}
	}

	public static void TickAll() {
		if (_dirty) {
			TickList.Clear();
			TickList.AddRange(Hosts.Values);
			_dirty = false;
		}
		for (int i = 0; i < TickList.Count; i++) {
			TickList[i].Tick();
		}
	}

	public static void ClearAll() {
		foreach (CozyExternalMediaHost host in Hosts.Values) {
			host.ReleaseAll();
		}
		Hosts.Clear();
		TickList.Clear();
		_dirty = false;
	}

	public static bool IsSenderInRange(Thing hostDevice, long senderId) =>
		hostDevice != null && HeldItemValidation.TryValidateSenderInRange(senderId, hostDevice.Position, 10f, out _);
}
