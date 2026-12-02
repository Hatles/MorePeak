using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Zorro.Core;

namespace MorePeak.Selection;

internal enum IslandMode { Daily, Random, Biomes, Fixed, Pool }

/// <summary>Which biome variants the "By biome" mode accepts.</summary>
internal enum VariantFilter { Normal, Hell, All }

/// <summary>What the boarding-pass island row shows for the current selection.</summary>
internal struct IslandModeView {
	public IslandMode Mode;
	public string Title;
	public string Description;
	public string BiomeLine;
	public string DestinationCode;
}

/// <summary>
/// Island selection model on top of the <c>SelectedLevel</c> config string.
///
/// Accepted values (backward compatible with older configs):
/// <c>Daily</c> (or <c>Daily-1</c> / <c>Daily+2</c>: a past or future daily island),
/// <c>Random</c>, <c>Biomes:ST?V</c> (biome filter, '?' = any; optional suffix
/// <c>+H</c> = Hell variants only, <c>+*</c> = all variants; none = Hell excluded),
/// a level name (<c>Level_12</c>) or a comma-separated pool.
///
/// Biome codes come from <c>MapBaker.BiomeIDs</c>, one letter per segment:
/// [0] S = Shore, [1] T/R = Tropics/Roots, [2] A/M = Alpine/Mesa, [3] V/S = Volcano/Swamp.
/// Variant names come from <c>MapBaker.selectedBiomes[i].variantNames</c>.
/// </summary>
internal static class IslandSelection {
	internal const string BiomesPrefix = "Biomes:";
	internal const string DailyPrefix = "Daily";
	internal const int MaxDayOffset = 7;
	private const StringComparison IC = StringComparison.OrdinalIgnoreCase;

	private static readonly string[] AllowedLetters = { "S", "TR", "AM", "VS" };

	private static bool Fr => LocalizedText.CURRENT_LANGUAGE == LocalizedText.Language.French;
	private static string T(string en, string fr) => Fr ? fr : en;

	// =========================================================================
	// Parsing / serialisation
	// =========================================================================

	internal static IslandMode Parse(string value, out string arg) {
		value = value?.Trim() ?? "";
		arg = "";
		if (value.Length == 0 || value.Equals("Random", IC)) return IslandMode.Random;
		if (value.StartsWith(DailyPrefix, IC)) {
			arg = ParseDayOffset(value).ToString(CultureInfo.InvariantCulture);
			return IslandMode.Daily;
		}
		if (value.StartsWith(BiomesPrefix, IC)) {
			arg = NormalizeSpec(value.Substring(BiomesPrefix.Length));
			return IslandMode.Biomes;
		}
		arg = value;
		return value.Contains(",") ? IslandMode.Pool : IslandMode.Fixed;
	}

	internal static IslandMode CurrentMode(out string arg) =>
		Parse(MorePeakPlugin.selectedLevelConfig?.Value, out arg);

	/// <summary>"Daily" → 0, "Daily-1" → -1, "Daily+3" → 3 (clamped to ±7).</summary>
	internal static int ParseDayOffset(string value) {
		value = value?.Trim() ?? "";
		if (!value.StartsWith(DailyPrefix, IC)) return 0;
		string rest = value.Substring(DailyPrefix.Length).Trim();
		if (rest.Length == 0) return 0;
		return int.TryParse(rest, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int d)
			? Mathf.Clamp(d, -MaxDayOffset, MaxDayOffset)
			: 0;
	}

	/// <summary>Day offset from the <c>arg</c> that <see cref="Parse"/> returns for Daily ("-1", "2").</summary>
	internal static int DayOffsetFromArg(string arg) =>
		int.TryParse(arg, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int d)
			? Mathf.Clamp(d, -MaxDayOffset, MaxDayOffset) : 0;

	internal static string SerializeDaily(int offset) {
		offset = Mathf.Clamp(offset, -MaxDayOffset, MaxDayOffset);
		return offset == 0 ? DailyPrefix : DailyPrefix + offset.ToString("+0;-0", CultureInfo.InvariantCulture);
	}

	/// <summary>Returns a 4-char filter like "ST?V"; unknown letters become '?'.</summary>
	internal static string NormalizeFilter(string filter) {
		filter = (filter ?? "").Trim().ToUpperInvariant();
		var chars = new char[4];
		chars[0] = 'S';
		for (int i = 1; i < 4; i++) {
			char c = i < filter.Length ? filter[i] : '?';
			chars[i] = AllowedLetters[i].IndexOf(c) >= 0 ? c : '?';
		}
		return new string(chars);
	}

	/// <summary>"st?v+h" → "ST?V+H". The spec is the 4-char filter plus the variant suffix.</summary>
	internal static string NormalizeSpec(string spec) {
		SplitSpec(spec, out string filter, out var variant);
		return filter + VariantSuffix(variant);
	}

	internal static void SplitSpec(string spec, out string filter, out VariantFilter variant) {
		spec = (spec ?? "").Trim();
		int plus = spec.IndexOf('+');
		string suffix = plus >= 0 ? spec.Substring(plus + 1).Trim() : "";
		filter = NormalizeFilter(plus >= 0 ? spec.Substring(0, plus) : spec);
		variant = suffix.Equals("H", IC) ? VariantFilter.Hell
			: suffix == "*" ? VariantFilter.All
			: VariantFilter.Normal;
	}

	internal static string VariantSuffix(VariantFilter variant) => variant switch {
		VariantFilter.Hell => "+H",
		VariantFilter.All => "+*",
		_ => "",
	};

	internal static bool Matches(string code, string filter) {
		if (string.IsNullOrEmpty(code) || code.Length < 4) return false;
		for (int i = 1; i < 4; i++) {
			if (filter[i] != '?' && filter[i] != code[i]) return false;
		}
		return true;
	}

	/// <summary>Moves to the previous/next mode, remembering the current mode's value.</summary>
	internal static void Cycle(int direction) {
		var cfg = MorePeakPlugin.selectedLevelConfig;
		var mode = CurrentMode(out string arg);

		switch (mode) {
			case IslandMode.Biomes: MorePeakPlugin.lastBiomeFilterConfig.Value = arg; break;
			case IslandMode.Fixed: MorePeakPlugin.lastFixedLevelConfig.Value = arg; break;
			case IslandMode.Pool: MorePeakPlugin.lastPoolConfig.Value = arg; break;
		}

		var modes = new List<IslandMode> { IslandMode.Daily, IslandMode.Random, IslandMode.Biomes, IslandMode.Fixed };
		if (!string.IsNullOrWhiteSpace(MorePeakPlugin.lastPoolConfig.Value)) modes.Add(IslandMode.Pool);

		int idx = modes.IndexOf(mode);
		if (idx < 0) idx = 0;
		var next = modes[(idx + direction % modes.Count + modes.Count) % modes.Count];
		cfg.Value = Serialize(next);
		MorePeakPlugin.LogVerbose($"Island mode cycled {mode} -> {next} (SelectedLevel='{cfg.Value}').");
	}

	private static string Serialize(IslandMode mode) => mode switch {
		IslandMode.Daily => DailyPrefix,
		IslandMode.Random => "Random",
		IslandMode.Biomes => BiomesPrefix + NormalizeSpec(MorePeakPlugin.lastBiomeFilterConfig.Value),
		IslandMode.Fixed => string.IsNullOrWhiteSpace(MorePeakPlugin.lastFixedLevelConfig.Value)
			? "Level_0" : MorePeakPlugin.lastFixedLevelConfig.Value.Trim(),
		IslandMode.Pool => MorePeakPlugin.lastPoolConfig.Value.Trim(),
		_ => "Random",
	};

	// =========================================================================
	// Level data (MapBaker)
	// =========================================================================

	private static MapBaker Baker {
		get {
			try { return SingletonAsset<MapBaker>.Instance; } catch { return null; }
		}
	}

	internal static int LevelCount(MapBaker baker = null) => (baker ?? Baker)?.ScenePaths?.Length ?? 0;

	internal static string LevelName(MapBaker baker, int index) =>
		System.IO.Path.GetFileNameWithoutExtension(baker.ScenePaths[index] ?? "");

	internal static int IndexOfLevel(string levelName, MapBaker baker = null) {
		baker ??= Baker;
		if (baker?.ScenePaths == null || string.IsNullOrEmpty(levelName)) return -1;
		for (int i = 0; i < baker.ScenePaths.Length; i++) {
			if (LevelName(baker, i).Equals(levelName.Trim(), IC)) return i;
		}
		return -1;
	}

	/// <summary>
	/// Biome code of a scene index. Assumes BiomeIDs[i] describes Level_i — checked
	/// at runtime against the loaded scene (see <see cref="ProbeLoadedSceneBiomes"/>).
	/// </summary>
	internal static string BiomeCode(int sceneIndex, MapBaker baker = null) {
		var ids = (baker ?? Baker)?.BiomeIDs;
		if (ids == null || sceneIndex < 0 || sceneIndex >= ids.Count) return "";
		return ids[sceneIndex] ?? "";
	}

	internal static List<int> AllIndices(MapBaker baker = null) =>
		Enumerable.Range(0, LevelCount(baker)).ToList();

	/// <summary>Scene indices matching a biome spec such as "ST?V" or "S??V+H".</summary>
	internal static List<int> Candidates(string spec, MapBaker baker = null) {
		baker ??= Baker;
		SplitSpec(spec, out string filter, out var variant);
		var result = new List<int>();
		int n = Math.Min(LevelCount(baker), baker?.BiomeIDs?.Count ?? 0);
		for (int i = 0; i < n; i++) {
			if (Matches(BiomeCode(i, baker), filter) && VariantMatches(i, variant, baker)) result.Add(i);
		}
		return result;
	}

	/// <summary>Scene index of the daily island <paramref name="dayOffset"/> days from today, or -1.</summary>
	internal static int DailySceneIndex(int dayOffset = 0) {
		try {
			int n = LevelCount();
			var service = GameHandler.GetService<NextLevelService>();
			if (n == 0 || service == null) return -1;
			int idx = service.NextLevelIndexOrFallback + NextLevelService.debugLevelIndexOffset + dayOffset;
			return ((idx % n) + n) % n;
		} catch {
			return -1;
		}
	}

	// =========================================================================
	// Biome variants
	// =========================================================================

	private static readonly List<string> NoVariants = new List<string>();

	internal static List<string> VariantNames(int sceneIndex, MapBaker baker = null) {
		var selected = (baker ?? Baker)?.selectedBiomes;
		if (selected == null || sceneIndex < 0 || sceneIndex >= selected.Count) return NoVariants;
		return selected[sceneIndex]?.variantNames ?? NoVariants;
	}

	/// <summary>True when the game ships variant names for the islands (else the variant filter is ignored).</summary>
	internal static bool HasVariantData(MapBaker baker = null) {
		baker ??= Baker;
		var selected = baker?.selectedBiomes;
		int n = LevelCount(baker);
		if (selected == null || n == 0 || selected.Count < n) return false;
		for (int i = 0; i < n; i++) {
			if (selected[i]?.variantNames != null && selected[i].variantNames.Count > 0) return true;
		}
		return false;
	}

	internal static bool IsHellName(string name) => name != null && name.IndexOf("hell", IC) >= 0;

	internal static bool IsHell(int sceneIndex, MapBaker baker = null) =>
		VariantNames(sceneIndex, baker).Any(IsHellName);

	private static bool VariantMatches(int sceneIndex, VariantFilter variant, MapBaker baker) {
		if (variant == VariantFilter.All || !HasVariantData(baker)) return true;
		bool hell = IsHell(sceneIndex, baker);
		return variant == VariantFilter.Hell ? hell : !hell;
	}

	/// <summary>Notable variants of an island ("Ivy · CacusHell"), Hell ones in red when <paramref name="rich"/>.</summary>
	internal static string DescribeVariants(int sceneIndex, bool rich, string hellColor = "#B0303F") {
		var parts = new List<string>();
		foreach (var raw in VariantNames(sceneIndex)) {
			string name = (raw ?? "").Trim().TrimStart('-').Trim();
			if (name.Length == 0 || name.Equals("None", IC) || name.Equals("NoVariant", IC) ||
			    name.IndexOf("default", IC) >= 0) continue;
			parts.Add(rich && IsHellName(name) ? $"<color={hellColor}>{name}</color>" : name);
		}
		return parts.Count == 0 ? T("standard", "standard") : string.Join(" · ", parts);
	}

	// =========================================================================
	// No repeats ("shuffle bag")
	// =========================================================================

	/// <summary>Scene indices already played (loaded as host), from the config.</summary>
	internal static HashSet<int> Played() {
		var set = new HashSet<int>();
		var raw = MorePeakPlugin.playedIslandsConfig?.Value ?? "";
		foreach (var part in raw.Split(',')) {
			if (int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) && i >= 0) set.Add(i);
		}
		return set;
	}

	private static void SavePlayed(HashSet<int> played) {
		if (MorePeakPlugin.playedIslandsConfig == null) return;
		MorePeakPlugin.playedIslandsConfig.Value = string.Join(",", played.OrderBy(i => i));
	}

	internal static void MarkPlayed(string levelName) {
		int idx = IndexOfLevel(levelName);
		if (idx < 0) return;
		var played = Played();
		if (played.Add(idx)) {
			SavePlayed(played);
			MorePeakPlugin.LogVerbose($"Island {levelName} (index {idx}) marked as played ({played.Count} played).");
		}
	}

	internal static int PlayedCount(IEnumerable<int> candidates) {
		var played = Played();
		return candidates.Count(played.Contains);
	}

	internal static void ResetPlayed(IEnumerable<int> candidates) {
		var played = Played();
		foreach (int i in candidates) played.Remove(i);
		SavePlayed(played);
	}

	/// <summary>
	/// Picks a candidate not played yet. When every candidate has been played, they are
	/// all made available again (the bag is refilled) before picking.
	/// </summary>
	internal static int PickNoRepeat(List<int> candidates) {
		var played = Played();
		var remaining = candidates.Where(i => !played.Contains(i)).ToList();
		if (remaining.Count == 0) {
			foreach (int i in candidates) played.Remove(i);
			SavePlayed(played);
			remaining = candidates;
			MorePeakPlugin.ModLogger.LogInfo($"[MorePeak] All {candidates.Count} islands of this selection were played: starting over.");
		}
		return remaining[UnityEngine.Random.Range(0, remaining.Count)];
	}

	private static string BagSentence(List<int> candidates) {
		if (MorePeakPlugin.noRepeatConfig?.Value != true || candidates.Count == 0) return "";
		int played = PlayedCount(candidates);
		return T($" No repeats: {played} / {candidates.Count} played.", $" Sans répétition : {played} / {candidates.Count} jouées.");
	}

	// =========================================================================
	// Display
	// =========================================================================

	// color: text on the light boarding pass; dot: colour swatch (picker chips);
	// hud: bright text over the game, readable with the HUD's black outline.
	private static readonly Dictionary<Biome.BiomeType, (string en, string fr, string color, string dot, string hud)> BiomeInfo =
		new Dictionary<Biome.BiomeType, (string, string, string, string, string)> {
			{ Biome.BiomeType.Shore, ("SHORE", "PLAGE", "#B8860B", "#E9C46A", "#F5CF63") },
			{ Biome.BiomeType.Tropics, ("TROPICS", "TROPIQUES", "#1E7B45", "#2A9D5B", "#5BD88A") },
			{ Biome.BiomeType.Roots, ("ROOTS", "RACINES", "#7A4A22", "#8B5A2B", "#D49A62") },
			{ Biome.BiomeType.Alpine, ("ALPINE", "ALPES", "#2C6FA8", "#6CB4E4", "#9AD3FA") },
			{ Biome.BiomeType.Mesa, ("MESA", "MESA", "#B5561A", "#D9792B", "#F5A25A") },
			{ Biome.BiomeType.Volcano, ("VOLCANO", "VOLCAN", "#A8291C", "#C0392B", "#FF6F5E") },
			{ Biome.BiomeType.Swamp, ("SWAMP", "MARAIS", "#3F5A2E", "#4F6D3A", "#9CC274") },
		};

	internal const string AnyDotColor = "#B5B5B5";

	/// <summary>Swatch colour of a biome letter at a segment ("#B5B5B5" for '?' / unknown).</summary>
	internal static Color DotColor(char letter, int segment) {
		var biome = LetterToBiome(letter, segment);
		string hex = biome != null && BiomeInfo.TryGetValue(biome.Value, out var info) ? info.dot : AnyDotColor;
		return ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.gray;
	}

	/// <summary>"PLAGE · RACINES · ..." in bright colours for the in-game HUD.</summary>
	internal static string DescribeBiomesForHud(IEnumerable<Biome.BiomeType> biomes) =>
		string.Join(" · ", biomes.Where(BiomeInfo.ContainsKey)
			.Select(b => $"<color={BiomeInfo[b].hud}>{BiomeName(b)}</color>"));

	internal static Biome.BiomeType? LetterToBiome(char letter, int segment) => (segment, letter) switch {
		(0, 'S') => Biome.BiomeType.Shore,
		(1, 'T') => Biome.BiomeType.Tropics,
		(1, 'R') => Biome.BiomeType.Roots,
		(2, 'A') => Biome.BiomeType.Alpine,
		(2, 'M') => Biome.BiomeType.Mesa,
		(3, 'V') => Biome.BiomeType.Volcano,
		(3, 'S') => Biome.BiomeType.Swamp,
		_ => null,
	};

	internal static string BiomeName(Biome.BiomeType biome) =>
		BiomeInfo.TryGetValue(biome, out var info) ? (Fr ? info.fr : info.en) : biome.ToString().ToUpperInvariant();

	/// <summary>"PLAGE · TROPIQUES · ? · VOLCAN" with TMP colour tags when <paramref name="rich"/>.</summary>
	internal static string DescribeCode(string code, bool rich) {
		if (string.IsNullOrEmpty(code)) return "";
		var parts = new List<string>();
		for (int i = 0; i < Math.Min(4, code.Length); i++) {
			var biome = LetterToBiome(code[i], i);
			if (biome == null) {
				parts.Add(T("ANY", "PEU IMPORTE"));
			} else if (rich && BiomeInfo.TryGetValue(biome.Value, out var info)) {
				parts.Add($"<color={info.color}>{BiomeName(biome.Value)}</color>");
			} else {
				parts.Add(BiomeName(biome.Value));
			}
		}
		return string.Join(" · ", parts);
	}

	/// <summary>"TODAY", "YESTERDAY", "IN 3 DAYS"...</summary>
	internal static string DayLabel(int offset) {
		if (offset == 0) return T("TODAY", "AUJOURD'HUI");
		if (offset == -1) return T("YESTERDAY", "HIER");
		if (offset == 1) return T("TOMORROW", "DEMAIN");
		return offset < 0 ? T($"{-offset} DAYS AGO", $"IL Y A {-offset} JOURS") : T($"IN {offset} DAYS", $"DANS {offset} JOURS");
	}

	/// <summary>Date of the daily island <paramref name="offset"/> days from today ("WED. 2 DEC.").</summary>
	internal static string DayDate(int offset) {
		// The daily island changes at 17:00 UTC (see NextLevelService fallback data).
		var date = DateTime.UtcNow.AddHours(-17).Date.AddDays(offset);
		try {
			var culture = Fr ? new CultureInfo("fr-FR") : new CultureInfo("en-US");
			return date.ToString("ddd d MMM", culture).ToUpperInvariant();
		} catch {
			return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
		}
	}

	internal static string DailyCode(int offset) =>
		offset == 0 ? "DLY" : "DLY" + offset.ToString("+0;-0", CultureInfo.InvariantCulture);

	internal static string VariantPhrase(VariantFilter variant) => variant switch {
		VariantFilter.Hell => T("Hell variants only", "variantes « Hell » uniquement"),
		VariantFilter.All => T("all variants", "toutes variantes"),
		_ => T("Hell variants excluded", "hors variantes « Hell »"),
	};

	internal static IslandModeView Describe(bool revealDaily) {
		var mode = CurrentMode(out string arg);
		var view = new IslandModeView { Mode = mode };
		int total = LevelCount();

		switch (mode) {
			case IslandMode.Daily: {
				int offset = DayOffsetFromArg(arg);
				view.Title = offset == 0 ? T("DAILY", "QUOTIDIENNE") : T("DAILY", "QUOTIDIENNE") + " · " + DayLabel(offset);
				view.Description = offset == 0
					? T("Today's island, as without the mod.", "L'île du jour, comme sans le mod.")
					: T($"The daily island of {DayDate(offset)}.", $"L'île quotidienne du {DayDate(offset)}.");
				view.DestinationCode = DailyCode(offset);
				string code = BiomeCode(DailySceneIndex(offset));
				view.BiomeLine = revealDaily && code.Length > 0
					? DescribeCode(code, rich: true)
					: "??? · ??? · ??? · ???";
				break;
			}
			case IslandMode.Random:
				view.Title = T("RANDOM", "ALÉATOIRE");
				view.Description = T($"A different island every ascent, out of {total}.",
				                     $"Une île différente à chaque ascension, parmi les {total}.")
				                   + BagSentence(AllIndices());
				view.DestinationCode = "RND";
				view.BiomeLine = "";
				break;
			case IslandMode.Biomes: {
				SplitSpec(arg, out string filter, out var variant);
				var candidates = Candidates(arg);
				int count = candidates.Count;
				view.Title = T("BY BIOME", "PAR BIOMES") + (variant == VariantFilter.Hell ? " · HELL" : "");
				view.Description = count > 0
					? T($"Random pick among {count} islands ({VariantPhrase(variant)}).",
					    $"Tirage parmi {count} îles ({VariantPhrase(variant)}).") + BagSentence(candidates)
					: T("No island matches: fully random.", "Aucune île ne correspond : tirage complètement aléatoire.");
				view.DestinationCode = arg;
				view.BiomeLine = DescribeCode(filter, rich: true);
				break;
			}
			case IslandMode.Fixed: {
				int idx = IndexOfLevel(arg);
				view.Title = idx >= 0 ? T($"ISLAND {idx}", $"ÎLE {idx}") : arg.ToUpperInvariant();
				view.Description = idx >= 0
					? T($"Always the same island (variants: {DescribeVariants(idx, rich: true)}).",
					    $"Toujours la même île (variantes : {DescribeVariants(idx, rich: true)}).")
					: T($"'{arg}' not found: random island instead.", $"« {arg} » introuvable : île aléatoire à la place.");
				view.DestinationCode = idx >= 0 ? $"L{idx:000}" : "???";
				view.BiomeLine = idx >= 0 ? DescribeCode(BiomeCode(idx), rich: true) : "";
				break;
			}
			default: {
				int count = arg.Split(',').Count(s => IndexOfLevel(s) >= 0);
				view.Title = T("CUSTOM POOL", "SÉLECTION PERSO");
				view.Description = T($"Random pick among {count} chosen islands.", $"Tirage parmi {count} îles choisies.");
				view.DestinationCode = "MIX";
				view.BiomeLine = "";
				break;
			}
		}
		return view;
	}

	// =========================================================================
	// Runtime check of the BiomeIDs ↔ Level_N assumption
	// =========================================================================

	private static readonly HashSet<string> checkedLevels = new HashSet<string>();

	/// <summary>
	/// Reads the biomes actually present in the loaded island (MapHandler) and returns
	/// them as a display string, or null if the map is not ready yet. Logs once per
	/// level whether they match the BiomeIDs code the selection logic relies on.
	/// </summary>
	internal static string ProbeLoadedSceneBiomes(string levelName) {
		var map = UnityEngine.Object.FindFirstObjectByType<MapHandler>();
		if (map == null || map.biomes == null || map.biomes.Count == 0) return null;

		var segments = map.biomes.Where(b => BiomeInfo.ContainsKey(b)).ToList();
		if (segments.Count == 0) return null;

		if (checkedLevels.Add(levelName)) {
			int idx = IndexOfLevel(levelName);
			string actual = new string(segments.Select(b => b.ToString()[0]).ToArray());
			string expected = BiomeCode(idx);
			string verdict = expected == actual ? "OK" : "MISMATCH";
			MorePeakPlugin.ModLogger.LogInfo(
				$"[MorePeak] Biome check {levelName}: BiomeIDs says '{expected}', scene has '{actual}' " +
				$"[{string.Join(", ", map.biomes)}] -> {verdict}; variants: {string.Join(", ", VariantNames(idx))}");
		}
		return DescribeBiomesForHud(segments);
	}
}
