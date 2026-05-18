using UnityEngine;
using UnityEngine.UI;
using FlowDot.VR.Agent;
using FlowDot.VR.Bootstrap;

namespace FlowDot.VR.UI
{
    /// <summary>
    /// Three-button row: Simple / Capable / Complex. Wires their onClick
    /// handlers to AgentRuntime.SetTier and visually highlights the
    /// selected one.
    /// </summary>
    public class TierChipRow : MonoBehaviour
    {
        public Button SimpleButton;
        public Button CapableButton;
        public Button ComplexButton;

        public Color SelectedColor = new Color(0.302f, 0.565f, 0.478f, 1f); // olive #4d907a
        public Color UnselectedColor = new Color(0.16f, 0.18f, 0.22f, 1f);

        FlowDotBootstrap _boot;

        void OnEnable()
        {
            _boot = FlowDotBootstrap.Instance;
            if (SimpleButton != null) SimpleButton.onClick.AddListener(() => Select(LlmTier.Simple));
            if (CapableButton != null) CapableButton.onClick.AddListener(() => Select(LlmTier.Capable));
            if (ComplexButton != null) ComplexButton.onClick.AddListener(() => Select(LlmTier.Complex));
            Refresh();
        }

        void OnDisable()
        {
            if (SimpleButton != null) SimpleButton.onClick.RemoveAllListeners();
            if (CapableButton != null) CapableButton.onClick.RemoveAllListeners();
            if (ComplexButton != null) ComplexButton.onClick.RemoveAllListeners();
        }

        void Select(LlmTier tier)
        {
            if (_boot == null || _boot.Agent == null) return;
            _boot.Agent.SetTier(tier);
            Refresh();
        }

        void Refresh()
        {
            LlmTier current = _boot != null && _boot.Agent != null ? _boot.Agent.Tier : LlmTier.Capable;
            SetButtonColor(SimpleButton, current == LlmTier.Simple);
            SetButtonColor(CapableButton, current == LlmTier.Capable);
            SetButtonColor(ComplexButton, current == LlmTier.Complex);
        }

        void SetButtonColor(Button b, bool selected)
        {
            if (b == null) return;
            var img = b.GetComponent<Image>();
            if (img != null) img.color = selected ? SelectedColor : UnselectedColor;
        }
    }
}
