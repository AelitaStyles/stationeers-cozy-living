// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Electrical;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Motherboards;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using ConsoleDevice = Assets.Scripts.Objects.Electrical.Console;

namespace CozyLiving;

/// <summary>
/// Device-agnostic host context for Cozy Living's streaming media engines,
/// decoupling satellite dish polling and speaker acoustics from <see cref="ConsoleDevice"/>.
/// </summary>
internal readonly struct MediaHostContext {
	public readonly bool IsAliveAndPowered;
	public readonly CableNetwork DataNetwork;
	public readonly Vector3 WorldPosition;

	public MediaHostContext(bool isAliveAndPowered, CableNetwork dataNetwork, Vector3 worldPosition) {
		IsAliveAndPowered = isAliveAndPowered;
		DataNetwork = dataNetwork;
		WorldPosition = worldPosition;
	}

	public static MediaHostContext FromConsole(ConsoleDevice console) {
		bool powered = ThingLifetime.IsAlive(console) && console.Powered && console.OnOff;
		return new MediaHostContext(powered, console?.DataCable?.CableNetwork, console != null ? console.Position : Vector3.zero);
	}

	public static MediaHostContext FromThing(Thing host) {
		if (!ThingLifetime.IsAlive(host)) {
			return default;
		}
		if (host is ConsoleDevice console) {
			return FromConsole(console);
		}
		bool powered = host.Powered && host.OnOff;
		CableNetwork net = host is Computer computer ? computer.DataCableNetwork : null;
		return new MediaHostContext(powered, net, host.Position);
	}
}

/// <summary>Controller actions invoked by <see cref="RadioLiveScreen"/>.</summary>
internal interface IRadioLiveController {
	void UiToggleTuner();
	void UiStepStation(int delta);
	void UiSelectStation(int index);
	void UiAdjustVolume(int delta);
}

/// <summary>Controller actions invoked by <see cref="TvLiveScreen"/> and <see cref="TvLiveOverlay"/>.</summary>
internal interface ITvLiveController {
	void UiTogglePlay();
	void UiStepChannel(int delta);
	void UiSelectChannel(string channelId);
	void UiAdjustVolume(int delta);
}

/// <summary>
/// Shared runtime base for Cozy Living's media console circuitboards (Jukebox, Radio, and TV).
/// Unifies save-data dispatch, thread-safe IC10 logic routing, network speaker discovery,
/// transient status banners, and screen refresh wiring.
/// </summary>
public abstract class MediaCircuitboardBase : ManagedCircuitboardHost {
	private readonly TimedStatusMessage _transientStatus = new();

	/// <summary><c>true</c> when this instance is authoritative for relaying state updates and advancing tracks.</summary>
	public static bool IsAuthoritativeHost => !NetworkManager.IsClient || NetworkManager.IsServer;

	/// <summary>Populates <paramref name="output"/> with all alive <see cref="PassiveSpeaker"/> devices in <paramref name="linkedIds"/> on <paramref name="net"/>.</summary>
	public static void ResolveLinkedSpeakers(CableNetwork net, IReadOnlyList<long> linkedIds, List<PassiveSpeaker> output) {
		output.Clear();
		if (net == null || linkedIds == null || linkedIds.Count == 0) {
			return;
		}
		for (int i = 0; i < linkedIds.Count; i++) {
			if (ThingLifetime.TryFindAlive(linkedIds[i], out PassiveSpeaker spk)
				&& spk.DataCable?.CableNetwork == net) {
				output.Add(spk);
			}
		}
	}

	/// <summary>Thread-safe lookup for off-thread IC10 and <see cref="GasDisplay"/> callbacks.</summary>
	public static bool TryGetForMotherboard(Motherboard motherboard, out MediaCircuitboardBase board) =>
		TryGetForMotherboard<MediaCircuitboardBase>(motherboard, out board);

	/// <summary>Returns all alive <see cref="PassiveSpeaker"/> devices on <paramref name="net"/>.</summary>
	public static List<PassiveSpeaker> FindNetworkSpeakers(CableNetwork net) {
		List<PassiveSpeaker> result = new();
		if (net?.DataDeviceList == null) {
			return result;
		}

		for (int i = 0; i < net.DataDeviceList.Count; i++) {
			if (net.DataDeviceList[i] is PassiveSpeaker speaker && ThingLifetime.IsAlive(speaker)) {
				result.Add(speaker);
			}
		}
		return result;
	}

	/// <summary>Returns all alive <see cref="PassiveSpeaker"/> devices on <paramref name="console"/>'s data network.</summary>
	public static List<PassiveSpeaker> FindNetworkSpeakers(ConsoleDevice console) =>
		FindNetworkSpeakers(console?.DataCable?.CableNetwork);

	/// <summary>Returns all alive <see cref="PassiveSpeaker"/> devices on this board's hosting Console network.</summary>
	public List<PassiveSpeaker> FindNetworkSpeakers() => FindNetworkSpeakers(HostConsole);

	/// <summary>Builds speaker toggle rows and a linked-count hint for <paramref name="net"/>.</summary>
	internal static (List<MediaConfigHelper.SpeakerRow> Rows, string Hint) BuildSpeakerRows(CableNetwork net, IList<long> linkedIds) {
		List<PassiveSpeaker> speakers = FindNetworkSpeakers(net);
		List<MediaConfigHelper.SpeakerRow> rows = new(speakers.Count);
		for (int i = 0; i < speakers.Count; i++) {
			long id = speakers[i].ReferenceId;
			rows.Add(new MediaConfigHelper.SpeakerRow(id, speakers[i].DisplayName, linkedIds.Contains(id)));
		}
		return (rows, $"{linkedIds.Count} linked");
	}

	/// <summary>Builds speaker toggle rows and a linked-count hint for this board's Config screen.</summary>
	internal (List<MediaConfigHelper.SpeakerRow> Rows, string Hint) BuildSpeakerRows(IList<long> linkedIds) =>
		BuildSpeakerRows(HostConsole?.DataCable?.CableNetwork, linkedIds);

	/// <summary>Serialises this board's configuration and playback state for world save and join-suffix sync.</summary>
	public abstract string SerializePayload();

	/// <summary>Restores this board's state from a saved or join-suffix payload string.</summary>
	public abstract void DeserializePayload(string payload);

	/// <summary>Broadcasts this board's current state to multiplayer peers.</summary>
	protected abstract void BroadcastState(long excludeClientId = -1);

	/// <summary>Refreshes the live WorldSpace screen with an optional status note.</summary>
	protected abstract void RefreshLiveScreen(string statusNote);

	/// <summary>Refreshes the configuration WorldSpace screen.</summary>
	protected abstract void RefreshConfigScreen();

	/// <summary>Broadcasts state changes and refreshes the currently visible WorldSpace screen.</summary>
	protected void CommitAndBroadcast() {
		BroadcastState();
		RefreshScreensAfterUpdate();
	}

	/// <summary>Refreshes whichever WorldSpace screen is currently active, skipping headless servers.</summary>
	protected void RefreshScreensAfterUpdate() {
		if (GameManager.IsBatchMode || !ScreensBuilt) {
			return;
		}
		if (IsNormalMode) {
			RefreshLiveScreen(null);
		} else {
			RefreshConfigScreen();
		}
	}

	/// <summary>Displays a temporary status banner on the live screen for <paramref name="durationSeconds"/>.</summary>
	protected void SetTransientStatus(string text, float durationSeconds) =>
		_transientStatus.Set(text, Time.unscaledTime, durationSeconds);

	/// <summary>Returns the active transient status message if unexpired, otherwise <paramref name="engineStatus"/>.</summary>
	protected string ResolveStatusNote(string engineStatus) =>
		_transientStatus.TryGetActive(Time.unscaledTime, out string active, out _) ? active : engineStatus;
}
