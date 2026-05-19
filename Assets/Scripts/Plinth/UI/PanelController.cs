using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Plinth.VR.UI.Widgets;
using Plinth.VR.UI.Views;
using Plinth.VR.Services;

namespace Plinth.VR.UI
{
    /// <summary>
    /// Top-level controller for the wrist hand menu. Owns:
    ///   - The title bar (one centered title swapped per active view).
    ///   - The body container (where the active view's content lives).
    ///   - The bottom 5-circle navigation bar.
    ///
    /// Switches the active view via the bottom-bar circles. Each view is
    /// responsible for its own content; the controller only orchestrates.
    ///
    /// References to the icon Sprite assets are wired in the Inspector
    /// from Assets/UI/Icons/{Settings,Build,Scene,Plugins,More}.png.
    /// </summary>
    public class PanelController : MonoBehaviour
    {
        [Header("Wired in inspector")]
        public RectTransform TitleContainer;       // top row
        public RectTransform BodyContainer;        // center area where views mount
        public RectTransform BottomBarContainer;   // bottom horizontal layout

        [Header("Icon textures (Assets/UI/Icons/)")]
        // Texture2D, not Sprite — the unity-mcp bridge can wire Texture2D
        // references reliably whereas Sprite sub-assets are flaky to address
        // by asset path. We build Sprites at Awake via Sprite.Create.
        public Texture2D SettingsIcon;
        public Texture2D BuildIcon;
        public Texture2D SceneIcon;
        public Texture2D PluginsIcon;
        public Texture2D MoreIcon;

        [Tooltip("Plinth logo rendered in the wrist menu title row.")]
        public Texture2D LogoIcon;

        Sprite _settingsSprite, _buildSprite, _sceneSprite, _pluginsSprite, _moreSprite;
        Sprite _logoSprite;

        [Header("Spatial panel hosting")]
        [Tooltip("Empty Transform under which spatial-panel views are parented. Lives in world-space, NOT under the wrist menu.")]
        public Transform SpatialPanelsRoot;
        [Tooltip("Head/main camera used for Recall positioning when a spatial circle is tapped.")]
        public Camera HeadCamera;

        TextMeshProUGUI _titleText;
        readonly Dictionary<string, IPlinthView> _views = new Dictionary<string, IPlinthView>();
        readonly Dictionary<string, CircleNavButton> _circles = new Dictionary<string, CircleNavButton>();
        IPlinthView _activeView;

        void Awake()
        {
            BuildSpritesFromTextures();
            BuildTitle();
            BuildBottomBar();
            // Views are registered in Start() — gives any other Awake-time
            // services time to initialize before views ask for them.
        }

        void BuildSpritesFromTextures()
        {
            _settingsSprite = ToSprite(SettingsIcon);
            _buildSprite    = ToSprite(BuildIcon);
            _sceneSprite    = ToSprite(SceneIcon);
            _pluginsSprite  = ToSprite(PluginsIcon);
            _moreSprite     = ToSprite(MoreIcon);
            _logoSprite     = ToSprite(LogoIcon);
        }

        static Sprite ToSprite(Texture2D tex)
        {
            if (tex == null) return null;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        void Start()
        {
            if (HeadCamera == null) HeadCamera = Camera.main;
            if (SpatialPanelsRoot == null)
            {
                var rootGo = new GameObject("Spatial Panels");
                SpatialPanelsRoot = rootGo.transform;
                PlinthLogger.Info("Panel", "Created Spatial Panels root (none assigned in inspector)");
            }

            // Phase 1: Settings + Build registered. Scene + Plugins views
            // land in subsequent phases (ROADMAP.md). The corresponding nav
            // circles still appear in the bottom bar so the layout is
            // final; tapping them logs a "view not registered yet" message
            // instead of crashing.
            RegisterView(SettingsView.Build(BodyContainer));
            RegisterView(BuildView.Build(BodyContainer));

            ShowView("build");
        }

        void BuildTitle()
        {
            if (TitleContainer == null) return;

            // Logo on the left of the title row.
            if (_logoSprite != null)
            {
                var logoGo = new GameObject("Logo", typeof(RectTransform), typeof(Image));
                logoGo.transform.SetParent(TitleContainer, false);
                var logoRt = (RectTransform)logoGo.transform;
                logoRt.anchorMin = new Vector2(0, 0.5f);
                logoRt.anchorMax = new Vector2(0, 0.5f);
                logoRt.pivot = new Vector2(0, 0.5f);
                logoRt.sizeDelta = new Vector2(48, 48);
                logoRt.anchoredPosition = new Vector2(8, 0);
                var logoImg = logoGo.GetComponent<Image>();
                logoImg.sprite = _logoSprite;
                logoImg.preserveAspect = true;
                logoImg.raycastTarget = false;
            }

            var go = new GameObject("TitleText", typeof(RectTransform));
            go.transform.SetParent(TitleContainer, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            // Indent text past the logo so it doesn't overlap.
            rt.offsetMin = new Vector2(_logoSprite != null ? 64 : 0, 0);
            rt.offsetMax = new Vector2(_logoSprite != null ? -8 : 0, 0);

            _titleText = go.AddComponent<TextMeshProUGUI>();
            _titleText.text = "Plinth";
            _titleText.fontSize = UiTokens.TitleFontSize;
            _titleText.color = UiTokens.TitleColor;
            _titleText.alignment = TextAlignmentOptions.Center;
            _titleText.fontStyle = FontStyles.Bold;
            _titleText.raycastTarget = false;
        }

        void BuildBottomBar()
        {
            if (BottomBarContainer == null) return;

            var hlg = BottomBarContainer.gameObject.GetComponent<HorizontalLayoutGroup>();
            if (hlg == null) hlg = BottomBarContainer.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.spacing = UiTokens.BottomBarGap;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            void Add(string key, Sprite icon, string accessibleName)
            {
                if (icon == null)
                {
                    PlinthLogger.Warn("Panel", $"BottomBar: icon for '{key}' is null — assign in inspector");
                    return;
                }
                var btn = CircleNavButton.Build(BottomBarContainer, key, icon, accessibleName);
                btn.Clicked += OnNavClicked;
                _circles[key] = btn;
            }

            Add("settings", _settingsSprite, "Settings");
            Add("build",    _buildSprite,    "Build");
            Add("scene",    _sceneSprite,    "Scene");
            Add("plugins",  _pluginsSprite,  "Plugins");
            Add("more",     _moreSprite,     "More");
        }

        void OnNavClicked(CircleNavButton btn) => ShowView(btn.ViewKey);

        public void RegisterView(IPlinthView view)
        {
            if (view == null || string.IsNullOrEmpty(view.Key)) return;
            _views[view.Key] = view;
            view.Mount(BodyContainer);
            view.SetVisible(false);
        }

        /// <summary>
        /// Look up a registered view by key. Used for cross-view handoffs.
        /// </summary>
        public IPlinthView GetView(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            return _views.TryGetValue(key, out var v) ? v : null;
        }

        public void ShowView(string key)
        {
            if (string.IsNullOrEmpty(key)) return;

            foreach (var kv in _circles)
            {
                kv.Value.SetActive(kv.Key == key);
            }

            var prevView = _activeView;

            if (prevView != null && !prevView.IsPinned)
            {
                prevView.SetVisible(false);
            }

            if (_views.TryGetValue(key, out var view))
            {
                _activeView = view;
                view.SetVisible(true);
                view.Recall(HeadCamera);
                view.Refresh();
                if (_titleText != null) _titleText.text = view.Title;

                if (prevView != null && prevView != view)
                {
                    try { prevView.OnFocusChanged(false, HeadCamera); }
                    catch (System.Exception ex) { PlinthLogger.Warn("Panel", $"OnFocusChanged(false) failed: {ex.Message}"); }
                }
                try { view.OnFocusChanged(true, HeadCamera); }
                catch (System.Exception ex) { PlinthLogger.Warn("Panel", $"OnFocusChanged(true) failed: {ex.Message}"); }
            }
            else
            {
                PlinthLogger.Info("Panel", $"ShowView('{key}'): no view registered yet (Phase {ViewPhase(key)} feature)");
            }
        }

        // Helper to give nicer not-yet-implemented messages per the roadmap.
        static string ViewPhase(string key) => key switch
        {
            "scene"   => "1 or 2",
            "plugins" => "3",
            _         => "later"
        };
    }
}
