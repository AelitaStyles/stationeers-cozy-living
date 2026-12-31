// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using Assets.Scripts;
using Assets.Scripts.Networking;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Assets.Scripts.Objects.Structures;
using LaunchPadBooster;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;

namespace CozyLiving;

/// <summary>
/// Registers Cozy Living's core SaveData types, join serialisers, and light/wood sync messages.
/// </summary>
internal static class CozyNetworkingRegistration {
	public static void Configure(Mod boosterMod) {
		boosterMod.AddSaveDataType<LightBulbPackSaveData>();
		boosterMod.AddSaveDataType<WoodPanelSaveData>();
		boosterMod.Networking.JoinPrefixSerializer = new CozyJoinPrefixSerializer();
		boosterMod.Networking.JoinSuffixSerializer = new CozyJoinSuffixSerializer();
		boosterMod.Networking.RegisterMessage<LightBulbSyncMessage>();
		boosterMod.Networking.RegisterMessage<BulbPackSelectMessage>();
		boosterMod.Networking.RegisterMessage<BatteryLightModeMessage>();
		boosterMod.Networking.RegisterMessage<WoodPanelSelectMessage>();
		boosterMod.Networking.RegisterMessage<WoodFinishSyncMessage>();
		boosterMod.Networking.RegisterMessage<TableWoodSyncMessage>();
	}
}

/// <summary>
/// Consolidated <see cref="IJoinSuffixSerializer"/> syncing all per-<see cref="Thing"/> Cozy Living
/// state (light bulb temperatures, battery light modes, wood finishes, contraband printer unlocks,
/// and Jukebox/Radio/TV circuitboard payloads) after vanilla world join deserialisation so live
/// objects can be hydrated directly without pending-join dictionaries.
/// </summary>
internal sealed class CozyJoinSuffixSerializer : IJoinSuffixSerializer {
	private const byte LegacyWireVersion = 1;
	private const byte WireVersion = 2;
	private const int MaxJoinEntries = 65536;
	private const int MaxBoardPayloadLength = 128 * 1024;

	/// <inheritdoc />
	public void SerializeJoinSuffix(RocketBinaryWriter writer) {
		writer.WriteByte(WireVersion);
		LightBulbStateRegistry.SerializeTemperatureJoinSnapshot(writer);
		BinaryIoHelper.WriteIdBytePairs(writer, LightBulbStateRegistry.SnapshotBatteryModes(), static v => (byte)v);
		WoodFinishStateRegistry.SerializeJoinSnapshot(writer);
		ContrabandFirmwareRegistry.SerializeJoinSnapshot(writer);
		WriteMediaCircuitboards(writer);
		TableWoodStateRegistry.SerializeJoinSnapshot(writer);
	}

	/// <inheritdoc />
	public void DeserializeJoinSuffix(RocketBinaryReader reader) {
		byte version = reader.ReadByte();
		if (version != LegacyWireVersion && version != WireVersion) {
			CozyLivingPlugin.Log?.LogWarning($"Unsupported Cozy Living join-suffix wire version {version} (expected {WireVersion}).");
			return;
		}

		if (!LightBulbStateRegistry.DeserializeTemperatureJoinSnapshot(reader, ApplyJoinedTemperature)
			|| !BinaryIoHelper.ReadIdBytePairs(reader, MaxJoinEntries, static (refId, raw) =>
				ApplyJoinedBatteryMode(refId, BatteryBackupLogic.Sanitize(raw)))
			|| !WoodFinishStateRegistry.DeserializeJoinSnapshot(reader)
			|| !ContrabandFirmwareRegistry.DeserializeJoinSnapshot(reader)
			|| !ReadMediaCircuitboards(reader)
			|| (version >= WireVersion && !TableWoodStateRegistry.DeserializeJoinSnapshot(reader))) {
			CozyLivingPlugin.Log?.LogWarning("Aborted Cozy Living join-suffix deserialisation after invalid block entry count.");
		}
	}

	private static void ApplyJoinedTemperature(long referenceId, BulbTemperature temperature) {
		if (ThingLifetime.TryFindAlive(referenceId, out Thing thing)) {
			LightBulbStateRegistry.SetTemperature(thing, temperature, broadcast: false);
		} else {
			LightBulbStateRegistry.SetStoredTemperature(referenceId, temperature);
		}
	}

	private static void ApplyJoinedBatteryMode(long referenceId, BatteryLightMode mode) {
		if (ThingLifetime.TryFindAlive(referenceId, out WallLightBattery batteryLight)) {
			LightBulbStateRegistry.SetBatteryMode(batteryLight, mode, broadcast: false);
		} else {
			LightBulbStateRegistry.SetStoredBatteryMode(referenceId, mode);
		}
	}

	private static void WriteMediaCircuitboards(RocketBinaryWriter writer) {
		List<(long id, MediaCircuitboardBase board)> boards = CollectActiveMediaBoards();
		writer.WriteInt32(boards.Count);
		for (int i = 0; i < boards.Count; i++) {
			writer.WriteInt64(boards[i].id);
			writer.WriteString(boards[i].board.SerializePayload() ?? string.Empty);
		}
	}

	private static List<(long id, MediaCircuitboardBase board)> CollectActiveMediaBoards() {
		List<(long id, MediaCircuitboardBase board)> boards = new();
		foreach (Thing thing in OcclusionManager.AllThings.Active()) {
			if (!thing.IsAlive() || thing.ReferenceId <= 0L || thing.IsCursor) {
				continue;
			}
			if (thing is Circuitboard && thing.TryGetComponent(out MediaCircuitboardBase board)) {
				boards.Add((thing.ReferenceId, board));
			}
		}
		return boards;
	}

	private static bool ReadMediaCircuitboards(RocketBinaryReader reader) {
		int count = reader.ReadInt32();
		if (count < 0 || count > MaxJoinEntries) {
			return false;
		}
		for (int i = 0; i < count; i++) {
			long id = reader.ReadInt64();
			string payload = reader.ReadString() ?? string.Empty;
			if (payload.Length > MaxBoardPayloadLength) {
				continue;
			}
			if (ThingLifetime.TryFindAlive(id, out Circuitboard cb) && cb.TryGetComponent(out MediaCircuitboardBase board)) {
				board.DeserializePayload(payload);
			}
		}
		return true;
	}
}
