using System;
using UnityEngine;
using UnityEngine.UI;

namespace FlowDot.VR.UI.Widgets
{
    /// <summary>
    /// Pill-shaped on/off toggle, Meta-style. The knob slides between
    /// the two ends and the pill fill changes color (gray → olive) when ON.
    ///
    /// We don't animate (yet) — just snap on click. Animation polish is a
    /// Phase 2b nice-to-have.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class PillToggle : MonoBehaviour
    {
        public event Action<bool> ValueChanged;

        public bool IsOn { get; private set; }

        Image _bg;
        RectTransform _knobRt;

        public static PillToggle Build(Transform parent, bool initial = false)
        {
            var go = new GameObject("PillToggle", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(UiTokens.ToggleWidth, UiTokens.ToggleHeight);

            var bg = go.AddComponent<Image>();
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = UiTokens.ToggleOffFill;
            bg.raycastTarget = true;

            var knobGo = new GameObject("Knob", typeof(RectTransform));
            knobGo.transform.SetParent(go.transform, false);
            var knobRt = (RectTransform)knobGo.transform;
            float knobDiameter = UiTokens.ToggleHeight - UiTokens.ToggleKnobInset * 2;
            knobRt.anchorMin = new Vector2(0, 0.5f);
            knobRt.anchorMax = new Vector2(0, 0.5f);
            knobRt.pivot = new Vector2(0, 0.5f);
            knobRt.sizeDelta = new Vector2(knobDiameter, knobDiameter);
            var knob = knobGo.AddComponent<Image>();
            knob.sprite = RoundedSpriteFactory.CircleSprite;
            knob.color = UiTokens.ToggleKnobColor;
            knob.raycastTarget = false;
            knob.preserveAspect = true;

            var button = go.AddComponent<Button>();
            button.targetGraphic = bg;

            var toggle = go.AddComponent<PillToggle>();
            toggle._bg = bg;
            toggle._knobRt = knobRt;
            button.onClick.AddListener(() => toggle.SetValue(!toggle.IsOn));

            toggle.SetValue(initial, fireEvent: false);
            return toggle;
        }

        public void SetValue(bool on, bool fireEvent = true)
        {
            IsOn = on;
            if (_bg != null) _bg.color = on ? UiTokens.ToggleOnFill : UiTokens.ToggleOffFill;
            if (_knobRt != null)
            {
                float knobDiameter = UiTokens.ToggleHeight - UiTokens.ToggleKnobInset * 2;
                float x = on ? UiTokens.ToggleWidth - knobDiameter - UiTokens.ToggleKnobInset
                             : UiTokens.ToggleKnobInset;
                _knobRt.anchoredPosition = new Vector2(x, 0);
            }
            if (fireEvent) ValueChanged?.Invoke(on);
        }
    }
}
