using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FlowDot.VR.Bootstrap;
using FlowDot.VR.UI.Widgets;
using FlowDot.VR.UI.Views;
using FlowDot.VR.Services;

namespace FlowDot.VR.UI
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
    /// from Assets/UI/Icons/{Settings,Agent,Characters,Knowledge,More}.png.
    /// </summary>
    public class FlowDotPanelController : MonoBehaviour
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
        public Texture2D AgentIcon;
        public Texture2D CharactersIcon;
        public Texture2D KnowledgeIcon;
        public Texture2D MoreIcon;

        [Tooltip("FlowDot logo rendered in the wrist menu title row.")]
        public Texture2D LogoIcon;

        [Tooltip("Phone glyph for the dynamic Call nav circle that appears when a call is active. Optional — falls back to MoreIcon if unwired.")]
        public Texture2D CallIcon;

        [Tooltip("Shield glyph for the persistent Permissions nav circle. Reaches PermissionsView in one tap. Optional — falls back to MoreIcon if unwired.")]
        public Texture2D ShieldIcon;

        Sprite _settingsSprite, _agentSprite, _charactersSprite, _knowledgeSprite, _moreSprite;
        Sprite _logoSprite, _callSprite, _shieldSprite;

        [Header("Spatial panel hosting")]
        [Tooltip("Empty Transform under which spatial-panel views (Agent, Characters) are parented. Lives in world-space, NOT under the wrist menu.")]
        public Transform SpatialPanelsRoot;
        [Tooltip("Head/main camera used for Recall positioning when a spatial circle is tapped.")]
        public Camera HeadCamera;

        TextMeshProUGUI _titleText;
        readonly Dictionary<string, IFlowDotView> _views = new Dictionary<string, IFlowDotView>();
        readonly Dictionary<string, CircleNavButton> _circles = new Dictionary<string, CircleNavButton>();
        IFlowDotView _activeView;

        void Awake()
        {
            BuildSpritesFromTextures();
            BuildTitle();
            BuildBottomBar();
            // Views are registered in Start() after Bootstrap is up.
        }

        void BuildSpritesFromTextures()
        {
            _settingsSprite = ToSprite(SettingsIcon);
            _agentSprite = ToSprite(AgentIcon);
            _charactersSprite = ToSprite(CharactersIcon);
            _knowledgeSprite = ToSprite(KnowledgeIcon);
            _moreSprite = ToSprite(MoreIcon);
            _logoSprite = ToSprite(LogoIcon);
            // Fallback: if no dedicated phone icon is wired, the Call nav
            // circle reuses the More glyph so something visible appears.
            _callSprite = ToSprite(CallIcon) ?? _moreSprite;
            // Same fallback rule for the Permissions shield circle — if the
            // shield PNG isn't wired in the inspector, reuse the More glyph
            // so the circle still appears (degraded but functional).
            _shieldSprite = ToSprite(ShieldIcon) ?? _moreSprite;
        }

        static Sprite ToSprite(Texture2D tex)
        {
            if (tex == null) return null;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        void Start()
        {
            var boot = FlowDotBootstrap.Instance;
            if (boot == null)
            {
                TelemetryLogger.Error("Panel", "FlowDotPanelController.Start: bootstrap not in scene");
                return;
            }

            if (HeadCamera == null) HeadCamera = Camera.main;
            if (SpatialPanelsRoot == null)
            {
                var rootGo = new GameObject("Spatial Panels");
                SpatialPanelsRoot = rootGo.transform;
                TelemetryLogger.Info("Panel", "Created Spatial Panels root (none assigned in inspector)");
            }

            // Body-resident views — Settings + Characters live inside the
            // wrist hand menu body.
            RegisterView(SettingsView.Build(BodyContainer));
            RegisterView(CharactersView.Build(BodyContainer));
            // Permissions view: a wrist-resident list of persistent tool grants
            // (mirrors mobile's ToolPermissionsManager). Reachable via the
            // "Permissions" pill in Settings — no top-level nav circle, since
            // the user only needs it occasionally to revoke or audit grants.
            RegisterView(PermissionsView.Build(BodyContainer));

            // Agent is still a spatial panel parented to SpatialPanelsRoot.
            RegisterView(AgentSpatialView.Build(SpatialPanelsRoot, HeadCamera));

            // CallView is a spatial panel summoned by the Characters view's
            // "Call" pill — no nav circle, reachable via ShowView("call").
            RegisterView(CallView.Build(SpatialPanelsRoot, HeadCamera));

            // Knowledge — body-resident wrist browser (categories +
            // documents-in-category lists) plus a spatial document viewer
            // that opens when the user taps a document row.
            RegisterView(KnowledgeView.Build(BodyContainer));
            RegisterView(KnowledgeDocumentSpatialView.Build(SpatialPanelsRoot, HeadCamera));

            // More remains a stubbed placeholder for now.
            RegisterView(PlaceholderSpatialView.Build(
                SpatialPanelsRoot, HeadCamera, "more", "More",
                "Workflows, recipes, apps, and shared results — coming soon.\n\nFor now, run those from the FlowDot mobile or web client and the agent here can read their results.",
                new Vector3(0.0f, -0.4f, 0)));

            ShowView("settings");
        }

        void BuildTitle()
        {
            if (TitleContainer == null) return;

            // Logo on the left of the title row. Acts as the persistent
            // FlowDot brand mark so the active-view text alone doesn't make
            // the wrist menu feel un-attributed when the user switches tabs.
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
            _titleText.text = "FlowDot";
            _titleText.fontSize = UiTokens.TitleFontSize;
            _titleText.color = UiTokens.TitleColor;
            _titleText.alignment = TextAlignmentOptions.Center;
            _titleText.fontStyle = FontStyles.Bold;
            _titleText.raycastTarget = false;
        }

        void BuildBottomBar()
        {
            if (BottomBarContainer == null) return;

            // Use a HorizontalLayoutGroup with even spacing.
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
                    TelemetryLogger.Warn("Panel", $"BottomBar: icon for '{key}' is null — assign in inspector");
                    return;
                }
                var btn = CircleNavButton.Build(BottomBarContainer, key, icon, accessibleName);
                btn.Clicked += OnNavClicked;
                _circles[key] = btn;
            }

            Add("settings",    _settingsSprite,   "Settings");
            Add("agent",       _agentSprite,      "Agent");
            Add("characters",  _charactersSprite, "Characters");
            Add("knowledge",   _knowledgeSprite,  "Knowledge");
            Add("permissions", _shieldSprite,     "Permissions");
            Add("more",        _moreSprite,       "More");
        }

        void OnNavClicked(CircleNavButton btn) => ShowView(btn.ViewKey);

        /// <summary>
        /// Add (or no-op if already present) the persistent Call nav circle
        /// to the bottom bar. Call this when a live call session starts —
        /// the circle remains visible across other navigation so the user
        /// can return to the call view at any time.
        /// </summary>
        public void EnsureCallNavCircle()
        {
            if (BottomBarContainer == null) return;
            if (_circles.ContainsKey("call")) return;
            if (_callSprite == null)
            {
                TelemetryLogger.Warn("Panel", "EnsureCallNavCircle: no CallIcon and no MoreIcon fallback available");
            }
            var btn = CircleNavButton.Build(BottomBarContainer, "call", _callSprite, "Call");
            btn.Clicked += OnNavClicked;
            // Keep the call circle visually distinct (olive bg even when
            // inactive) — it represents an active session, not just a tab.
            ApplyCallCircleStyle(btn);
            _circles["call"] = btn;
        }

        /// <summary>
        /// Tear down the Call nav circle. Call when the live call session
        /// ends. If the call was the active view, fall back to settings.
        /// </summary>
        public void RemoveCallNavCircle()
        {
            if (!_circles.TryGetValue("call", out var btn)) return;
            _circles.Remove("call");
            if (btn != null && btn.gameObject != null) Destroy(btn.gameObject);
            // If the call view was active in the wrist body, fall back.
            if (_activeView != null && _activeView.Key == "call")
            {
                ShowView("settings");
            }
        }

        static void ApplyCallCircleStyle(CircleNavButton btn)
        {
            // Tint the inactive bg olive too so the call circle stands out
            // among the regular tabs. The active/inactive colors still flip
            // when the user navigates away/back.
            // (CircleNavButton's _bg is private — we read via component lookup
            // on the same GameObject's Image.)
            var img = btn.GetComponent<UnityEngine.UI.Image>();
            if (img != null)
            {
                img.color = new Color(UiTokens.OliveAccent.r, UiTokens.OliveAccent.g,
                                      UiTokens.OliveAccent.b, 0.55f);
            }
        }

        public void RegisterView(IFlowDotView view)
        {
            if (view == null || string.IsNullOrEmpty(view.Key)) return;
            _views[view.Key] = view;
            view.Mount(BodyContainer);
            view.SetVisible(false);
        }

        /// <summary>
        /// Look up a registered view by key. Used for cross-view handoffs
        /// (e.g. KnowledgeView taps a document row → asks for the
        /// "knowledge-doc" view to call Open(id) on it).
        /// </summary>
        public IFlowDotView GetView(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            return _views.TryGetValue(key, out var v) ? v : null;
        }

        public void ShowView(string key)
        {
            if (string.IsNullOrEmpty(key)) return;

            // Update the active circle indicator on the bottom bar.
            foreach (var kv in _circles)
            {
                kv.Value.SetActive(kv.Key == key);
            }

            // Capture the previous active view so we can dispatch a
            // OnFocusChanged(false, ...) to it AFTER the new one is shown.
            // This lets pinned spatial panels (e.g. the Call panel in
            // spatial mode) react to losing focus by sliding to the side
            // — separately from the SetVisible(false) teardown path that
            // unpinned views still use.
            var prevView = _activeView;

            // Hide the previous in-body view — but skip if pinned.
            if (prevView != null && !prevView.IsPinned)
            {
                prevView.SetVisible(false);
            }

            // Show the new one. Body-resident views (Settings) just toggle
            // their gameObject; spatial-panel views (Agent, Characters) also
            // recall to in-front-of-user so the user sees the panel even if
            // it had been dragged elsewhere in the room.
            if (_views.TryGetValue(key, out var view))
            {
                _activeView = view;
                view.SetVisible(true);
                view.Recall(HeadCamera);
                view.Refresh();
                if (_titleText != null) _titleText.text = view.Title;

                // Focus dispatch — fire AFTER the new view is shown so the
                // previously-pinned spatial can slide aside without racing
                // its own visibility logic.
                if (prevView != null && prevView != view)
                {
                    try { prevView.OnFocusChanged(false, HeadCamera); }
                    catch (System.Exception ex) { TelemetryLogger.Warn("Panel", $"OnFocusChanged(false) failed: {ex.Message}"); }
                }
                try { view.OnFocusChanged(true, HeadCamera); }
                catch (System.Exception ex) { TelemetryLogger.Warn("Panel", $"OnFocusChanged(true) failed: {ex.Message}"); }
            }
            else
            {
                TelemetryLogger.Info("Panel", $"ShowView('{key}'): no view registered yet (placeholder)");
            }
        }
    }
}
