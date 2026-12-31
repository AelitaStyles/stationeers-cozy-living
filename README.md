# Cozy Living

Stationeers mod for BepInEx and [StationeersLaunchPad](https://github.com/StationeersLaunchPad/StationeersLaunchPad) (`net48`, `Krafs.Publicizer`, `LaunchPadBooster`).

## Features
- **Lamp Packs** (`ItemCozyLightBulbPack`, `ItemCozyLightTubePack`): Tier 1 Electronics Printer consumables (10 charges, 6 presets from 2200 K to 6500 K). Scroll or right-click cycles presets (Shift+right-click reverses). Multiplies `CustomColor.Light` by lamp tint; Screwdriver recovers fitted lamps, deconstruction refunds them.
- **Custom Lights**: Slab ceiling light and five pendant fixtures (standard, wood, small, small wood, globe) on `ItemWallLight`.
- **Emergency Battery Lights**: `WallLightBattery` defaults to emergency backup (`LogicType.Mode = 0`: charges on grid power, lights during blackouts; `1`: manual). Toggle via IC10 or Screwdriver.
- **Flashing Light**: Configurable rotation speed (`FlashingLightRotationSpeed`, default `360` deg/s) and painted dome tinting (`TintFlashingLightGlass`).
- **Interiors**:
  - `ItemWoodPanels` (Pine, Oak, Dark Oak): clads wood floors, decorative walls, wood pendants, wood counters, vanilla tabletops, and vanilla seat/bed frames.
  - `ItemKitCozyFlooring` (wood, paintable carpet, paintable tile) and `ItemKitCozyDecorativeWalls` (wood slab and slatted walls).
  - Flat wall 3-way corner joint caps (`Square`, `Round`, `Triangle`, `Triangle Flat`) on `ItemKitWallFlat`.
  - `ItemKitCozyCounters`: 26 modular powered, unpowered, corner, compact 1 m, and wood counters with opening cupboards (4 slots full-width, 2 slots short) and world-aligned wood grain.
  - Windowless `StructureCompositeDoorWindowless` on `ItemKitDoor` and enclosed 2-door elevators with a lit carriage on `ItemKitElevator`.
- **Contraband & Entertainment**:
  - `Unregistered Vessel` small-pad smuggler selling contraband kits, media circuitboards, and the reusable `ItemContrabandFirmwareDisk` (flashes Electronics Printers to unlock contraband recipes).
  - `CircuitboardJukebox`: local `.ogg`/`.mp3` playback from `CustomMusic` via linked Passive Speakers, chunked MP sync, upload policies, and room acoustics.
  - `CircuitboardRadio`: 42 live HTTPS presets plus custom URLs via a Satellite Dish locked to `Unlisted Orbital Relay`, sample-locked multi-speaker DSP audio, signal-scaled static, and URL policies.
  - `CircuitboardTv`: 8 live HTTPS feeds plus `CustomTv/*.m3u` packs (up to 64 channels) and custom URLs via `Unlisted Orbital Relay`, decoded via an embedded minimal LGPL-2.1+ FFmpeg bridge, with multi-speaker audio, 45 m proximity standby, and CRT snow on weak signal.
  - `ItemKitDancefloor` (illuminated 2 m x 2 m 4-square tiles + edge power connector) and `ItemKitDiscoBall` (spinning mirrored disco ball, accepts bulb packs).
- **Stationpedia**: Two in-universe guides (`SKÏS Interiors & Lighting` and `Frontier Speakeasies & Contraband`).
- **Soft Mod Compat**: `AuthorisedPersonnel`, `Bureaucracy`, `DelightfulDiegetics`, `SprayerMkII`, `SEGIPlus`, `FloodLightMod`, `LightPosts`, `SpotlightsMod`, and `ModularConsolesReloaded`.

## Build & Deploy

Requires sibling checkouts of `stationeers-buildkit`, `stationeers-modkit`, `stationeers-prefabkit`, `stationeers-uikit`, `stationeers-screenkit`, `stationeers-mediakit`, and `stationeers-tradekit`.

```bash
./build.sh                  # Build Release, run tests, atomically deploy DLL
./build.sh --assets         # Convert Assets/Source/ -> Assets/Build/, then build/test/deploy
./build.sh --assets-only    # Convert Assets/Source/ -> Assets/Build/ only
./build.sh --dump <Pattern> # Dump vanilla prefab to Assets/Raw/
```

Native FFmpeg Win64 DLLs and `cozy_tv_bridge.dll` under `Assets/Native/win-x64/` rebuild via `Native/build_ffmpeg_win64.sh`. Assets under `Assets/Build/` embed as `CozyLiving.Assets.<RelativePath>` via `EmbeddedAssetPack`.

## Credits & Asset Licences

- **Cupboard audio**: *Ultimate SFX Bundle - HD Remaster* by Sidearm Studios (raw files excluded; falls back to vanilla corner locker SFX when absent).

## Licence

[MIT License](LICENSE). Embedded FFmpeg libraries are LGPL-2.1+ (`Assets/Native/win-x64/LICENSE.FFmpeg.LGPLv2.1.txt`).
