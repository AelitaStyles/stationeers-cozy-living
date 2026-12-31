// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Reflection;
using LaunchPadBooster;
using Stationeers.PrefabKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Coordinates LaunchPadBooster save/network registration and prefab/session lifecycle
/// across all Cozy Living subsystems.
/// </summary>
internal static class CozyPrefabRegistry {
	/// <summary>Registers all custom SaveData types and LaunchPadBooster network messages.</summary>
	public static void ConfigureBooster(Mod boosterMod) {
		CozyNetworkingRegistration.Configure(boosterMod);
		CozyMediaRegistry.ConfigureBooster(boosterMod);
	}

	/// <summary>Registers all Cozy Living prefabs, localisations, and recipes in dependency order.</summary>
	public static void RegisterAllPrefabs() {
		BulbPackRegistrar.Register();
		CozyAutolatheRecipeRegistrar.RegisterLocalizations();
		WoodPanelRegistrar.Register();
		FlooringAndWallRegistrar.Register();
		CustomLightRegistrar.Register();
		DiscoBallRegistrar.Register();
		EnclosedElevatorRegistrar.Register();
		WindowlessDoorRegistrar.Register();
		DancefloorRegistrar.Register();
		CounterRegistrar.Register();
		CozyMediaRegistry.RegisterPrefabs();
		CozyAutolatheRecipeRegistrar.RegisterRecipes();
	}

	/// <summary>Re-injects recipes and localisations after XML data files finish loading.</summary>
	public static void EnsureAllRecipesRegistered() {
		BulbPackRegistrar.EnsureRecipesRegistered();
		CozyAutolatheRecipeRegistrar.RegisterLocalizations();
		CozyAutolatheRecipeRegistrar.RegisterRecipes();
		FlooringAndWallRegistrar.EnsureLocalizationsRegistered();
		CustomLightRegistrar.EnsureLocalizationsRegistered();
		DiscoBallRegistrar.EnsureRecipesRegistered();
		EnclosedElevatorRegistrar.EnsureLocalizationsRegistered();
		WindowlessDoorRegistrar.EnsureLocalizationsRegistered();
		DancefloorRegistrar.EnsureRecipesRegistered();
		CounterRegistrar.EnsureRecipesRegistered();
		CozyMediaRegistry.EnsureRecipesRegistered();
	}

	/// <summary>Clears per-world state on <c>WorldManager.ClearWorld</c>.</summary>
	public static void ClearWorldState() {
		LightBulbStateRegistry.ClearSessionState();
		WoodFinishStateRegistry.ClearSessionState();
		BatteryLightPatches.ClearSessionState();
		FlashingLightPatches.ClearSessionState();
		DancefloorPowerGrid.ClearSessionState();
		CozyMediaRegistry.ClearWorldState();
	}

	/// <summary>Resets prefab and material caches on <c>Prefab.Clear</c>.</summary>
	public static void ResetPrefabCaches() {
		BulbPackRegistrar.ResetPrefabs();
		WoodPanelRegistrar.ResetPrefabs();
		FlooringAndWallRegistrar.ResetPrefabs();
		CustomLightRegistrar.ResetPrefabs();
		DiscoBallRegistrar.ResetPrefabs();
		EnclosedElevatorRegistrar.ResetPrefabs();
		WindowlessDoorRegistrar.ResetPrefabs();
		DancefloorRegistrar.ResetPrefabs();
		CounterRegistrar.ResetPrefabs();
		CozyMediaRegistry.ResetPrefabCaches();
		PrefabMeshNormalRepair.Reset();
		BulbPackLabelMaterials.Reset();
		CozySurfaceMaterials.Reset();
		DancefloorMaterials.Reset();
		DiscoBallMaterials.Reset();
		EnclosedElevatorModelHelper.Reset();
		LightBulbVisualApplier.ResetMaterials();
		FlashingLightPatches.ResetMaterials();
	}

	public static void ShutdownAll() {
		ClearWorldState();
		ResetPrefabCaches();
		BulbPackRegistrar.Shutdown();
		WindowlessDoorRegistrar.Shutdown();
		CozyMediaRegistry.Shutdown();
		PrefabLocalization.Reset();
		CozyAssetCatalog.Unload();
		LightModCompat.Dispose();
		CozyLivingConfig.Reset();
	}
}

/// <summary>
/// Shared <see cref="EmbeddedAssetPack"/> instance for all Cozy Living models and textures.
/// </summary>
internal static class CozyAssetCatalog {
	public static readonly EmbeddedAssetPack Pack = new(
		Assembly.GetExecutingAssembly(),
		"CozyLiving.Assets."
	);

	public static GameObject LoadModel(params string[] candidates) => Pack.LoadModel(candidates);

	public static Mesh LoadMesh(params string[] candidates) => Pack.LoadMesh(candidates);

	public static Texture2D LoadTexture(params string[] candidates) => Pack.LoadTexture(candidates);

	public static AudioClip LoadAudioClip(params string[] candidates) => Pack.LoadAudioClip(candidates);

	public static void Unload() => Pack.Unload();
}
