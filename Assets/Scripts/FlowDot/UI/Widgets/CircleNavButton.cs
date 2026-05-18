using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FlowDot.VR.UI.Widgets
{
    /// <summary>
    /// One of the bottom-bar circle navigation buttons (the Meta-style
    /// "Settings / Agent / Characters / Knowledge / More" row).
    ///
    /// Renders a 64px circle with an inner SVG icon. Tracks active state —
    /// active circle takes the olive accent fill + bright icon, inactive
    /// gets the dark card fill + dim icon.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class CircleNavButton : MonoBehaviour
    {
        public string ViewKey { get; private set; }
        public bool IsActive { get; private set; }
        public event Action<CircleNavButton> Clicked;

        Image _bg;
        Image _icon;
        Button _button;

        public static CircleNavButton Build(
            Transform parent,
            string viewKey,
            Sprite iconSprite,
            string accessibleName = null)
        {
            var go = new GameObject($"Nav_{viewKey}", typeof(RectTransform));
            go.transform.SetParent(parent, false);

            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(UiTokens.CircleButtonDiameter, UiTokens.CircleButtonDiameter);

            var bg = go.AddComponent<Image>();
            bg.sprite = RoundedSpriteFactory.CircleSprite;
            bg.color = UiTokens.CircleInactiveFill;
            bg.preserveAspect = true;
            bg.raycastTarget = true;

            var iconGo = new GameObject("Icon", typeof(RectTransform));
            iconGo.transform.SetParent(go.transform, false);
            var iconRt = (RectTransform)iconGo.transform;
            iconRt.anchorMin = new Vector2(0.5f, 0.5f);
            iconRt.anchorMax = new Vector2(0.5f, 0.5f);
            iconRt.pivot = new Vector2(0.5f, 0.5f);
            iconRt.anchoredPosition = Vector2.zero;
            iconRt.sizeDelta = new Vector2(UiTokens.CircleIconSize, UiTokens.CircleIconSize);

            var icon = iconGo.AddComponent<Image>();
            icon.sprite = iconSprite;
            icon.color = UiTokens.CircleInactiveIcon;
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            var button = go.AddComponent<Button>();
            button.targetGraphic = bg;

            var nav = go.AddComponent<CircleNavButton>();
            nav.ViewKey = viewKey;
            nav._bg = bg;
            nav._icon = icon;
            nav._button = button;
            button.onClick.AddListener(() => nav.Clicked?.Invoke(nav));

            nav.SetActive(false);
            return nav;
        }

        public void SetActive(bool active)
        {
            IsActive = active;
            if (_bg != null) _bg.color = active ? UiTokens.CircleActiveFill : UiTokens.CircleInactiveFill;
            if (_icon != null) _icon.color = active ? UiTokens.CircleActiveIcon : UiTokens.CircleInactiveIcon;
        }
    }
}
