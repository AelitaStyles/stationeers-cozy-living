// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts.Networking;
using LaunchPadBooster.Networking;
using Stationeers.ModKit;

namespace CozyLiving;

/// <summary>
/// Serialises world-level media policies and the Jukebox track catalogue during
/// LaunchPadBooster's join prefix so late-joining clients have server policies before
/// world objects hydrate in <see cref="CozyJoinSuffixSerializer"/>.
/// </summary>
internal sealed class CozyJoinPrefixSerializer : IJoinPrefixSerializer {
	/// <summary>Writes the Jukebox catalogue and Radio/TV stream policies to the join prefix.</summary>
	public void SerializeJoinPrefix(RocketBinaryWriter writer) {
		MusicDiskStore.ScanLocalFolder();
		MusicCatalogMessage catalog = new(
			JukeboxConfig.LocalMode,
			JukeboxConfig.LocalMaxUploadBytes,
			MusicDiskStore.SnapshotServerCatalog()
		);
		catalog.Serialize(writer);

		RadioPolicyMessage radioPolicy = new(
			RadioConfig.LocalMode,
			RadioConfig.EffectiveAllowedDomains,
			RadioConfig.EffectiveBlockedDomains
		);
		radioPolicy.Serialize(writer);

		TvPolicyMessage tvPolicy = new(
			TvConfig.LocalMode,
			TvConfig.EffectiveAllowedDomains,
			TvConfig.EffectiveBlockedDomains
		);
		tvPolicy.Serialize(writer);
	}

	/// <summary>Reads the Jukebox catalogue and Radio/TV stream policies from the join prefix.</summary>
	public void DeserializeJoinPrefix(RocketBinaryReader reader) {
		MusicCatalogMessage catalog = new();
		catalog.Deserialize(reader);
		catalog.Process(clientId: 0);

		RadioPolicyMessage radioPolicy = new();
		radioPolicy.Deserialize(reader);
		radioPolicy.Process(clientId: 0);

		TvPolicyMessage tvPolicy = new();
		tvPolicy.Deserialize(reader);
		tvPolicy.Process(clientId: 0);
	}
}
