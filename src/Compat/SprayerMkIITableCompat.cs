// Copyright (c) 2026 Aelita Styles
// SPDX-License-Identifier: MIT

using System;
using System.Reflection;
using Assets.Scripts;
using Assets.Scripts.Objects;
using Assets.Scripts.Objects.Structures;
using HarmonyLib;
using Stationeers.ModKit;
using UnityEngine;

namespace CozyLiving;

/// <summary>
/// Zero-dependency soft compatibility bridge to <c>SprayerMkII.SprayerMkIIApi</c>.
/// When Sprayer MkII is loaded, Cozy Living supplies its tabletop wood (<c>ApiVersion &gt;= 3</c>)
/// and furniture frame wood (<c>ApiVersion &gt;= 4</c>) <see cref="Material"/> overrides through
/// Sprayer MkII's furniture renderer so wood finishes and two-tone paint share one unified mesh.
/// </summary>
internal static class SprayerMkIITableCompat {
	private const string RegistrationId = "cozy-living:furniture-wood";
	private const int MinPrimaryApiVersion = 3;
	private const int MinSecondaryApiVersion = 4;

	private static readonly SoftTypeProbe ApiProbe = new("SprayerMkII.SprayerMkIIApi");

	private static bool _bound;
	private static bool _supportsSecondary;
	private static MethodInfo _unregisterPrimaryOverride;
	private static MethodInfo _unregisterSecondaryOverride;
	private static MethodInfo _unregisterPrimaryListener;
	private static MethodInfo _unregisterSecondaryListener;
	private static MethodInfo _notifyVisualsChanged;

	/// <summary>
	/// Attempts to bind to <c>SprayerMkIIApi</c> if loaded. Returns <c>true</c> when bound for
	/// <paramref name="requireSecondary"/> capability (or primary-only when <c>false</c>).
	/// Never permanently caches <c>false</c> so BepInEx load order cannot break detection.
	/// </summary>
	internal static bool EnsureBound(bool requireSecondary = false) {
		if (_bound) {
			return !requireSecondary || _supportsSecondary;
		}
		if (!ApiProbe.TryGetType(out Type apiType)) {
			return false;
		}

		int apiVersion = ReadApiVersion(apiType);
		if (apiVersion < MinPrimaryApiVersion) {
			return false;
		}

		MethodInfo regPrimary = AccessTools.Method(apiType, "RegisterFurniturePrimaryOverride", new[] { typeof(string), typeof(Func<Thing, Material>) });
		MethodInfo notifyChanged = AccessTools.Method(apiType, "NotifyFurnitureVisualsChanged", new[] { typeof(Thing) });
		if (regPrimary == null || notifyChanged == null) {
			return false;
		}

		_unregisterPrimaryOverride = AccessTools.Method(apiType, "UnregisterFurniturePrimaryOverride", new[] { typeof(string) });
		_unregisterPrimaryListener = AccessTools.Method(apiType, "UnregisterFurniturePaintListener", new[] { typeof(string) });
		_notifyVisualsChanged = notifyChanged;

		try {
			regPrimary.Invoke(null, new object[] { RegistrationId, (Func<Thing, Material>)ResolveTableWoodMaterial });
			MethodInfo regPrimaryListener = AccessTools.Method(apiType, "RegisterFurniturePaintListener", new[] { typeof(string), typeof(Action<Thing>) });
			regPrimaryListener?.Invoke(null, new object[] { RegistrationId, (Action<Thing>)OnTablePaintedBySprayer });

			if (apiVersion >= MinSecondaryApiVersion) {
				BindSecondaryHooks(apiType);
			}

			_bound = true;
			CozyLivingPlugin.Log?.LogInfo("Enabled soft compatibility with SprayerMkII for wooden furniture surfaces.");
			return !requireSecondary || _supportsSecondary;
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogWarning($"Failed to register SprayerMkII furniture wood overrides: {ex.Message}");
			ClearHandles();
			return false;
		}
	}

	/// <summary>
	/// Notifies Sprayer MkII to refresh <paramref name="furniture"/>'s unified split mesh and materials.
	/// Returns <c>true</c> when Sprayer MkII handled the refresh, or <c>false</c> to fall back to standalone visuals.
	/// </summary>
	internal static bool TryNotifyVisualsChanged(Thing furniture) {
		bool needsSecondary = furniture is Seat;
		if (furniture == null || !EnsureBound(needsSecondary) || _notifyVisualsChanged == null) {
			return false;
		}

		try {
			_notifyVisualsChanged.Invoke(null, new object[] { furniture });
			return true;
		} catch (Exception ex) {
			CozyLivingPlugin.Log?.LogWarning($"SprayerMkII furniture visual refresh failed: {ex.Message}");
			return false;
		}
	}

	/// <summary>Unregisters callbacks and releases cached reflection handles on plugin shutdown.</summary>
	internal static void Dispose() {
		if (_bound) {
			TryInvokeUnregister(_unregisterPrimaryOverride);
			TryInvokeUnregister(_unregisterSecondaryOverride);
			TryInvokeUnregister(_unregisterPrimaryListener);
			TryInvokeUnregister(_unregisterSecondaryListener);
		}
		ClearHandles();
		ApiProbe.Dispose();
	}

	private static void BindSecondaryHooks(Type apiType) {
		MethodInfo regSecondary = AccessTools.Method(apiType, "RegisterFurnitureSecondaryOverride", new[] { typeof(string), typeof(Func<Thing, Material>) });
		if (regSecondary == null) {
			return;
		}

		_unregisterSecondaryOverride = AccessTools.Method(apiType, "UnregisterFurnitureSecondaryOverride", new[] { typeof(string) });
		_unregisterSecondaryListener = AccessTools.Method(apiType, "UnregisterFurnitureSecondaryPaintListener", new[] { typeof(string) });
		regSecondary.Invoke(null, new object[] { RegistrationId, (Func<Thing, Material>)ResolveFrameWoodMaterial });

		MethodInfo regSecondaryListener = AccessTools.Method(apiType, "RegisterFurnitureSecondaryPaintListener", new[] { typeof(string), typeof(Action<Thing>) });
		regSecondaryListener?.Invoke(null, new object[] { RegistrationId, (Action<Thing>)OnFramePaintedBySprayer });
		_supportsSecondary = true;
	}

	private static Material ResolveTableWoodMaterial(Thing thing) {
		if (GameManager.IsBatchMode || thing is not Table table) {
			return null;
		}
		return TableWoodStateRegistry.TryGetFinish(table, out WoodFinish finish)
			? CozySurfaceMaterials.GetWoodMaterial(WoodSurfaceFamily.Wall, finish)
			: null;
	}

	private static Material ResolveFrameWoodMaterial(Thing thing) {
		if (GameManager.IsBatchMode || thing is not Seat seat || !WoodFinishCatalog.IsVanillaWoodFrameFurniture(seat.PrefabName)) {
			return null;
		}
		return TableWoodStateRegistry.TryGetFinish(seat, out WoodFinish finish)
			? CozySurfaceMaterials.GetWoodMaterial(WoodSurfaceFamily.Wall, finish)
			: null;
	}

	private static void OnTablePaintedBySprayer(Thing thing) {
		if (thing is Table table && TableWoodStateRegistry.HasWood(table)) {
			TableWoodStateRegistry.ClearFinish(table, broadcast: true, notifyVisuals: false);
		}
	}

	private static void OnFramePaintedBySprayer(Thing thing) {
		if (thing is Seat seat && TableWoodStateRegistry.HasWood(seat)) {
			TableWoodStateRegistry.ClearFinish(seat, broadcast: true, notifyVisuals: false);
		}
	}

	private static int ReadApiVersion(Type apiType) {
		FieldInfo versionField = AccessTools.Field(apiType, "ApiVersion");
		return versionField != null && versionField.IsStatic && versionField.GetValue(null) is int version
			? version
			: 0;
	}

	private static void TryInvokeUnregister(MethodInfo method) {
		if (method == null) {
			return;
		}
		try {
			method.Invoke(null, new object[] { RegistrationId });
		} catch {
			// Best-effort cleanup during shutdown.
		}
	}

	private static void ClearHandles() {
		_bound = false;
		_supportsSecondary = false;
		_unregisterPrimaryOverride = null;
		_unregisterSecondaryOverride = null;
		_unregisterPrimaryListener = null;
		_unregisterSecondaryListener = null;
		_notifyVisualsChanged = null;
	}
}
