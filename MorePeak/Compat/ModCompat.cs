using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace MorePeak.Compat;

/// <summary>
/// Compatibility with other PEAK mods.
///
/// - Peak-A-Map and PeakLevelSelect also pick the island. Using them together with
///   MorePeak makes one silently override the other, so we only warn (log + boarding
///   pass row) and let the player uninstall one of them.
/// - PeakGeneralImprovements can skip the airport and load the island directly; its
///   loader counts as an island load so the MorePeak selection still applies.
/// </summary>
internal static class ModCompat {
	private static readonly (string guid, string name)[] IslandPickers = {
		("com.github.snowybunny.PeakAMap", "Peak-A-Map"),
		("PeakLevelSelect", "PeakLevelSelect"),
	};

	private const string LobbySkipType = "PeakGeneralImprovements.Patches.Shared.AirportLobbySkip";
	private const string LobbySkipMethod = "GetCurrentLoadingSceneName";

	private static bool initialised;
	private static string conflictingMod;

	/// <summary>Name of another installed mod that also picks the island, or null.</summary>
	internal static string ConflictingIslandPicker {
		get {
			if (conflictingMod == null) {
				var found = IslandPickers
					.Where(p => Chainloader.PluginInfos.ContainsKey(p.guid))
					.Select(p => p.name)
					.ToList();
				conflictingMod = found.Count > 0 ? string.Join(", ", found) : "";
			}
			return conflictingMod.Length > 0 ? conflictingMod : null;
		}
	}

	/// <summary>Runs once, after every plugin is loaded (first GUIManager.Start).</summary>
	internal static void Init(Harmony harmony) {
		if (initialised) return;
		initialised = true;

		if (ConflictingIslandPicker != null) {
			MorePeakPlugin.ModLogger.LogWarning(
				$"[MorePeak] {ConflictingIslandPicker} is installed and also picks the island. " +
				"The two mods override each other: keep only one of them.");
		}

		try {
			// Look the type up quietly: AccessTools logs a warning when it is missing,
			// which is the normal case (most players don't have the mod).
			var type = AppDomain.CurrentDomain.GetAssemblies()
				.Select(a => { try { return a.GetType(LobbySkipType, false); } catch { return null; } })
				.FirstOrDefault(t => t != null);
			var lobbySkip = type != null ? AccessTools.Method(type, LobbySkipMethod) : null;
			if (lobbySkip != null) {
				harmony.Patch(lobbySkip,
					prefix: new HarmonyMethod(typeof(MorePeakPlugin), nameof(MorePeakPlugin.EnterIslandLoad)),
					finalizer: new HarmonyMethod(typeof(MorePeakPlugin), nameof(MorePeakPlugin.ExitIslandLoad)));
				MorePeakPlugin.ModLogger.LogInfo("[MorePeak] PeakGeneralImprovements airport skip detected: the island selection applies to it too.");
			}
		} catch (Exception ex) {
			MorePeakPlugin.ModLogger.LogWarning($"[MorePeak] Could not hook PeakGeneralImprovements' airport skip: {ex.Message}");
		}
	}
}
