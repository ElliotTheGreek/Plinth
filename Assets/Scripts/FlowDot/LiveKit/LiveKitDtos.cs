using System;

namespace FlowDot.VR.LiveKit
{
    /// <summary>
    /// Wire DTOs for /hub/livekit-token and /hub/livekit-end-session.
    /// Mirrors mobile's livekitApi.ts. snake_case is the on-the-wire shape;
    /// JsonUtility serializes [Serializable] public fields directly so we
    /// keep these as bare data carriers.
    ///
    /// The Hub mints a LiveKit AccessToken JWT scoped to a uniquely-named
    /// `flowdot-*` room. LiveKit Cloud's Dispatch Rule then dispatches the
    /// FlowDot voice-agent worker into that room as the AI participant.
    ///
    /// OAuth pass-through (oauth_bearer / oauth_provider / oauth_model) is
    /// optional. When set, the Hub stashes the bearer in Redis keyed by
    /// room_name so the voice worker can route the LLM leg through the
    /// user's OAuth subscription instead of the FlowDot aggregator. Mobile
    /// fetches a fresh bearer via getAccessToken() before the mint; VR uses
    /// OAuthService.GetAccessTokenAsync the same way.
    /// </summary>
    [Serializable]
    public class LiveKitTokenRequest
    {
        public string character_id;
        public string audio_provider;
        public string voice_id;
        public string tts_model;
        public string llm_provider;
        public string llm_model;
        public float llm_temperature;
        public string stt_provider;
        public string stt_model;
        public string flowdot_source;
        public string oauth_bearer;
        public string oauth_provider;
        public string oauth_model;
    }

    [Serializable]
    public class LiveKitTokenResponse
    {
        public bool success;
        public string token;
        public string url;
        public string room;
        public string identity;

        // Hub error fields (present on 4xx). Mobile reads:
        //   code = "CHARACTER_VOICE_CONFIG_INCOMPLETE" → missing[]
        //   code = "LIVE_007"                          → limit/current/tier/is_paid/upgrade_url
        public string code;
        public string error;
        public string[] missing;
        public int limit;
        public int current;
        public string tier;
        public bool is_paid;
        public string upgrade_url;
    }

    [Serializable]
    public class LiveKitEndSessionRequest
    {
        public string room;
    }

    [Serializable]
    public class LiveKitEndSessionResponse
    {
        public bool success;
    }

    public class CharacterVoiceConfigIncompleteException : Exception
    {
        public string[] Missing;
        public CharacterVoiceConfigIncompleteException(string[] missing)
            : base(missing != null && missing.Length > 0
                ? $"Character voice config is incomplete. Missing: {string.Join(", ", missing)}."
                : "Character voice config is incomplete.")
        {
            Missing = missing ?? Array.Empty<string>();
        }
    }

    public class LiveCallQuotaExceededException : Exception
    {
        public int Limit;
        public int Current;
        public string Tier;
        public bool IsPaid;
        public string UpgradeUrl;
        public LiveCallQuotaExceededException(string message, int limit, int current,
            string tier, bool isPaid, string upgradeUrl) : base(message)
        {
            Limit = limit;
            Current = current;
            Tier = tier;
            IsPaid = isPaid;
            UpgradeUrl = upgradeUrl;
        }
    }
}
