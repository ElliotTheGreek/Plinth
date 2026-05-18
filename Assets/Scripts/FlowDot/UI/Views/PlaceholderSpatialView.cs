using TMPro;
using UnityEngine;
using FlowDot.VR.UI.Widgets;

namespace FlowDot.VR.UI.Views
{
    /// <summary>
    /// Placeholder spatial panel for views whose backend integration is
    /// staged for a later phase (Knowledge, More). Renders a centered
    /// "Coming soon" body so the bottom-bar circle still has somewhere to
    /// dispatch users — preferable to a no-op tap.
    /// </summary>
    public class PlaceholderSpatialView : MonoBehaviour, IFlowDotView
    {
        public string Key => _key;
        public string Title => _title;
        public bool IsVisible => _panel != null && _panel.gameObject.activeSelf;
        public bool IsPinned => _panel != null && _panel.IsPinned;

        SpatialPanel _panel;
        string _key;
        string _title;
        string _bodyText;

        public static PlaceholderSpatialView Build(
            Transform sceneRoot, Camera headCamera,
            string key, string title, string bodyText, Vector3 worldOffset)
        {
            var pos = headCamera != null
                ? headCamera.transform.position + headCamera.transform.forward * 1.5f
                  + headCamera.transform.right * worldOffset.x
                  + headCamera.transform.up * worldOffset.y
                : new Vector3(worldOffset.x, 1.4f + worldOffset.y, 1.5f);

            var panel = SpatialPanel.Build(sceneRoot, title, pos, new Vector2(640, 480));
            var view = panel.gameObject.AddComponent<PlaceholderSpatialView>();
            view._panel = panel;
            view._key = key;
            view._title = title;
            view._bodyText = bodyText;
            view.BuildBody(panel.Body);
            view.SetVisible(false);
            return view;
        }

        public void Mount(RectTransform body) { /* spatial panel — content goes in SpatialPanel.Body */ }
        public void SetVisible(bool visible) => _panel?.SetVisible(visible);
        public void Recall(Camera headCamera) => _panel?.Recall(headCamera);
        public void Refresh() { /* placeholder: nothing dynamic */ }

        void BuildBody(RectTransform body)
        {
            var go = new GameObject("Body", typeof(RectTransform));
            go.transform.SetParent(body, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(24, 24);
            rt.offsetMax = new Vector2(-24, -24);

            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = _bodyText;
            tmp.fontSize = 22;
            tmp.color = UiTokens.StatusColor;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;

            // Word-wrap via reflection — TMP's word-wrap property name varies
            // across versions (textWrappingMode vs enableWordWrapping). Same
            // dance as AgentSpatialView.
            var t = tmp.GetType();
            var p = t.GetProperty("textWrappingMode");
            if (p != null) p.SetValue(tmp, System.Enum.ToObject(p.PropertyType, 1));
            else
            {
                var legacy = t.GetProperty("enableWordWrapping");
                if (legacy != null) legacy.SetValue(tmp, true);
            }
        }
    }
}
