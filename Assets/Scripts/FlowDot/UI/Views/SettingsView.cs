using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Templates.MR;
using FlowDot.VR.Bootstrap;
using FlowDot.VR.Services;
using FlowDot.VR.Agent;
using FlowDot.VR.UI.Widgets;
using FlowDot.VR.UI.World;

namespace FlowDot.VR.UI.Views
{
    /// <summary>
    /// Settings view rendered inside the wrist hand menu's body. Six rows:
    ///   - Account    pill button (chevron)  → starts browser sign-in / shows email
    ///   - OAuth      pill button (chevron)  → connect / disconnect OpenAI
    ///   - Tier       pill button (chevron)  → tap-cycles Simple/Capable/Complex
    ///   - Provider   read-only chain text   → "oauth/openai/gpt-5.4" or "flowdot/..."
    ///   - Sign out   pill button (chevron)  → only shown when authenticated
    ///   - Status     small hint text
    ///
    /// Reads/writes live state from FlowDotBootstrap services — same
    /// behavior as the old FlowDotSettingsPanel, just different rendering.
    /// </summary>
    public class SettingsView : MonoBehaviour, IFlowDotView
    {
        public string Key => "settings";
        public string Title => "FlowDot";
        public bool IsVisible => gameObject.activeSelf;
        public bool IsPinned => false; // body-resident view — pinning is spatial-panel-only

        FlowDotBootstrap _boot;
        PillButton _accountPill;
        PillButton _oauthPill;
        PillButton _tierPill;
        TextMeshProUGUI _providerText;
        PillToggle _passthroughToggle;
        ARFeatureController _arFeatures;
        PillButton _signOutPill;
        PillButton _panicPill;
        TextMeshProUGUI _statusText;

        CancellationTokenSource _signInCts;
        CancellationTokenSource _oauthCts;
        CancellationTokenSource _panicArmCts;
        bool _panicArmed;

        public static SettingsView Build(Transform parent)
        {
            var go = new GameObject("SettingsView", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go.AddComponent<SettingsView>();
        }

        public void Mount(RectTransform body)
        {
            // Stack rows in a VerticalLayoutGroup so they auto-arrange.
            var vlg = gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 8;
            vlg.padding = new RectOffset(0, 0, 8, 8);
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Account row
            var accountRow = RowItem.Build(transform, "Account");
            _accountPill = PillButton.Build(transform, "Sign in", chevron: true);
            _accountPill.Clicked += OnAccountClicked;
            accountRow.SetControl((RectTransform)_accountPill.transform);

            // OAuth row
            var oauthRow = RowItem.Build(transform, "OpenAI OAuth");
            _oauthPill = PillButton.Build(transform, "Connect", chevron: true);
            _oauthPill.Clicked += OnOAuthClicked;
            oauthRow.SetControl((RectTransform)_oauthPill.transform);

            // Tier row
            var tierRow = RowItem.Build(transform, "Tier");
            _tierPill = PillButton.Build(transform, "Capable", chevron: true);
            _tierPill.Clicked += OnTierClicked;
            tierRow.SetControl((RectTransform)_tierPill.transform);

            // Passthrough toggle — drives MR Template's ARFeatureController
            // (flips ARCameraManager.enabled). Default state mirrors whatever
            // the AR Camera Manager is set to at scene load.
            _arFeatures = FindFirstObjectByType<ARFeatureController>();
            bool passthroughOn = _arFeatures != null && _arFeatures.arCameraManager != null
                && _arFeatures.arCameraManager.enabled;
            var passthroughRow = RowItem.Build(transform, "Passthrough");
            _passthroughToggle = PillToggle.Build(transform, initial: passthroughOn);
            _passthroughToggle.ValueChanged += OnPassthroughToggled;
            passthroughRow.SetControl((RectTransform)_passthroughToggle.transform);

            // Provider chain (read-only)
            var providerRow = RowItem.Build(transform, "Provider");
            var providerLabelGo = new GameObject("ProviderText", typeof(RectTransform));
            providerLabelGo.transform.SetParent(transform, false);
            var pRt = (RectTransform)providerLabelGo.transform;
            pRt.sizeDelta = new Vector2(280, UiTokens.PillButtonHeight);
            _providerText = providerLabelGo.AddComponent<TextMeshProUGUI>();
            _providerText.fontSize = 16;
            _providerText.color = UiTokens.StatusColor;
            _providerText.alignment = TextAlignmentOptions.MidlineRight;
            _providerText.text = "(loading...)";
            _providerText.raycastTarget = false;
            providerRow.SetControl(pRt);

            // Permissions row — opens the wrist-resident PermissionsView so
            // the user can audit and revoke "Always allow" tool grants
            // (mirrors mobile's shield-icon Tool Permissions sheet,
            // CALLING.md §4.5).
            var permissionsRow = RowItem.Build(transform, "Permissions");
            var permissionsPill = PillButton.Build(transform, "Manage", chevron: true);
            permissionsPill.Clicked += OnPermissionsClicked;
            permissionsRow.SetControl((RectTransform)permissionsPill.transform);

            // Sign out row (visible only when signed in)
            var signOutRow = RowItem.Build(transform, "Account");
            _signOutPill = PillButton.Build(transform, "Sign out", chevron: true);
            _signOutPill.Clicked += OnSignOutClicked;
            signOutRow.SetControl((RectTransform)_signOutPill.transform);
            signOutRow.gameObject.SetActive(false);
            // Tagged so Refresh can flip its visibility.
            signOutRow.gameObject.name = "Row_SignOut";

            // Emergency stop row — placed directly under Sign out to mirror
            // the mobile drawer pattern. Hidden when not signed in (the call
            // requires a Sanctum token). Two-tap arming (3s window) prevents
            // accidental presses. PANIC.md §5.8.
            var panicRow = RowItem.Build(transform, "Emergency stop");
            _panicPill = PillButton.Build(transform, "Emergency stop", chevron: false);
            _panicPill.Clicked += OnPanicClicked;
            panicRow.SetControl((RectTransform)_panicPill.transform);
            panicRow.gameObject.SetActive(false);
            panicRow.gameObject.name = "Row_Panic";

            // Status text (small hint at bottom)
            var statusGo = new GameObject("Status", typeof(RectTransform));
            statusGo.transform.SetParent(transform, false);
            var sRt = (RectTransform)statusGo.transform;
            sRt.sizeDelta = new Vector2(0, 24);
            _statusText = statusGo.AddComponent<TextMeshProUGUI>();
            _statusText.fontSize = UiTokens.StatusFontSize;
            _statusText.color = UiTokens.StatusColor;
            _statusText.alignment = TextAlignmentOptions.Center;
            _statusText.text = "Ready.";
            _statusText.raycastTarget = false;
            var sLe = statusGo.AddComponent<LayoutElement>();
            sLe.preferredHeight = 24;
        }

        public void SetVisible(bool visible) => gameObject.SetActive(visible);

        public void Recall(Camera headCamera) { /* body-resident view — no spatial pose */ }

        public void Refresh()
        {
            _boot ??= FlowDotBootstrap.Instance;
            if (_boot == null) return;

            bool signedIn = _boot.Auth.IsAuthenticated;
            bool oauthAttached = _boot.OAuth.IsAttached;

            // Account pill
            _accountPill?.SetText(signedIn
                ? (_boot.Auth.User?.email ?? "Signed in")
                : "Sign in");

            // OAuth pill
            _oauthPill?.SetText(oauthAttached
                ? $"openai · {_boot.OAuth.Model ?? "gpt-5.4"}"
                : "Connect");

            // Tier pill
            _tierPill?.SetText(_boot.Agent.Tier.ToString());

            // Provider chain
            if (_providerText != null) _providerText.text = _boot.Agent.ProviderChain;

            // Sign out row visibility
            var signOutRow = transform.Find("Row_SignOut");
            if (signOutRow != null) signOutRow.gameObject.SetActive(signedIn);

            // Emergency stop row visibility (auth-gated)
            var panicRow = transform.Find("Row_Panic");
            if (panicRow != null) panicRow.gameObject.SetActive(signedIn);
        }

        void OnEnable()
        {
            _boot = FlowDotBootstrap.Instance;
            if (_boot != null)
            {
                _boot.Auth.AuthStateChanged += _ => Refresh();
                _boot.OAuth.AttachedChanged += _ => Refresh();
                _boot.Agent.StateChanged += Refresh;
            }
            Refresh();
        }

        // ---------- Button handlers (try/catch + late-bind, the established pattern) ----------

        async void OnAccountClicked()
        {
            try
            {
                _boot ??= FlowDotBootstrap.Instance;
                if (_boot == null) { SetStatus("Bootstrap not ready"); return; }
                if (_boot.Auth.IsAuthenticated)
                {
                    SetStatus("Already signed in");
                    return;
                }
                _signInCts?.Cancel();
                _signInCts = new CancellationTokenSource();
                SetStatus("Starting browser sign-in...");
                bool ok = await _boot.Auth.BeginBrowserLoginAsync(_signInCts.Token, SetStatus);
                if (!ok) SetStatus("Sign-in did not complete");
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("Settings/SignIn", ex);
                SetStatus($"Sign-in error: {ex.Message}");
            }
        }

        async void OnSignOutClicked()
        {
            try
            {
                _boot ??= FlowDotBootstrap.Instance;
                if (_boot == null) return;
                SetStatus("Signing out...");
                await _boot.Auth.LogoutAsync();
                SetStatus("Signed out");
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("Settings/SignOut", ex);
                SetStatus($"Sign-out error: {ex.Message}");
            }
        }

        async void OnOAuthClicked()
        {
            try
            {
                _boot ??= FlowDotBootstrap.Instance;
                if (_boot == null) { SetStatus("Bootstrap not ready"); return; }
                if (_boot.OAuth.IsAttached)
                {
                    _boot.OAuth.Disconnect();
                    SetStatus("OAuth disconnected");
                    return;
                }
                _oauthCts?.Cancel();
                _oauthCts = new CancellationTokenSource();
                SetStatus("Starting OpenAI connect...");
                bool ok = await _boot.OAuth.ConnectOpenAIAsync(_oauthCts.Token, SetStatus);
                if (!ok) SetStatus("OAuth did not complete");
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("Settings/OAuth", ex);
                SetStatus($"OAuth error: {ex.Message}");
            }
        }

        void OnPassthroughToggled(bool on)
        {
            try
            {
                if (_arFeatures == null) _arFeatures = FindFirstObjectByType<ARFeatureController>();
                if (_arFeatures == null)
                {
                    SetStatus("Passthrough: ARFeatureController not in scene");
                    return;
                }
                _arFeatures.TogglePassthrough(on);
                SetStatus(on ? "Passthrough on" : "Passthrough off (VR background)");
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("Settings/Passthrough", ex);
                SetStatus($"Passthrough error: {ex.Message}");
            }
        }

        void OnPermissionsClicked()
        {
            try
            {
                var ctrl = FindFirstObjectByType<FlowDotPanelController>(FindObjectsInactive.Include);
                if (ctrl == null)
                {
                    SetStatus("Panel controller not found");
                    return;
                }
                ctrl.ShowView("permissions");
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("Settings/Permissions", ex);
                SetStatus($"Permissions error: {ex.Message}");
            }
        }

        void OnTierClicked()
        {
            try
            {
                _boot ??= FlowDotBootstrap.Instance;
                if (_boot == null) return;
                // Cycle Simple → Capable → Complex → Simple
                var next = _boot.Agent.Tier switch
                {
                    LlmTier.Simple => LlmTier.Capable,
                    LlmTier.Capable => LlmTier.Complex,
                    _ => LlmTier.Simple
                };
                _boot.Agent.SetTier(next);
                Refresh();
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("Settings/Tier", ex);
            }
        }

        void SetStatus(string msg)
        {
            if (_statusText != null) _statusText.text = msg;
            TelemetryLogger.Info("Settings", msg);
        }

        // ---------- Emergency stop (PANIC.md §5.8) ----------

        void OnPanicClicked()
        {
            if (!_panicArmed)
            {
                _panicArmed = true;
                if (_panicPill != null)
                {
                    _panicPill.SetText("Tap again to STOP");
                    if (_panicPill.Background != null) _panicPill.Background.color = UiTokens.WarningAccent;
                }
                _panicArmCts?.Cancel();
                _panicArmCts = new CancellationTokenSource();
                _ = DisarmAfterDelayAsync(_panicArmCts.Token);
                SetStatus("Tap again within 3 seconds to confirm.");
                return;
            }

            _panicArmCts?.Cancel();
            _panicArmed = false;
            if (_panicPill != null) _panicPill.SetText("Activating...");
            SetStatus("Emergency stop activating...");

            // Local instant feedback — collapse open spatial panels even if
            // the Hub call below fails.
            try
            {
                var mgr = WorldPanelManager.Instance;
                if (mgr != null) mgr.DespawnAll();
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Warn("Settings/Panic", $"DespawnAll failed: {ex.Message}");
            }

            _ = InvokeHubPanicAsync();
        }

        async Task DisarmAfterDelayAsync(CancellationToken ct)
        {
            try
            {
                await Task.Delay(3000, ct);
                if (!ct.IsCancellationRequested) Disarm();
            }
            catch (TaskCanceledException) { }
        }

        void Disarm()
        {
            _panicArmed = false;
            if (_panicPill != null)
            {
                _panicPill.SetText("Emergency stop");
                if (_panicPill.Background != null) _panicPill.Background.color = UiTokens.PillButtonFill;
            }
        }

        async Task InvokeHubPanicAsync()
        {
            try
            {
                _boot ??= FlowDotBootstrap.Instance;
                if (_boot == null || _boot.Hub == null)
                {
                    SetStatus("Hub client unavailable.");
                    return;
                }
                if (string.IsNullOrEmpty(_boot.Hub.AuthToken))
                {
                    SetStatus("Sign in first to activate emergency stop.");
                    return;
                }
                // T4 mitigation per PANIC.md §12.2 — panic invocation must NOT
                // carry recipe/goal mode (server rejects). Restore the prior
                // mode in finally so other call paths aren't disturbed.
                var prevMode = _boot.Hub.FlowDotMode;
                try
                {
                    _boot.Hub.FlowDotMode = "agent";
                    var result = await _boot.Hub.PanicAsync();
                    int stopped = result?.summary?.stopped_count ?? 0;
                    SetStatus($"Stopped {stopped} processes. Clear from web.");
                    TelemetryLogger.Info("Settings/Panic",
                        $"Hub panic OK; stopped {stopped}; panicked_at={result?.panicked_at}");
                }
                finally
                {
                    _boot.Hub.FlowDotMode = prevMode;
                }
            }
            catch (HubApiClient.HubApiException hex)
            {
                TelemetryLogger.Error("Settings/Panic", $"Hub panic failed {hex.StatusCode}: {hex.Body}");
                SetStatus($"Stop failed ({hex.StatusCode}).");
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("Settings/Panic", $"Hub panic threw: {ex.GetType().Name}: {ex.Message}");
                SetStatus("Stop failed (see logs).");
            }
            finally
            {
                Disarm();
            }
        }
    }
}
