using System;
using System.Collections.Generic;
using MorePeak.Selection;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace MorePeak.UI;

/// <summary>
/// "Choose the island" window opened by the pencil button of the boarding-pass
/// island row. Built in code (uGUI) with the game's own font and rounded sprite so
/// it matches the boarding pass. Edits a temporary copy of the selection; VALIDATE
/// writes it to the config, CANCEL / X discard it.
/// </summary>
internal sealed class IslandPickerWindow : MonoBehaviour {
	// Palette taken from the boarding pass dump.
	private static readonly Color Blue = Hex("#314BFA");
	private static readonly Color BlueTop = Hex("#517FFF");
	private static readonly Color Navy = Hex("#23307F");
	private static readonly Color Paper = Hex("#DCDFDF");
	private static readonly Color PanelGrey = Hex("#E0E0E0");
	private static readonly Color Ink = new Color(0.1f, 0.1f, 0.1f, 1f);
	private static readonly Color Muted = new Color(0.33f, 0.33f, 0.33f, 1f);

	private const float W = 1120f, H = 740f, HEADER = 92f, PAD = 22f, LEFT_W = 280f;

	private static IslandPickerWindow open;

	private TMP_FontAsset font;
	private Sprite rounded;
	private MenuWindow owner;
	private Action onClosed;

	// Temporary selection being edited.
	private IslandMode mode;
	private string filter;
	private VariantFilter variant;
	private int dayOffset;
	private int fixedIndex;
	private string pool;
	private bool noRepeat;

	private RectTransform modeList;
	private RectTransform content;
	private RectTransform footer;

	private static bool Fr => LocalizedText.CURRENT_LANGUAGE == LocalizedText.Language.French;
	private static string T(string en, string fr) => Fr ? fr : en;

	internal static bool IsOpen => open != null;

	internal static void Open(MenuWindow owner, TMP_FontAsset font, Sprite rounded, Action onClosed) {
		if (open != null) return;
		var go = new GameObject("MorePeakIslandPicker");
		var win = go.AddComponent<IslandPickerWindow>();
		win.owner = owner;
		win.font = font;
		win.rounded = rounded;
		win.onClosed = onClosed;
		win.LoadState();
		win.Build();
		open = win;
	}

	private void LoadState() {
		mode = IslandSelection.CurrentMode(out string arg);
		IslandSelection.SplitSpec(mode == IslandMode.Biomes ? arg : MorePeakPlugin.lastBiomeFilterConfig.Value, out filter, out variant);
		dayOffset = mode == IslandMode.Daily ? IslandSelection.DayOffsetFromArg(arg) : 0;
		noRepeat = MorePeakPlugin.noRepeatConfig.Value;
		string fixedName = mode == IslandMode.Fixed ? arg : MorePeakPlugin.lastFixedLevelConfig.Value;
		fixedIndex = Math.Max(0, IslandSelection.IndexOfLevel(fixedName));
		pool = mode == IslandMode.Pool ? arg : MorePeakPlugin.lastPoolConfig.Value?.Trim() ?? "";
	}

	// =========================================================================
	// Static layout
	// =========================================================================

	private void Build() {
		var canvas = gameObject.AddComponent<Canvas>();
		canvas.renderMode = RenderMode.ScreenSpaceOverlay;
		// Must render above the window that opened it (the boarding pass canvas has
		// its own, high sorting order).
		var ownerCanvas = owner != null ? owner.GetComponentInParent<Canvas>() : null;
		int ownerOrder = ownerCanvas != null ? ownerCanvas.rootCanvas.sortingOrder : 0;
		canvas.sortingOrder = Mathf.Clamp(Mathf.Max(ownerOrder + 10, 30000), short.MinValue, short.MaxValue);
		MorePeakPlugin.LogVerbose($"Island picker canvas sortingOrder={canvas.sortingOrder} (owner canvas order {ownerOrder}).");
		var scaler = gameObject.AddComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1920f, 1080f);
		scaler.matchWidthOrHeight = 1f;
		gameObject.AddComponent<GraphicRaycaster>();

		// Dim background that also blocks clicks on the boarding pass.
		var dim = NewRect(transform, "Dim");
		dim.anchorMin = Vector2.zero; dim.anchorMax = Vector2.one; dim.sizeDelta = Vector2.zero;
		AddImage(dim, new Color(0f, 0f, 0f, 0.6f), sliced: false);

		var frame = NewRect(transform, "Window");
		frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(0.5f, 0.5f);
		frame.sizeDelta = new Vector2(W, H);
		AddImage(frame, Navy, radius: 30f);

		var paper = Place(frame, "Paper", 6f, 6f, W - 12f, H - 12f);
		AddImage(paper, Paper, radius: 25f);

		// Header: rounded top corners only (square strip under the rounded part).
		var headerFill = Place(paper, "HeaderFill", 0f, HEADER / 2f, W - 12f, HEADER / 2f);
		AddImage(headerFill, BlueTop, sliced: false);
		var header = Place(paper, "Header", 0f, 0f, W - 12f, HEADER);
		AddImage(header, BlueTop, radius: 25f);
		AddText(header, "Title", 34f, 0f, 560f, HEADER, T("CHOOSE THE ISLAND", "CHOIX DE L'ÎLE"), 44f, Color.white, TextAlignmentOptions.MidlineLeft);
		AddText(header, "Note", 560f, 0f, 440f, HEADER,
			T("Does not make the run custom:\nbadges stay enabled.",
			  "Ne passe pas la partie en « personnalisée » :\nles badges restent actifs."),
			20f, Color.white, TextAlignmentOptions.MidlineRight);
		AddButton(header, "Close", W - 12f - 70f, 18f, 56f, 56f, "X", 34f, BlueTop, Color.white, Close);

		float bodyTop = HEADER + PAD;
		float bodyH = H - 12f - bodyTop - PAD;

		var left = Place(paper, "Modes", PAD, bodyTop, LEFT_W, bodyH);
		AddImage(left, PanelGrey, radius: 18f);
		AddText(left, "Label", 20f, 14f, LEFT_W - 40f, 36f, "MODE", 26f, Navy, TextAlignmentOptions.MidlineLeft);
		modeList = Place(left, "List", 20f, 60f, LEFT_W - 40f, bodyH - 80f);

		float rightX = PAD + LEFT_W + 20f;
		float rightW = W - 12f - rightX - PAD;
		var right = Place(paper, "Detail", rightX, bodyTop, rightW, bodyH);
		AddImage(right, PanelGrey, radius: 18f);
		content = Place(right, "Content", 26f, 20f, rightW - 52f, bodyH - 110f);
		// Left of CANCEL / VALIDATE: the "no repeats" switch (Random and By biome).
		footer = Place(right, "Footer", 26f, bodyH - 76f, rightW - 26f - 190f - 14f - 190f - 26f - 12f, 56f);

		AddButton(right, "Validate", rightW - 26f - 190f, bodyH - 76f, 190f, 56f,
			T("VALIDATE", "VALIDER"), 24f, Blue, Color.white, Validate);
		AddButton(right, "Cancel", rightW - 26f - 190f - 14f - 190f, bodyH - 76f, 190f, 56f,
			T("CANCEL", "ANNULER"), 24f, Color.white, Blue, Close);

		Rebuild();
	}

	// =========================================================================
	// Dynamic parts (rebuilt on every change)
	// =========================================================================

	private void Rebuild() {
		Clear(modeList);
		Clear(content);
		Clear(footer);
		BuildModeList();
		if (mode == IslandMode.Random) BuildNoRepeat(IslandSelection.AllIndices());
		if (mode == IslandMode.Biomes) BuildNoRepeat(IslandSelection.Candidates(Spec));
		switch (mode) {
			case IslandMode.Daily: BuildDaily(); break;
			case IslandMode.Random: BuildRandom(); break;
			case IslandMode.Biomes: BuildBiomes(); break;
			case IslandMode.Fixed: BuildFixed(); break;
			default: BuildPool(); break;
		}
	}

	private void BuildModeList() {
		var modes = new List<(IslandMode m, string label, string sub)> {
			(IslandMode.Daily, T("DAILY", "QUOTIDIENNE"), T("Yesterday, today, tomorrow", "Hier, aujourd'hui, demain")),
			(IslandMode.Random, T("RANDOM", "ALÉATOIRE"), T($"Among the {IslandSelection.LevelCount()} islands", $"Parmi les {IslandSelection.LevelCount()} îles")),
			(IslandMode.Biomes, T("BY BIOME", "PAR BIOMES"), T("Biomes and variants", "Biomes et variantes")),
			(IslandMode.Fixed, T("FIXED ISLAND", "ÎLE PRÉCISE"), T("Always the same", "Toujours la même")),
		};
		if (!string.IsNullOrWhiteSpace(pool)) {
			modes.Add((IslandMode.Pool, T("CUSTOM POOL", "SÉLECTION PERSO"), T("Your list of islands", "Ta liste d'îles")));
		}

		float y = 0f;
		foreach (var (m, label, sub) in modes) {
			bool on = m == mode;
			var mm = m;
			var (button, _, text) = AddButton(modeList, "Mode_" + m, 0f, y, modeList.sizeDelta.x, 70f,
				$"{label}\n<size=60%>{sub}</size>", 24f, on ? Blue : Color.white, on ? Color.white : Ink,
				() => { mode = mm; Rebuild(); });
			text.alignment = TextAlignmentOptions.MidlineLeft;
			text.margin = new Vector4(16f, 0f, 8f, 0f);
			AddOutline(button.gameObject, Blue);
			y += 80f;
		}
	}

	private void BuildDaily() {
		float w = content.sizeDelta.x;
		int max = IslandSelection.MaxDayOffset;
		dayOffset = Mathf.Clamp(dayOffset, -max, max);
		AddText(content, "Title", 0f, 0f, w, 40f, T("DAILY", "QUOTIDIENNE"), 28f, Navy, TextAlignmentOptions.MidlineLeft);
		AddText(content, "Desc", 0f, 46f, w, 64f,
			dayOffset == 0
				? T("Today's island, the same for every player, as without the mod.",
				    "L'île du jour, identique pour tous les joueurs, comme sans le mod.")
				: dayOffset < 0
					? T("Replay a past daily island, maybe one you missed.",
					    "Rejouer une île quotidienne passée, celle que vous avez peut-être ratée.")
					: T("Play an upcoming daily island ahead of time.",
					    "Jouer une île quotidienne à venir, en avant-première."),
			24f, Ink, TextAlignmentOptions.TopLeft);

		// Day stepper: < YESTERDAY / TODAY / TOMORROW >
		var (prev, _, _) = AddButton(content, "PrevDay", 0f, 122f, 56f, 56f, "<", 32f, Blue, Color.white,
			() => { dayOffset = Math.Max(-max, dayOffset - 1); Rebuild(); });
		prev.interactable = dayOffset > -max;
		AddText(content, "Day", 66f, 118f, 290f, 40f, IslandSelection.DayLabel(dayOffset), 34f, Blue, TextAlignmentOptions.Center);
		AddText(content, "Date", 66f, 156f, 290f, 26f,
			IslandSelection.DayDate(dayOffset) + " · CODE " + IslandSelection.DailyCode(dayOffset), 16f, Muted, TextAlignmentOptions.Center);
		var (next, _, _) = AddButton(content, "NextDay", 366f, 122f, 56f, 56f, ">", 32f, Blue, Color.white,
			() => { dayOffset = Math.Min(max, dayOffset + 1); Rebuild(); });
		next.interactable = dayOffset < max;
		if (dayOffset != 0) {
			var (today, _, _) = AddButton(content, "Today", w - 190f, 128f, 190f, 44f, T("TODAY", "AUJOURD'HUI"), 18f, Color.white, Navy,
				() => { dayOffset = 0; Rebuild(); });
			AddOutline(today.gameObject, Navy);
		}

		bool reveal = MorePeakPlugin.showDailyBiomesConfig.Value;
		AddText(content, "BiomesLabel", 0f, 210f, 260f, 48f, T("BIOMES", "BIOMES"), 22f, Muted, TextAlignmentOptions.MidlineLeft);
		var (eye, _, _) = AddButton(content, "Eye", 270f, 210f, 60f, 48f, "", 1f, Blue, Color.white, () => {
			MorePeakPlugin.showDailyBiomesConfig.Value = !MorePeakPlugin.showDailyBiomesConfig.Value;
			Rebuild();
		});
		var icon = Place((RectTransform)eye.transform, "Icon", 13f, 7f, 34f, 34f);
		var iconImg = icon.gameObject.AddComponent<Image>();
		iconImg.sprite = BoardingPassIslandRow.EyeSprite(open: reveal);
		iconImg.preserveAspect = true;
		iconImg.raycastTarget = false;

		int dayIndex = IslandSelection.DailySceneIndex(dayOffset);
		string code = IslandSelection.BiomeCode(dayIndex);
		AddBiomeChips(content, 0f, 274f, code, masked: !reveal || code.Length == 0);
		if (reveal && dayIndex >= 0) {
			AddText(content, "Variants", 0f, 322f, w, 30f,
				T("Variants: ", "Variantes : ") + IslandSelection.DescribeVariants(dayIndex, rich: true),
				18f, Muted, TextAlignmentOptions.MidlineLeft);
		}
	}

	private void BuildRandom() {
		float w = content.sizeDelta.x;
		int n = IslandSelection.LevelCount();
		AddText(content, "Title", 0f, 0f, w, 40f, T("RANDOM", "ALÉATOIRE"), 28f, Navy, TextAlignmentOptions.MidlineLeft);
		AddText(content, "Desc", 0f, 50f, w, 90f,
			T($"A different island every ascent, out of {n}. No filter.",
			  $"Une île différente à chaque ascension, tirée parmi les {n}. Pas de filtre."),
			24f, Ink, TextAlignmentOptions.TopLeft);
		AddText(content, "Hint", 0f, 150f, w, 80f,
			T($"With \"No repeats\", each island comes up once until all {n} have been played. The count is kept between sessions.",
			  $"Avec « Sans répétition », chaque île sort une seule fois tant que les {n} n'ont pas été jouées. Le compteur est gardé d'une session à l'autre."),
			18f, Muted, TextAlignmentOptions.TopLeft);
	}

	private string Spec => filter + IslandSelection.VariantSuffix(variant);

	/// <summary>"No repeats" switch with its counter and a reset button (footer, left of CANCEL).</summary>
	private void BuildNoRepeat(List<int> candidates) {
		var (toggle, _, _) = AddButton(footer, "NoRepeat", 0f, 0f, 240f, 56f, "", 1f, new Color(0f, 0f, 0f, 0f), Ink,
			() => { noRepeat = !noRepeat; Rebuild(); });
		var track = Place(toggle.transform, "Track", 0f, 13f, 56f, 30f);
		AddImage(track, noRepeat ? Blue : new Color(0.6f, 0.63f, 0.72f, 1f), radius: 15f).raycastTarget = false;
		var knob = Place(track, "Knob", noRepeat ? 29f : 3f, 3f, 24f, 24f);
		AddImage(knob, Color.white, radius: 12f).raycastTarget = false;

		int played = IslandSelection.PlayedCount(candidates);
		string sub = noRepeat
			? T($"{played} / {candidates.Count} played", $"{played} / {candidates.Count} jouées")
			: T("Islands can come up again", "Une île peut ressortir");
		AddText(toggle.transform, "Text", 66f, 0f, 174f, 56f,
			T("NO REPEATS", "SANS RÉPÉTITION") + $"\n<size=72%><color=#555555>{sub}</color></size>",
			20f, Ink, TextAlignmentOptions.MidlineLeft);

		if (noRepeat && played > 0) {
			// Text label: the game font has no circular-arrow glyph.
			var (reset, _, _) = AddButton(footer, "Reset", 244f, 8f, 58f, 40f, T("RESET", "RAZ"), 15f, Color.white, Navy, () => {
				IslandSelection.ResetPlayed(candidates);
				MorePeakPlugin.ModLogger.LogInfo($"[MorePeak] Played-islands counter reset for {candidates.Count} island(s).");
				Rebuild();
			});
			AddOutline(reset.gameObject, Navy);
		}
	}

	private void BuildBiomes() {
		float w = content.sizeDelta.x;
		AddText(content, "Title", 0f, 0f, w, 40f, T("BY BIOME", "PAR BIOMES"), 28f, Navy, TextAlignmentOptions.MidlineLeft);

		float y = 54f;
		AddText(content, "Step1", 0f, y, 170f, 48f, T("STAGE 1", "ÉTAPE 1"), 20f, Muted, TextAlignmentOptions.MidlineLeft);
		AddChip(content, 180f, y + 4f, 170f, IslandSelection.BiomeName(Biome.BiomeType.Shore), IslandSelection.DotColor('S', 0), masked: false);
		AddText(content, "Always", 364f, y, 300f, 48f, T("always there", "toujours présente"), 16f, Muted, TextAlignmentOptions.MidlineLeft);

		var steps = new (string label, char a, char b)[] {
			(T("STAGE 2", "ÉTAPE 2"), 'T', 'R'),
			(T("STAGE 3", "ÉTAPE 3"), 'A', 'M'),
			(T("STAGE 4", "ÉTAPE 4"), 'V', 'S'),
		};
		for (int s = 0; s < steps.Length; s++) {
			y += 56f;
			int segment = s + 1;
			AddText(content, "Step" + (segment + 1), 0f, y, 170f, 48f, steps[s].label, 20f, Muted, TextAlignmentOptions.MidlineLeft);
			float x = 180f;
			foreach (char letter in new[] { steps[s].a, steps[s].b, '?' }) {
				bool on = filter[segment] == letter;
				string label = letter == '?'
					? T("ANY", "PEU IMPORTE")
					: IslandSelection.BiomeName(IslandSelection.LetterToBiome(letter, segment).Value);
				char l = letter;
				var (btn, _, txt) = AddButton(content, $"Opt{segment}{letter}", x, y, 170f, 48f, label, 20f,
					on ? Blue : Color.white, on ? Color.white : Ink, () => {
						var chars = filter.ToCharArray();
						chars[segment] = l;
						filter = new string(chars);
						Rebuild();
					});
				AddOutline(btn.gameObject, letter == '?' && !on ? Muted : Blue);
				// Biome colour swatch on the left (white ring when the button is selected).
				txt.margin = new Vector4(30f, 0f, 6f, 0f);
				txt.enableAutoSizing = true;
				txt.fontSizeMax = 20f;
				txt.fontSizeMin = 14f;
				if (on) AddDot(btn.transform, 12f, 14f, Color.white, 20f);
				AddDot(btn.transform, 15f, 17f, IslandSelection.DotColor(letter, segment), 14f);
				x += 182f;
			}
		}

		// Variants: NORMAL (Hell excluded, default) / HELL only / ALL.
		y += 56f;
		AddText(content, "VariantsLabel", 0f, y, 170f, 48f, T("VARIANTS", "VARIANTES"), 20f, Navy, TextAlignmentOptions.MidlineLeft);
		var hellRed = Hex("#7A1F2B");
		var variantDefs = new (VariantFilter v, string label)[] {
			(VariantFilter.Normal, T("NORMAL", "NORMALES")),
			(VariantFilter.Hell, "HELL"),
			(VariantFilter.All, T("ALL", "TOUTES")),
		};
		float vx = 180f;
		foreach (var (v, label) in variantDefs) {
			bool on = variant == v;
			var vv = v;
			Color accent = v == VariantFilter.Hell ? hellRed : Blue;
			var (btn, _, _) = AddButton(content, "Variant" + v, vx, y, 170f, 48f, label, 20f,
				on ? accent : Color.white, on ? Color.white : Ink, () => { variant = vv; Rebuild(); });
			AddOutline(btn.gameObject, accent);
			vx += 182f;
		}
		if (!IslandSelection.HasVariantData()) {
			AddText(content, "NoVariantData", 0f, y + 46f, w, 20f,
				T("(variant data not found in this game version: filter ignored)", "(variantes introuvables dans cette version du jeu : filtre ignoré)"),
				14f, Muted, TextAlignmentOptions.MidlineLeft);
		}

		y += 64f;
		var line = Place(content, "Separator", 0f, y, w, 3f);
		AddImage(line, new Color(Navy.r, Navy.g, Navy.b, 0.35f), sliced: false);

		int count = IslandSelection.Candidates(Spec).Count;
		y += 12f;
		AddText(content, "Count", 0f, y, w * 0.65f, 60f,
			$"<size=200%><color=#314BFA>{count}</color></size>  " +
			T($"MATCHING ISLANDS OUT OF {IslandSelection.LevelCount()}", $"ÎLES CORRESPONDENT SUR {IslandSelection.LevelCount()}"),
			22f, Ink, TextAlignmentOptions.MidlineLeft);
		AddText(content, "Code", w * 0.65f, y, w * 0.35f, 60f, T("CODE ", "CODE ") + $"<color=#23307F><size=140%>{Spec}</size></color>",
			20f, Muted, TextAlignmentOptions.MidlineRight);
		AddText(content, "Hint", 0f, y + 62f, w, 30f,
			count == 0
				? T("No island matches: the pick will be fully random.", "Aucune île ne correspond : le tirage sera complètement aléatoire.")
				: variant == VariantFilter.Hell
					? T("Hell variants only: the hardest ones. An island is drawn among them.", "Uniquement des variantes « Hell » : les plus difficiles. Tirage au sort parmi elles.")
					: T("An island is drawn among them at every ascent.", "Une île est tirée au sort parmi elles à chaque ascension."),
			16f, Muted, TextAlignmentOptions.MidlineLeft);
	}

	private void BuildFixed() {
		float w = content.sizeDelta.x;
		int n = Math.Max(1, IslandSelection.LevelCount());
		fixedIndex = ((fixedIndex % n) + n) % n;

		AddText(content, "Title", 0f, 0f, w, 40f, T("FIXED ISLAND", "ÎLE PRÉCISE"), 28f, Navy, TextAlignmentOptions.MidlineLeft);
		// -10 / -1 / ISLAND N / +1 / +10: 208 islands are too many to step one by one.
		AddButton(content, "Prev10", 0f, 60f, 64f, 60f, "-10", 22f, Navy, Color.white, () => { fixedIndex -= 10; Rebuild(); });
		AddButton(content, "Prev", 72f, 60f, 60f, 60f, "<", 34f, Blue, Color.white, () => { fixedIndex--; Rebuild(); });
		AddText(content, "Island", 136f, 60f, 240f, 60f,
			T($"ISLAND {fixedIndex}", $"ÎLE {fixedIndex}") + $" <size=45%><color=#555555>/ {n - 1}</color></size>",
			44f, Blue, TextAlignmentOptions.Center);
		AddButton(content, "Next", 380f, 60f, 60f, 60f, ">", 34f, Blue, Color.white, () => { fixedIndex++; Rebuild(); });
		AddButton(content, "Next10", 448f, 60f, 64f, 60f, "+10", 22f, Navy, Color.white, () => { fixedIndex += 10; Rebuild(); });
		AddButton(content, "Roll", w - 180f, 60f, 180f, 60f, T("RANDOM ONE", "AU HASARD"), 22f, Navy, Color.white,
			() => { fixedIndex = UnityEngine.Random.Range(0, n); Rebuild(); });

		string code = IslandSelection.BiomeCode(fixedIndex);
		AddBiomeChips(content, 0f, 144f, code, masked: code.Length == 0);
		bool hell = IslandSelection.IsHell(fixedIndex);
		AddText(content, "Variants", 0f, 196f, w, 34f,
			T("VARIANTS  ", "VARIANTES  ") + IslandSelection.DescribeVariants(fixedIndex, rich: true) +
			(hell ? "  <color=#B0303F>(HELL)</color>" : ""),
			22f, Ink, TextAlignmentOptions.MidlineLeft);
		AddText(content, "Internal", 0f, 246f, w, 30f,
			T($"Internal name: Level_{fixedIndex} · code {code}", $"Nom interne : Level_{fixedIndex} · code {code}"),
			18f, Muted, TextAlignmentOptions.MidlineLeft);
	}

	private void BuildPool() {
		float w = content.sizeDelta.x;
		int count = 0;
		foreach (var s in pool.Split(',')) if (IslandSelection.IndexOfLevel(s) >= 0) count++;
		AddText(content, "Title", 0f, 0f, w, 40f, T("CUSTOM POOL", "SÉLECTION PERSO"), 28f, Navy, TextAlignmentOptions.MidlineLeft);
		AddText(content, "Desc", 0f, 50f, w, 150f,
			T($"Random pick among the {count} islands of your list:\n<size=80%>{pool}</size>\nEdit it in the config file (SelectedLevel).",
			  $"Tirage parmi les {count} îles de ta liste :\n<size=80%>{pool}</size>\nModifiable dans le fichier de config (SelectedLevel)."),
			24f, Ink, TextAlignmentOptions.TopLeft);
	}

	// =========================================================================
	// Actions
	// =========================================================================

	private void Validate() {
		MorePeakPlugin.noRepeatConfig.Value = noRepeat;
		switch (mode) {
			case IslandMode.Daily: MorePeakPlugin.selectedLevelConfig.Value = IslandSelection.SerializeDaily(dayOffset); break;
			case IslandMode.Random: MorePeakPlugin.selectedLevelConfig.Value = "Random"; break;
			case IslandMode.Biomes:
				MorePeakPlugin.lastBiomeFilterConfig.Value = Spec;
				MorePeakPlugin.selectedLevelConfig.Value = IslandSelection.BiomesPrefix + Spec;
				break;
			case IslandMode.Fixed: {
				var baker = Zorro.Core.SingletonAsset<MapBaker>.Instance;
				string name = baker != null && fixedIndex < IslandSelection.LevelCount(baker)
					? IslandSelection.LevelName(baker, fixedIndex) : "Level_" + fixedIndex;
				MorePeakPlugin.lastFixedLevelConfig.Value = name;
				MorePeakPlugin.selectedLevelConfig.Value = name;
				break;
			}
			default: MorePeakPlugin.selectedLevelConfig.Value = pool; break;
		}
		MorePeakPlugin.ModLogger.LogInfo($"[MorePeak] Island selection set to '{MorePeakPlugin.selectedLevelConfig.Value}' from the picker.");
		Close();
	}

	private bool closed;

	private void Close() {
		if (closed) return;
		closed = true;
		if (open == this) open = null;
		Destroy(gameObject);
		try { onClosed?.Invoke(); } catch (Exception ex) { MorePeakPlugin.ModLogger.LogError($"[MorePeak] Picker close callback failed: {ex}"); }
	}

	private void Update() {
		// The boarding pass closed underneath (Esc, pause...): close with it.
		if (owner == null || !owner.isOpen) Close();
	}

	private void OnDestroy() {
		if (open == this) open = null;
	}

	// =========================================================================
	// uGUI helpers (top-left based coordinates)
	// =========================================================================

	private static RectTransform NewRect(Transform parent, string name) {
		var go = new GameObject(name, typeof(RectTransform));
		go.transform.SetParent(parent, false);
		return (RectTransform)go.transform;
	}

	private static RectTransform Place(Transform parent, string name, float x, float y, float w, float h) {
		var rt = NewRect(parent, name);
		rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
		rt.anchoredPosition = new Vector2(x, -y);
		rt.sizeDelta = new Vector2(w, h);
		return rt;
	}

	/// <summary>Solid image; rounded corners of <paramref name="radius"/> UI units when sliced.</summary>
	private Image AddImage(RectTransform rt, Color color, bool sliced = true, float radius = 12f) {
		var img = rt.gameObject.AddComponent<Image>();
		img.color = color;
		if (sliced) {
			img.sprite = RoundedSprite();
			img.type = Image.Type.Sliced;
			img.pixelsPerUnitMultiplier = ROUND_PX / Mathf.Max(1f, radius);
		}
		return img;
	}

	// The game's UI_BlurCircle sprite has deliberately blurred edges (it is meant to
	// sit under a mask), so the window draws its own crisp anti-aliased rounded rect.
	private const int ROUND_PX = 24;
	private static Sprite roundedSprite;

	private static Sprite RoundedSprite() {
		if (roundedSprite != null) return roundedSprite;
		const int S = ROUND_PX * 2 + 4;
		var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) {
			filterMode = FilterMode.Bilinear,
			wrapMode = TextureWrapMode.Clamp,
		};
		var pixels = new Color32[S * S];
		for (int y = 0; y < S; y++) {
			for (int x = 0; x < S; x++) {
				float px = x + 0.5f, py = y + 0.5f;
				float cx = Mathf.Clamp(px, ROUND_PX, S - ROUND_PX);
				float cy = Mathf.Clamp(py, ROUND_PX, S - ROUND_PX);
				float d = Vector2.Distance(new Vector2(px, py), new Vector2(cx, cy));
				byte a = (byte)(Mathf.Clamp01(ROUND_PX - d + 0.5f) * 255f);
				pixels[y * S + x] = new Color32(255, 255, 255, a);
			}
		}
		tex.SetPixels32(pixels);
		tex.Apply();
		var border = new Vector4(ROUND_PX, ROUND_PX, ROUND_PX, ROUND_PX);
		roundedSprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
		return roundedSprite;
	}

	private TMP_Text AddText(Transform parent, string name, float x, float y, float w, float h,
		string text, float size, Color color, TextAlignmentOptions align) {
		var rt = Place(parent, name, x, y, w, h);
		var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
		if (font != null) tmp.font = font;
		tmp.text = text;
		tmp.fontSize = size;
		tmp.color = color;
		tmp.alignment = align;
		tmp.richText = true;
		tmp.textWrappingMode = TextWrappingModes.Normal;
		tmp.raycastTarget = false;
		return tmp;
	}

	private (Button, Image, TMP_Text) AddButton(Transform parent, string name, float x, float y, float w, float h,
		string label, float size, Color bg, Color fg, UnityAction onClick) {
		var rt = Place(parent, name, x, y, w, h);
		var img = AddImage(rt, bg, radius: 10f);
		var button = rt.gameObject.AddComponent<Button>();
		button.targetGraphic = img;
		var colors = button.colors;
		colors.highlightedColor = new Color(0.85f, 0.88f, 1f, 1f);
		colors.pressedColor = new Color(0.7f, 0.75f, 1f, 1f);
		button.colors = colors;
		button.onClick.AddListener(onClick);
		var text = AddText(rt, "Label", 0f, 0f, w, h, label, size, fg, TextAlignmentOptions.Center);
		return (button, img, text);
	}

	/// <summary>Round colour swatch.</summary>
	private void AddDot(Transform parent, float x, float y, Color color, float size) {
		var rt = Place(parent, "Dot", x, y, size, size);
		AddImage(rt, color, radius: size / 2f).raycastTarget = false;
	}

	/// <summary>White pill with a colour swatch and a label ("● TROPIQUES"); grey "???" when masked.</summary>
	private void AddChip(Transform parent, float x, float y, float w, string label, Color dot, bool masked) {
		const float h = 40f;
		var border = Place(parent, "Chip", x, y, w, h);
		AddImage(border, masked ? new Color(0.55f, 0.55f, 0.55f, 1f) : Navy, radius: h / 2f).raycastTarget = false;
		var inner = Place(border, "Fill", 2f, 2f, w - 4f, h - 4f);
		AddImage(inner, Color.white, radius: (h - 4f) / 2f).raycastTarget = false;
		AddDot(border, 14f, 13f, masked ? new Color(0.6f, 0.6f, 0.6f, 1f) : dot, 14f);
		var text = AddText(border, "Label", 34f, 0f, w - 44f, h, masked ? "???" : label, 18f, Ink, TextAlignmentOptions.MidlineLeft);
		text.enableAutoSizing = true;
		text.fontSizeMax = 18f;
		text.fontSizeMin = 12f;
	}

	/// <summary>One chip per stage of a biome code ("SRAV"), left to right.</summary>
	private void AddBiomeChips(Transform parent, float x, float y, string code, bool masked) {
		for (int i = 0; i < 4; i++) {
			char letter = !masked && i < code.Length ? code[i] : '?';
			var biome = IslandSelection.LetterToBiome(letter, i);
			string label = biome != null ? IslandSelection.BiomeName(biome.Value) : T("ANY", "PEU IMPORTE");
			AddChip(parent, x + i * 164f, y, 156f, label, IslandSelection.DotColor(letter, i), masked);
		}
	}

	/// <summary>Thin border: a slightly larger rounded rect drawn behind the button.</summary>
	private void AddOutline(GameObject go, Color color) {
		var rt = (RectTransform)go.transform;
		var border = Place(rt.parent, go.name + "_Border", 0f, 0f, 0f, 0f);
		border.anchorMin = rt.anchorMin; border.anchorMax = rt.anchorMax; border.pivot = rt.pivot;
		border.anchoredPosition = rt.anchoredPosition + new Vector2(-3f, 3f);
		border.sizeDelta = rt.sizeDelta + new Vector2(6f, 6f);
		AddImage(border, color, radius: 13f).raycastTarget = false;
		border.SetSiblingIndex(rt.GetSiblingIndex());
	}

	private static void Clear(Transform t) {
		for (int i = t.childCount - 1; i >= 0; i--) Destroy(t.GetChild(i).gameObject);
	}

	private static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
}
