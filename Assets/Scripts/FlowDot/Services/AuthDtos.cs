using System;

namespace FlowDot.VR.Services
{
    /// <summary>
    /// All DTOs for the auth + Hub round-trips. JsonUtility requires
    /// [Serializable] + public fields. snake_case wire names.
    ///
    /// IMPORTANT: The Hub's CliAuthController wraps every successful response
    /// as `{ "success": true, "data": { … }, "status": …? }`. Mobile reads
    /// `response.data.data.auth_token` (api.ts:806-812). Our DTOs MUST mirror
    /// that wrapping or JsonUtility deserializes the inner fields as null —
    /// which silently breaks the browser-poll login flow.
    /// </summary>
    [Serializable]
    public class FlowDotUser
    {
        public int id;
        public string name;
        public string email;
    }

    [Serializable]
    public class InitiateAuthRequest
    {
        public string device_name;
    }

    /// <summary>Inner payload of POST /cli/auth/initiate.</summary>
    [Serializable]
    public class InitiateAuthData
    {
        public string auth_token;
        public string auth_url;
        public string expires_at;
    }

    /// <summary>
    /// Wire shape for POST /cli/auth/initiate. Hub line 40-47 of CliAuthController.
    /// </summary>
    [Serializable]
    public class InitiateAuthResponse
    {
        public bool success;
        public InitiateAuthData data;
        public string error;
    }

    /// <summary>Inner payload of GET /cli/auth/verify when status=completed.</summary>
    [Serializable]
    public class VerifyAuthData
    {
        public string api_token;
        public FlowDotUser user;
    }

    /// <summary>
    /// Wire shape for GET /cli/auth/verify/{token}. Hub line 76-115 of
    /// CliAuthController. Note `status` is at top level alongside `data`.
    /// Possible status values: "pending", "completed", "expired".
    /// </summary>
    [Serializable]
    public class VerifyAuthResponse
    {
        public bool success;
        public string status;
        public VerifyAuthData data;
        public string error;
        public string message;
    }

    [Serializable]
    public class WhoamiResponse
    {
        public FlowDotUser data;
    }
}
