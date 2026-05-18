using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FlowDot.VR.UI.World
{
    /// <summary>
    /// Generic world-space panel: handle bar (close / pin / title) + content slot.
    /// Spawned by WorldPanelManager. Pin toggle hands off lazy-follow to a
    /// world-locked freeze.
    /// </summary>
    public class FlowDotWorldPanel : MonoBehaviour
    {
        [Header("Identity")]
        public string surfaceName;
        public TMP_Text titleLabel;

        [Header("Handle")]
        public Button closeButton;
        public Button pinButton;
        public Image pinIcon;

        [Header("Content")]
        public RectTransform contentContainer;

        [Header("Behavior")]
        public DeadZoneLazyFollow follow;

        bool _pinned;

        void OnEnable()
        {
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (pinButton != null) pinButton.onClick.AddListener(TogglePin);
            ApplyPinVisual();
        }

        void OnDisable()
        {
            if (closeButton != null) closeButton.onClick.RemoveListener(Close);
            if (pinButton != null) pinButton.onClick.RemoveListener(TogglePin);
        }

        public void SetTitle(string title)
        {
            surfaceName = title;
            if (titleLabel != null) titleLabel.text = title;
        }

        public void TogglePin()
        {
            _pinned = !_pinned;
            if (follow != null) follow.enabled = !_pinned;
            ApplyPinVisual();
        }

        public void Close()
        {
            var mgr = WorldPanelManager.Instance;
            if (mgr != null) mgr.Despawn(this);
            else Destroy(gameObject);
        }

        void ApplyPinVisual()
        {
            if (pinIcon != null) pinIcon.color = _pinned ? Color.white : new Color(1f, 1f, 1f, 0.5f);
        }
    }
}
