// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using LaunchPadBooster;
using Stationeers.PrefabKit;
using Stationeers.ScreenKit;
using Stationeers.UiKit;

namespace CozyLiving;

/// <summary>
/// Coordinates LaunchPadBooster registration and session/prefab lifecycle for the Jukebox,
/// Radio, and TV media circuitboard subsystems.
/// </summary>
internal static class CozyMediaRegistry {
	/// <summary>Registrar for <c>CircuitboardJukebox</c>.</summary>
	public static readonly CircuitboardPrefabRegistrar<JukeboxCircuitboard> Jukebox = new(
		prefabName: "CircuitboardJukebox",
		displayName: "Circuitboard (Jukebox)",
		description: "Modified audio board for playing local music files through linked Passive Speakers. Unsanctioned by the ODA.\n"
			+ CozyStationpediaRegistrar.ContrabandGuideLink,
		pcbAccentHue: null,
		thumbnailName: "CozyJukeboxBoardThumb",
		logInfo: static msg => CozyLivingPlugin.Log?.LogInfo(msg),
		logError: static msg => CozyLivingPlugin.Log?.LogError(msg)
	);

	/// <summary>Registrar for <c>CircuitboardRadio</c>.</summary>
	public static readonly CircuitboardPrefabRegistrar<RadioCircuitboard> Radio = new(
		prefabName: "CircuitboardRadio",
		displayName: "Circuitboard (Radio)",
		description: "Modified comms board for tuning unlisted orbital radio feeds via a Satellite Dish and Passive Speakers. Unsanctioned by the ODA.\n"
			+ CozyStationpediaRegistrar.ContrabandGuideLink,
		pcbAccentHue: null,
		thumbnailName: "CozyRadioBoardThumb",
		logInfo: static msg => CozyLivingPlugin.Log?.LogInfo(msg),
		logError: static msg => CozyLivingPlugin.Log?.LogError(msg)
	);

	/// <summary>Registrar for <c>CircuitboardTv</c>.</summary>
	public static readonly CircuitboardPrefabRegistrar<TvCircuitboard> Tv = new(
		prefabName: "CircuitboardTv",
		displayName: "Circuitboard (TV)",
		description: "Bootleg decoder for unlisted orbital video feeds via a Satellite Dish and Passive Speakers. Unsanctioned by the ODA.\n"
			+ CozyStationpediaRegistrar.ContrabandGuideLink,
		pcbAccentHue: null,
		thumbnailName: "CozyTvBoardThumb",
		logInfo: static msg => CozyLivingPlugin.Log?.LogInfo(msg),
		logError: static msg => CozyLivingPlugin.Log?.LogError(msg)
	);

	/// <summary>Registers Jukebox, Radio, and TV SaveData types and network messages.</summary>
	public static void ConfigureBooster(Mod boosterMod) => CozyMediaNetworking.Configure(boosterMod);

	/// <summary>Registers Jukebox, Radio, TV, and Contraband Firmware Disk prefabs and localisations.</summary>
	public static void RegisterPrefabs() {
		Jukebox.Register();
		Radio.Register();
		Tv.Register();
		ContrabandFirmwareDisk.Register();
		ContrabandCompatBridge.TryRegister();
	}

	/// <summary>Ensures Jukebox, Radio, TV recipes and the Unregistered Vessel trader are registered after XML loads.</summary>
	public static void EnsureRecipesRegistered() {
		Jukebox.EnsureRecipesRegistered();
		Radio.EnsureRecipesRegistered();
		Tv.EnsureRecipesRegistered();
		ContrabandFirmwareDisk.RegisterLocalizations();
		ContrabandTraderRegistry.EnsureRegistered();
		ContrabandCompatBridge.TryRegister();
	}

	/// <summary>Clears per-world media session state on <c>WorldManager.ClearWorld</c>.</summary>
	public static void ClearWorldState() => CozyMediaLifecycle.ClearWorldState();

	/// <summary>Resets Jukebox, Radio, TV, and Contraband Disk prefab caches on <c>Prefab.Clear</c>.</summary>
	public static void ResetPrefabCaches() {
		Jukebox.Reset();
		Radio.Reset();
		Tv.Reset();
		ContrabandFirmwareDisk.Reset();
	}

	/// <summary>Releases Jukebox, Radio, TV, and Contraband Firmware runtime resources on plugin shutdown.</summary>
	public static void Shutdown() => CozyMediaLifecycle.Shutdown();
}

/// <summary>
/// Manages per-world reset and plugin shutdown for Cozy Living's media playback engines and configs.
/// </summary>
internal static class CozyMediaLifecycle {
	public static void ClearWorldState() {
		JukeboxConfig.ClearSessionOverrides();
		MusicDiskStore.ClearSessionState();
		MusicTransferService.ClearSessionState();
		MusicAudioCache.ClearAll();
		RadioConfig.ClearSessionOverrides();
		RadioStreamManager.ClearAll();
		TvConfig.ClearSessionOverrides();
		TvStaticGenerator.Reset();
		CozyExternalMediaRegistry.ClearAll();
		GeostationarySatellite.ClearSessionState();
		ContrabandFirmwareRegistry.ClearSessionState();
		Stationeers.ScreenKit.CircuitboardScreenHost.ClearSessionState();
	}

	public static void Shutdown() {
		CozyExternalMediaRegistry.ClearAll();
		MusicTransferService.Shutdown();
		TvStaticGenerator.Reset();
		ContrabandFirmwareRegistry.Shutdown();
		ContrabandCompatBridge.Shutdown();
		JukeboxConfig.Reset();
		RadioConfig.Reset();
		TvConfig.Reset();
		CozyKitShutdown.Shutdown();
	}
}

/// <summary>
/// Registers media SaveData subclasses and LaunchPadBooster network messages for Cozy Living.
/// </summary>
internal static class CozyMediaNetworking {
	public static void Configure(Mod boosterMod) {
		boosterMod.AddSaveDataType<JukeboxCircuitboardSaveData>();
		boosterMod.AddSaveDataType<RadioCircuitboardSaveData>();
		boosterMod.AddSaveDataType<TvCircuitboardSaveData>();
		boosterMod.Networking.RegisterMessage<JukeboxStateMessage>();
		boosterMod.Networking.RegisterMessage<MusicCatalogMessage>();
		boosterMod.Networking.RegisterMessage<MusicChunkRequestMessage>();
		boosterMod.Networking.RegisterMessage<MusicChunkDataMessage>();
		boosterMod.Networking.RegisterMessage<RadioStateMessage>();
		boosterMod.Networking.RegisterMessage<RadioPolicyMessage>();
		boosterMod.Networking.RegisterMessage<TvStateMessage>();
		boosterMod.Networking.RegisterMessage<TvPolicyMessage>();
		boosterMod.Networking.RegisterMessage<CozyExternalMediaSyncMessage>();
		boosterMod.Networking.RegisterMessage<ContrabandPrinterFlashMessage>();
	}
}

/// <summary>
/// Releases shared PrefabKit and UiKit static hooks and procedural caches for Cozy Living.
/// </summary>
internal static class CozyKitShutdown {
	/// <summary>Tears down shared kit Harmony patches, hooks, and static caches on plugin unload.</summary>
	public static void Shutdown() {
		StandaloneCircuitboardHelper.Shutdown();
		ScreenKit.Shutdown();
		UiKit.Shutdown();
	}
}
