using TMPro;
using UnityEngine;
using FlowDot.VR.Bootstrap;

namespace FlowDot.VR.UI
{
    /// <summary>
    /// TextMeshProUGUI binder that shows the live provider chain.
    /// Drop on any TMP text element next to the agent header. Reads
    /// AgentRuntime.ProviderChain on every state change.
    /// </summary>
    [RequireComponent(typeof(TMP_Text))]
    public class ProviderChainText : MonoBehaviour
    {
        TMP_Text _label;
        FlowDotBootstrap _boot;

        void Awake()
        {
            _label = GetComponent<TMP_Text>();
        }

        void OnEnable()
        {
            _boot = FlowDotBootstrap.Instance;
            if (_boot != null && _boot.Agent != null)
            {
                _boot.Agent.StateChanged += Refresh;
                _boot.OAuth.AttachedChanged += _ => Refresh();
            }
            Refresh();
        }

        void OnDisable()
        {
            if (_boot != null && _boot.Agent != null)
            {
                _boot.Agent.StateChanged -= Refresh;
            }
        }

        void Refresh()
        {
            if (_label == null) return;
            string chain = _boot != null && _boot.Agent != null ? _boot.Agent.ProviderChain : "(boot pending)";
            _label.text = chain;
        }
    }
}
