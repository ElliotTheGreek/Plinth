using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FlowDot.VR.LiveKit;
using FlowDot.VR.Services;

namespace FlowDot.VR.UI.Widgets
{
    /// <summary>
    /// Wrist-resident dialog asking the user whether to grant the agent
    /// permission to invoke a tool. Mirrors mobile ToolPermissionModal
    /// (CALLING.md §4.4 + §6.4) — same five-button vocabulary, same
    /// hide-toolkit-when-tool+query rule, same scope semantics.
    ///
    /// **Always renders in the wrist body** (not as a spatial panel) so the
    /// permission gate is consistent regardless of whether the call is in
    /// wrist or spatial mode. Plays a notification sound on appearance so
    /// the user knows to raise their palm if the wrist menu is currently
    /// hidden.
    ///
    /// The five-scope vocabulary:
    ///   - Allow once         → approve, scope=once    (don't cache)
    ///   - Allow for this call → approve, scope=session (worker session-grants only)
    ///   - Always allow this tool    → approve, scope=tool    (worker session + persistent device cache)
    ///   - Always allow this toolkit → approve, scope=toolkit (toolkit wildcard, persistent)
    ///   - Deny               → deny, scope=once
    ///
    /// The toolkit button is hidden when cacheKeyStrategy == 'tool+query'
    /// — toolkit wildcards don't compose with per-query gating.
    ///
    /// Mounting: the dialog is built as a full-cover child of the wrist body
    /// container (FlowDotPanelController.BodyContainer) with sibling-index
    /// last so it renders on top of whatever wrist view was active. An
    /// opaque background blocks click-through to underlying controls. On
    /// resolve, the dialog GameObject is destroyed and the underlying view
    /// becomes visible/clickable again.
    /// </summary>
    public class ToolPermissionDialog : MonoBehaviour
    {
        public readonly struct Result
        {
            public readonly string Decision; // approve | deny
            public readonly string Scope;    // once | session | tool | toolkit
            public Result(string decision, string scope) { Decision = decision; Scope = scope; }
        }

        public event Action<Result> Resolved;

        Action<Result> _onResolved;

        public static ToolPermissionDialog Build(
            RectTransform wristBody,
            string toolName,
            string toolkitName,
            string description,
            string inputsPreview,
            bool isPerQuery,
            Action<Result> onResolved)
        {
            if (wristBody == null)
            {
                TelemetryLogger.Warn("ToolPermissionDialog",
                    "Build called with null wristBody — dialog will not appear. " +
                    "CallView.Mount(body) must run before any permission gate.");
                // Resolve as deny so the agent worker does not hang. The
                // user couldn't make an informed choice; fail closed.
                onResolved?.Invoke(new Result(PermissionDecisions.Deny, PermissionScopes.Once));
                return null;
            }

            // Full-cover root sized to the wrist body container. Last sibling
            // index so it renders on top of whatever wrist view was active.
            var go = new GameObject("ToolPermissionDialog",
                typeof(RectTransform), typeof(Image));
            go.transform.SetParent(wristBody, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.SetAsLastSibling();

            // Opaque background — blocks click-through to the underlying
            // wrist view's controls so the user can't miss the prompt and
            // accidentally interact with whatever was previously active.
            var bg = go.GetComponent<Image>();
            bg.color = new Color(0.05f, 0.07f, 0.10f, 0.96f);
            bg.raycastTarget = true;

            var dlg = go.AddComponent<ToolPermissionDialog>();
            dlg._onResolved = onResolved;
            dlg.BuildBody(rt, toolName, toolkitName, description, inputsPreview, isPerQuery);
            return dlg;
            // Note: alert sound is NOT played here. The wrist body container
            // can be inactive (palm down) when the dialog is built, and
            // AudioSources on inactive hierarchies don't play. CallView plays
            // the sound from its always-active host GameObject so the user
            // hears the cue even with their palm down.
        }

        void BuildBody(
            RectTransform body,
            string toolName,
            string toolkitName,
            string description,
            string inputsPreview,
            bool isPerQuery)
        {
            // Title — "<toolkitTitle>: <toolTitle>"
            string title = string.IsNullOrEmpty(toolkitName)
                ? toolName
                : $"{toolkitName}: {toolName}";
            BuildTitleText(body, title);

            // Body — description + per-query hint + inputs preview
            BuildDescriptionBlock(body, description, inputsPreview, isPerQuery);

            // Five buttons in a vertical column at the bottom.
            BuildButtonColumn(body, isPerQuery);
        }

        void BuildTitleText(RectTransform body, string title)
        {
            var go = new GameObject("Title", typeof(RectTransform));
            go.transform.SetParent(body, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(0, 36);
            rt.anchoredPosition = new Vector2(0, -6);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = title;
            tmp.fontSize = 16;
            tmp.color = Color.white;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            EnableWordWrap(tmp);
        }

        void BuildDescriptionBlock(RectTransform body, string description, string inputsPreview, bool isPerQuery)
        {
            // Description text — fills the area between title and button column.
            // Wrist body is ~smaller than the spatial panel, so use compact
            // typography and tighter offsets.
            var go = new GameObject("Description", typeof(RectTransform));
            go.transform.SetParent(body, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 1);
            // 5 buttons × 36px row + 4 × 4px spacing = ~196px. Leave 8px
            // gutter at top + 8px at bottom of column.
            rt.offsetMin = new Vector2(8, 200);
            rt.offsetMax = new Vector2(-8, -44);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            string text = string.IsNullOrEmpty(description)
                ? "The agent wants to run this tool."
                : description;
            if (!string.IsNullOrEmpty(inputsPreview))
            {
                text += $"\n\nInputs:\n{inputsPreview}";
            }
            if (isPerQuery)
            {
                text += "\n\n<i>Allowing applies only to this exact request.</i>";
            }
            tmp.text = text;
            tmp.fontSize = 13;
            tmp.color = UiTokens.PillButtonText;
            tmp.alignment = TextAlignmentOptions.TopLeft;
            tmp.raycastTarget = false;
            EnableWordWrap(tmp);
        }

        void BuildButtonColumn(RectTransform body, bool isPerQuery)
        {
            var col = new GameObject("Buttons", typeof(RectTransform), typeof(VerticalLayoutGroup));
            col.transform.SetParent(body, false);
            var rt = (RectTransform)col.transform;
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.sizeDelta = new Vector2(0, 196);
            rt.anchoredPosition = new Vector2(0, 4);
            var vlg = col.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 4;
            vlg.padding = new RectOffset(8, 8, 2, 2);
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            BuildScopeButton(col.transform, "Allow once",
                UiTokens.OliveAccent,
                () => Resolve(PermissionDecisions.Approve, PermissionScopes.Once));

            BuildScopeButton(col.transform, "Allow for this call",
                UiTokens.PillButtonFill,
                () => Resolve(PermissionDecisions.Approve, PermissionScopes.Session));

            BuildScopeButton(col.transform, "Always allow this tool",
                UiTokens.PillButtonFill,
                () => Resolve(PermissionDecisions.Approve, PermissionScopes.Tool));

            // Toolkit-wildcard button is hidden for per-query strategies —
            // a wildcard grant doesn't compose with per-query gating.
            if (!isPerQuery)
            {
                BuildScopeButton(col.transform, "Always allow this toolkit",
                    UiTokens.PillButtonFill,
                    () => Resolve(PermissionDecisions.Approve, PermissionScopes.Toolkit));
            }

            BuildScopeButton(col.transform, "Deny",
                UiTokens.WarningAccent,
                () => Resolve(PermissionDecisions.Deny, PermissionScopes.Once));
        }

        void BuildScopeButton(Transform parent, string label, Color bgColor, Action onClick)
        {
            var btn = PillButton.Build(parent, label);
            btn.Background.color = bgColor;
            btn.Clicked += onClick;
            // Compact wrist row sizing — narrower than the spatial dialog.
            var le = btn.gameObject.GetComponent<LayoutElement>();
            if (le == null) le = btn.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 32;
            le.minHeight = 28;
            le.flexibleWidth = 1;
            if (btn.Label != null) btn.Label.fontSize = 13;
        }

        void Resolve(string decision, string scope)
        {
            try
            {
                var result = new Result(decision, scope);
                _onResolved?.Invoke(result);
                Resolved?.Invoke(result);
            }
            finally
            {
                Destroy(gameObject);
            }
        }

        static void EnableWordWrap(TextMeshProUGUI tmp)
        {
            var t = tmp.GetType();
            var p = t.GetProperty("textWrappingMode");
            if (p != null) { p.SetValue(tmp, System.Enum.ToObject(p.PropertyType, 1)); return; }
            var legacy = t.GetProperty("enableWordWrapping");
            if (legacy != null) legacy.SetValue(tmp, true);
        }
    }
}
