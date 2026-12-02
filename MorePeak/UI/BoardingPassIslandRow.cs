using System;
using HarmonyLib;
using MorePeak.Selection;
using Peak.Network;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MorePeak.UI;

/// <summary>
/// Adds an "ISLAND" row under the ascent (difficulty) block of the boarding pass.
///
/// The card is made taller, the ascent block is cloned to get the game's exact
/// look (font, arrow buttons, underline), and the clone's arrows cycle the island
/// mode (Daily / Random / By biome / Fixed / Custom pool). In Daily mode an eye
/// button reveals or hides today's biomes (hidden by default: no spoiler).
/// The DESTINATION field of the header shows a short code of the selection.
///
/// Only the host's config decides the island, so other players see a read-only row.
/// </summary>
internal sealed class BoardingPassIslandRow : MonoBehaviour {
	private const float GROW = 200f;      // extra card height
	private const float BLOCK_H = 170f;   // island block height
	private const float BLOCK_GAP = 12f;  // gap between ascent block and island block
	private static readonly Color Blue = new Color(0.192f, 0.294f, 0.980f, 1f);

	/// <summary>True when the boarding pass could not be modified: the settings cog is shown instead.</summary>
	internal static bool InjectionFailed { get; private set; }

	private BoardingPass pass;
	private RectTransform card;
	private Sprite roundedSprite;
	private float targetHeight;
	private bool built;
	private bool failed;

	private TMP_Text title;
	private TMP_Text desc;
	private TMP_Text destination;
	private float destinationSize;
	private Button prevButton;
	private Button nextButton;
	private Button pencilButton;
	private Button eyeButton;
	private Image eyeIcon;

	// Children of the vanilla boarding pass (PEAK 2.0a), see the UI dump.
	private static readonly System.Collections.Generic.HashSet<string> VanillaHeader = new System.Collections.Generic.HashSet<string> {
		"BlueTop", "BOARDING PASS", "PASSENGER:", "PassengerName", "Gate", "From", "To",
		"Gate (1)", "From (1)", "To (1)", "Plane", "Logo", "CloseButton",
	};
	private static readonly System.Collections.Generic.HashSet<string> VanillaAscent = new System.Collections.Generic.HashSet<string> {
		"Title", "Description", "and all previous modifiers", "Border", "IncrementButton",
		"DecrementButton", "CustomButton", "Reward", "CUSTOM_OPTIONS_BUTTON",
	};

	private static Sprite eyeOpen;
	private static Sprite eyeClosed;

	private static bool Fr => LocalizedText.CURRENT_LANGUAGE == LocalizedText.Language.French;

	internal static void Attach(BoardingPass pass) {
		var row = pass.GetComponent<BoardingPassIslandRow>() ?? pass.gameObject.AddComponent<BoardingPassIslandRow>();
		row.Build(pass);
		row.Refresh();
	}

	// =========================================================================
	// Construction
	// =========================================================================

	private void Build(BoardingPass boardingPass) {
		if (built || failed) return;
		pass = boardingPass;
		try {
			card = pass.transform.Find("BoardingPass") as RectTransform;
			var panel = card != null ? card.Find("Panel") : null;
			var ascent = panel != null ? panel.Find("Ascent") as RectTransform : null;
			if (card == null || panel == null || ascent == null) {
				failed = true;
				InjectionFailed = true;
				MorePeakPlugin.ModLogger.LogWarning(
					"[MorePeak] Boarding pass layout not recognised (BoardingPass/Panel/Ascent missing) — " +
					"island row not added. The settings cog still works.");
				return;
			}

			// 1. Grow the card and push header / footer elements outwards.
			targetHeight = card.sizeDelta.y + GROW;
			card.sizeDelta = new Vector2(card.sizeDelta.x, targetHeight);
			float dy = GROW / 2f;

			foreach (Transform t in panel) {
				if (!(t is RectTransform child)) continue;
				switch (child.name) {
					case "Ascent":
						child.anchoredPosition += new Vector2(0f, dy);
						break;
					case "BlueBot":
						child.anchoredPosition -= new Vector2(0f, dy);
						break;
					case "StartGameButton":
						child.sizeDelta += new Vector2(0f, GROW / 2f);
						break;
					case "BarCode":
					case "DottedLine":
						// Vertical decorations are rotated sprites: lengthen them.
						if (Mathf.Abs(Mathf.DeltaAngle(child.localEulerAngles.z, 90f)) < 10f ||
						    Mathf.Abs(Mathf.DeltaAngle(child.localEulerAngles.z, -90f)) < 10f) {
							child.sizeDelta += new Vector2(GROW, 0f);
						}
						break;
					default:
						// Only the game's own header elements: other mods' controls stay where they put them.
						if (VanillaHeader.Contains(child.name) && child.anchoredPosition.y > 50f) {
							child.anchoredPosition += new Vector2(0f, dy);
						}
						break;
				}
			}

			// 2. Clone the ascent block as the island block, right under it.
			var block = (RectTransform)Instantiate(ascent, panel);
			block.name = "MorePeakIsland";
			block.sizeDelta = new Vector2(ascent.sizeDelta.x, BLOCK_H);
			float ascentBottom = ascent.anchoredPosition.y - ascent.sizeDelta.y * ascent.pivot.y;
			block.anchoredPosition = new Vector2(ascent.anchoredPosition.x,
				ascentBottom - BLOCK_GAP - BLOCK_H * (1f - block.pivot.y));
			// Drop anything another mod added inside the ascent block (e.g. Leveling's warning).
			for (int i = block.childCount - 1; i >= 0; i--) {
				var extra = block.GetChild(i);
				if (!VanillaAscent.Contains(extra.name)) {
					MorePeakPlugin.LogVerbose($"Island row: removed non-vanilla child '{extra.name}' from the cloned ascent block.");
					DestroyImmediate(extra.gameObject);
				}
			}

			var bg = block.GetComponent<Image>();
			if (bg != null) bg.color = new Color(Blue.r, Blue.g, Blue.b, 0.12f);

			SetActive(block, "and all previous modifiers", false);
			SetActive(block, "Reward", false);
			SetActive(block, "CUSTOM_OPTIONS_BUTTON", false);

			float top = BLOCK_H / 2f;

			title = block.Find("Title")?.GetComponent<TMP_Text>();
			if (title != null) {
				title.enableAutoSizing = true;
				title.fontSizeMax = title.fontSize;
				title.fontSizeMin = 24f;
			}

			roundedSprite = panel.GetComponent<Image>()?.sprite;

			desc = block.Find("Description")?.GetComponent<TMP_Text>();
			if (desc != null) {
				var r = desc.rectTransform;
				// Leave room on the right for the eye button.
				r.sizeDelta = new Vector2(block.sizeDelta.x - 2f * r.anchoredPosition.x - 70f, 84f);
				r.anchoredPosition = new Vector2(r.anchoredPosition.x, -(80f + 42f));
				desc.richText = true;
				desc.enableAutoSizing = true;
				desc.fontSizeMax = 26f;
				desc.fontSizeMin = 16f;
			}

			var border = block.Find("Border") as RectTransform;
			if (border != null) border.anchoredPosition = new Vector2(border.anchoredPosition.x, top - 75f);

			prevButton = PrepareButton(block, "DecrementButton", top, rotateArrow: true);
			nextButton = PrepareButton(block, "IncrementButton", top, rotateArrow: true);
			pencilButton = PrepareButton(block, "CustomButton", top, rotateArrow: false);

			if (prevButton != null) prevButton.onClick.AddListener(() => OnCycle(-1));
			if (nextButton != null) nextButton.onClick.AddListener(() => OnCycle(+1));
			if (pencilButton != null) {
				// The purple "custom run" pencil becomes a blue pencil opening the picker.
				var anim = pencilButton.GetComponent<Animator>();
				if (anim != null) anim.enabled = false;
				var img = pencilButton.GetComponent<Image>();
				if (img != null) img.color = Blue;
				pencilButton.onClick.AddListener(OpenPicker);

				// Eye toggle: a smaller copy of the pencil, bottom-right of the block.
				var eyeRt = (RectTransform)Instantiate(pencilButton.transform, block);
				eyeRt.name = "MorePeakEye";
				eyeRt.sizeDelta = new Vector2(52f, 52f);
				eyeRt.anchoredPosition = new Vector2(((RectTransform)pencilButton.transform).anchoredPosition.x, -top + 14f + 26f);
				eyeButton = eyeRt.GetComponent<Button>();
				eyeButton.onClick = new Button.ButtonClickedEvent();
				eyeButton.onClick.AddListener(OnToggleEye);
				eyeIcon = eyeRt.Find("Image")?.GetComponent<Image>();
				if (eyeIcon != null) ((RectTransform)eyeIcon.transform).sizeDelta = new Vector2(32f, 32f);
			}

			destination = panel.Find("To (1)")?.GetComponent<TMP_Text>();
			if (destination != null) {
				// Codes can be up to 6 characters (ST?V+H, DLY-1): shrink instead of overflowing.
				destination.enableAutoSizing = true;
				destinationSize = destination.fontSize;
				destination.fontSizeMax = destinationSize;
				destination.fontSizeMin = Mathf.Min(14f, destinationSize);
			}

			built = true;
			MorePeakPlugin.ModLogger.LogInfo("[MorePeak] Island row added to the boarding pass.");
		} catch (Exception ex) {
			failed = true;
			InjectionFailed = true;
			MorePeakPlugin.ModLogger.LogError($"[MorePeak] Failed to build the boarding-pass island row: {ex}");
		}
	}

	private static Button PrepareButton(Transform block, string name, float top, bool rotateArrow) {
		var rt = block.Find(name) as RectTransform;
		if (rt == null) return null;
		rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, top - 49f);
		var button = rt.GetComponent<Button>();
		if (button == null) return null;
		// Drop any listener copied from the original (the game's run-time listeners
		// are not cloned, but serialized ones would be).
		button.onClick = new Button.ButtonClickedEvent();
		button.interactable = true;
		if (rotateArrow) {
			// The ascent arrows point diagonally (↙ ↗); turn them into ← →.
			var icon = rt.Find("Image");
			if (icon != null) icon.localEulerAngles += new Vector3(0f, 0f, -45f);
		}
		return button;
	}

	private static void SetActive(Transform parent, string name, bool active) {
		var t = parent.Find(name);
		if (t != null) t.gameObject.SetActive(active);
	}

	// =========================================================================
	// Behaviour
	// =========================================================================

	private static bool IsClient => NetCode.Session.InRoom && !NetCode.Session.IsHost;

	private void OnCycle(int direction) {
		if (IsClient) return;
		IslandSelection.Cycle(direction);
		Refresh();
	}

	private void OpenPicker() {
		if (IsClient || pass == null) return;
		IslandPickerWindow.Open(pass, title != null ? title.font : null, roundedSprite, Refresh);
	}

	private void OnToggleEye() {
		MorePeakPlugin.showDailyBiomesConfig.Value = !MorePeakPlugin.showDailyBiomesConfig.Value;
		Refresh();
	}

	internal void Refresh() {
		if (!built) return;
		try {
			bool reveal = MorePeakPlugin.showDailyBiomesConfig.Value;

			if (IsClient) {
				SetText(title, Fr ? "ÎLE : CHOISIE PAR L'HÔTE" : "ISLAND: HOST'S CHOICE");
				SetText(desc, Fr ? "Seul l'hôte choisit l'île." : "Only the host picks the island.");
				SetText(destination, "???\n");
				if (prevButton != null) prevButton.interactable = false;
				if (nextButton != null) nextButton.interactable = false;
				if (pencilButton != null) pencilButton.interactable = false;
				if (eyeButton != null) eyeButton.gameObject.SetActive(false);
				return;
			}

			var view = IslandSelection.Describe(reveal);
			SetText(title, (Fr ? "ÎLE : " : "ISLAND: ") + view.Title);
			string body = string.IsNullOrEmpty(view.BiomeLine) ? view.Description : view.Description + "\n" + view.BiomeLine;
			string other = Compat.ModCompat.ConflictingIslandPicker;
			if (other != null) {
				// Another island picker is installed: the two override each other.
				body = "<color=#B0303F>" + (Fr
					? $"{other} aussi installé : les deux choisissent l'île, gardez-en un seul."
					: $"{other} is also installed: both pick the island, keep only one.") + "</color>\n" + body;
			}
			SetText(desc, body);
			// The field's box reaches the dashed separator: a 6-char code (ST?S+H) touched it.
			if (destination != null && destinationSize > 0f) {
				int len = view.DestinationCode?.Length ?? 0;
				destination.fontSizeMax = len > 4 ? destinationSize * 4.5f / len : destinationSize;
			}
			SetText(destination, view.DestinationCode + "\n");
			if (prevButton != null) prevButton.interactable = true;
			if (nextButton != null) nextButton.interactable = true;
			if (pencilButton != null) pencilButton.interactable = true;

			if (eyeButton != null) {
				eyeButton.gameObject.SetActive(view.Mode == IslandMode.Daily);
				if (eyeIcon != null) {
					eyeIcon.sprite = reveal ? EyeSprite(open: true) : EyeSprite(open: false);
					eyeIcon.color = Color.white;
					eyeIcon.preserveAspect = true;
				}
			}
		} catch (Exception ex) {
			MorePeakPlugin.ModLogger.LogError($"[MorePeak] Failed to refresh the island row: {ex}");
		}
	}

	private static void SetText(TMP_Text text, string value) {
		if (text != null) text.text = value;
	}

	private void LateUpdate() {
		// The boarding pass animator could reset the card size; keep our height.
		if (built && card != null && Mathf.Abs(card.sizeDelta.y - targetHeight) > 0.5f) {
			card.sizeDelta = new Vector2(card.sizeDelta.x, targetHeight);
		}
	}

	// =========================================================================
	// Eye icon (drawn procedurally: no extra asset to ship)
	// =========================================================================

	internal static Sprite EyeSprite(bool open) {
		if (open) return eyeOpen ??= DrawEye(slashed: false);
		return eyeClosed ??= DrawEye(slashed: true);
	}

	private static Sprite DrawEye(bool slashed) {
		const int S = 64;
		var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
		var pixels = new Color32[S * S];
		var on = new Color32(255, 255, 255, 255);
		var off = new Color32(255, 255, 255, 0);

		for (int y = 0; y < S; y++) {
			for (int x = 0; x < S; x++) {
				float u = (x + 0.5f) / S * 2f - 1f;
				float v = (y + 0.5f) / S * 2f - 1f;
				float lens = 0.55f * (1f - u * u);
				bool inside = Mathf.Abs(u) <= 0.95f && Mathf.Abs(v) <= lens;
				bool outline = inside && Mathf.Abs(v) >= lens - 0.15f;
				bool pupil = u * u + v * v <= 0.26f * 0.26f;
				bool fill = outline || pupil;

				if (slashed) {
					float d = Mathf.Abs(u - v) / 1.4142f;
					bool line = d < 0.08f && Mathf.Abs(u) < 0.85f;
					bool gap = d < 0.18f && Mathf.Abs(u) < 0.9f;
					if (gap) fill = false;
					if (line) fill = true;
				}
				pixels[y * S + x] = fill ? on : off;
			}
		}
		tex.SetPixels32(pixels);
		tex.Apply();
		return Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
	}

	// =========================================================================
	// Harmony hook
	// =========================================================================

	[HarmonyPatch(typeof(BoardingPass), "OnOpen")]
	static class BoardingPass_OnOpen_IslandRow_Patch {
		static void Postfix(BoardingPass __instance) {
			try {
				Attach(__instance);
			} catch (Exception ex) {
				MorePeakPlugin.ModLogger.LogError($"[MorePeak] Island row hook failed: {ex}");
			}
		}
	}
}
