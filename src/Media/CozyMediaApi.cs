// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using Assets.Scripts.Objects;
using Stationeers.MediaKit;
using Stationeers.ModKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CozyLiving;

/// <summary>
/// Public soft-compatibility API allowing external mods (such as Bureaucracy's Modified PC Motherboard)
/// to host Cozy Living's satellite Radio and TV engines and embed their WorldSpace UI views with
/// zero compile-time dependency on <c>CozyLiving.dll</c>.
/// </summary>
public static class CozyMediaApi {
	/// <summary>Monotonic contract version incremented on breaking API changes.</summary>
	public const int ApiVersion = 1;

	/// <summary>Registers or updates an external desktop Computer media host keyed by <paramref name="hostId"/>.</summary>
	public static object RegisterExternalHost(long hostId, Thing hostDevice) =>
		CozyExternalMediaRegistry.Register(hostId, hostDevice);

	/// <summary>Unregisters and releases audio/video resources for <paramref name="hostId"/>.</summary>
	public static void UnregisterExternalHost(long hostId) =>
		CozyExternalMediaRegistry.Unregister(hostId);

	/// <summary>Looks up an active external media host handle by <paramref name="hostId"/>.</summary>
	public static bool TryGetExternalHost(long hostId, out object handle) {
		if (CozyExternalMediaRegistry.TryGet(hostId, out CozyExternalMediaHost host)) {
			handle = host;
			return true;
		}
		handle = null;
		return false;
	}

	/// <summary>Mounts an embedded satellite Radio view (Live + Config) inside <paramref name="parent"/>.</summary>
	public static IDisposable CreateEmbeddedRadioView(
		RectTransform parent,
		object hostHandle,
		Action<string, string, string, Action<string>> promptCallback = null
	) {
		if (parent == null || hostHandle is not CozyExternalMediaHost host) {
			return null;
		}
		return new CozyEmbeddedRadioController(parent, host, promptCallback);
	}

	/// <summary>Mounts an embedded satellite TV view (Live + Config) inside <paramref name="parent"/>.</summary>
	public static IDisposable CreateEmbeddedTvView(
		RectTransform parent,
		object hostHandle,
		Action<string, string, string, Action<string>> promptCallback = null
	) {
		if (parent == null || hostHandle is not CozyExternalMediaHost host) {
			return null;
		}
		return new CozyEmbeddedTvController(parent, host, promptCallback);
	}

	/// <summary>Exports an XML-safe persistence snapshot of Radio state for <paramref name="hostHandle"/>.</summary>
	public static string ExportRadioSnapshot(object hostHandle) =>
		hostHandle is CozyExternalMediaHost host ? host.ExportRadioSnapshot() : string.Empty;

	/// <summary>Restores Radio state on <paramref name="hostHandle"/> from a saved snapshot.</summary>
	public static bool ImportRadioSnapshot(object hostHandle, string payload) =>
		hostHandle is CozyExternalMediaHost host && host.ImportRadioSnapshot(payload);

	/// <summary>Exports an XML-safe persistence snapshot of TV state for <paramref name="hostHandle"/>.</summary>
	public static string ExportTvSnapshot(object hostHandle) =>
		hostHandle is CozyExternalMediaHost host ? host.ExportTvSnapshot() : string.Empty;

	/// <summary>Restores TV state on <paramref name="hostHandle"/> from a saved snapshot.</summary>
	public static bool ImportTvSnapshot(object hostHandle, string payload) =>
		hostHandle is CozyExternalMediaHost host && host.ImportTvSnapshot(payload);
}

/// <summary>Shared base controller managing Live/Config screen toggling and lifecycle for embedded media views.</summary>
public abstract class CozyEmbeddedMediaControllerBase : IDisposable {
	private readonly CozyExternalMediaHost _host;
	private readonly StreamConfigScreen _configScreen;
	private readonly Action _refreshLive;
	private readonly GameObject _liveRoot;
	private readonly GameObject _configRoot;
	private bool _showingConfig;
	private bool _disposed;

	private protected CozyEmbeddedMediaControllerBase(
		RectTransform parent,
		CozyExternalMediaHost host,
		string liveName,
		string configName,
		Action<RectTransform, Action> buildLive,
		Action refreshLive,
		StreamConfigScreen configScreen
	) {
		_host = host;
		_refreshLive = refreshLive;
		_liveRoot = CreateStretchHost(parent, liveName);
		_configRoot = CreateStretchHost(parent, configName);

		buildLive(_liveRoot.GetComponent<RectTransform>(), () => SetConfigVisible(true));
		_configScreen = configScreen;
		_configScreen.Build(_configRoot.GetComponent<RectTransform>(), () => SetConfigVisible(false));
		_host.StateChanged += Refresh;
		SetConfigVisible(false);
	}

	/// <summary>Refreshes the currently visible live or configuration screen.</summary>
	public void Refresh() {
		if (_disposed) return;
		if (_showingConfig) {
			_configScreen.Refresh();
		} else {
			_refreshLive();
		}
	}

	/// <inheritdoc />
	public void Dispose() {
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	/// <summary>Releases UI roots and event subscriptions.</summary>
	protected virtual void Dispose(bool disposing) {
		if (_disposed) return;
		_disposed = true;
		if (!disposing) return;
		_host.StateChanged -= Refresh;
		if (_liveRoot != null) Object.Destroy(_liveRoot);
		if (_configRoot != null) Object.Destroy(_configRoot);
	}

	private void SetConfigVisible(bool showConfig) {
		_showingConfig = showConfig;
		if (_liveRoot != null) _liveRoot.SetActive(!showConfig);
		if (_configRoot != null) _configRoot.SetActive(showConfig);
		Refresh();
	}

	private static GameObject CreateStretchHost(RectTransform parent, string name) {
		GameObject go = ScreenLayoutBuilder.CreateVerticalView(parent, name, new RectOffset(0, 0, 0, 0), spacing: 0f);
		LayoutElement le = go.AddComponent<LayoutElement>();
		le.minWidth = 0f;
		ScreenLayoutBuilder.SetFlexibleLayout(le, flexibleWidth: 1f, flexibleHeight: 1f);
		return go;
	}
}

/// <summary>Embedded WorldSpace Radio screen controller combining Live tuner and Speakers/Dish/URLs config.</summary>
public sealed class CozyEmbeddedRadioController : CozyEmbeddedMediaControllerBase {
	internal CozyEmbeddedRadioController(
		RectTransform parent,
		CozyExternalMediaHost host,
		Action<string, string, string, Action<string>> promptCallback
	) : this(parent, host, promptCallback, new RadioLiveScreen()) { }

	private CozyEmbeddedRadioController(
		RectTransform parent,
		CozyExternalMediaHost host,
		Action<string, string, string, Action<string>> promptCallback,
		RadioLiveScreen liveScreen
	) : base(
		parent,
		host,
		"CozyRadioLiveHost",
		"CozyRadioConfigHost",
		(liveRect, openConfig) => liveScreen.Build(liveRect, host, openConfig),
		() => liveScreen.Refresh(
			host.RadioState,
			host.RadioSignalStrength,
			host.RadioActiveSpeakerCount,
			RadioConfig.IsFeatureEnabled,
			host.EffectiveRadioStatus
		),
		CozyExternalConfigFactory.CreateRadioConfig(host, promptCallback)
	) { }
}

/// <summary>Embedded WorldSpace TV screen controller combining Live full-bleed player and Speakers/Dish/URLs config.</summary>
public sealed class CozyEmbeddedTvController : CozyEmbeddedMediaControllerBase {
	internal CozyEmbeddedTvController(
		RectTransform parent,
		CozyExternalMediaHost host,
		Action<string, string, string, Action<string>> promptCallback
	) : this(parent, host, promptCallback, new TvLiveScreen()) { }

	private CozyEmbeddedTvController(
		RectTransform parent,
		CozyExternalMediaHost host,
		Action<string, string, string, Action<string>> promptCallback,
		TvLiveScreen liveScreen
	) : base(
		parent,
		host,
		"CozyTvLiveHost",
		"CozyTvConfigHost",
		(liveRect, openConfig) => liveScreen.Build(liveRect, host, openConfig),
		() => liveScreen.Refresh(
			host.TvState,
			host.TvVideoTexture,
			host.IsTvVideoPlaying,
			host.TvVideoAspectRatio,
			host.TvSignalStrength,
			TvConfig.IsFeatureEnabled,
			host.EffectiveTvStatus
		),
		CozyExternalConfigFactory.CreateTvConfig(host, promptCallback)
	) { }
}

/// <summary>Builds <see cref="StreamConfigScreen"/> descriptors for <see cref="CozyExternalMediaHost"/>.</summary>
internal static class CozyExternalConfigFactory {
	public static StreamConfigScreen CreateRadioConfig(
		CozyExternalMediaHost host,
		Action<string, string, string, Action<string>> promptCallback
	) => new(new StreamConfigDescriptor {
		PageName = "PcRadioConfig",
		HeaderTitle = "RADIO CONFIG",
		SpeakersTabLabel = "SPEAKERS",
		CustomDisabledHint = "Custom URLs disabled by server.",
		GetSpeakers = () => MediaCircuitboardBase.BuildSpeakerRows(host.GetDataNetwork(), host.RadioState.LinkedSpeakerIds),
		OnSpeakerClicked = row => host.UiToggleRadioSpeaker(row.ReferenceId),
		GetDishMetrics = () => MediaConfigHelper.GetDishMetrics(host.RadioBestDishName, host.RadioSignalStrength),
		CanAddCustomUrls = () => RadioConfig.CanLocalUserAddCustomUrls,
		GetCustomHint = () => $"{host.RadioState.CustomStations.Count}/{RadioState.MaxCustomStations} custom (.mp3, .aac, .m3u8, .ogg, .m3u, .pls)",
		GetCustomNames = () => CollectRadioNames(host.RadioState.CustomStations),
		PromptForCustomUrl = onDone => PromptUrl(promptCallback, "Add Radio URL", "https://example.com/stream.mp3", raw => {
			host.UiAddCustomRadioStation(raw);
			onDone?.Invoke();
		}),
		OnRemoveCustom = host.UiRemoveCustomRadioStation
	});

	public static StreamConfigScreen CreateTvConfig(
		CozyExternalMediaHost host,
		Action<string, string, string, Action<string>> promptCallback
	) => new(new StreamConfigDescriptor {
		PageName = "PcTvConfig",
		HeaderTitle = "TV CONFIG",
		SpeakersTabLabel = "SPEAKERS",
		CustomDisabledHint = "Custom URLs disabled by server.",
		GetSpeakers = () => MediaCircuitboardBase.BuildSpeakerRows(host.GetDataNetwork(), host.TvState.LinkedSpeakerIds),
		OnSpeakerClicked = row => host.UiToggleTvSpeaker(row.ReferenceId),
		GetDishMetrics = () => MediaConfigHelper.GetDishMetrics(host.TvBestDishName, host.TvSignalStrength),
		CanAddCustomUrls = () => TvConfig.CanLocalUserAddCustomUrls,
		GetCustomHint = () => $"{host.TvState.CustomChannels.Count}/{TvState.MaxCustomChannels} custom (.m3u8, .mp4, .webm)",
		GetCustomNames = () => CollectTvNames(host.TvState.CustomChannels),
		PromptForCustomUrl = onDone => PromptUrl(promptCallback, "Add TV URL", "https://example.com/stream.mp4", raw => {
			host.UiAddCustomTvChannel(raw);
			onDone?.Invoke();
		}),
		OnRemoveCustom = host.UiRemoveCustomTvChannel
	});

	private static void PromptUrl(
		Action<string, string, string, Action<string>> promptCallback,
		string title,
		string placeholder,
		Action<string> onSubmit
	) {
		if (promptCallback != null) {
			promptCallback(title, placeholder, "https://", onSubmit);
			return;
		}
		TextPromptModal.Show(title, "https://", onSubmit, placeholder: placeholder, characterLimit: PublicUrlValidator.MaxUrlLength);
	}

	private static List<string> CollectRadioNames(List<RadioStationInfo> list) {
		List<string> names = new(list.Count);
		for (int i = 0; i < list.Count; i++) names.Add(list[i].Name);
		return names;
	}

	private static List<string> CollectTvNames(List<TvChannelInfo> list) {
		List<string> names = new(list.Count);
		for (int i = 0; i < list.Count; i++) names.Add(list[i].Name);
		return names;
	}
}
