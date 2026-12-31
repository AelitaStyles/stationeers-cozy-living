// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

namespace CozyLiving;

/// <summary>
/// Public mod-interoperability API for registering additional Electronics Printer recipes
/// gated behind Cozy Living's reusable <c>ItemContrabandFirmwareDisk</c>.
/// </summary>
public static class ContrabandFirmwareApi {
	/// <summary>Registers an Electronics Printer recipe prefab to remain hidden until the printer is flashed.</summary>
	public static void RegisterGatedRecipe(string prefabName) =>
		ContrabandFirmwareRegistry.RegisterGatedRecipe(prefabName);

	/// <summary>Unregisters a previously added firmware-gated recipe prefab.</summary>
	public static bool UnregisterGatedRecipe(string prefabName) =>
		ContrabandFirmwareRegistry.UnregisterGatedRecipe(prefabName);

	/// <summary>Returns <c>true</c> if the given Electronics Printer reference ID has contraband firmware installed.</summary>
	public static bool IsPrinterUnlocked(long referenceId) =>
		ContrabandFirmwareRegistry.IsPrinterUnlocked(referenceId);
}
