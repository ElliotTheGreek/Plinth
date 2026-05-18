using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FlowDot.VR.UI.Widgets
{
    /// <summary>
    /// One row in a setting list. Layout: label flush-left, control
    /// flush-right, both vertically centered. Height fixed at
    /// UiTokens.RowHeight.
    ///
    /// Use the Build(parent, label) factory then call SetControl(...)
    /// to attach a PillButton, PillToggle, or any RectTransform-backed
    /// control on the right side.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class RowItem : MonoBehaviour
    {
        public TextMeshProUGUI Label { get; private set; }
        public RectTransform ControlSlot { get; private set; }

        public static RowItem Build(Transform parent, string label)
        {
            var go = new GameObject("Row", typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(0, UiTokens.RowHeight);

            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = UiTokens.RowHeight;
            le.minHeight = UiTokens.RowHeight;
            le.flexibleHeight = 0;

            // Label (flush-left, vertically centered)
            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(go.transform, false);
            var labelRt = (RectTransform)labelGo.transform;
            labelRt.anchorMin = new Vector2(0, 0.5f);
            labelRt.anchorMax = new Vector2(0.45f, 0.5f);
            labelRt.pivot = new Vector2(0, 0.5f);
            labelRt.sizeDelta = new Vector2(0, UiTokens.RowHeight - 8);
            labelRt.anchoredPosition = new Vector2(8, 0);

            var labelTmp = labelGo.AddComponent<TextMeshProUGUI>();
            labelTmp.text = label;
            labelTmp.fontSize = UiTokens.RowLabelFontSize;
            labelTmp.color = UiTokens.RowLabelColor;
            labelTmp.alignment = TextAlignmentOptions.MidlineLeft;
            labelTmp.raycastTarget = false;

            // Control slot (flush-right, vertically centered)
            var slotGo = new GameObject("Control", typeof(RectTransform));
            slotGo.transform.SetParent(go.transform, false);
            var slotRt = (RectTransform)slotGo.transform;
            slotRt.anchorMin = new Vector2(1, 0.5f);
            slotRt.anchorMax = new Vector2(1, 0.5f);
            slotRt.pivot = new Vector2(1, 0.5f);
            slotRt.anchoredPosition = new Vector2(-8, 0);
            slotRt.sizeDelta = new Vector2(0, UiTokens.RowHeight - 8);

            var row = go.AddComponent<RowItem>();
            row.Label = labelTmp;
            row.ControlSlot = slotRt;
            return row;
        }

        /// <summary>Place the control RectTransform into the right-aligned slot
        /// and resize the slot to fit the control's preferred size.</summary>
        public void SetControl(RectTransform control)
        {
            if (control == null) return;
            control.SetParent(ControlSlot, false);
            control.anchorMin = new Vector2(1, 0.5f);
            control.anchorMax = new Vector2(1, 0.5f);
            control.pivot = new Vector2(1, 0.5f);
            control.anchoredPosition = Vector2.zero;
            ControlSlot.sizeDelta = control.sizeDelta;
        }
    }
}
