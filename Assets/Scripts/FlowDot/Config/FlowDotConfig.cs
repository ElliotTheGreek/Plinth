using UnityEngine;

namespace FlowDot.VR.Config
{
    /// <summary>
    /// Single source of truth for every URL, client id, scope, and per-machine
    /// override the FlowDot-VR client uses. Per MVP §1.3 — no other file in the
    /// project hardcodes any of these values.
    /// </summary>
    public static class FlowDotConfig
    {
        // ---------- Production toggle (compile-time) ----------
        // Defaults to PRODUCTION (matches mobile's PRODUCTION_MODE=true default
        // in FlowDotMobile/src/constants/config.ts). Add the FLOWDOT_DEV
        // scripting define to flip to local Hub at $DevHostLanIp:8000.
#if FLOWDOT_DEV
        public const bool ProductionMode = false;
#else
        public const bool ProductionMode = true;
#endif

        // ---------- Hub URLs ----------
        public const string ProdHubUrl = "https://flowdot.ai";

        /// <summary>
        /// LAN IP of the dev host running Laravel Hub at :8000.
        /// Persisted per-machine via PlayerPrefs so different dev devices can
        /// share the same project. Set in editor inspector or at runtime via
        /// FlowDotConfig.DevHostLanIp = "...".
        /// </summary>
        public static string DevHostLanIp
        {
            get => PlayerPrefs.GetString(PrefDevHostIp, DefaultDevHostLanIp);
            set { PlayerPrefs.SetString(PrefDevHostIp, value ?? string.Empty); PlayerPrefs.Save(); }
        }
        const string PrefDevHostIp = "flowdot.devHostLanIp";
        const string DefaultDevHostLanIp = "192.168.1.100"; // operator overrides on first run

        public static string HubBaseUrl => ProductionMode
            ? $"{ProdHubUrl}/api"
            : $"http://{DevHostLanIp}:8000/api";

        public static string HubWebUrl => ProductionMode
            ? ProdHubUrl
            : $"http://{DevHostLanIp}:8000";

        // ---------- Outbound source / mode headers ----------
        // Hub may not yet recognize 'vr'. If first whoami after auth returns 4xx
        // we'll fall back to 'mobile' at the HubApiClient layer (see MVP §1.6).
        public const string FlowDotSourcePreferred = "vr";
        public const string FlowDotSourceFallback = "mobile";

        // Device name MUST start with "FlowDot Native" or "FlowDot CLI" to
        // trigger the native_app_access subscription gate on the Hub
        // (CliAuthController). See OAUTH_GUIDE §2.1 / DEV_GUIDE §7.
        public const string DeviceName = "FlowDot Native VR - quest";

        // ---------- OpenAI Codex OAuth (mirrors mobile + cli + electron) ----------
        public const string OpenAIClientId = "app_EMoamEEZ73f0CkXaXp7hrann";
        public const string OpenAIAuthUrl = "https://auth.openai.com/oauth/authorize";
        public const string OpenAITokenUrl = "https://auth.openai.com/oauth/token";
        public const string OpenAIRedirect = "http://localhost:1455/auth/callback";
        public const string OpenAIScopes = "openid profile email offline_access api.connectors.read api.connectors.invoke";
        public const string OpenAIDefaultModel = "gpt-5.4";
        public const int OpenAILocalhostPort = 1455;
        public const string CodexResponsesUrl = "https://chatgpt.com/backend-api/codex/responses";

        // ---------- Storage keys (mirror mobile naming) ----------
        public const string StoreAuthToken = "@flowdot_auth_token";
        public const string StoreUserJson = "@flowdot_user_json";
        public const string StoreOAuthProvider = "@flowdot_oauth_provider";
        public const string StoreOAuthModel = "@flowdot_oauth_model";
        public const string StoreOAuthTokens = "flowdot-oauth-openai";
        public const string StoreCodexInstallationId = "flowdot-codex-installation-id";
        public const string StoreSourceFallback = "@flowdot_source_fallback"; // "1" if Hub rejects 'vr'
        public const string StoreSelectedCharacterId = "@flowdot_agent_selected_character";

        // ---------- Polling / retry budgets ----------
        public const int BrowserAuthPollIntervalMs = 2000;
        public const int BrowserAuthTimeoutMs = 10 * 60 * 1000; // 10 min
        public const int OAuthCallbackTimeoutMs = 5 * 60 * 1000; // 5 min
        public const int TokenRefreshSlackSeconds = 5 * 60; // refresh if <5min to expiry
    }
}
