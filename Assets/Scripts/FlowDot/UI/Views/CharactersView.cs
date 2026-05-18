using System.Collections.Generic;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FlowDot.VR.Bootstrap;
using FlowDot.VR.Services;
using FlowDot.VR.UI.Widgets;

namespace FlowDot.VR.UI.Views
{
    /// <summary>
    /// Characters list as a body-resident view inside the wrist hand menu
    /// (sister to SettingsView). Layout: small status header at the top,
    /// scrollable list of character rows, two right-aligned pills (Refresh,
    /// Call) inset above the list. Tapping a row sets it as the selected
    /// character via CharacterService — same model the mobile call screen
    /// consumes — and tapping Call summons the spatial CallView.
    /// </summary>
    public class CharactersView : MonoBehaviour, IFlowDotView
    {
        public string Key => "characters";
        public string Title => "Characters";
        public bool IsVisible => gameObject.activeSelf;
        public bool IsPinned => false; // body-resident — pinning is spatial-only

        FlowDotBootstrap _boot;
        RectTransform _content;
        ScrollRect _scroll;
        PillButton _refreshPill;
        PillButton _callPill;
        TextMeshProUGUI _statusText;
        CancellationTokenSource _loadCts;
        readonly List<CharacterRow> _rows = new List<CharacterRow>();
        bool _serviceSubscribed;

        public static CharactersView Build(Transform parent)
        {
            var go = new GameObject("CharactersView", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go.AddComponent<CharactersView>();
        }

        public void Mount(RectTransform body) => BuildLayout((RectTransform)transform);
        public void SetVisible(bool visible) => gameObject.SetActive(visible);
        public void Recall(Camera headCamera) { /* body-resident — no spatial pose */ }
        public void Refresh()
        {
            RebuildRows();
            UpdateStatus();
        }

        void BuildLayout(RectTransform root)
        {
            // Header row: status text on the left, two pills on the right.
            var headerGo = new GameObject("Header", typeof(RectTransform));
            headerGo.transform.SetParent(root, false);
            var hRt = (RectTransform)headerGo.transform;
            hRt.anchorMin = new Vector2(0, 1);
            hRt.anchorMax = new Vector2(1, 1);
            hRt.pivot = new Vector2(0.5f, 1);
            hRt.sizeDelta = new Vector2(0, UiTokens.PillButtonHeight + 8);
            hRt.anchoredPosition = Vector2.zero;

            // Two pills hugging the right. Tighter widths than the spatial
            // version (the wrist body is narrow).
            const float pillW = 90f;
            const float pillGap = 6f;

            _callPill = PillButton.Build(headerGo.transform, "Call");
            var callRt = (RectTransform)_callPill.transform;
            callRt.anchorMin = new Vector2(1, 0.5f);
            callRt.anchorMax = new Vector2(1, 0.5f);
            callRt.pivot = new Vector2(1, 0.5f);
            callRt.anchoredPosition = new Vector2(-4, 0);
            callRt.sizeDelta = new Vector2(pillW, UiTokens.PillButtonHeight);
            _callPill.Background.color = UiTokens.OliveAccent;
            _callPill.Clicked += OnCallClicked;

            _refreshPill = PillButton.Build(headerGo.transform, "Refresh", chevron: false);
            var rRt = (RectTransform)_refreshPill.transform;
            rRt.anchorMin = new Vector2(1, 0.5f);
            rRt.anchorMax = new Vector2(1, 0.5f);
            rRt.pivot = new Vector2(1, 0.5f);
            rRt.anchoredPosition = new Vector2(-(4 + pillW + pillGap), 0);
            rRt.sizeDelta = new Vector2(pillW, UiTokens.PillButtonHeight);
            _refreshPill.Clicked += OnRefreshClicked;

            // Status text fills the remaining left side.
            var statusGo = new GameObject("Status", typeof(RectTransform));
            statusGo.transform.SetParent(headerGo.transform, false);
            var sRt = (RectTransform)statusGo.transform;
            sRt.anchorMin = new Vector2(0, 0);
            sRt.anchorMax = new Vector2(1, 1);
            sRt.offsetMin = new Vector2(8, 0);
            // Reserve room for two pills + their gaps + side padding.
            sRt.offsetMax = new Vector2(-(4 + pillW + pillGap + pillW + pillGap), 0);
            _statusText = statusGo.AddComponent<TextMeshProUGUI>();
            _statusText.fontSize = UiTokens.StatusFontSize + 1;
            _statusText.color = UiTokens.StatusColor;
            _statusText.alignment = TextAlignmentOptions.MidlineLeft;
            _statusText.text = "Loading...";
            _statusText.raycastTarget = false;

            // Scroll list filling the rest of the body under the header.
            var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            scrollGo.transform.SetParent(root, false);
            var scrollRt = (RectTransform)scrollGo.transform;
            scrollRt.anchorMin = new Vector2(0, 0);
            scrollRt.anchorMax = new Vector2(1, 1);
            scrollRt.offsetMin = new Vector2(0, 0);
            // Top inset = header height + small gap.
            scrollRt.offsetMax = new Vector2(0, -(UiTokens.PillButtonHeight + 16));
            var scrollImg = scrollGo.GetComponent<Image>();
            scrollImg.sprite = RoundedSpriteFactory.PillSprite;
            scrollImg.type = Image.Type.Sliced;
            scrollImg.color = new Color(0.04f, 0.06f, 0.10f, 1f);

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var vRt = (RectTransform)viewportGo.transform;
            vRt.anchorMin = Vector2.zero;
            vRt.anchorMax = Vector2.one;
            vRt.offsetMin = new Vector2(6, 6);
            vRt.offsetMax = new Vector2(-6, -6);
            viewportGo.GetComponent<Image>().color = new Color(0, 0, 0, 0.01f);
            viewportGo.GetComponent<Mask>().showMaskGraphic = false;

            var contentGo = new GameObject("Content", typeof(RectTransform),
                typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(viewportGo.transform, false);
            var cRt = (RectTransform)contentGo.transform;
            cRt.anchorMin = new Vector2(0, 1);
            cRt.anchorMax = new Vector2(1, 1);
            cRt.pivot = new Vector2(0.5f, 1);
            cRt.sizeDelta = Vector2.zero;
            cRt.anchoredPosition = Vector2.zero;
            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 6;
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var fitter = contentGo.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _content = cRt;
            _scroll = scrollGo.GetComponent<ScrollRect>();
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.viewport = vRt;
            _scroll.content = cRt;
        }

        void OnEnable()
        {
            _boot ??= FlowDotBootstrap.Instance;
            if (_boot?.Characters != null && !_serviceSubscribed)
            {
                _boot.Characters.CharactersChanged += OnCharactersChanged;
                _boot.Characters.SelectionChanged += OnSelectionChanged;
                _serviceSubscribed = true;
            }
            // First-time activation kicks off a list load. Subsequent visits
            // just paint cached data; user taps Refresh to re-fetch.
            if (_boot?.Characters != null && !_boot.Characters.IsLoaded)
            {
                _ = LoadAsync();
            }
            Refresh();
        }

        void OnDisable()
        {
            if (_boot?.Characters != null && _serviceSubscribed)
            {
                _boot.Characters.CharactersChanged -= OnCharactersChanged;
                _boot.Characters.SelectionChanged -= OnSelectionChanged;
                _serviceSubscribed = false;
            }
            _loadCts?.Cancel();
        }

        void OnCharactersChanged(IReadOnlyList<AgentCharacter> _) => Refresh();
        void OnSelectionChanged(AgentCharacter _) => Refresh();

        void OnCallClicked()
        {
            try
            {
                _boot ??= FlowDotBootstrap.Instance;
                if (_boot?.Characters?.Selected == null)
                {
                    if (_statusText != null) _statusText.text = "Pick a character first";
                    return;
                }
                // Include-inactive lookup — when this body view's parent
                // canvas hides on palm-down, the controller GO might be
                // marked inactive but is still in the scene.
                var controller = FindFirstObjectByType<FlowDotPanelController>(FindObjectsInactive.Include);
                if (controller == null)
                {
                    TelemetryLogger.Warn("CharactersView", "FlowDotPanelController not in scene (even with inactive)");
                    return;
                }
                controller.ShowView("call");
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("CharactersView", ex);
            }
        }

        async void OnRefreshClicked()
        {
            try
            {
                await LoadAsync();
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("CharactersView", ex);
                if (_statusText != null) _statusText.text = $"Load failed: {ex.Message}";
            }
        }

        async System.Threading.Tasks.Task LoadAsync()
        {
            _boot ??= FlowDotBootstrap.Instance;
            if (_boot?.Characters == null)
            {
                if (_statusText != null) _statusText.text = "Bootstrap not ready";
                return;
            }
            if (!_boot.Auth.IsAuthenticated)
            {
                if (_statusText != null) _statusText.text = "Sign in to load characters";
                return;
            }
            _loadCts?.Cancel();
            _loadCts = new CancellationTokenSource();
            if (_statusText != null) _statusText.text = "Loading...";
            if (_refreshPill != null) _refreshPill.gameObject.GetComponent<Button>().interactable = false;
            try
            {
                await _boot.Characters.LoadAsync(_loadCts.Token);
            }
            finally
            {
                if (_refreshPill != null) _refreshPill.gameObject.GetComponent<Button>().interactable = true;
            }
        }

        void RebuildRows()
        {
            if (_content == null) return;
            foreach (var r in _rows)
            {
                if (r != null && r.gameObject != null) Destroy(r.gameObject);
            }
            _rows.Clear();

            if (_boot?.Characters == null) return;
            string selectedId = _boot.Characters.SelectedId;
            foreach (var c in _boot.Characters.Characters)
            {
                var row = CharacterRow.Build(_content, c, c.Id == selectedId, OnRowClicked);
                _rows.Add(row);
            }
        }

        void UpdateStatus()
        {
            if (_statusText == null || _boot?.Characters == null) return;
            int n = _boot.Characters.Characters.Count;
            string sel = _boot.Characters.Selected?.Name;
            if (n == 0)
            {
                _statusText.text = _boot.Characters.IsLoaded
                    ? "No characters yet"
                    : "Loading...";
            }
            else if (!string.IsNullOrEmpty(sel))
            {
                _statusText.text = $"{n} · selected: {sel}";
            }
            else
            {
                _statusText.text = $"{n} character{(n == 1 ? "" : "s")}";
            }

            // Call pill is only useful when a character is selected.
            if (_callPill != null)
            {
                var btn = _callPill.GetComponent<UnityEngine.UI.Button>();
                if (btn != null) btn.interactable = !string.IsNullOrEmpty(sel);
            }
        }

        void OnRowClicked(AgentCharacter c)
        {
            if (_boot?.Characters == null || c == null) return;
            // Toggle: tapping the selected row clears selection.
            string newId = (_boot.Characters.SelectedId == c.Id) ? null : c.Id;
            _boot.Characters.SetSelected(newId);
        }
    }

    /// <summary>
    /// One row in the characters list — name + provider/model subtitle, with
    /// an olive border when selected. Clickable surface fires a callback.
    /// Sized smaller than the spatial-panel form because the wrist body is
    /// narrow.
    /// </summary>
    public class CharacterRow : MonoBehaviour
    {
        public AgentCharacter Character { get; private set; }
        Image _bg;
        Image _selectedRing;
        TextMeshProUGUI _name;
        TextMeshProUGUI _subtitle;
        System.Action<AgentCharacter> _onClick;

        public static CharacterRow Build(Transform parent, AgentCharacter c, bool isSelected,
            System.Action<AgentCharacter> onClick)
        {
            var go = new GameObject($"Row_{c.Id}", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(0, 56);

            var bg = go.GetComponent<Image>();
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = UiTokens.PillButtonFill;
            bg.raycastTarget = true;

            // Selection ring — olive outline behind the bg.
            var ringGo = new GameObject("SelectedRing", typeof(RectTransform), typeof(Image));
            ringGo.transform.SetParent(go.transform, false);
            var ringRt = (RectTransform)ringGo.transform;
            ringRt.anchorMin = Vector2.zero;
            ringRt.anchorMax = Vector2.one;
            ringRt.offsetMin = new Vector2(-3, -3);
            ringRt.offsetMax = new Vector2(3, 3);
            var ringImg = ringGo.GetComponent<Image>();
            ringImg.sprite = RoundedSpriteFactory.PillSprite;
            ringImg.type = Image.Type.Sliced;
            ringImg.color = UiTokens.OliveAccent;
            ringImg.raycastTarget = false;
            ringGo.SetActive(isSelected);
            ringGo.transform.SetSiblingIndex(0);

            var nameGo = new GameObject("Name", typeof(RectTransform));
            nameGo.transform.SetParent(go.transform, false);
            var nRt = (RectTransform)nameGo.transform;
            nRt.anchorMin = new Vector2(0, 0.5f);
            nRt.anchorMax = new Vector2(1, 1);
            nRt.offsetMin = new Vector2(12, 0);
            nRt.offsetMax = new Vector2(-12, -4);
            var name = nameGo.AddComponent<TextMeshProUGUI>();
            name.text = string.IsNullOrEmpty(c.Name) ? "(unnamed)" : c.Name;
            name.fontSize = 18;
            name.color = Color.white;
            name.alignment = TextAlignmentOptions.MidlineLeft;
            name.fontStyle = FontStyles.Bold;
            name.raycastTarget = false;

            var subGo = new GameObject("Subtitle", typeof(RectTransform));
            subGo.transform.SetParent(go.transform, false);
            var subRt = (RectTransform)subGo.transform;
            subRt.anchorMin = new Vector2(0, 0);
            subRt.anchorMax = new Vector2(1, 0.5f);
            subRt.offsetMin = new Vector2(12, 4);
            subRt.offsetMax = new Vector2(-12, 0);
            var sub = subGo.AddComponent<TextMeshProUGUI>();
            sub.text = BuildSubtitle(c);
            sub.fontSize = 12;
            sub.color = UiTokens.StatusColor;
            sub.alignment = TextAlignmentOptions.MidlineLeft;
            sub.raycastTarget = false;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bg;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = UiTokens.PillButtonHoverFill;
            colors.pressedColor = UiTokens.OliveAccent * 0.85f;
            colors.selectedColor = Color.white;
            btn.colors = colors;

            var row = go.AddComponent<CharacterRow>();
            row.Character = c;
            row._bg = bg;
            row._selectedRing = ringImg;
            row._name = name;
            row._subtitle = sub;
            row._onClick = onClick;
            btn.onClick.AddListener(() => row._onClick?.Invoke(row.Character));
            return row;
        }

        static string BuildSubtitle(AgentCharacter c)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(c.LlmProvider) || !string.IsNullOrEmpty(c.LlmModel))
            {
                parts.Add($"{c.LlmProvider ?? ""}/{c.LlmModel ?? ""}".Trim('/'));
            }
            if (!string.IsNullOrEmpty(c.VoiceProvider) && !string.IsNullOrEmpty(c.VoiceName))
            {
                parts.Add($"{c.VoiceProvider}: {c.VoiceName}");
            }
            return parts.Count > 0 ? string.Join("  ·  ", parts) : "(no provider configured)";
        }
    }
}
