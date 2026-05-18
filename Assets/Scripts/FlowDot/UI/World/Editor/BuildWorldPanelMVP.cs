#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.UI;
using FlowDot.VR.UI.Theme;
using FlowDot.VR.UI.World;

namespace FlowDot.VR.UI.World.EditorOnly
{
    /// <summary>
    /// Builds the FlowDotWorldPanel base prefab and a scene-level
    /// WorldPanelManager singleton GameObject. Run via menu: FlowDot/Build
    /// World Panel MVP.
    ///
    /// Prefab anatomy (M size, 1000x1200 px at scale 0.000375 ≈ 37.5×45 cm):
    ///   Root (Canvas world-space, RectTransform 1000x1200, scale 0.000375)
    ///   ├── Background (Image — panel fill)
    ///   ├── Handle (left edge, 160 px wide ≈ 6 cm)
    ///   │   ├── GrabHandle (XRGrabInteractable + collider)
    ///   │   ├── CloseButton (×)
    ///   │   ├── PinButton (📌)
    ///   │   └── TitleLabel (vertical TMP)
    ///   ├── PageControlBar (44 px at top of body — placeholder for now)
    ///   └── Body (scrollable content slot)
    ///
    /// Components wired:
    ///   - FlowDotWorldPanel
    ///   - DeadZoneLazyFollow
    ///   - TrackedDeviceGraphicRaycaster (so XR rays hit UI)
    ///   - GraphicRaycaster
    /// </summary>
    public static class BuildWorldPanelMVP
    {
        const string PaletteAssetPath = "Assets/Art/Palette/FlowDotPalette.asset";
        const string PrefabPath = "Assets/Prefabs/UI/FlowDotWorldPanel.prefab";
        const string ManagerName = "World Panel Manager";

        [MenuItem("FlowDot/Build World Panel MVP")]
        public static void Build()
        {
            var palette = AssetDatabase.LoadAssetAtPath<FlowDotPalette>(PaletteAssetPath);
            if (palette == null)
            {
                Debug.LogError("BuildWorldPanelMVP: FlowDotPalette not found.");
                return;
            }

            var prefab = BuildPrefab(palette);
            EnsureManagerInScene(prefab);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());

            Debug.Log($"BuildWorldPanelMVP: prefab + manager ready. Prefab: {PrefabPath}");
        }

        [InitializeOnLoadMethod]
        static void AutoBuildIfMissing()
        {
            EditorApplication.delayCall += () =>
            {
                if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null) return;
                var palette = AssetDatabase.LoadAssetAtPath<FlowDotPalette>(PaletteAssetPath);
                if (palette == null) return;
                Build();
            };
        }

        static GameObject BuildPrefab(FlowDotPalette palette)
        {
            EnsureFolder("Assets/Prefabs");
            EnsureFolder("Assets/Prefabs/UI");

            // Root canvas
            var root = new GameObject("FlowDotWorldPanel", typeof(RectTransform));
            var rootRt = root.GetComponent<RectTransform>();
            rootRt.sizeDelta = new Vector2(1000, 1200);
            rootRt.localScale = new Vector3(0.000375f, 0.000375f, 0.000375f);

            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            root.AddComponent<CanvasScaler>();
            root.AddComponent<GraphicRaycaster>();
            root.AddComponent<TrackedDeviceGraphicRaycaster>();

            // Background fill
            var bg = NewUIChild(root, "Background");
            var bgRt = bg.GetComponent<RectTransform>();
            SetAnchors(bgRt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var bgImg = bg.AddComponent<Image>();
            bgImg.color = new Color(palette.panelDark.r, palette.panelDark.g, palette.panelDark.b, 0.94f);
            bgImg.raycastTarget = true;

            // Handle bar (left edge)
            var handle = NewUIChild(root, "Handle");
            var handleRt = handle.GetComponent<RectTransform>();
            SetAnchors(handleRt, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(160, 0));
            var handleBg = handle.AddComponent<Image>();
            handleBg.color = new Color(palette.primary800.r, palette.primary800.g, palette.primary800.b, 1f);
            handleBg.raycastTarget = true;

            // Vertical title down the handle
            NewTMP(handle, "Title", "Panel",
                Vector2.zero, Vector2.one, new Vector2(8, 80), new Vector2(-8, -80),
                palette.textPrimary, 36, TextAlignmentOptions.Center).textWrappingMode = TextWrappingModes.NoWrap;

            // Close button at handle top
            var closeBtn = NewButton(handle, "CloseButton", "×", palette.primary600, palette.textPrimary,
                new Vector2(0.1f, 1f), new Vector2(0.9f, 1f), new Vector2(0, -64), new Vector2(0, -8));

            // Pin button below close
            var pinBtn = NewButton(handle, "PinButton", "·", palette.primary700, palette.textPrimary,
                new Vector2(0.1f, 1f), new Vector2(0.9f, 1f), new Vector2(0, -120), new Vector2(0, -72));
            // Pin icon (small Image inside the pin button — could swap for a real sprite later)
            var pinIcon = pinBtn.GetComponentInChildren<TMP_Text>();

            // Body container (right of handle)
            var body = NewUIChild(root, "Body");
            var bodyRt = body.GetComponent<RectTransform>();
            SetAnchors(bodyRt, new Vector2(0, 0), new Vector2(1, 1), new Vector2(160, 0), Vector2.zero);

            // PageControlBar placeholder (top 88 px of body)
            var ctrlBar = NewUIChild(body, "PageControlBar");
            var ctrlRt = ctrlBar.GetComponent<RectTransform>();
            SetAnchors(ctrlRt, new Vector2(0, 1), new Vector2(1, 1), new Vector2(8, -88), new Vector2(-8, -8));
            var ctrlBg = ctrlBar.AddComponent<Image>();
            ctrlBg.color = new Color(palette.primary900.r, palette.primary900.g, palette.primary900.b, 0.6f);
            NewTMP(ctrlBar, "Hint", "Page controls (placeholder)",
                Vector2.zero, Vector2.one, new Vector2(12, 0), new Vector2(-12, 0),
                palette.textMuted, 24, TextAlignmentOptions.MidlineLeft);

            // Content slot
            var content = NewUIChild(body, "Content");
            var contentRt = content.GetComponent<RectTransform>();
            SetAnchors(contentRt, new Vector2(0, 0), new Vector2(1, 1), new Vector2(8, 8), new Vector2(-8, -96));
            NewTMP(content, "Hint", "World Panel content slot.\n(Replaced per surface at spawn time)",
                Vector2.zero, Vector2.one, new Vector2(16, 16), new Vector2(-16, -16),
                palette.textPrimary, 28, TextAlignmentOptions.Center);

            // FlowDotWorldPanel + lazy-follow
            var panel = root.AddComponent<FlowDotWorldPanel>();
            var follow = root.AddComponent<DeadZoneLazyFollow>();
            panel.surfaceName = "Panel";
            panel.titleLabel = handle.transform.Find("Title").GetComponent<TMP_Text>();
            panel.closeButton = closeBtn;
            panel.pinButton = pinBtn;
            panel.contentContainer = contentRt;
            panel.follow = follow;

            // Save
            if (System.IO.File.Exists(System.IO.Path.GetFullPath(PrefabPath)))
                AssetDatabase.DeleteAsset(PrefabPath);
            var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return saved;
        }

        static void EnsureManagerInScene(GameObject prefab)
        {
            var existing = GameObject.Find(ManagerName);
            if (existing == null)
            {
                existing = new GameObject(ManagerName);
            }

            var mgr = existing.GetComponent<WorldPanelManager>() ?? existing.AddComponent<WorldPanelManager>();

            // Ensure spawn anchor is the main camera at runtime; leave null and let WorldPanelManager.Awake() pick Camera.main.
            mgr.spawnAnchor = null;
            mgr.spawnDistance = 0.7f;
            mgr.arcSpreadDegrees = 60f;
            mgr.maxOpen = 5;

            // Register the base prefab as a fallback for every named surface and as a generic.
            mgr.surfaces.Clear();
            string[] surfaces = {
                "dashboard", "search", "workflows", "recipes", "apps",
                "knowledge", "toolkits", "models", "memories", "goals",
                "conversations", "characters", "schedules", "communications",
                "custom-nodes", "loops", "mcp", "usage", "credits",
                "agent", "profile", "keys", "subscriptions"
            };
            var panelComp = prefab.GetComponent<FlowDotWorldPanel>();
            foreach (var s in surfaces)
            {
                mgr.surfaces.Add(new WorldPanelManager.SurfacePrefab { surfaceName = s, prefab = panelComp });
            }

            EditorUtility.SetDirty(existing);
        }

        // ---- helpers ----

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

        static Button NewButton(GameObject parent, string name, string label, Color bg, Color fg,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = NewUIChild(parent, name);
            var rt = go.GetComponent<RectTransform>();
            SetAnchors(rt, anchorMin, anchorMax, offsetMin, offsetMax);
            var img = go.AddComponent<Image>();
            img.color = bg;
            var btn = go.AddComponent<Button>();
            NewTMP(go, "Label", label,
                Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero,
                fg, 36, TextAlignmentOptions.Center);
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
