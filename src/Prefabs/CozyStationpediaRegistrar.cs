// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Text;
using Assets.Scripts;
using Assets.Scripts.Objects;
using LaunchPadBooster.Utils;
using Stationeers.PrefabKit;

namespace CozyLiving;

/// <summary>
/// Registers Cozy Living's in-game Stationpedia guides covering the SKÏS interior range
/// and off-hours frontier speakeasy contraband via <see cref="PrefabStationpedia"/>.
/// </summary>
internal static class CozyStationpediaRegistrar {
	/// <summary>Stationpedia page key for the SKÏS interiors and lighting guide.</summary>
	public const string GuidePageKey = "CozyLivingGuidePage";

	/// <summary>Stationpedia page title for the SKÏS interiors and lighting guide.</summary>
	public const string GuidePageTitle = "SKÏS Interiors & Lighting";

	/// <summary>Stationpedia link token pointing to the SKÏS interiors and lighting guide.</summary>
	public const string GuideLink = "{LINK:" + GuidePageKey + ";" + GuidePageTitle + "}";

	/// <summary>Stationpedia page key for the contraband entertainment and speakeasy guide.</summary>
	public const string ContrabandGuidePageKey = "CozyLivingContrabandGuidePage";

	/// <summary>Stationpedia page title for the contraband entertainment and speakeasy guide.</summary>
	public const string ContrabandGuidePageTitle = "Frontier Speakeasies & Contraband";

	/// <summary>Stationpedia link token pointing to the contraband entertainment guide.</summary>
	public const string ContrabandGuideLink = "{LINK:" + ContrabandGuidePageKey + ";" + ContrabandGuidePageTitle + "}";

	private const string ModdedPcMotherboardPrefabName = "MotherboardPCModded";
	private const string RosGuidePageKey = "BureaucracyGuidePage";
	private const string SecurityScannerPrefabName = "StructureSecurityScanner";
	private const string SecurityTradersGuidePageKey = "AuthorisedPersonnelScannersAndTradersGuide";

	/// <summary>Registers Cozy Living's Stationpedia guide pages (no-op on headless servers).</summary>
	public static void Register() {
		if (GameManager.IsBatchMode) {
			return;
		}

		PrefabStationpedia.RegisterGuide(
			GuidePageKey,
			GuidePageTitle,
			BuildInteriorsGuideText,
			importantPage: true,
			sortPriority: 10
		);

		PrefabStationpedia.RegisterGuide(
			ContrabandGuidePageKey,
			ContrabandGuidePageTitle,
			BuildContrabandGuideText,
			importantPage: true,
			sortPriority: 11
		);
	}

	/// <summary>Clears registered Stationpedia pages on plugin shutdown.</summary>
	public static void Shutdown() => PrefabStationpedia.Reset();

	private static string BuildInteriorsGuideText() {
		StringBuilder sb = new();
		sb.AppendLine("As larger outposts under the Stationeers Program outgrew bare survival habitats, SKÏS expanded its flat-pack furniture catalogue with domestic finishes, cabinetry, and warm lighting.");
		sb.AppendLine();
		AppendLightingSection(sb);
		sb.AppendLine();
		AppendSurfacesAndTablesSection(sb);
		sb.AppendLine();
		AppendCountersDoorsAndLiftsSection(sb);
		sb.AppendLine();
		sb.Append("Enterprising crews have since paired SKÏS interiors with modified radio and lighting gear to run frontier speakeasies, much to the ODA's annoyance. See ")
			.Append(ContrabandGuideLink)
			.AppendLine(".");
		return sb.ToString().TrimEnd();
	}

	private static void AppendLightingSection(StringBuilder sb) {
		sb.AppendLine("<b>Lighting & Emergency Backup</b>");
		sb.AppendLine("- {THING:ItemCozyLightBulbPack} and {THING:ItemCozyLightTubePack} (Electronics Printer, Tier 1, 10 charges): Six colour temperatures (2200 K to 6500 K). Scroll or right-click to pick a warmth (Shift+right-click reverses); left-click a compatible light to fit. Tints multiply with painted glass; a Screwdriver recovers fitted lamps.");
		sb.AppendLine("- {THING:ItemWallLight}: Adds {THING:StructureLightSlab} (tubes) plus {THING:StructureLightPendantSimple}, {THING:StructureLightPendantSimpleWood}, {THING:StructureLightPendantSmall}, {THING:StructureLightPendantSmallWood}, and {THING:StructureLightPendantBall} (bulbs).");
		sb.AppendLine("- {THING:StructureWallLightBattery}: Defaults to Automatic Emergency Backup (Mode 0 charges on grid power and switches on during blackouts; Mode 1 is manual). Toggle with a Screwdriver or IC10.");
		sb.AppendLine("- {THING:StructureFlashingLight}: Slower configurable rotation (360 deg/s default) and painted dome tinting.");
	}

	private static void AppendSurfacesAndTablesSection(StringBuilder sb) {
		sb.AppendLine("<b>Panelling, Flooring & Walls</b>");
		sb.AppendLine("- {THING:ItemWoodPanels} (Autolathe, Tier 1): Scroll or right-click to pick Pine, Oak, or Dark Oak. Clads wood floors, decorative walls, wooden pendants, wooden counters, standard SKÏS tabletops, and vanilla seat/bed frames (spray-painting restores a painted surface).");
		sb.Append("- {THING:ItemKitCozyFlooring} (Autolathe, Tier 1): Wood, Carpet, and Tile floors. Finish wood with {THING:ItemWoodPanels}; finish carpet or tile with ")
			.Append(PrefabStationpedia.ThingLink(PrefabNames.PlasticSheets, "Plastic Sheets"))
			.AppendLine(".");
		sb.AppendLine("- {THING:ItemKitCozyDecorativeWalls} (Autolathe, Tier 1): Wood Slab and Wood Slats walls (roll end pieces 180 deg for the opposite side).");
		sb.AppendLine("- {THING:ItemKitWallFlat}: Adds Square, Round, Triangle, and Triangle Flat corner joint caps.");
	}

	private static void AppendCountersDoorsAndLiftsSection(StringBuilder sb) {
		sb.AppendLine("<b>Counters, Doors & Lifts</b>");
		sb.AppendLine("- {THING:ItemKitCozyCounters} (Autolathe, Tier 1): 26 powered, unpowered, and wood counter variants. Full-width straight counters hold two appliances and four cupboard slots; Short (1 m) counters hold one appliance and two cupboard slots; corners are decorative.");
		sb.AppendLine("- {THING:ItemKitDoor}: Adds the windowless {THING:StructureCompositeDoorWindowless}.");
		sb.AppendLine("- {THING:ItemKitElevator}: Adds {THING:StructureCozyElevatorLevel} and {THING:StructureCozyElevatorLevelCabled} enclosed landings with a lit {THING:CozyElevatorCarriage} for standard shafts.");
	}

	private static string BuildContrabandGuideText() {
		StringBuilder sb = new();
		sb.Append("Once SKÏS began shipping domestic interiors to frontier outposts (see ")
			.Append(GuideLink)
			.AppendLine("), crews started wiring modified radio, television, and lighting gear into off-hours speakeasies, much to the ODA's annoyance.");
		sb.AppendLine();
		AppendSmugglerAndFirmwareSection(sb);
		sb.AppendLine();
		AppendMediaAndRelaySection(sb);
		sb.AppendLine();
		AppendSpeakeasyLightingSection(sb);
		sb.AppendLine();
		AppendLocalMediaAndLogicSection(sb);
		return sb.ToString().TrimEnd();
	}

	private static void AppendSmugglerAndFirmwareSection(StringBuilder sb) {
		sb.AppendLine("<b>Smuggler & Printer Flashing</b>");
		sb.AppendLine("- <b>Unregistered Vessel:</b> Small-pad trader on a Communications Motherboard. Buys chocolates, cakes, and ship food packages; sells {THING:CircuitboardJukebox}, {THING:CircuitboardRadio}, {THING:CircuitboardTv}, {THING:ItemKitDancefloor}, {THING:ItemKitDiscoBall}, and occasionally {THING:ItemContrabandFirmwareDisk}.");
		sb.AppendLine("- <b>Printer Flashing:</b> Use {THING:ItemContrabandFirmwareDisk} on a powered Electronics Printer (4.5 s) to unlock unlisted recipes permanently on that printer. The disk is reusable.");
		if (Prefab.Find<Thing>(ModdedPcMotherboardPrefabName) != null) {
			sb.Append("- <b>Modified Recatek Boards:</b> Flashed Electronics Printers also unlock ")
				.Append(PrefabStationpedia.ThingLink(ModdedPcMotherboardPrefabName, "Modified PC Motherboard"))
				.Append(" for desktop Computers ({LINK:")
				.Append(RosGuidePageKey)
				.AppendLine(";Recatek Workstations}).");
		}
		if (Prefab.Find<Thing>(SecurityScannerPrefabName) != null) {
			sb.Append("- <b>Security Checkpoints:</b> ")
				.Append(PrefabStationpedia.ThingLink(SecurityScannerPrefabName, "Security Scanner"))
				.Append(" checkpoints flag contraband boards, speakeasy kits, and firmware disks ({LINK:")
				.Append(SecurityTradersGuidePageKey)
				.AppendLine(";Security Scanners, Traders & Firmware}).");
		}
	}

	private static void AppendMediaAndRelaySection(StringBuilder sb) {
		sb.AppendLine("<b>Media Circuitboards & Orbital Relay</b>");
		sb.AppendLine("- {THING:CircuitboardJukebox}: Plays local .ogg and .mp3 tracks through linked Passive Speakers.");
		sb.AppendLine("- {THING:CircuitboardRadio}: Tunes 42 built-in stations plus custom stream URLs.");
		sb.AppendLine("- {THING:CircuitboardTv}: Plays 8 built-in feeds, local .m3u channel packs, and custom stream URLs.");
		sb.AppendLine("- <b>Unlisted Orbital Relay:</b> Radio and TV require a powered Satellite Dish on the Console's cable network aimed at your world's geostationary Unlisted Orbital Relay (+/- 12 deg lock cone; storms reduce signal). Check a Communications Motherboard or the Radio/TV Config Dish tab for bearings.");
		sb.AppendLine("- <b>Speakers:</b> Link Passive Speakers on the Console's data network in Config. Live streams pause when no player is within 45 m.");
	}

	private static void AppendSpeakeasyLightingSection(StringBuilder sb) {
		sb.AppendLine("<b>Speakeasy Lighting</b>");
		sb.AppendLine("- {THING:ItemKitDancefloor}: Builds {THING:StructureDancefloor} tiles and {THING:StructureDancefloorConnector} edge tiles. Power one connector to light the connected floor.");
		sb.AppendLine("- {THING:ItemKitDiscoBall}: Ceiling-mounted {THING:StructureDiscoBall}. Accepts {THING:ItemCozyLightBulbPack} colour temperatures.");
	}

	private static void AppendLocalMediaAndLogicSection(StringBuilder sb) {
		sb.AppendLine("<b>Local Folders & IC10</b>");
		sb.AppendLine("- <b>Jukebox (.ogg, .mp3):</b> Documents/My Games/Stationeers/CustomMusic (override via CustomMusicFolder in config).");
		sb.AppendLine("- <b>TV Packs (.m3u):</b> Documents/My Games/Stationeers/CustomTv (up to 64 #EXTINF channels).");
		sb.AppendLine("- <b>Jukebox IC10:</b> Activate (play/pause), Setting (track index), Mode (repeat 0..2, +4 shuffle), Volume (0..100).");
		sb.AppendLine("- <b>Radio & TV IC10:</b> Activate (on/off), Setting (station or channel index), Volume (0..100), SignalStrength (0..100, read-only).");
	}
}

