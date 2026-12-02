using System;
using HarmonyLib;
using MorePeak.Selection;
using Peak.Network;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MorePeak.UI;

/// <summary>
/// Mirrors the island setting in the Custom Run window (EXPEDITION panel), right
/// under the mini-run options. Same setting as the boarding pass: clicking the blue
/// button cycles the mode. It does not touch RunSettings (the island choice never
/// makes a run "custom").
/// </summary>
internal static class CustomOptionsIslandRow {
	private const string ROW_NAME = "Option_MorePeakIsland";

	private static bool Fr => LocalizedText.CURRENT_LANGUAGE == LocalizedText.Language.French;

	private static TMP_Text buttonLabel;
	private static TMP_Text hint;
	private static Button button;
	private static Button pickerButton;

	/// <summary>The game's pencil icon (boarding pass "custom run" button), or null.</summary>
	private static Sprite PencilSprite() {
		try {
			var custom = GUIManager.instance?.boardingPass?.customRunButton;
			return custom != null ? custom.transform.Find("Image")?.GetComponent<Image>()?.sprite : null;
		} catch {
			return null;
		}
	}

	private static void Ensure(CustomOptionsWindow window) {
		var list = FindExpeditionList(window.transform);
		if (list == null) {
			MorePeakPlugin.LogVerbose("Custom options window: EXPEDITION list not found, island row skipped.");
			return;
		}
		if (list.Find(ROW_NAME) != null) return;

		var template = list.Find("Option_MiniRun");
		if (template == null) return;

		var row = Instantiate(template, list);
		row.name = ROW_NAME;
		row.gameObject.SetActive(true);

		// Strip the game's option logic: it would drive RunSettings.MiniRun.
		foreach (var c in row.GetComponentsInChildren<CustomOptionBase>(true)) UnityEngine.Object.DestroyImmediate(c);
		foreach (var c in row.GetComponentsInChildren<CustomOptionButtonHelper>(true)) UnityEngine.Object.DestroyImmediate(c);
		foreach (var c in row.GetComponentsInChildren<CustomOptionTooltip>(true)) UnityEngine.Object.DestroyImmediate(c);
		foreach (var c in row.GetComponentsInChildren<LocalizedText>(true)) UnityEngine.Object.DestroyImmediate(c);

		// Place it after the last mini-run option.
		var after = list.Find("Option_MiniRunBiome") ?? template;
		row.SetSiblingIndex(after.GetSiblingIndex() + 1);

		var title = row.Find("Title")?.GetComponent<TMP_Text>();
		if (title != null) title.text = Fr ? "ÎLE (MOREPEAK)" : "ISLAND (MOREPEAK)";

		button = row.Find("Button")?.GetComponent<Button>();
		buttonLabel = row.Find("Button")?.GetComponentInChildren<TMP_Text>(true);
		if (buttonLabel != null) {
			buttonLabel.enableAutoSizing = true;
			buttonLabel.fontSizeMax = buttonLabel.fontSize;
			buttonLabel.fontSizeMin = 10f;
		}
		if (button != null) {
			button.onClick = new Button.ButtonClickedEvent();
			button.onClick.AddListener(() => {
				if (NetCode.Session.InRoom && !NetCode.Session.IsHost) return;
				IslandSelection.Cycle(+1);
				Refresh();
			});
		}

		// Pencil button left of the value: opens the island picker.
		if (button != null) {
			var btnRt = (RectTransform)button.transform;
			var pencilRt = (RectTransform)UnityEngine.Object.Instantiate(btnRt, btnRt.parent);
			pencilRt.name = "PickerButton";
			pencilRt.sizeDelta = new Vector2(btnRt.sizeDelta.y, btnRt.sizeDelta.y);
			pencilRt.anchoredPosition = btnRt.anchoredPosition - new Vector2(btnRt.sizeDelta.x + 8f, 0f);
			foreach (var t in pencilRt.GetComponentsInChildren<TMP_Text>(true)) UnityEngine.Object.Destroy(t.gameObject);

			var icon = new GameObject("Icon", typeof(RectTransform)).GetComponent<RectTransform>();
			icon.SetParent(pencilRt, false);
			icon.anchorMin = Vector2.zero; icon.anchorMax = Vector2.one;
			icon.offsetMin = new Vector2(4f, 4f); icon.offsetMax = new Vector2(-4f, -4f);
			var iconImg = icon.gameObject.AddComponent<Image>();
			iconImg.sprite = PencilSprite();
			iconImg.preserveAspect = true;
			iconImg.raycastTarget = false;

			pickerButton = pencilRt.GetComponent<Button>();
			pickerButton.onClick = new Button.ButtonClickedEvent();
			var font = title != null ? title.font : null;
			var rounded = button.GetComponent<Image>()?.sprite;
			pickerButton.onClick.AddListener(() => {
				if (NetCode.Session.InRoom && !NetCode.Session.IsHost) return;
				IslandPickerWindow.Open(window, font, rounded, Refresh);
			});
		}

		// Small hint line under the row (code + number of islands).
		if (title != null) {
			var hintGo = UnityEngine.Object.Instantiate(title.gameObject, list);
			hintGo.name = ROW_NAME + "_Hint";
			hintGo.transform.SetSiblingIndex(row.GetSiblingIndex() + 1);
			hint = hintGo.GetComponent<TMP_Text>();
			hint.fontSize = Mathf.Max(12f, title.fontSize * 0.7f);
			var le = hintGo.GetComponent<LayoutElement>() ?? hintGo.AddComponent<LayoutElement>();
			le.preferredHeight = 22f;
		}

		MorePeakPlugin.ModLogger.LogInfo("[MorePeak] Island row added to the custom run window.");
	}

	private static Transform FindExpeditionList(Transform root) {
		foreach (var t in root.GetComponentsInChildren<Transform>(true)) {
			if (t.name == "Custom_Panel_Expedition") return t.Find("List");
		}
		return null;
	}

	private static Transform Instantiate(Transform t, Transform parent) => UnityEngine.Object.Instantiate(t, parent);

	internal static void Refresh() {
		try {
			bool client = NetCode.Session.InRoom && !NetCode.Session.IsHost;
			var view = IslandSelection.Describe(MorePeakPlugin.showDailyBiomesConfig.Value);
			if (buttonLabel != null) buttonLabel.text = client ? (Fr ? "HÔTE" : "HOST") : view.Title;
			if (button != null) button.interactable = !client;
			if (pickerButton != null) pickerButton.interactable = !client;
			if (hint != null) {
				hint.text = client
					? (Fr ? "Choisie par l'hôte." : "Picked by the host.")
					: $"{view.DestinationCode} · " + (Fr ? "même réglage que la carte d'embarquement" : "same setting as the boarding pass");
			}
		} catch (Exception ex) {
			MorePeakPlugin.ModLogger.LogError($"[MorePeak] Failed to refresh the custom-run island row: {ex}");
		}
	}

	[HarmonyPatch(typeof(CustomOptionsWindow), "OnOpen")]
	static class CustomOptionsWindow_OnOpen_Patch {
		static void Postfix(CustomOptionsWindow __instance) {
			try {
				Ensure(__instance);
				Refresh();
			} catch (Exception ex) {
				MorePeakPlugin.ModLogger.LogError($"[MorePeak] Custom-run island row hook failed: {ex}");
			}
		}
	}
}
