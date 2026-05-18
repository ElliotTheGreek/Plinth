using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using FlowDot.VR.Config;
using FlowDot.VR.Services;

namespace FlowDot.VR.OAuth
{
    /// <summary>
    /// PKCE + localhost-callback OAuth attach for OpenAI Codex. Mirrors mobile
    /// OAUTH_GUIDE §1, §8 and electron/cli implementations. When attached,
    /// LLM calls bypass the FlowDot aggregator and bill against the user's
    /// own ChatGPT subscription (~100x cheaper for FlowDot).
    ///
    /// State exposed via IsAttached + Provider/Model getters. Subscribe to
    /// AttachedChanged to refresh UI.
    /// </summary>
    public class OAuthService
    {
        public event Action<bool> AttachedChanged;

        OAuthTokens _tokens;
        string _provider;
        string _model;

        public bool IsAttached => _tokens != null && !string.IsNullOrEmpty(_tokens.access);
        public string Provider => _provider;
        public string Model => _model;

        public OAuthService()
        {
            LoadFromStorage();
        }

        // ---------- Public API ----------

        /// <summary>
        /// Run the full PKCE connect flow. Returns true on success.
        /// </summary>
        public async Task<bool> ConnectOpenAIAsync(
            CancellationToken ct = default,
            Action<string> onStatus = null)
        {
            string verifier = PkceUtil.GenerateVerifier();
            string challenge = PkceUtil.Challenge(verifier);
            string state = PkceUtil.GenerateState();

            using var server = StartCallbackServerOrFail(onStatus);
            if (server == null) return false;

            string authUrl = BuildAuthUrl(challenge, state);
            TelemetryLogger.Info("OAuth", "Opening browser for OpenAI authorize");
            onStatus?.Invoke("Opening browser — authorize there, then return.");
            Application.OpenURL(authUrl);

            // Wait for the localhost callback or timeout
            LocalhostCallbackServer.CallbackResult cb;
            try
            {
                Task<LocalhostCallbackServer.CallbackResult> codeTask = server.CodeTask;
                Task timeoutTask = Task.Delay(FlowDotConfig.OAuthCallbackTimeoutMs, ct);
                Task winner = await Task.WhenAny(codeTask, timeoutTask);
                if (winner == timeoutTask)
                {
                    onStatus?.Invoke("OAuth timed out — try again");
                    return false;
                }
                cb = await codeTask;
            }
            catch (OperationCanceledException)
            {
                onStatus?.Invoke("OAuth cancelled");
                return false;
            }

            if (cb.IsError)
            {
                TelemetryLogger.Warn("OAuth", $"callback error: {cb.Error} {cb.ErrorDescription}");
                onStatus?.Invoke($"Authorization failed: {cb.Error}");
                return false;
            }
            if (cb.State != state)
            {
                onStatus?.Invoke("OAuth state mismatch — aborting (possible attack)");
                TelemetryLogger.Error("OAuth", "state mismatch");
                return false;
            }

            // Quest may still be backgrounded — wait for focus before
            // attempting outbound HTTPS to auth.openai.com.
            onStatus?.Invoke("Exchanging code for tokens...");
            try
            {
                await AppFocusWaiter.WaitForFocusAsync(ct);
            }
            catch (OperationCanceledException)
            {
                onStatus?.Invoke("OAuth cancelled");
                return false;
            }

            TokenResponse tr;
            try
            {
                tr = await ExchangeCodeAsync(cb.Code, verifier, ct);
            }
            catch (Exception ex)
            {
                TelemetryLogger.Error("OAuth", ex);
                onStatus?.Invoke($"Token exchange failed: {ex.Message}");
                return false;
            }

            if (tr == null || string.IsNullOrEmpty(tr.access_token))
            {
                string err = tr?.error ?? "unknown";
                onStatus?.Invoke($"Token exchange returned no token ({err})");
                return false;
            }

            _tokens = OAuthTokens.FromTokenResponse(tr);
            _provider = "openai";
            _model = FlowDotConfig.OpenAIDefaultModel;
            Persist();

            onStatus?.Invoke($"Connected · {_model}");
            AttachedChanged?.Invoke(true);
            TelemetryLogger.Info("OAuth", $"Connected; model={_model}");
            return true;
        }

        /// <summary>
        /// Best-effort detach. No remote revocation in MVP (mobile parity).
        /// </summary>
        public void Disconnect()
        {
            _tokens = null;
            _provider = null;
            _model = null;
            OAuthTokens.Delete();
            SecureStorage.Delete(FlowDotConfig.StoreOAuthProvider);
            SecureStorage.Delete(FlowDotConfig.StoreOAuthModel);
            AttachedChanged?.Invoke(false);
            TelemetryLogger.Info("OAuth", "Disconnected");
        }

        /// <summary>
        /// Returns a usable access_token. Refreshes silently if within the
        /// slack window. Throws if no tokens or refresh fails.
        /// </summary>
        public async Task<string> GetAccessTokenAsync(CancellationToken ct = default)
        {
            if (_tokens == null) throw new InvalidOperationException("OAuth not attached");
            if (_tokens.NeedsRefresh())
            {
                TelemetryLogger.Info("OAuth", "Refreshing access token");
                await RefreshAsync(ct);
            }
            return _tokens.access;
        }

        // ---------- Internal ----------

        LocalhostCallbackServer StartCallbackServerOrFail(Action<string> onStatus)
        {
            try
            {
                return new LocalhostCallbackServer();
            }
            catch (Exception ex)
            {
                TelemetryLogger.Error("OAuth", ex);
                onStatus?.Invoke(
                    $"Could not bind localhost:{FlowDotConfig.OpenAILocalhostPort}: {ex.Message}");
                return null;
            }
        }

        static string BuildAuthUrl(string challenge, string state)
        {
            // Param order + extras must match the working mobile/cli/electron
            // flows. The two trailing OpenAI-specific flags are NOT optional —
            // without them OpenAI's auth server takes a path that 502s near
            // the end of the consent flow. (See FlowDotMobile/src/services/
            // oauthService.ts:343-346.)
            var sb = new StringBuilder(FlowDotConfig.OpenAIAuthUrl);
            sb.Append("?response_type=code");
            sb.Append("&client_id=").Append(UnityWebRequest.EscapeURL(FlowDotConfig.OpenAIClientId));
            sb.Append("&redirect_uri=").Append(UnityWebRequest.EscapeURL(FlowDotConfig.OpenAIRedirect));
            sb.Append("&scope=").Append(UnityWebRequest.EscapeURL(FlowDotConfig.OpenAIScopes));
            sb.Append("&code_challenge=").Append(UnityWebRequest.EscapeURL(challenge));
            sb.Append("&code_challenge_method=S256");
            sb.Append("&id_token_add_organizations=true");
            sb.Append("&codex_cli_simplified_flow=true");
            sb.Append("&state=").Append(UnityWebRequest.EscapeURL(state));
            return sb.ToString();
        }

        async Task<TokenResponse> ExchangeCodeAsync(string code, string verifier, CancellationToken ct)
        {
            var fields = new Dictionary<string, string>
            {
                { "grant_type", "authorization_code" },
                { "code", code },
                { "code_verifier", verifier },
                { "redirect_uri", FlowDotConfig.OpenAIRedirect },
                { "client_id", FlowDotConfig.OpenAIClientId }
            };
            return await PostFormAsync(FlowDotConfig.OpenAITokenUrl, fields, ct);
        }

        async Task RefreshAsync(CancellationToken ct)
        {
            if (_tokens == null || string.IsNullOrEmpty(_tokens.refresh))
            {
                throw new InvalidOperationException("Cannot refresh: no refresh token");
            }
            var fields = new Dictionary<string, string>
            {
                { "grant_type", "refresh_token" },
                { "refresh_token", _tokens.refresh },
                { "client_id", FlowDotConfig.OpenAIClientId }
            };
            TokenResponse tr = await PostFormAsync(FlowDotConfig.OpenAITokenUrl, fields, ct);
            if (tr == null || string.IsNullOrEmpty(tr.access_token))
            {
                Disconnect();
                throw new Exception($"Refresh failed: {tr?.error ?? "no token"}");
            }
            _tokens = OAuthTokens.FromTokenResponse(tr);
            // Some IdPs don't return a new refresh token on refresh; preserve old.
            if (string.IsNullOrEmpty(_tokens.refresh)) _tokens.refresh = _tokens.refresh ?? tr.refresh_token;
            Persist();
        }

        static async Task<TokenResponse> PostFormAsync(
            string url, Dictionary<string, string> fields, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var sb = new StringBuilder();
            bool first = true;
            foreach (var kv in fields)
            {
                if (!first) sb.Append('&');
                sb.Append(UnityWebRequest.EscapeURL(kv.Key))
                  .Append('=')
                  .Append(UnityWebRequest.EscapeURL(kv.Value ?? string.Empty));
                first = false;
            }
            byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());

            using UnityWebRequest req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(bytes) { contentType = "application/x-www-form-urlencoded" },
                downloadHandler = new DownloadHandlerBuffer()
            };
            req.SetRequestHeader("Content-Type", "application/x-www-form-urlencoded");
            req.SetRequestHeader("Accept", "application/json");

            await req.SendAsTask();

            string body = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
            if (req.result != UnityWebRequest.Result.Success || req.responseCode < 200 || req.responseCode >= 300)
            {
                throw new Exception($"OAuth token endpoint {req.responseCode}: {body}");
            }
            return JsonUtility.FromJson<TokenResponse>(body);
        }

        void LoadFromStorage()
        {
            _tokens = OAuthTokens.Load();
            _provider = SecureStorage.Get(FlowDotConfig.StoreOAuthProvider);
            _model = SecureStorage.Get(FlowDotConfig.StoreOAuthModel);
            if (IsAttached)
            {
                TelemetryLogger.Info("OAuth", $"Restored OAuth attach; provider={_provider} model={_model}");
            }
        }

        void Persist()
        {
            _tokens.Save();
            SecureStorage.Set(FlowDotConfig.StoreOAuthProvider, _provider);
            SecureStorage.Set(FlowDotConfig.StoreOAuthModel, _model);
        }
    }
}
