// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Networks;
using Assets.Scripts.Objects.Electrical;
using HarmonyLib;
using Stationeers.ModKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Thin facade over <see cref="GeostationaryRelay"/> for Cozy Living's <c>Unlisted Orbital Relay</c>.
/// </summary>
internal static class GeostationarySatellite {
	/// <summary>Display callsign shown on Comms Motherboards and Radio/TV Config screens.</summary>
	public const string Callsign = "Unlisted Orbital Relay";

	/// <summary>Maximum angular error (degrees) from the satellite bearing for signal reception.</summary>
	public const float LockConeDegrees = 12f;

	/// <summary>Signal strength threshold (0..1) above which the radio is considered locked.</summary>
	public const float LockedSignalThreshold = 0.25f;

	/// <summary>Minimum contact power floor (W) for the Unlisted Orbital Relay.</summary>
	public const float MinContactWatts = 140f;

	/// <summary>Maximum contact power ceiling (W) for the Unlisted Orbital Relay.</summary>
	public const float MaxContactWatts = 200f;

	private const long RelayReferenceId = -9001L;
	private const uint SeedSalt = 0x9E3779B9u;

	private static readonly GeostationaryRelay Relay = new(
		Callsign,
		RelayReferenceId,
		SeedSalt,
		LockConeDegrees,
		LockedSignalThreshold,
		minWattsToContact: MinContactWatts,
		maxWattsToContact: MaxContactWatts,
		logInfo: msg => CozyLivingPlugin.Log?.LogInfo(msg),
		logWarning: msg => CozyLivingPlugin.Log?.LogWarning(msg)
	);

	/// <summary>World-seeded minimum wattage reaching the relay required for contact (140..200 W).</summary>
	public static float MinimumWattsToContact => Relay.MinimumWattsToContact;

	/// <summary>Geostationary satellite azimuth in degrees (0..359).</summary>
	public static float AzimuthDegrees => Relay.AzimuthDegrees;

	/// <summary>Geostationary satellite elevation above the horizon in degrees (32..72).</summary>
	public static float ElevationDegrees => Relay.ElevationDegrees;

	/// <summary>Stationeers Satellite Dish <c>Vertical</c> angle in degrees from zenith (0 = straight up, 90 = horizon).</summary>
	public static float VerticalDegrees => Relay.VerticalDegrees;

	/// <summary>Unit world-space direction vector pointing toward the geostationary satellite.</summary>
	public static Vector3 WorldDirection => Relay.WorldDirection;

	/// <summary>Permanent non-trading contact registered in <see cref="TraderContact.AllStationContacts"/>.</summary>
	public static TraderContact ActiveContact => Relay.ActiveContact;

	/// <summary>Wires the shared <see cref="GeostationaryRelay"/> lifecycle hooks into <paramref name="lifecycle"/>.</summary>
	public static void RegisterLifecycle(Harmony harmony, ModLifecycle lifecycle) => Relay.RegisterLifecycle(harmony, lifecycle);

	/// <summary>Initialises the deterministic sky bearing for the active world and injects the Comms contact.</summary>
	public static void EnsureInitializedForWorld() => Relay.EnsureInitializedForWorld();

	/// <summary>Pure deterministic bearing derivation from a world seed (elevation 32..72 deg, azimuth 0..359 deg).</summary>
	public static void ComputeBearingFromSeed(int seed, out float azimuthDeg, out float elevationDeg) =>
		GeostationaryRelay.ComputeBearingFromSeed(seed, SeedSalt, out azimuthDeg, out elevationDeg);

	/// <summary>Evaluates the strongest satellite lock signal (0..1) from any powered <see cref="SatelliteDish"/> on <paramref name="network"/>.</summary>
	public static float EvaluateNetworkSignal(CableNetwork network, out SatelliteDish bestDish, out float bestAngleErrorDeg) =>
		Relay.EvaluateNetworkSignal(network, out bestDish, out bestAngleErrorDeg);

	/// <summary>Computes normalised lock signal (0..1) from angular error in degrees.</summary>
	public static float EvaluateConeSignal(float angleErrorDeg) => Relay.EvaluateConeSignal(angleErrorDeg);

	/// <summary>Clears the active contact reference on <c>WorldManager.ClearWorld</c>.</summary>
	public static void ClearSessionState() => Relay.ClearSessionState();

	/// <summary>Restores the synthetic relay's <c>Contacted</c> state during the post-load window.</summary>
	public static void TryRestoreLinkFromDish(SatelliteDish dish) => Relay.TryRestoreLinkFromDish(dish);

	/// <summary>Temporarily detaches synthetic relay contacts before world save or MP join serialisation.</summary>
	public static bool TemporarilyDetachForSerialization() => Relay.TemporarilyDetachForSerialization();

	/// <summary>Restores the synthetic relay contact after world save or MP join serialisation completes.</summary>
	public static void RestoreAfterSerialization(bool wasAttached) => Relay.RestoreAfterSerialization(wasAttached);
}
