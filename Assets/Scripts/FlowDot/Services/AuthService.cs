using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using FlowDot.VR.Config;

namespace FlowDot.VR.Services
{
    /// <summary>
    /// FlowDot account login via the Hub's polling browser-auth flow
    /// (CliAuthController). Mirrors mobile DEV_GUIDE §7b. No deep-link or
    /// localhost callback required for this path — the Hub issues a one-time
    /// `auth_token`, the user finishes login on the web, the app polls
    /// `/cli/auth/verify/{auth_token}` until `status=completed`.
    ///
    /// State is persisted to SecureStorage so cold restarts pick the session
    /// back up. There's no auto-refresh; Sanctum tokens don't expire by
    /// default unless the user revokes from /memories or another client.
    /// </summary>
    public class AuthService
    {
        public event Action<bool> AuthStateChanged;

        readonly HubApiClient _hub;
        string _token;
        FlowDotUser _user;

        public bool IsAuthenticated => !string.IsNullOrEmpty(_token);
        public FlowDotUser User => _user;
        public string Token => _token;

        public AuthService(HubApiClient hub)
        {
            _hub = hub;
            LoadFromStorage();
        }

        // ---------- Public API ----------

        /// <summary>
        /// Begin the polling browser-auth flow.
        /// 1) POST /api/cli/auth/initiate → { auth_token, auth_url }
        /// 2) Application.OpenURL(auth_url) — opens system browser.
        /// 3) Poll GET /api/cli/auth/verify/{auth_token} every 2s up to 10min.
        /// Returns true on completion; false on expiry/cancel/error.
        /// Progress callback fires for each poll cycle so UI can show ticks.
        /// </summary>
        public async Task<bool> BeginBrowserLoginAsync(
            CancellationToken ct = default,
            Action<string> onStatus = null)
        {
            if (IsAuthenticated)
            {
                TelemetryLogger.Warn("Auth", "BeginBrowserLogin called while already authenticated; ignoring");
                return true;
            }

            InitiateAuthResponse init;
            try
            {
                onStatus?.Invoke("Requesting browser auth token...");
                init = await _hub.PostJson<InitiateAuthRequest, InitiateAuthResponse>(
                    "/cli/auth/initiate",
                    new InitiateAuthRequest { device_name = FlowDotConfig.DeviceName });
            }
            catch (Exception ex)
            {
                TelemetryLogger.Error("Auth", ex);
                onStatus?.Invoke($"Could not start sign-in: {ex.Message}");
                return false;
            }

            if (init == null || init.data == null
                || string.IsNullOrEmpty(init.data.auth_token)
                || string.IsNullOrEmpty(init.data.auth_url))
            {
                onStatus?.Invoke("Hub returned an empty initiate response");
                return false;
            }

            string authToken = init.data.auth_token;
            string authUrl = init.data.auth_url;

            TelemetryLogger.Info("Auth", $"Opening browser: {authUrl}");
            onStatus?.Invoke("Opening browser — complete sign-in there, then return here.");
            Application.OpenURL(authUrl);

            DateTime started = DateTime.UtcNow;
            DateTime deadline = started.AddMilliseconds(FlowDotConfig.BrowserAuthTimeoutMs);

            while (DateTime.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();

                try
                {
                    await Task.Delay(FlowDotConfig.BrowserAuthPollIntervalMs, ct);
                }
                catch (OperationCanceledException)
                {
                    onStatus?.Invoke("Sign-in cancelled");
                    return false;
                }

                VerifyAuthResponse verify;
                try
                {
                    verify = await _hub.Get<VerifyAuthResponse>($"/cli/auth/verify/{authToken}");
                }
                catch (HubApiClient.HubApiException ex)
                {
                    // Mobile (api.ts:839-843) treats 404 (not found) and 410
                    // (expired) — and any body carrying status:expired — as
                    // terminal. Everything else is a transient retry.
                    if (ex.StatusCode == 404 || ex.StatusCode == 410
                        || (ex.Body != null && ex.Body.Contains("\"status\":\"expired\"")))
                    {
                        TelemetryLogger.Warn("Auth", $"verify expired/not-found ({ex.StatusCode})");
                        onStatus?.Invoke("Browser sign-in expired or revoked — try again");
                        return false;
                    }
                    TelemetryLogger.Warn("Auth", $"verify {ex.StatusCode}: {ex.Body}");
                    continue;
                }
                catch (Exception ex)
                {
                    TelemetryLogger.Warn("Auth", $"verify network err: {ex.Message}");
                    continue;
                }

                if (verify == null) continue;

                if (verify.status == "completed"
                    && verify.data != null
                    && !string.IsNullOrEmpty(verify.data.api_token))
                {
                    _token = verify.data.api_token;
                    _user = verify.data.user;
                    PushToHub();
                    Persist();
                    AuthStateChanged?.Invoke(true);
                    onStatus?.Invoke($"Signed in as {_user?.email}");
                    TelemetryLogger.Info("Auth", $"Signed in as {_user?.email} (id {_user?.id})");
                    return true;
                }

                if (verify.status == "expired")
                {
                    onStatus?.Invoke("Browser sign-in expired — try again");
                    return false;
                }

                onStatus?.Invoke($"Waiting for browser sign-in...");
            }

            onStatus?.Invoke("Sign-in timed out after 10 min — try again");
            return false;
        }

        /// <summary>
        /// Best-effort logout. Clears local state regardless of remote outcome.
        /// </summary>
        public async Task LogoutAsync()
        {
            if (!string.IsNullOrEmpty(_token))
            {
                try
                {
                    await _hub.Post<string>("/auth/logout", null);
                }
                catch (Exception ex)
                {
                    TelemetryLogger.Warn("Auth", $"logout remote failed (ignored): {ex.Message}");
                }
            }
            ClearLocal();
            AuthStateChanged?.Invoke(false);
            TelemetryLogger.Info("Auth", "Signed out");
        }

        // ---------- Internal ----------

        void LoadFromStorage()
        {
            _token = SecureStorage.Get(FlowDotConfig.StoreAuthToken);
            string userJson = SecureStorage.Get(FlowDotConfig.StoreUserJson);
            if (!string.IsNullOrEmpty(userJson))
            {
                try { _user = JsonUtility.FromJson<FlowDotUser>(userJson); }
                catch { _user = null; }
            }
            if (IsAuthenticated)
            {
                PushToHub();
                TelemetryLogger.Info("Auth", $"Restored session for {_user?.email ?? "(unknown)"}");
            }
        }

        void PushToHub()
        {
            _hub.AuthToken = _token;
            _hub.UserId = _user != null ? _user.id.ToString() : null;
            _hub.UserEmail = _user?.email;
        }

        void Persist()
        {
            SecureStorage.Set(FlowDotConfig.StoreAuthToken, _token);
            SecureStorage.Set(FlowDotConfig.StoreUserJson, _user != null ? JsonUtility.ToJson(_user) : "");
        }

        void ClearLocal()
        {
            _token = null;
            _user = null;
            SecureStorage.Delete(FlowDotConfig.StoreAuthToken);
            SecureStorage.Delete(FlowDotConfig.StoreUserJson);
            _hub.AuthToken = null;
            _hub.UserId = null;
            _hub.UserEmail = null;
        }
    }
}
