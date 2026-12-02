using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine.Localization;
using Zorro.Settings;

namespace MorePeak.Settings;

internal enum MorePeakHudMode { Off, Island, IslandAndConfig }

/// <summary>
/// "MorePeak HUD" dropdown in Esc › Settings › General, using the game's own
/// settings system (Zorro.Settings). The value lives in the BepInEx config
/// (ShowCurrentLevel / ShowSelectedLevelConfig), not in the game's save, so the
/// .cfg file stays the single source of truth.
/// </summary>
internal sealed class MorePeakHudSetting : CustomLocalizedEnumSetting<MorePeakHudMode>, IExposedSetting {
	private const string NAME_KEY = "MOREPEAK_SETTING_HUD";

	private static bool Fr => LocalizedText.CURRENT_LANGUAGE == LocalizedText.Language.French;

	public string GetDisplayName() {
		EnsureLabel();
		return NAME_KEY;
	}

	public string GetCategory() => SettingsCategory.General.ToString();

	protected override MorePeakHudMode GetDefaultValue() => MorePeakHudMode.Off;

	public override List<LocalizedString> GetLocalizedChoices() => null;

	public override List<string> GetCustomLocalizedChoices() => Fr
		? new List<string> { "MASQUÉ", "ÎLE + BIOMES", "ÎLE + BIOMES + CONFIG (SPEEDRUN)" }
		: new List<string> { "HIDDEN", "ISLAND + BIOMES", "ISLAND + BIOMES + CONFIG (SPEEDRUN)" };

	public override void Load(ISettingsSaveLoad loader) {
		bool level = MorePeakPlugin.showCurrentLevelGUIConfig?.Value ?? false;
		bool config = MorePeakPlugin.showSelectedLevelConfigGUIConfig?.Value ?? false;
		Value = config ? MorePeakHudMode.IslandAndConfig : level ? MorePeakHudMode.Island : MorePeakHudMode.Off;
	}

	public override void Save(ISettingsSaveLoad saver) {
		// Persisted through ApplyValue -> BepInEx config.
	}

	public override void ApplyValue() {
		if (MorePeakPlugin.showCurrentLevelGUIConfig == null) return;
		MorePeakPlugin.showCurrentLevelGUIConfig.Value = Value != MorePeakHudMode.Off;
		MorePeakPlugin.showSelectedLevelConfigGUIConfig.Value = Value == MorePeakHudMode.IslandAndConfig;
	}

	/// <summary>
	/// The settings cell shows <c>LocalizedText.GetText(GetDisplayName())</c>, which
	/// returns "" for unknown keys: register our label in the game's table.
	/// </summary>
	private static void EnsureLabel() {
		try {
			var table = LocalizedText.mainTable;
			if (table == null || table.ContainsKey(NAME_KEY)) return;
			int languages = Enum.GetValues(typeof(LocalizedText.Language)).Length;
			var values = new List<string>(languages);
			for (int i = 0; i < languages; i++) values.Add("MOREPEAK HUD");
			values[(int)LocalizedText.Language.French] = "HUD MOREPEAK";
			table[NAME_KEY] = values;
		} catch (Exception ex) {
			MorePeakPlugin.ModLogger.LogWarning($"[MorePeak] Could not register the settings label: {ex.Message}");
		}
	}

	[HarmonyPatch(typeof(SettingsHandler), MethodType.Constructor)]
	static class SettingsHandler_Ctor_Patch {
		static void Postfix(SettingsHandler __instance) {
			try {
				__instance.AddSetting(new MorePeakHudSetting());
				MorePeakPlugin.LogVerbose("MorePeak HUD setting registered in Settings › General.");
			} catch (Exception ex) {
				MorePeakPlugin.ModLogger.LogError($"[MorePeak] Could not add the HUD setting to the game settings: {ex}");
			}
		}
	}
}
