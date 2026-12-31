// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using LaunchPadBooster;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;
using StationeersMods.Interface;
using ThisAssembly;

namespace CozyLiving;

/// <summary>
/// BepInEx and StationeersLaunchPad entry point for Cozy Living.
/// </summary>
[StationeersMod(PluginGuid, PluginName, PluginVersion)]
[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class CozyLivingPlugin : BaseUnityPlugin {
	/// <summary>Unique plugin identifier.</summary>
	public const string PluginGuid = ModInfo.AssemblyGuid;
	/// <summary>Human-readable plugin name.</summary>
	public const string PluginName = ModInfo.AssemblyName;
	/// <summary>Numeric plugin version derived from git tags.</summary>
	public const string PluginVersion = ModInfo.Version;
	/// <summary>Full <c>git describe</c> version string.</summary>
	public const string PluginVersionGit = ModInfo.VersionGit;
	/// <summary>Local-time ISO-8601 build timestamp.</summary>
	public static readonly string PluginBuildTime = ThingLifetime.FormatLocalBuildTime(ModInfo.BuiltTime);

	/// <summary>Shared BepInEx log source.</summary>
	internal static ManualLogSource Log { get; private set; }
	/// <summary>LaunchPadBooster handle for save-data registration and networking.</summary>
	internal static Mod BoosterMod { get; private set; }
	/// <summary>Harmony instance owning Cozy Living patches.</summary>
	internal static Harmony HarmonyInstance { get; private set; }
	/// <summary>Lifecycle hook manager for prefab, world and shutdown events.</summary>
	internal static ModLifecycle Lifecycle { get; } = new();

	private void Awake() {
		Log = Logger;

		try {
			Log.LogInfo(
				$"Awake (Guid: {PluginGuid}, Version: {PluginVersionGit}, BuildTime: {PluginBuildTime})"
			);

			CozyLivingConfig.Bind(Config);

			BoosterMod = new Mod(PluginGuid, PluginVersion);
			BoosterMod.Networking.Required = true;
			BoosterMod.Networking.VersionValidator = VersionValidators.SameMinor(BoosterMod);
			CozyPrefabRegistry.ConfigureBooster(BoosterMod);

			Lifecycle.Clear();
			Lifecycle.OnPrefabsLoaded(CozyPrefabRegistry.RegisterAllPrefabs);
			Lifecycle.OnPrefabsLoaded(CozyStationpediaRegistrar.Register);
			Lifecycle.OnAfterLoadDataFiles(CozyPrefabRegistry.EnsureAllRecipesRegistered);
			Lifecycle.OnClearWorld(CozyPrefabRegistry.ClearWorldState);
			Lifecycle.OnClearWorld(TableWoodStateRegistry.ClearSessionState);
			Lifecycle.OnClearWorld(AudioMixerHelper.Reset);
			Lifecycle.OnClearPrefabs(CozyPrefabRegistry.ResetPrefabCaches);
			Lifecycle.OnClearPrefabs(TableWoodMeshLoader.Reset);
			Lifecycle.OnShutdown(CozyPrefabRegistry.ShutdownAll);
			Lifecycle.OnShutdown(TableWoodStateRegistry.ClearSessionState);
			Lifecycle.OnShutdown(TableWoodMeshLoader.Reset);
			Lifecycle.OnShutdown(SprayerMkIITableCompat.Dispose);
			Lifecycle.OnShutdown(CozyCounterAudio.Shutdown);
			Lifecycle.OnShutdown(AudioMixerHelper.Reset);
			Lifecycle.OnShutdown(CozyStationpediaRegistrar.Shutdown);

			HarmonyInstance = new Harmony(PluginGuid);
			HarmonyInstance.PatchAll();
			CozyMediaLifecycleSetup.Install(HarmonyInstance, Lifecycle);
			LightModCompat.TryPatchLoadedMods(HarmonyInstance);
			SprayerMkIITableCompat.EnsureBound();
			Lifecycle.Patch(HarmonyInstance, ex => Log?.LogError($"Error during lifecycle callback: {ex}"));
		} catch (Exception ex) {
			Log.LogError($"Error during Awake: {ex}");
		}
	}

	private void Update() {
		if (!enabled) {
			return;
		}
		LightBulbStateRegistry.FlushPendingBroadcasts();
		DancefloorPowerGrid.FlushIfDirty();
		CozyExternalMediaRegistry.TickAll();
	}

	private void OnDestroy() {
		Logger?.LogInfo($"OnDestroy (Version: {PluginVersionGit})");
		Lifecycle.RunShutdown(ex => Logger?.LogError($"Error during OnDestroy: {ex}"));
		Lifecycle.Clear();
		HarmonyInstance?.UnpatchSelf();
		HarmonyInstance = null;
	}
}

internal static class CozyMediaLifecycleSetup {
	internal static void Install(Harmony harmony, ModLifecycle lifecycle) {
		lifecycle.RegisterConsoleCommand("cozy-jukebox", JukeboxAccessCommandFactory.Create());
		lifecycle.RegisterConsoleCommand("cozy-radio", MediaStreamPolicyRegistry.CreateRadioAccessCommand());
		lifecycle.RegisterConsoleCommand("cozy-tv", MediaStreamPolicyRegistry.CreateTvAccessCommand());
		ContrabandFirmwareRegistry.RegisterPatches(harmony, lifecycle);
		GeostationarySatellite.RegisterLifecycle(harmony, lifecycle);
	}
}
