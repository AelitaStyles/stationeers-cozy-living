# Cozy Living Agent Notes

## Overview
Lighting, wood/carpet/tile interiors, modular counters, enclosed 2-door elevators, windowless composite doors, contraband media circuitboards (Jukebox, Radio, TV), dancefloor, and disco ball for Stationeers.

## Architecture
- `src/Core/`: Pure C# catalogues and state machines (`BulbTemperature`, `LightFixtureKind`, `BatteryBackupLogic`, `WoodFinish`) linked into `tests/CozyLiving.Tests.csproj`, plus `CozyLivingConfig`.
- `src/Items/`: `LightBulbPack` (`Consumable`, `348x128` procedural labels, `LightBulbPackSaveData`) and `WoodPanelItem` (`Stackable` finish selector, `WoodPanelSaveData`).
- `src/Lights/` & `src/Patches/Light*.cs`, `BatteryLightPatches.cs`, `FlashingLightPatches.cs`: `LightBulbStateRegistry`, `LightBulbVisualApplier`, fitting/removal hooks, `WallLightBattery` emergency backup (`LogicType.Mode`), vanilla `FlashingLight` speed + glass tinting, and `DiscoBallMaterials` / `DiscoBallAnimator`.
- `src/Wood/`, `src/Materials/`, `src/Patches/WoodFinish*.cs`: `WoodFinishStateRegistry`, `TableWoodStateRegistry`, `TableWoodVisuals`, `TableWoodMeshLoader`, `TableWoodSprayExecutor`, `CozySurfaceMaterials` (wood, carpet, tile), `CozySurfaceMaterialApplier`, refinishing hooks (including vanilla `Table` wood tabletops and vanilla `Seat`/`Bed` wood frames via `Assets/Build/Furniture/*.glb.gz`), and `ThingStatePersistence` save/load.
- `src/Counters/`: `CozyCounter` (`Bench` subclass, 26 modular variants including short 1 m and inner/outer corners, hinged cupboard doors, 4/2 internal storage slots, powerless variants, world-aligned wood UVs via `PrefabSurfaceHelper.ApplyWorldAlignedUvs`) and `CozyCounterAudio` (IMA-ADPCM SFX under `Assets/Build/Audio/`, vanilla corner-locker fallback).
- `src/Dancefloor/`: `DancefloorMaterials`, `DancefloorPowerGrid` (2 m horizontal BFS power propagation), and `DancefloorStructures` (`DancefloorTile`, `DancefloorConnector`, `DancefloorSquareAnimator`).
- `src/Elevator/` & `src/Patches/ElevatorShaftPatches.cs`: `CozyElevatorDoorController`, `CozyElevatorCarriageLight`, and carriage auto-spawn hook.
- `src/Media/`: Shared media circuitboard layer (`MediaCircuitboardBase`, `MediaStreamPolicy` + `RadioConfig`/`TvConfig`, `SatelliteMediaLogicMailbox`, `SatelliteDishTracker`, `StreamSpeakerRig`, `FfmpegNativeLoader`, `GeostationarySatellitePatches`, `StreamConfigScreen`, `MediaConfigHelper`) plus contraband smuggler/jailbreak (`ContrabandFirmwareDisk`, `ContrabandFirmwareRegistry`, `ContrabandPrinterPatches`, `ContrabandTraderRegistry`, `ContrabandCompatBridge`, `ContrabandFirmwareApi`).
- `src/Jukebox/`: `JukeboxCircuitboard` (+ `JukeboxCircuitboardSaveData`), `JukeboxState`, `JukeboxPlaybackEngine`, `JukeboxSpeakerRig`, `JukeboxLogicMailbox`, `JukeboxConfig`, `MusicDiskStore`, `MusicAudioCache`, `MusicTransferService`, `MusicChunkAssembler`, `MusicFormatValidator`, Live/Config screens, and MP messages.
- `src/Radio/`: `RadioCircuitboard` (+ `RadioCircuitboardSaveData`), `RadioState`, `RadioPlaybackEngine`, `RadioStreamManager`, `RadioConfigHelper`, `RadioPresetCatalogue`, `GeostationarySatellite` (`Unlisted Orbital Relay`), Live screen, and MP messages.
- `src/Tv/`: `TvCircuitboard` (+ `TvCircuitboardSaveData`), `TvState`, `TvPlaybackEngine`, `TvVideoPlayerRig`, `TvStaticGenerator`, `TvConfigHelper`, `TvPresetCatalogue` (plus `CustomTv/*.m3u` loader), Live screen + overlay, and MP messages.
- `src/Prefabs/`: `CozyPrefabRegistry` (+ `CozyAssetCatalog`), `CozyMediaRegistry` (+ `CozyMediaNetworking`, `CozyMediaLifecycle`), `CozyStationpediaRegistrar` (`SKÏS Interiors & Lighting` and `Frontier Speakeasies & Contraband`), and prefab/recipe registrars (`BulbPack*`, `WoodPanelRegistrar`, `FlooringAndWall*`, `WallCornerJoint*`, `CustomLight*`, `DiscoBallRegistrar`, `Dancefloor*`, `Counter*`, `EnclosedElevator*`, `WindowlessDoor*`, `CozyAutolatheRecipeRegistrar`).
- `src/Networking/`: `LightMessages`, `WoodMessages`, and `CozyJoinPrefixSerializer`.
- `src/Compat/`: Zero-dependency soft compat for `LightPosts` and `SpotlightsMod` (`LightModCompat`), plus `SprayerMkII` v3/v4 unified wooden tabletop and furniture frame rendering (`SprayerMkIITableCompat`).

## Build & Deploy
- `net48`, `LangVersion latest`, `Krafs.Publicizer` (`CS0436` suppressed). Imports `stationeers-modkit`, `stationeers-prefabkit`, and `stationeers-uikit`.
- `VersionInfo.g.cs` is generated from git tags by `stationeers-buildkit/VersionGenerator`; never edit or commit.
- Build: `dotnet build CozyLiving.csproj -c Release` (0 warnings, 0 errors).
- `build.sh`: compiles `Release`, runs `tests/**/*.csproj` (`--test-only` / `--no-test`), deploys DLL atomically (`.tmp` + `mv -f`), copies `LICENSE.FFmpeg.LGPLv2.1.txt` alongside the DLL when present, and strips stale loose `Assets/`.
- `./build.sh --assets` converts `Assets/Source/` to `Assets/Build/` (`.glb.gz`/`.dds.gz`/`.png`/`.wav`), auto-embedded as `CozyLiving.Assets.<RelativePath>`.
- `Native/build_ffmpeg_win64.sh` cross-compiles minimal LGPL-2.1+ FFmpeg 7.1.1 + `cozy_tv_bridge.c` into `Assets/Native/win-x64/`.

## Invariants
- Register every `*SaveData` subclass via `BoosterMod.AddSaveDataType<T>()` in `Awake()`.
- `LaunchPadBooster`: `Networking.Required = true`, `VersionValidators.SameMinor(BoosterMod)`.
- Guard visuals, materials, thumbnails, audio, and UI with `!GameManager.IsBatchMode`.
- Keep simulation/IC10 callbacks off-thread safe (no Unity APIs or `GetComponent`; use `volatile`/`Interlocked` and apply in `Update()`).
- Register session (`OnClearWorld`), prefab (`OnPrefabsLoaded`, `OnAfterLoadDataFiles`, `OnClearPrefabs`), and shutdown (`OnShutdown`) hooks on `CozyLivingPlugin.Lifecycle`.
- Fully qualify `UnityEngine.UI.Mask`.
- Style: tabs, file-scoped namespace `CozyLiving`, MIT header, concise XML `<summary>` docs on public APIs and non-obvious types only, British English.
