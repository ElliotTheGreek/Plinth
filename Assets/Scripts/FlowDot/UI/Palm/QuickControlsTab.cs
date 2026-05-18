using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FlowDot.VR.Bootstrap;
using FlowDot.VR.Services;
using FlowDot.VR.UI.World;

namespace FlowDot.VR.UI.Palm
{
    /// <summary>
    /// Quick Controls dial/switch row. Lives inside the Dashboard tab of the
    /// palm menu. No network, no auth — these are local controls.
    /// </summary>
    public class QuickControlsTab : MonoBehaviour
    {
        [Header("Buttons")]
        public Button panicButton;
        public Button recallButton;
        public Button voiceButton;
        public Button themeButton;

        [Header("Labels")]
        public TMP_Text voiceLabel;
        public TMP_Text themeLabel;

        public enum VoiceMode { Off, PushToTalk, AlwaysOn }
        public VoiceMode voiceMode = VoiceMode.PushToTalk;

        public enum ThemeMode { Dark, Light, Auto }
        public ThemeMode themeMode = ThemeMode.Dark;

        void OnEnable()
        {
            if (panicButton != null)  panicButton.onClick.AddListener(OnPanic);
            if (recallButton != null) recallButton.onClick.AddListener(OnRecall);
            if (voiceButton != null)  voiceButton.onClick.AddListener(OnCycleVoice);
            if (themeButton != null)  themeButton.onClick.AddListener(OnCycleTheme);
            UpdateLabels();
        }

        void OnDisable()
        {
            if (panicButton != null)  panicButton.onClick.RemoveListener(OnPanic);
            if (recallButton != null) recallButton.onClick.RemoveListener(OnRecall);
            if (voiceButton != null)  voiceButton.onClick.RemoveListener(OnCycleVoice);
            if (themeButton != null)  themeButton.onClick.RemoveListener(OnCycleTheme);
        }

        void OnPanic()
        {
            TelemetryLogger.Info("QuickControls", "Panic stop pressed");

            // 1. Local: instant visual feedback — collapse every open world
            //    panel even if the Hub call below fails or auth is missing.
            var mgr = WorldPanelManager.Instance;
            if (mgr != null)
            {
                var snapshot = mgr.GetType().GetField("_open",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (snapshot?.GetValue(mgr) is System.Collections.IList list)
                {
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        if (list[i] is FlowDotWorldPanel p) mgr.Despawn(p);
                    }
                }
            }

            // 2. Server: ask the Hub PanicCoordinator to fan out (Node halt +
            //    relay stop + queue cancel + daemon broadcast + notification).
            //    See Docs/DevGuides/PANIC.md §5.8. Fire-and-forget so palm UI
            //    stays responsive; failures only log.
            _ = InvokeHubPanicAsync();
        }

        async System.Threading.Tasks.Task InvokeHubPanicAsync()
        {
            try
            {
                var bootstrap = FlowDotBootstrap.Instance;
                if (bootstrap == null || bootstrap.Hub == null)
                {
                    TelemetryLogger.Warn("QuickControls", "Hub client unavailable; skipped /hub/panic call");
                    return;
                }
                if (string.IsNullOrEmpty(bootstrap.Hub.AuthToken))
                {
                    TelemetryLogger.Warn("QuickControls", "Not signed in; skipped /hub/panic call");
                    return;
                }
                // T4 mitigation per PANIC.md §12.2 — panic invocation must
                // NOT carry recipe/goal mode (server rejects). Restore the
                // prior mode so we don't disturb other call paths.
                var prevMode = bootstrap.Hub.FlowDotMode;
                try
                {
                    bootstrap.Hub.FlowDotMode = "agent";
                    var result = await bootstrap.Hub.PanicAsync();
                    int stopped = result?.summary?.stopped_count ?? 0;
                    TelemetryLogger.Info("QuickControls",
                        $"Hub panic OK; stopped {stopped} processes; panicked_at={result?.panicked_at}");
                }
                finally
                {
                    bootstrap.Hub.FlowDotMode = prevMode;
                }
            }
            catch (HubApiClient.HubApiException hex)
            {
                TelemetryLogger.Error("QuickControls",
                    $"Hub panic failed {hex.StatusCode}: {hex.Body}");
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("QuickControls",
                    $"Hub panic threw: {ex.GetType().Name}: {ex.Message}");
            }
        }

        void OnRecall()
        {
            TelemetryLogger.Info("QuickControls", "Recall pressed");
            var mgr = WorldPanelManager.Instance;
            if (mgr != null) mgr.RecallAll();
        }

        void OnCycleVoice()
        {
            voiceMode = (VoiceMode)(((int)voiceMode + 1) % 3);
            TelemetryLogger.Info("QuickControls", $"Voice → {voiceMode}");
            UpdateLabels();
        }

        void OnCycleTheme()
        {
            themeMode = (ThemeMode)(((int)themeMode + 1) % 3);
            TelemetryLogger.Info("QuickControls", $"Theme → {themeMode}");
            UpdateLabels();
        }

        void UpdateLabels()
        {
            if (voiceLabel != null) voiceLabel.text = $"Voice: {voiceMode}";
            if (themeLabel != null) themeLabel.text = $"Theme: {themeMode}";
        }
    }
}
