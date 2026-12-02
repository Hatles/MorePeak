using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Zorro.Core;

namespace MorePeak.Diagnostics;

/// <summary>
/// Diagnostic dumps used to design the UI integration (boarding pass, custom-run
/// window, settings menu) and the per-biome level selection.
///
/// Only active when VerboseLogging is enabled. Each dump runs once per session and
/// is written to <c>BepInEx/MorePeak-dump/&lt;label&gt;.txt</c>; a one-line summary
/// goes to the BepInEx log.
/// </summary>
internal static class UIDump {
	private const int MAX_DEPTH = 20;
	private const int MAX_NODES = 4000;

	private static readonly HashSet<string> done = new HashSet<string>();

	private static bool Enabled => MorePeakPlugin.verboseLoggingConfig?.Value == true;

	private static string DumpDir => Path.Combine(Paths.BepInExRootPath, "MorePeak-dump");

	// =========================================================================
	// Entry points
	// =========================================================================

	/// <summary>Lists every level with its biome ID and baked biome composition.</summary>
	internal static void DumpLevels() {
		if (!Enabled || !done.Add("levels")) return;
		try {
			var sb = new StringBuilder();
			var baker = SingletonAsset<MapBaker>.Instance;
			if (baker == null) {
				sb.AppendLine("MapBaker instance is null.");
			} else {
				int scenes = baker.ScenePaths?.Length ?? 0;
				int ids = baker.BiomeIDs?.Count ?? 0;
				int baked = baker.selectedBiomes?.Count ?? 0;
				sb.AppendLine($"ScenePaths={scenes}  BiomeIDs={ids}  selectedBiomes={baked}");
				sb.AppendLine("index | scene | biomeID | selectedBiomes (types / variants) | scenePath");
				int rows = Math.Max(scenes, Math.Max(ids, baked));
				for (int i = 0; i < rows; i++) {
					string path = i < scenes ? baker.ScenePaths[i] : "";
					string scene = string.IsNullOrEmpty(path) ? "" : Path.GetFileNameWithoutExtension(path);
					string biomeId = i < ids ? baker.BiomeIDs[i] : "";
					string bakedStr = "";
					if (i < baked && baker.selectedBiomes[i] != null) {
						var r = baker.selectedBiomes[i];
						bakedStr = string.Join(",", r.biomeTypes ?? new List<Biome.BiomeType>()) +
						           " / " + string.Join(",", r.variantNames ?? new List<string>());
					}
					sb.AppendLine($"{i} | {scene} | {biomeId} | {bakedStr} | {path}");
				}
			}

			try {
				var service = GameHandler.GetService<NextLevelService>();
				if (service != null && service.Data.IsSome) {
					sb.AppendLine($"Today's CurrentLevelIndex={service.Data.Value.CurrentLevelIndex} " +
					              $"(debugOffset={NextLevelService.debugLevelIndexOffset})");
				} else {
					sb.AppendLine("NextLevelService data not available yet.");
				}
			} catch (Exception ex) {
				sb.AppendLine($"NextLevelService read failed: {ex.Message}");
			}

			sb.AppendLine();
			sb.AppendLine("Biome.BiomeType values: " + string.Join(", ", Enum.GetNames(typeof(Biome.BiomeType))));
			Write("levels", sb.ToString());
		} catch (Exception ex) {
			MorePeakPlugin.ModLogger.LogError($"[MorePeak] Level dump failed: {ex}");
		}
	}

	/// <summary>Dumps the full transform/component tree under <paramref name="root"/>.</summary>
	internal static void DumpHierarchy(string label, Transform root) {
		if (!Enabled || root == null || !done.Add(label)) return;
		try {
			var sb = new StringBuilder();
			sb.AppendLine($"Path: {GetPath(root)}");
			sb.AppendLine($"Screen: {Screen.width}x{Screen.height}");
			var canvas = root.GetComponentInParent<Canvas>();
			if (canvas != null) {
				var scaler = canvas.rootCanvas.GetComponent<CanvasScaler>();
				sb.AppendLine($"Root canvas: '{canvas.rootCanvas.name}' renderMode={canvas.rootCanvas.renderMode} " +
				              $"scale={canvas.rootCanvas.scaleFactor}" +
				              (scaler != null ? $" scaler={scaler.uiScaleMode} ref={scaler.referenceResolution}" : ""));
			}
			sb.AppendLine();
			int count = 0;
			AppendNode(sb, root, 0, ref count);
			if (count >= MAX_NODES) sb.AppendLine($"... truncated at {MAX_NODES} nodes");
			Write(label, sb.ToString());
		} catch (Exception ex) {
			MorePeakPlugin.ModLogger.LogError($"[MorePeak] Hierarchy dump '{label}' failed: {ex}");
		}
	}

	// =========================================================================
	// Formatting
	// =========================================================================

	private static void AppendNode(StringBuilder sb, Transform t, int depth, ref int count) {
		if (count++ >= MAX_NODES) return;
		string indent = new string(' ', depth * 2);
		var go = t.gameObject;

		sb.Append(indent).Append(go.activeSelf ? "+ " : "- ").Append(go.name);

		var comps = go.GetComponents<Component>();
		var names = new List<string>();
		foreach (var c in comps) {
			if (c == null) { names.Add("<missing>"); continue; }
			if (c is Transform) continue;
			names.Add(c.GetType().Name);
		}
		if (names.Count > 0) sb.Append("  [").Append(string.Join(", ", names)).Append(']');
		sb.AppendLine();

		string detail = indent + "    ";
		if (t is RectTransform rt) {
			sb.Append(detail).AppendLine(
				$"rect: aMin={rt.anchorMin} aMax={rt.anchorMax} pivot={rt.pivot} " +
				$"pos={rt.anchoredPosition} size={rt.sizeDelta}");
		}
		foreach (var c in comps) {
			switch (c) {
				case TMP_Text tmp:
					sb.Append(detail).AppendLine(
						$"text: \"{Truncate(tmp.text)}\" font={tmp.font?.name} size={tmp.fontSize} " +
						$"color={tmp.color} align={tmp.alignment}");
					break;
				case Image img:
					sb.Append(detail).AppendLine(
						$"image: sprite={img.sprite?.name} color={img.color} type={img.type} raycast={img.raycastTarget}");
					break;
				case Selectable sel:
					sb.Append(detail).AppendLine($"selectable: interactable={sel.interactable} transition={sel.transition}");
					break;
				case LayoutGroup lg:
					sb.Append(detail).AppendLine($"layout: padding={lg.padding} align={lg.childAlignment}" +
					                             (lg is HorizontalOrVerticalLayoutGroup hv ? $" spacing={hv.spacing}" : ""));
					break;
			}
		}

		if (depth >= MAX_DEPTH) {
			if (t.childCount > 0) sb.Append(detail).AppendLine($"... {t.childCount} children (max depth)");
			return;
		}
		for (int i = 0; i < t.childCount; i++) AppendNode(sb, t.GetChild(i), depth + 1, ref count);
	}

	private static string Truncate(string s) {
		if (string.IsNullOrEmpty(s)) return "";
		s = s.Replace("\n", "\\n");
		return s.Length > 80 ? s.Substring(0, 80) + "..." : s;
	}

	private static string GetPath(Transform t) {
		var parts = new List<string>();
		for (var cur = t; cur != null; cur = cur.parent) parts.Insert(0, cur.name);
		return t.gameObject.scene.name + ":/" + string.Join("/", parts);
	}

	private static void Write(string label, string content) {
		Directory.CreateDirectory(DumpDir);
		string file = Path.Combine(DumpDir, label + ".txt");
		File.WriteAllText(file, content);
		MorePeakPlugin.ModLogger.LogInfo($"[MorePeak] Diagnostic dump '{label}' written to {file}");
	}

	// =========================================================================
	// Harmony triggers
	// =========================================================================

	[HarmonyPatch(typeof(BoardingPass), "OnOpen")]
	static class BoardingPass_OnOpen_Patch {
		static void Postfix(BoardingPass __instance) {
			DumpLevels();
			DumpHierarchy("boarding-pass", __instance.transform);
			if (__instance.customOptionsWindow != null) {
				// Dumped here too, in case the window is never opened in this session.
				DumpHierarchy("custom-options-window", __instance.customOptionsWindow.transform);
			}
			if (Enabled && done.Add("todays-biomes")) {
				foreach (var tb in UnityEngine.Object.FindObjectsByType<TodaysBiomes>(
					         FindObjectsInactive.Include, FindObjectsSortMode.None)) {
					done.Remove("todays-biomes-tree");
					DumpHierarchy("todays-biomes-tree", tb.transform);
				}
			}
		}
	}

	// Targeted by name: PauseMenuSettingsMenuPage derives from Zorro.UI.UIPage, and
	// referencing it statically would require an extra assembly reference.
	[HarmonyPatch]
	static class PauseMenuSettingsMenuPage_Start_Patch {
		static System.Reflection.MethodBase TargetMethod() =>
			AccessTools.Method(AccessTools.TypeByName("PauseMenuSettingsMenuPage"), "Start");

		static void Postfix(MonoBehaviour __instance) {
			DumpHierarchy("pause-settings-page", __instance.transform);
			// Parent holds the sibling pages (main, controls, accolades...).
			if (__instance.transform.parent != null) {
				DumpHierarchy("pause-menu-pages", __instance.transform.parent);
			}
		}
	}

	[HarmonyPatch(typeof(SharedSettingsMenu), "OnEnable")]
	static class SharedSettingsMenu_OnEnable_Patch {
		static void Postfix(SharedSettingsMenu __instance) {
			DumpHierarchy("shared-settings-menu", __instance.transform);
		}
	}
}
