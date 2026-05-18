using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FlowDot.VR.Bootstrap;
using FlowDot.VR.LiveKit;
using FlowDot.VR.Services;
using FlowDot.VR.UI.Widgets;

namespace FlowDot.VR.UI.Views
{
    /// <summary>
    /// Body-resident wrist view that lists every persistent tool-permission
    /// grant the user has issued ("Always allow this tool" / "Always allow
    /// this toolkit" / per-query research grants). Mirrors the mobile
    /// <c>ToolPermissionsManager</c> "Permanent" section (CALLING.md §4.5).
    /// VR doesn't surface session-only grants — those live on the agent
    /// worker, never reach the client.
    ///
    /// Data source: <see cref="FlowDotBootstrap.Permissions"/>, the shared
    /// PermissionCache instance. Subscribing to GrantsChanged keeps the row
    /// list in sync whether the user revokes from this view or whether a
    /// fresh grant landed via ToolPermissionDialog during a call.
    /// </summary>
    public class PermissionsView : MonoBehaviour, IFlowDotView
    {
        public string Key => "permissions";
        public string Title => "Permissions";
        public bool IsVisible => gameObject.activeSelf;
        public bool IsPinned => false;

        FlowDotBootstrap _boot;
        PermissionCache _cache;
        RectTransform _scrollContent;
        TextMeshProUGUI _summaryText;
        PillButton _clearAllPill;
        TextMeshProUGUI _emptyHint;
        bool _subscribed;

        public static PermissionsView Build(Transform parent)
        {
            var go = new GameObject("PermissionsView", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go.AddComponent<PermissionsView>();
        }

        public void Mount(RectTransform body)
        {
            // Header row: summary text on the left, "Clear all" pill on the right.
            var header = new GameObject("Header", typeof(RectTransform));
            header.transform.SetParent(transform, false);
            var headerRt = (RectTransform)header.transform;
            headerRt.anchorMin = new Vector2(0, 1);
            headerRt.anchorMax = new Vector2(1, 1);
            headerRt.pivot = new Vector2(0.5f, 1);
            headerRt.sizeDelta = new Vector2(0, 36);
            headerRt.anchoredPosition = new Vector2(0, -8);

            // The "Clear all" pill is right-anchored at fixed width 90px;
            // summary fills the remaining width minus pill (90) + gap (8) +
            // outer pad (8). Without sizeDelta override the pill renders at
            // its 160px default and overlaps the summary on a 344px-wide
            // wrist body.
            const float clearPillW = 90f;
            const float headerPad = 8f;
            const float gap = 6f;

            var summaryGo = new GameObject("Summary", typeof(RectTransform));
            summaryGo.transform.SetParent(header.transform, false);
            var sumRt = (RectTransform)summaryGo.transform;
            sumRt.anchorMin = new Vector2(0, 0);
            sumRt.anchorMax = new Vector2(1, 1);
            sumRt.offsetMin = new Vector2(headerPad, 0);
            sumRt.offsetMax = new Vector2(-(headerPad + clearPillW + gap), 0);
            _summaryText = summaryGo.AddComponent<TextMeshProUGUI>();
            _summaryText.text = "(loading...)";
            _summaryText.fontSize = 14;
            _summaryText.color = UiTokens.StatusColor;
            _summaryText.alignment = TextAlignmentOptions.MidlineLeft;
            _summaryText.raycastTarget = false;
            _summaryText.overflowMode = TextOverflowModes.Ellipsis;

            _clearAllPill = PillButton.Build(header.transform, "Clear all");
            _clearAllPill.Background.color = UiTokens.WarningAccent;
            var clearRt = (RectTransform)_clearAllPill.transform;
            clearRt.anchorMin = new Vector2(1, 0.5f);
            clearRt.anchorMax = new Vector2(1, 0.5f);
            clearRt.pivot = new Vector2(1, 0.5f);
            clearRt.anchoredPosition = new Vector2(-headerPad, 0);
            clearRt.sizeDelta = new Vector2(clearPillW, UiTokens.PillButtonHeight);
            if (_clearAllPill.Label != null) _clearAllPill.Label.fontSize = 13;
            _clearAllPill.Clicked += OnClearAllClicked;

            // Scroll list of grants.
            var scrollGo = new GameObject("Scroll",
                typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            scrollGo.transform.SetParent(transform, false);
            var srt = (RectTransform)scrollGo.transform;
            srt.anchorMin = new Vector2(0, 0);
            srt.anchorMax = new Vector2(1, 1);
            srt.offsetMin = new Vector2(8, 8);
            srt.offsetMax = new Vector2(-8, -52);
            var bg = scrollGo.GetComponent<Image>();
            bg.color = new Color(0, 0, 0, 0.18f);
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;

            var vpGo = new GameObject("Viewport",
                typeof(RectTransform), typeof(Image), typeof(Mask));
            vpGo.transform.SetParent(scrollGo.transform, false);
            var vRt = (RectTransform)vpGo.transform;
            vRt.anchorMin = Vector2.zero;
            vRt.anchorMax = Vector2.one;
            vRt.offsetMin = new Vector2(4, 4);
            vRt.offsetMax = new Vector2(-4, -4);
            vpGo.GetComponent<Image>().color = new Color(0, 0, 0, 0.01f);
            vpGo.GetComponent<Mask>().showMaskGraphic = false;

            var contentGo = new GameObject("Content",
                typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(vpGo.transform, false);
            var cRt = (RectTransform)contentGo.transform;
            cRt.anchorMin = new Vector2(0, 1);
            cRt.anchorMax = new Vector2(1, 1);
            cRt.pivot = new Vector2(0.5f, 1);
            // CRITICAL: GameObject default sizeDelta is (100,100). With
            // anchors (0,1)..(1,1) the actual width = parent_width + 100,
            // and pivot 0.5 means rows overhang the viewport by ~50 px on
            // each side, clipping text under both edges. Pin to zero so
            // width tracks the viewport exactly.
            cRt.sizeDelta = Vector2.zero;
            cRt.anchoredPosition = Vector2.zero;
            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 4;
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var fit = contentGo.GetComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _scrollContent = cRt;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.viewport = vRt;
            scroll.content = cRt;

            // Empty-state hint, sits inside the viewport behind any rows.
            var hintGo = new GameObject("EmptyHint", typeof(RectTransform));
            hintGo.transform.SetParent(vpGo.transform, false);
            var hRt = (RectTransform)hintGo.transform;
            hRt.anchorMin = Vector2.zero;
            hRt.anchorMax = Vector2.one;
            hRt.offsetMin = new Vector2(16, 16);
            hRt.offsetMax = new Vector2(-16, -16);
            _emptyHint = hintGo.AddComponent<TextMeshProUGUI>();
            _emptyHint.text = "No tool permissions granted yet.\n\nWhen the agent tries to use a tool during a call, you'll be prompted — choose \"Always allow\" to land here.";
            _emptyHint.fontSize = 14;
            _emptyHint.color = new Color(1, 1, 1, 0.45f);
            _emptyHint.alignment = TextAlignmentOptions.Center;
            _emptyHint.raycastTarget = false;
            // Word-wrap reflection (TMP version-tolerant — same trick CallView uses).
            var t = _emptyHint.GetType();
            var p = t.GetProperty("textWrappingMode");
            if (p != null) p.SetValue(_emptyHint, System.Enum.ToObject(p.PropertyType, 1));
            else
            {
                var legacy = t.GetProperty("enableWordWrapping");
                if (legacy != null) legacy.SetValue(_emptyHint, true);
            }
        }

        public void SetVisible(bool visible) => gameObject.SetActive(visible);
        public void Recall(Camera headCamera) { /* body-resident view */ }

        public void Refresh() => Rebuild();

        void OnEnable()
        {
            _boot ??= FlowDotBootstrap.Instance;
            EnsureSubscription();
            Rebuild();
        }

        void OnDisable()
        {
            if (_cache != null && _subscribed)
            {
                _cache.GrantsChanged -= Rebuild;
                _subscribed = false;
            }
        }

        void EnsureSubscription()
        {
            if (_subscribed) return;
            _boot ??= FlowDotBootstrap.Instance;
            _cache = _boot?.Permissions;
            if (_cache == null) return;
            _cache.GrantsChanged += Rebuild;
            _subscribed = true;
        }

        void Rebuild()
        {
            EnsureSubscription();
            if (_scrollContent == null) return;

            // Clear any existing rows. Skip the EmptyHint which is parented
            // to the viewport, not the scroll content.
            for (int i = _scrollContent.childCount - 1; i >= 0; i--)
            {
                Destroy(_scrollContent.GetChild(i).gameObject);
            }

            int count = _cache?.Grants?.Count ?? 0;
            if (_summaryText != null)
                _summaryText.text = count == 0
                    ? "No grants"
                    : count == 1 ? "1 grant" : $"{count} grants";
            if (_clearAllPill != null)
                _clearAllPill.gameObject.SetActive(count > 0);
            if (_emptyHint != null)
                _emptyHint.gameObject.SetActive(count == 0);

            if (count == 0 || _cache == null) return;

            // Snapshot the keys (Grants is an IReadOnlyCollection backed by
            // a HashSet, but we'll be removing entries during onRemove which
            // would invalidate the enumerator).
            var keys = new List<string>(_cache.Grants);
            // Sort for stable display order; otherwise HashSet enumeration
            // is hash-bucket order and shifts each add/remove.
            keys.Sort(System.StringComparer.OrdinalIgnoreCase);

            foreach (var key in keys)
            {
                BuildGrantRow(_scrollContent, key);
            }
        }

        void BuildGrantRow(RectTransform parent, string key)
        {
            var parsed = PermissionKeyParser.Parse(key);

            var rowGo = new GameObject($"row_{key}",
                typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            rowGo.transform.SetParent(parent, false);
            var le = rowGo.GetComponent<LayoutElement>();
            le.preferredHeight = 56;
            le.minHeight = 56;
            le.flexibleHeight = 0;
            var bg = rowGo.GetComponent<Image>();
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1, 1, 1, 0.06f);

            // Left column: tool name (top) + toolkit + badge (bottom).
            var leftGo = new GameObject("Text", typeof(RectTransform));
            leftGo.transform.SetParent(rowGo.transform, false);
            var leftRt = (RectTransform)leftGo.transform;
            leftRt.anchorMin = new Vector2(0, 0);
            leftRt.anchorMax = new Vector2(1, 1);
            leftRt.offsetMin = new Vector2(10, 6);
            leftRt.offsetMax = new Vector2(-72, -6);

            var toolGo = new GameObject("Tool", typeof(RectTransform));
            toolGo.transform.SetParent(leftGo.transform, false);
            var toolRt = (RectTransform)toolGo.transform;
            toolRt.anchorMin = new Vector2(0, 0.55f);
            toolRt.anchorMax = new Vector2(1, 1);
            toolRt.offsetMin = Vector2.zero;
            toolRt.offsetMax = Vector2.zero;
            var toolTmp = toolGo.AddComponent<TextMeshProUGUI>();
            toolTmp.text = parsed.Tool;
            toolTmp.fontSize = 15;
            toolTmp.fontStyle = FontStyles.Bold;
            toolTmp.color = Color.white;
            toolTmp.alignment = TextAlignmentOptions.MidlineLeft;
            toolTmp.raycastTarget = false;
            toolTmp.overflowMode = TextOverflowModes.Ellipsis;

            var metaGo = new GameObject("Meta", typeof(RectTransform));
            metaGo.transform.SetParent(leftGo.transform, false);
            var metaRt = (RectTransform)metaGo.transform;
            metaRt.anchorMin = new Vector2(0, 0);
            metaRt.anchorMax = new Vector2(1, 0.55f);
            metaRt.offsetMin = Vector2.zero;
            metaRt.offsetMax = Vector2.zero;
            var metaTmp = metaGo.AddComponent<TextMeshProUGUI>();
            metaTmp.text = string.IsNullOrEmpty(parsed.Badge)
                ? parsed.Toolkit
                : $"{parsed.Toolkit}  ·  {parsed.Badge}";
            metaTmp.fontSize = 12;
            metaTmp.color = new Color(1, 1, 1, 0.55f);
            metaTmp.alignment = TextAlignmentOptions.MidlineLeft;
            metaTmp.raycastTarget = false;
            metaTmp.overflowMode = TextOverflowModes.Ellipsis;

            // Right: small remove pill. We use a PillButton with text "Revoke"
            // rather than a Unicode glyph — LiberationSans SDF lacks ✕ etc.
            var revoke = PillButton.Build(rowGo.transform, "Revoke");
            revoke.Background.color = new Color(UiTokens.WarningAccent.r,
                UiTokens.WarningAccent.g, UiTokens.WarningAccent.b, 0.85f);
            var revokeRt = (RectTransform)revoke.transform;
            revokeRt.anchorMin = new Vector2(1, 0.5f);
            revokeRt.anchorMax = new Vector2(1, 0.5f);
            revokeRt.pivot = new Vector2(1, 0.5f);
            revokeRt.anchoredPosition = new Vector2(-8, 0);
            revokeRt.sizeDelta = new Vector2(60, 32);
            if (revoke.Label != null) revoke.Label.fontSize = 12;
            string capturedKey = key;
            revoke.Clicked += () => OnRevokeClicked(capturedKey);
        }

        void OnRevokeClicked(string key)
        {
            if (_cache == null) return;
            TelemetryLogger.Info("Permissions", $"revoke {key}");
            _cache.Remove(key);
            // GrantsChanged → Rebuild (subscribed in OnEnable).
        }

        void OnClearAllClicked()
        {
            if (_cache == null) return;
            TelemetryLogger.Info("Permissions", $"clear all ({_cache.Grants.Count} grants)");
            _cache.Clear();
        }
    }
}
