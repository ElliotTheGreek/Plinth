using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FlowDot.VR.UI.Widgets
{
    /// <summary>
    /// Right-side pill button used in setting rows: "Randomize ▸",
    /// "Connected · gpt-5.4 ▸", etc.
    ///
    /// Auto-sizes width to label content, with a min width and a
    /// trailing chevron when chevron=true.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class PillButton : MonoBehaviour
    {
        public event Action Clicked;
        public TextMeshProUGUI Label { get; private set; }
        public Image Background { get; private set; }

        public static PillButton Build(Transform parent, string text, bool chevron = false)
        {
            var go = new GameObject("PillButton", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(UiTokens.PillButtonMinWidth, UiTokens.PillButtonHeight);

            var bg = go.AddComponent<Image>();
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = UiTokens.PillButtonFill;
            bg.raycastTarget = true;

            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(go.transform, false);
            var labelRt = (RectTransform)labelGo.transform;
            labelRt.anchorMin = new Vector2(0, 0);
            labelRt.anchorMax = new Vector2(1, 1);
            labelRt.offsetMin = new Vector2(16, 0);
            labelRt.offsetMax = new Vector2(chevron ? -32 : -16, 0);
            var label = labelGo.AddComponent<TextMeshProUGUI>();
            label.text = text;
            label.fontSize = UiTokens.PillButtonFontSize;
            label.color = UiTokens.PillButtonText;
            label.alignment = TextAlignmentOptions.Left;
            label.raycastTarget = false;

            if (chevron)
            {
                var chevGo = new GameObject("Chevron", typeof(RectTransform));
                chevGo.transform.SetParent(go.transform, false);
                var chevRt = (RectTransform)chevGo.transform;
                chevRt.anchorMin = new Vector2(1, 0.5f);
                chevRt.anchorMax = new Vector2(1, 0.5f);
                chevRt.pivot = new Vector2(1, 0.5f);
                chevRt.anchoredPosition = new Vector2(-12, 0);
                chevRt.sizeDelta = new Vector2(16, 16);
                var chev = chevGo.AddComponent<TextMeshProUGUI>();
                chev.text = "›";
                chev.fontSize = UiTokens.PillButtonFontSize + 4;
                chev.color = UiTokens.PillButtonText;
                chev.alignment = TextAlignmentOptions.Center;
                chev.raycastTarget = false;
            }

            var button = go.AddComponent<Button>();
            button.targetGraphic = bg;
            // Color tint on press
            var colors = button.colors;
            colors.highlightedColor = UiTokens.PillButtonHoverFill;
            colors.pressedColor = UiTokens.OliveAccent * 0.85f;
            colors.normalColor = Color.white;
            colors.selectedColor = Color.white;
            button.colors = colors;

            var pill = go.AddComponent<PillButton>();
            pill.Label = label;
            pill.Background = bg;
            button.onClick.AddListener(() => pill.Clicked?.Invoke());
            return pill;
        }

        public void SetText(string text)
        {
            if (Label != null) Label.text = text;
        }
    }
}
