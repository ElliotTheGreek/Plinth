#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using FlowDot.VR.UI.Icons;
using FlowDot.VR.UI.Palm;
using FlowDot.VR.UI.Theme;

namespace FlowDot.VR.UI.Palm.EditorOnly
{
    /// <summary>
    /// One-shot palm menu UI builder. Run via menu: FlowDot/Build Palm Menu MVP.
    /// Targets the active scene's "Spatial Panel Scroll" canvas (the live one
    /// inside Hand Menu Setup MR Template Variant), wipes any existing
    /// children, and lays out a minimal MVP that follows the MR Template
    /// pattern (horizontal button strip at the bottom):
    ///
    ///   ┌────────────────────────────────────┐
    ///   │ TopStrip (60px, top)               │
    ///   ├────────────────────────────────────┤
    ///   │                                    │
    ///   │  Body (tab content + per-tab       │
    ///   │  Spawn button in top-right)        │
    ///   │                                    │
    ///   ├────────────────────────────────────┤
    ///   │ ⌂ 🔍 ≡ ✦ 🍳 🧩 📚 👥 📊 $ ⋯       │  ← Footer rail (64px)
    ///   └────────────────────────────────────┘
    ///
    /// Wires a FlowDotPalmMenu component, default Dashboard + Agent tabs,
    /// references the palette + icon library assets, and creates a rail button
    /// prefab.
    /// </summary>
    public static class BuildPalmMenuMVP
    {
        const string PalmCanvasName = "Spatial Panel Scroll";
        const string HandMenuRootName = "Hand Menu Setup MR Template Variant";

        const string PaletteAssetPath = "Assets/Art/Palette/FlowDotPalette.asset";
        const string IconLibraryAssetPath = "Assets/Art/Icons/MinimalIconLibrary.asset";
        const string RailButtonPrefabPath = "Assets/Prefabs/UI/PalmRailButton.prefab";

        // Phase 2a superseded the palm-menu MVP layout with the
        // FlowDotPanelController bottom-bar nav. The auto-builder was racing
        // the new layout: any time Spatial Panel Scroll briefly had zero
        // children (eg. after a domain reload during in-progress wiring) it
        // rebuilt the OLD top-strip + footer-rail + tab body and the two
        // layouts then coexisted. The MenuItem path stays for forensics —
        // the auto path is gone.

        [MenuItem("FlowDot/Build Palm Menu MVP")]
        public static void Build()
        {
            var palette = AssetDatabase.LoadAssetAtPath<FlowDotPalette>(PaletteAssetPath);
            var library = AssetDatabase.LoadAssetAtPath<MinimalIconLibrary>(IconLibraryAssetPath);
            if (palette == null || library == null)
            {
                Debug.LogError("BuildPalmMenuMVP: palette or icon library not found. Run Phase A foundations first.");
                return;
            }

            var canvasGo = FindLivePalmCanvas();
            if (canvasGo == null)
            {
                Debug.LogError("BuildPalmMenuMVP: live Spatial Panel Scroll not found.");
                return;
            }

            // 1) Ensure rail button prefab exists.
            var railButtonPrefab = EnsureRailButtonPrefab(palette, library);

            // 2) Wipe children of the canvas (start clean).
            for (int i = canvasGo.transform.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(canvasGo.transform.GetChild(i).gameObject);
            }

            // 3) Background panel (so the canvas shows as a card on passthrough).
            var bgImage = canvasGo.GetComponent<Image>() ?? canvasGo.AddComponent<Image>();
            bgImage.color = new Color(palette.panelDark.r, palette.panelDark.g, palette.panelDark.b, 0.92f);

            var canvasRt = canvasGo.GetComponent<RectTransform>();
            // Canvas is 360x640; build relative to that.

            // 4) Top strip
            var topStrip = NewUIChild(canvasGo, "TopStrip");
            var topRt = topStrip.GetComponent<RectTransform>();
            SetAnchors(topRt, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -60), new Vector2(0, 0));
            var topBg = topStrip.AddComponent<Image>();
            topBg.color = new Color(palette.primary900.r, palette.primary900.g, palette.primary900.b, 1f);

            var avatarLabel = NewTMP(topStrip, "AvatarLabel", "Sign in",
                new Vector2(0, 0), new Vector2(0.5f, 1), new Vector2(8, 8), new Vector2(-4, -8),
                palette.textPrimary, 16, TextAlignmentOptions.MidlineLeft);
            var creditsLabel = NewTMP(topStrip, "CreditsLabel", "—",
                new Vector2(0.5f, 0), new Vector2(0.8f, 1), new Vector2(4, 8), new Vector2(-4, -8),
                palette.textMuted, 14, TextAlignmentOptions.Midline);
            var tierLabel = NewTMP(topStrip, "TierLabel", "Capable",
                new Vector2(0.8f, 0), new Vector2(1, 1), new Vector2(4, 8), new Vector2(-8, -8),
                palette.primary300, 14, TextAlignmentOptions.MidlineRight);

            // 5) Footer rail (horizontal, bottom edge — MR Template style)
            var rail = NewUIChild(canvasGo, "FooterRail");
            var railRt = rail.GetComponent<RectTransform>();
            SetAnchors(railRt, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 64));
            var railBg = rail.AddComponent<Image>();
            railBg.color = new Color(palette.primary950.r, palette.primary950.g, palette.primary950.b, 1f);
            var hlg = rail.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(6, 6, 8, 8);
            hlg.spacing = 2;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            // 6) Body container (between top strip and footer rail)
            var body = NewUIChild(canvasGo, "Body");
            var bodyRt = body.GetComponent<RectTransform>();
            SetAnchors(bodyRt, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, 64), new Vector2(0, -60));

            // 7) Default tab — Dashboard / Quick Controls (real interactive buttons)
            var dashboardTab = NewUIChild(body, "DashboardTab");
            var dashRt = dashboardTab.GetComponent<RectTransform>();
            SetAnchors(dashRt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            NewTMP(dashboardTab, "Heading", "Quick Controls",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(12, -36), new Vector2(-12, -8),
                palette.textPrimary, 18, TextAlignmentOptions.MidlineLeft);

            // Two-column control grid in the dashboard tab body.
            var grid = NewUIChild(dashboardTab, "Grid");
            var gridRt = grid.GetComponent<RectTransform>();
            SetAnchors(gridRt, new Vector2(0, 0), new Vector2(1, 1), new Vector2(8, 8), new Vector2(-8, -44));
            var gridLayout = grid.AddComponent<GridLayoutGroup>();
            gridLayout.padding = new RectOffset(4, 4, 4, 4);
            gridLayout.spacing = new Vector2(6, 6);
            gridLayout.cellSize = new Vector2(140, 56);
            gridLayout.childAlignment = TextAnchor.UpperLeft;

            var panicBtn  = NewSimpleButton(grid, "PanicButton",  "Panic stop", palette.error,    Color.white);
            var recallBtn = NewSimpleButton(grid, "RecallButton", "Recall all", palette.primary600, Color.white);
            var voiceBtn  = NewSimpleButton(grid, "VoiceButton",  "Voice: Push-to-talk", palette.primary800, palette.textPrimary);
            var themeBtn  = NewSimpleButton(grid, "ThemeButton",  "Theme: Dark",  palette.primary800, palette.textPrimary);

            // Wire QuickControlsTab component
            var qc = dashboardTab.AddComponent<QuickControlsTab>();
            qc.panicButton  = panicBtn;
            qc.recallButton = recallBtn;
            qc.voiceButton  = voiceBtn;
            qc.themeButton  = themeBtn;
            qc.voiceLabel = voiceBtn.GetComponentInChildren<TMP_Text>();
            qc.themeLabel = themeBtn.GetComponentInChildren<TMP_Text>();

            // 8) Agent tab (hidden by default)
            var agentTab = NewUIChild(body, "AgentTab");
            var agentRt = agentTab.GetComponent<RectTransform>();
            SetAnchors(agentRt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            NewTMP(agentTab, "Heading", "Agent",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(12, -36), new Vector2(-12, -8),
                palette.textPrimary, 18, TextAlignmentOptions.MidlineLeft);
            NewTMP(agentTab, "Body", "Mini chat preview\n(expand spawns full chat panel)",
                new Vector2(0, 0), new Vector2(1, 1), new Vector2(12, 12), new Vector2(-12, -44),
                palette.textMuted, 14, TextAlignmentOptions.TopLeft);
            agentTab.SetActive(false);

            // 9) Spawn CTA — sits inside the body (top-right of active tab)
            //    rather than as a separate footer row, since the footer is the rail.
            var cta = NewUIChild(body, "SpawnCTA");
            var ctaRt = cta.GetComponent<RectTransform>();
            SetAnchors(ctaRt, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-92, -32), new Vector2(-8, -8));
            var ctaImg = cta.AddComponent<Image>();
            ctaImg.color = palette.primary600;
            var ctaBtn = cta.AddComponent<Button>();
            var ctaLabel = NewTMP(cta, "Label", "Open >",
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                Color.white, 14, TextAlignmentOptions.Center);

            // 10) Pre-populate rail at edit time (preview).
            //     Runtime FlowDotPalmMenu.OnEnable will clear & rebuild from
            //     NavConfigService, so this is purely for Scene-view preview.
            string[] previewRail = {
                "dashboard", "search", "workflows", "agent", "recipes",
                "apps", "knowledge", "teams", "usage", "credits"
            };
            foreach (var name in previewRail)
            {
                var btnGo = (GameObject)PrefabUtility.InstantiatePrefab(railButtonPrefab, rail.transform);
                btnGo.name = $"Rail_{name}";
                var icon = btnGo.GetComponentInChildren<IconImage>();
                if (icon != null)
                {
                    icon.library = library;
                    icon.iconName = name;
                    icon.tint = palette.textPrimary;
                }
            }

            // 11) Wire FlowDotPalmMenu component
            var palmMenu = canvasGo.GetComponent<FlowDotPalmMenu>() ?? canvasGo.AddComponent<FlowDotPalmMenu>();
            palmMenu.library = library;
            palmMenu.palette = palette;
            palmMenu.railContainer = rail.GetComponent<RectTransform>();
            palmMenu.railButtonPrefab = railButtonPrefab.GetComponent<Button>();
            palmMenu.bodyContainer = body.GetComponent<RectTransform>();
            palmMenu.tabs.Clear();
            palmMenu.tabs.Add(new FlowDotPalmMenu.NamedTab { name = "dashboard", root = dashboardTab });
            palmMenu.tabs.Add(new FlowDotPalmMenu.NamedTab { name = "agent",     root = agentTab });
            palmMenu.accountLabel = avatarLabel;
            palmMenu.creditsLabel = creditsLabel;
            palmMenu.tierLabel = tierLabel;
            palmMenu.spawnCtaButton = ctaBtn;
            palmMenu.spawnCtaLabel = ctaLabel;

            // 11) Mark dirty + save scene.
            EditorUtility.SetDirty(canvasGo);
            EditorUtility.SetDirty(palmMenu);
            EditorSceneManager.MarkSceneDirty(canvasGo.scene);
            EditorSceneManager.SaveScene(canvasGo.scene);

            Debug.Log("BuildPalmMenuMVP: palm menu MVP wired. Rail will populate at runtime via FlowDotPalmMenu.OnEnable.");
            Selection.activeGameObject = canvasGo;
            EditorGUIUtility.PingObject(canvasGo);
        }

        static GameObject FindLivePalmCanvas()
        {
            // Find the active (non-backup) Hand Menu Setup. The backup has "(Backup" in its name.
            var roots = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().GetRootGameObjects();
            foreach (var root in roots)
            {
                var found = FindLiveCanvasRecursive(root.transform);
                if (found != null) return found;
            }
            return null;
        }

        static GameObject FindLiveCanvasRecursive(Transform t)
        {
            // Skip subtrees rooted at a backup
            if (t.name.Contains("Backup")) return null;
            if (t.name == PalmCanvasName) return t.gameObject;
            for (int i = 0; i < t.childCount; i++)
            {
                var hit = FindLiveCanvasRecursive(t.GetChild(i));
                if (hit != null) return hit;
            }
            return null;
        }

        static GameObject EnsureRailButtonPrefab(FlowDotPalette palette, MinimalIconLibrary library)
        {
            EnsureFolder("Assets/Prefabs");
            EnsureFolder("Assets/Prefabs/UI");

            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(RailButtonPrefabPath);
            if (existing != null) return existing;

            // Build a transient GO, save as prefab, destroy the transient.
            var go = new GameObject("PalmRailButton", typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(40, 40);
            var img = go.AddComponent<Image>();
            img.color = new Color(palette.primary800.r, palette.primary800.g, palette.primary800.b, 0f); // hit area only
            img.raycastTarget = true;
            var btn = go.AddComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = new Color(1, 1, 1, 0);
            colors.highlightedColor = new Color(palette.primary600.r, palette.primary600.g, palette.primary600.b, 0.25f);
            colors.pressedColor = new Color(palette.primary700.r, palette.primary700.g, palette.primary700.b, 0.4f);
            btn.colors = colors;

            // Icon child
            var iconGo = new GameObject("Icon", typeof(RectTransform));
            iconGo.transform.SetParent(go.transform, false);
            var iconRt = iconGo.GetComponent<RectTransform>();
            SetAnchors(iconRt, new Vector2(0.1f, 0.1f), new Vector2(0.9f, 0.9f), Vector2.zero, Vector2.zero);
            var iconImage = iconGo.AddComponent<Image>();
            iconImage.color = palette.textPrimary;
            iconImage.raycastTarget = false;
            var iconImageDriver = iconGo.AddComponent<IconImage>();
            iconImageDriver.library = library;
            iconImageDriver.iconName = "agent"; // default

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, RailButtonPrefabPath);
            Object.DestroyImmediate(go);
            return prefab;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
            var name = System.IO.Path.GetFileName(path);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(name)) return;
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        static GameObject NewUIChild(GameObject parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent.transform, false);
            return go;
        }

        static TMP_Text NewTMP(GameObject parent, string name, string text,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax,
            Color color, float fontSize, TextAlignmentOptions align)
        {
            var go = NewUIChild(parent, name);
            var rt = go.GetComponent<RectTransform>();
            SetAnchors(rt, anchorMin, anchorMax, offsetMin, offsetMax);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.color = color;
            tmp.fontSize = fontSize;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        static Button NewSimpleButton(GameObject parent, string name, string label, Color bg, Color fg)
        {
            var go = NewUIChild(parent, name);
            var img = go.AddComponent<Image>();
            img.color = bg;
            var btn = go.AddComponent<Button>();
            NewTMP(go, "Label", label,
                Vector2.zero, Vector2.one, new Vector2(6, 4), new Vector2(-6, -4),
                fg, 12, TextAlignmentOptions.Center);
            return btn;
        }

        static void SetAnchors(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;
        }
    }
}
#endif
