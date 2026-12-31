// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Stationeers.TradeKit;
using Trading;

namespace CozyLiving;

/// <summary>
/// Registers Cozy Living's Small-pad contraband smuggler trader (<c>Unregistered Vessel</c>),
/// which sells the unauthorised media circuitboards and occasionally stocks the expensive,
/// reusable <see cref="ContrabandFirmwareDisk"/> floppy.
/// </summary>
internal static class ContrabandTraderRegistry {
	/// <summary>Shared <see cref="TraderData.Id"/> for the Unregistered Vessel smuggler.</summary>
	public const string TraderId = TraderRegistrationHelper.SharedSmugglerTraderId;

	private static readonly string[] SlotTypes = { "BasicTrader" };
	private static readonly string[] TraderNames = { "Unregistered Vessel" };
	private static readonly string[] VanillaComfortBuyIds = {
		"BoxOfChocolates",
		"Cake",
		"BirthdayCake",
		"ShipFoodPackage"
	};

	/// <summary>
	/// Registers the <c>Unregistered Vessel</c> Small-pad trader into <see cref="TraderData.AllTraderData"/>
	/// after vanilla <c>tradeables.xml</c> has loaded. Idempotent across repeated calls.
	/// </summary>
	public static void EnsureRegistered() {
		SellData[] sells = {
			TraderRegistrationHelper.CreateSell("CircuitboardJukebox", value: 650f, minStock: 1, maxStockExclusive: 3, chance: 1f),
			TraderRegistrationHelper.CreateSell("CircuitboardRadio", value: 750f, minStock: 1, maxStockExclusive: 3, chance: 1f),
			TraderRegistrationHelper.CreateSell("CircuitboardTv", value: 950f, minStock: 1, maxStockExclusive: 2, chance: 1f),
			TraderRegistrationHelper.CreateSell(DancefloorRegistrar.KitPrefabName, value: 450f, minStock: 2, maxStockExclusive: 7, chance: 1f),
			TraderRegistrationHelper.CreateSell(DiscoBallRegistrar.KitPrefabName, value: 850f, minStock: 1, maxStockExclusive: 3, chance: 1f),
			TraderRegistrationHelper.CreateSell(ContrabandFirmwareDisk.PrefabName, value: 4200f, minStock: 1, maxStockExclusive: 2, chance: 0.30f)
		};

		TraderRegistrationHelper.EnsureRegisteredOrMerge(new TraderRegistrationOptions {
			TraderId = TraderId,
			SlotTypes = SlotTypes,
			Names = TraderNames,
			Sells = sells,
			VanillaBuyIds = VanillaComfortBuyIds,
			LogInfo = static msg => CozyLivingPlugin.Log?.LogInfo(msg),
			LogError = static msg => CozyLivingPlugin.Log?.LogError(msg)
		});
	}
}
