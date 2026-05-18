using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FlowDot.VR.Bootstrap;
using FlowDot.VR.Navigation;
using FlowDot.VR.Services;
using FlowDot.VR.UI.Icons;
using FlowDot.VR.UI.Theme;
using FlowDot.VR.UI.World;

namespace FlowDot.VR.UI.Palm
{
    /// <summary>
    /// Top-level controller for the palm menu. Owns the rail (10+1 icons) and a
    /// pluggable body area whose contents change per active rail tab. Reads the
    /// rail order from NavConfigService (Hub-driven) with a static fallback.
    ///
    /// Inspector wiring:
    ///   - Library / Palette: ScriptableObject refs
    ///   - RailContainer: Vertical layout group where rail buttons are spawned
    ///   - RailButtonPrefab: button prefab with an IconImage child
    ///   - BodyContainer: parent for the active tab content
    ///   - Tab GameObjects: assigned by name; only the active one is enabled
    ///   - TopStripLabels: avatar / credits / tier text
    ///   - SpawnCtaButton + Label: drives the bottom "Spawn full panel" CTA
    /// </summary>
    public class FlowDotPalmMenu : MonoBehaviour
    {
        [Header("Theme + icons")]
        public MinimalIconLibrary library;
        public FlowDotPalette palette;

        [Header("Rail")]
        public RectTransform railContainer;
        public Button railButtonPrefab;

        [Header("Body")]
        public RectTransform bodyContainer;
        [Tooltip("Tabs by name. The activeTabName drives which is enabled.")]
        public List<NamedTab> tabs = new List<NamedTab>();

        [Header("Top strip")]
        public TMP_Text accountLabel;
        public TMP_Text creditsLabel;
        public TMP_Text tierLabel;

        [Header("Spawn CTA")]
        public Button spawnCtaButton;
        public TMP_Text spawnCtaLabel;

        [Serializable]
        public class NamedTab
        {
            public string name;
            public GameObject root;
        }

        readonly List<Button> _railButtons = new List<Button>();
        string _activeTab = "dashboard";
        FlowDotBootstrap _boot;
        NavConfigService _nav;

        void OnEnable()
        {
            _boot = FlowDotBootstrap.Instance;
            _nav = _boot != null ? _boot.NavConfig : null;

            if (_nav != null)
            {
                _nav.Loaded += OnNavLoaded;
                if (_nav.Current != null) BuildRail(_nav.Current);
                else BuildRail(NavConfigService.DefaultRail());
                _ = _nav.RefreshAsync();
            }
            else
            {
                BuildRail(NavConfigService.DefaultRail());
            }

            if (spawnCtaButton != null) spawnCtaButton.onClick.AddListener(OnSpawnClicked);
            ShowTab(_activeTab);
            RefreshTopStrip();
        }

        void OnDisable()
        {
            if (_nav != null) _nav.Loaded -= OnNavLoaded;
            if (spawnCtaButton != null) spawnCtaButton.onClick.RemoveListener(OnSpawnClicked);
        }

        void OnNavLoaded(NavConfigService.NavConfig cfg)
        {
            BuildRail(cfg);
        }

        void BuildRail(NavConfigService.NavConfig cfg)
        {
            foreach (var b in _railButtons) if (b != null) Destroy(b.gameObject);
            _railButtons.Clear();

            if (railContainer == null || railButtonPrefab == null || cfg == null || cfg.rail == null) return;

            foreach (var item in cfg.rail)
            {
                var btn = Instantiate(railButtonPrefab, railContainer);
                btn.gameObject.name = $"Rail_{item.name}";
                var icon = btn.GetComponentInChildren<IconImage>();
                if (icon != null)
                {
                    icon.library = library;
                    icon.SetIcon(item.icon ?? item.name);
                    if (palette != null) icon.SetTint(palette.textPrimary);
                }
                var label = btn.GetComponentInChildren<TMP_Text>();
                if (label != null) label.text = item.label;

                var name = item.name;
                btn.onClick.AddListener(() => ShowTab(name));
                _railButtons.Add(btn);
            }

            TelemetryLogger.Info("Palm", $"Rail built: {_railButtons.Count} items");
        }

        public void ShowTab(string name)
        {
            _activeTab = name;
            foreach (var t in tabs)
            {
                if (t == null || t.root == null) continue;
                t.root.SetActive(string.Equals(t.name, name, StringComparison.OrdinalIgnoreCase));
            }
            if (spawnCtaLabel != null)
            {
                spawnCtaLabel.text = SpawnLabelForTab(name);
            }
            if (spawnCtaButton != null)
            {
                spawnCtaButton.gameObject.SetActive(SpawnsWorldPanel(name));
            }
        }

        void OnSpawnClicked()
        {
            var mgr = WorldPanelManager.Instance;
            if (mgr != null) mgr.Spawn(_activeTab);
            else TelemetryLogger.Warn("Palm", $"Spawn ignored: no WorldPanelManager (tab={_activeTab})");
        }

        void RefreshTopStrip()
        {
            var auth = _boot != null ? _boot.Auth : null;
            if (accountLabel != null)
            {
                accountLabel.text = auth != null && auth.IsAuthenticated
                    ? (auth.User?.email ?? "FlowDot")
                    : "Sign in";
            }
            if (creditsLabel != null) creditsLabel.text = "—"; // TODO: poll /api/credits
            if (tierLabel != null) tierLabel.text = "Capable"; // TODO: bind to TierChipRow
        }

        static string SpawnLabelForTab(string name) => name switch
        {
            "dashboard" => "Open layout",
            "agent"     => "Expand chat",
            "search"    => "Open results",
            _           => $"Open {name}",
        };

        static bool SpawnsWorldPanel(string name) => name switch
        {
            "dashboard" => true,
            "search"    => true,
            "workflows" => true,
            "recipes"   => true,
            "apps"      => true,
            "knowledge" => true,
            "usage"     => true,
            "credits"   => true,
            "agent"     => true,
            _           => false,
        };

#if UNITY_EDITOR
        [ContextMenu("Build palm menu MVP UI")]
        public void EditorBuildMVP()
        {
            var t = System.Type.GetType("FlowDot.VR.UI.Palm.EditorOnly.BuildPalmMenuMVP, Assembly-CSharp-Editor");
            if (t == null)
            {
                TelemetryLogger.Warn("Palm", "BuildPalmMenuMVP type not found (Editor-only). Compile errors?");
                return;
            }
            var m = t.GetMethod("Build", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            m?.Invoke(null, null);
        }
#endif
    }
}
