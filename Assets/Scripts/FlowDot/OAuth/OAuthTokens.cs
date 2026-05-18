using System;
using FlowDot.VR.Services;
using FlowDot.VR.Config;

namespace FlowDot.VR.OAuth
{
    /// <summary>
    /// Persistable token bundle. expires_at is unix epoch seconds (UTC).
    /// </summary>
    [Serializable]
    public class OAuthTokens
    {
        public string access;
        public string refresh;
        public long expires_at;

        public bool IsExpired() => DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= expires_at;

        public bool NeedsRefresh()
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            return now + FlowDotConfig.TokenRefreshSlackSeconds >= expires_at;
        }

        public static OAuthTokens FromTokenResponse(TokenResponse resp)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            return new OAuthTokens
            {
                access = resp.access_token,
                refresh = resp.refresh_token,
                expires_at = now + Math.Max(60, resp.expires_in)
            };
        }

        public static OAuthTokens Load()
        {
            string json = SecureStorage.Get(FlowDotConfig.StoreOAuthTokens);
            if (string.IsNullOrEmpty(json)) return null;
            try { return UnityEngine.JsonUtility.FromJson<OAuthTokens>(json); }
            catch { return null; }
        }

        public void Save()
        {
            SecureStorage.Set(FlowDotConfig.StoreOAuthTokens, UnityEngine.JsonUtility.ToJson(this));
        }

        public static void Delete()
        {
            SecureStorage.Delete(FlowDotConfig.StoreOAuthTokens);
        }
    }

    /// <summary>The wire shape returned by https://auth.openai.com/oauth/token.</summary>
    [Serializable]
    public class TokenResponse
    {
        public string access_token;
        public string refresh_token;
        public string token_type;
        public int expires_in;
        public string scope;
        public string error;
        public string error_description;
    }
}
