using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FlowDot.VR.Bootstrap;
using FlowDot.VR.Services;

namespace FlowDot.VR.UI
{
    /// <summary>
    /// Spatial settings panel. Three rows:
    ///   1. FlowDot account — Sign in (browser-poll) / Sign out
    ///   2. OpenAI OAuth   — Connect / Disconnect, status
    ///   3. Provider chain — read-only live chain text
    /// All interactive bits are TMP/uGUI controls that XR ray + poke
    /// interactors handle natively (no extra wiring needed; that's why we
    /// use a World-Space Canvas + TrackedDeviceGraphicRaycaster).
    /// </summary>
    public class FlowDotSettingsPanel : MonoBehaviour
    {
        [Header("Account row")]
        public Button SignInButton;
        public Button SignOutButton;
        public TMP_Text AccountStatusLabel;

        [Header("OAuth row")]
        public Button OAuthConnectButton;
        public Button OAuthDisconnectButton;
        public TMP_Text OAuthStatusLabel;

        [Header("Status / chain")]
        public TMP_Text StatusLine;

        FlowDotBootstrap _boot;
        CancellationTokenSource _signInCts;
        CancellationTokenSource _oauthCts;

        void OnEnable()
        {
            // Same lesson as FlowDotChatPanel: register button listeners
            // UNCONDITIONALLY. Bootstrap availability is checked inside the
            // handlers (which already log if it's missing). An early return
            // here was leaving SendButton/etc. with no listeners registered
            // when Awake order put this OnEnable before Bootstrap.Awake.
            if (SignInButton != null) SignInButton.onClick.AddListener(OnSignInClicked);
            if (SignOutButton != null) SignOutButton.onClick.AddListener(OnSignOutClicked);
            if (OAuthConnectButton != null) OAuthConnectButton.onClick.AddListener(OnOAuthConnectClicked);
            if (OAuthDisconnectButton != null) OAuthDisconnectButton.onClick.AddListener(OnOAuthDisconnectClicked);

            _boot = FlowDotBootstrap.Instance;
            if (_boot != null)
            {
                _boot.Auth.AuthStateChanged += _ => Refresh();
                _boot.OAuth.AttachedChanged += _ => Refresh();
                Refresh();
                SetStatus("Ready.");
                TelemetryLogger.Info("UI", "SettingsPanel OnEnable: bootstrap bound");
            }
            else
            {
                TelemetryLogger.Warn("UI", "SettingsPanel OnEnable: bootstrap null — handlers will retry on click");
            }
        }

        void OnDisable()
        {
            if (SignInButton != null) SignInButton.onClick.RemoveListener(OnSignInClicked);
            if (SignOutButton != null) SignOutButton.onClick.RemoveListener(OnSignOutClicked);
            if (OAuthConnectButton != null) OAuthConnectButton.onClick.RemoveListener(OnOAuthConnectClicked);
            if (OAuthDisconnectButton != null) OAuthDisconnectButton.onClick.RemoveListener(OnOAuthDisconnectClicked);
            _signInCts?.Cancel();
            _oauthCts?.Cancel();
        }

        // ---------- Button handlers ----------
        // EVERY async void handler must wrap the whole body in try/catch.
        // `async void` swallows synchronous exceptions to the
        // SynchronizationContext, where they vanish into a logcat black hole
        // — UI shows nothing, logs show nothing. Wrap explicitly.

        async void OnSignInClicked()
        {
            try
            {
                if (!EnsureBootstrap()) { SetStatus("Bootstrap not ready"); return; }
                _signInCts?.Cancel();
                _signInCts = new CancellationTokenSource();
                SetStatus("Starting browser sign-in...");
                bool ok = await _boot.Auth.BeginBrowserLoginAsync(_signInCts.Token, SetStatus);
                if (!ok) SetStatus("Sign-in did not complete.");
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("UI/SignIn", ex);
                SetStatus($"Sign-in error: {ex.Message}");
            }
        }

        async void OnSignOutClicked()
        {
            try
            {
                if (!EnsureBootstrap()) { SetStatus("Bootstrap not ready"); return; }
                SetStatus("Signing out...");
                await _boot.Auth.LogoutAsync();
                SetStatus("Signed out.");
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("UI/SignOut", ex);
                SetStatus($"Sign-out error: {ex.Message}");
            }
        }

        async void OnOAuthConnectClicked()
        {
            try
            {
                if (!EnsureBootstrap()) { SetStatus("Bootstrap not ready"); return; }
                _oauthCts?.Cancel();
                _oauthCts = new CancellationTokenSource();
                SetStatus("Starting OpenAI connect...");
                bool ok = await _boot.OAuth.ConnectOpenAIAsync(_oauthCts.Token, SetStatus);
                if (!ok) SetStatus("OAuth connect did not complete.");
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("UI/OAuthConnect", ex);
                SetStatus($"OAuth error: {ex.Message}");
            }
        }

        void OnOAuthDisconnectClicked()
        {
            try
            {
                if (!EnsureBootstrap()) { SetStatus("Bootstrap not ready"); return; }
                _boot.OAuth.Disconnect();
                SetStatus("OAuth disconnected.");
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("UI/OAuthDisconnect", ex);
                SetStatus($"Disconnect error: {ex.Message}");
            }
        }

        // ---------- View ----------

        void Refresh()
        {
            if (_boot == null) return;
            bool signedIn = _boot.Auth.IsAuthenticated;
            bool oauth = _boot.OAuth.IsAttached;

            if (SignInButton != null) SignInButton.gameObject.SetActive(!signedIn);
            if (SignOutButton != null) SignOutButton.gameObject.SetActive(signedIn);
            if (OAuthConnectButton != null) OAuthConnectButton.gameObject.SetActive(!oauth);
            if (OAuthDisconnectButton != null) OAuthDisconnectButton.gameObject.SetActive(oauth);

            if (AccountStatusLabel != null)
            {
                AccountStatusLabel.text = signedIn
                    ? $"Signed in: {_boot.Auth.User?.email ?? "(unknown)"}"
                    : "Not signed in";
            }
            if (OAuthStatusLabel != null)
            {
                OAuthStatusLabel.text = oauth
                    ? $"OpenAI · {_boot.OAuth.Model}"
                    : "Not connected";
            }
        }

        void SetStatus(string msg)
        {
            if (StatusLine != null) StatusLine.text = msg;
            TelemetryLogger.Info("UI", msg);
        }

        /// <summary>
        /// Late-bind the bootstrap if OnEnable ran before
        /// FlowDotBootstrap.Awake (script execution order race).
        /// </summary>
        bool EnsureBootstrap()
        {
            if (_boot != null) return true;
            _boot = FlowDotBootstrap.Instance;
            if (_boot == null) return false;
            _boot.Auth.AuthStateChanged += _ => Refresh();
            _boot.OAuth.AttachedChanged += _ => Refresh();
            Refresh();
            TelemetryLogger.Info("UI", "Settings: bootstrap late-bound");
            return true;
        }
    }
}
