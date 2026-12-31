// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using Assets.Scripts;
using Assets.Scripts.Inventory;
using Assets.Scripts.Localization2;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Items;
using Stationeers.ModKit;

namespace CozyLiving;

/// <summary>
/// Handles spray-painting over wooden vanilla tabletops when Sprayer MkII is not installed,
/// clearing the wood tabletop finish and applying the sprayed swatch cleanly.
/// </summary>
internal static class TableWoodSprayExecutor {
	/// <summary>Evaluates a standalone spray attack on a wooden vanilla table.</summary>
	internal static bool TryExecute(
		Thing thing,
		in Attack attack,
		bool doAction,
		out Thing.DelayedActionInstance result
	) {
		result = null;
		if (thing is not Table table
			|| !table.IsStructureCompleted
			|| !WoodFinishCatalog.IsVanillaWoodTable(table.PrefabName)
			|| !TableWoodStateRegistry.HasWood(table)
			|| SprayerMkIITableCompat.EnsureBound()) {
			return false;
		}

		if (attack.SourceItem is not ISprayer sprayer) {
			return false;
		}

		result = Execute(table, attack.SourceItem, sprayer, doAction);
		return true;
	}

	private static Thing.DelayedActionInstance Execute(
		Table table,
		DynamicThing sourceItem,
		ISprayer sprayer,
		bool doAction
	) {
		var action = new Thing.DelayedActionInstance {
			Duration = sprayer.TimeToUse(),
			ActionMessage = ActionStrings.Paint
		};

		if (sourceItem is Tool { OnOff: false } tool) {
			return action.Fail(GameStrings.CannotUseWhenNotOn, tool.ToTooltip());
		}

		SprayCan can = ResolveSprayCan(sourceItem);
		int swatchIndex = AttackInteractionHelper.GetCanSwatchIndex(can);
		if (sprayer.IsEmpty || swatchIndex < 0) {
			return action.Fail(GameStrings.NotEnoughSprayPaint, sprayer.ToTooltip());
		}

		ColorSwatch swatch = GameManager.GetColorSwatch(swatchIndex);
		if (swatch != null) {
			action.ExtendedMessage = swatch.ToTooltip();
		}

		if (doAction && GameManager.RunSimulation && sprayer.OnUseItem(sprayer.GetUseAmount(), table)) {
			if (sprayer.TimeToUse() <= float.Epsilon) {
				AudioEvent.Create(sourceItem, ISprayer.SprayPaintSoundHash);
			}
			TableWoodStateRegistry.ClearFinish(table, broadcast: true);
			OnServer.SetCustomColor(table, swatchIndex);
		}
		return action;
	}

	private static SprayCan ResolveSprayCan(DynamicThing sourceItem) => sourceItem switch {
		SprayGun gun => gun.SprayCan,
		SprayCan can => can,
		_ => null
	};
}
