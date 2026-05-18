using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine.Networking;
using FlowDot.VR.Config;

namespace FlowDot.VR.Services
{
    /// <summary>
    /// Thin UnityWebRequest wrapper that attaches every header the FlowDot
    /// Hub expects (Sanctum bearer, source, mode, user id/email) and surfaces
    /// every non-2xx as a typed exception. Mirrors mobile's `api.ts` 1-for-1.
    ///
    /// Construct with no args for an anonymous client (login). Set AuthToken
    /// + UserId + UserEmail after sign-in completes.
    ///
    /// All requests use JSON body + JSON response. Vision/multipart variants
    /// are explicit add-ons (see PostMultipart).
    /// </summary>
    public class HubApiClient
    {
        public class HubApiException : Exception
        {
            public long StatusCode;
            public string Body;
            public string Url;
            public string Method;
            public override string ToString() =>
                $"HubApiException {Method} {Url} -> {StatusCode}: {Body}";
        }

        // Mutable per-session state. Bootstrap sets these.
        public string AuthToken;
        public string UserId;
        public string UserEmail;

        /// <summary>
        /// One of "agent", "recipe", "goal", "voice", "workflow". Controls
        /// the Hub-side memory matrix bucket. Defaults to "agent".
        /// </summary>
        public string FlowDotMode = "agent";

        // ---------- Convenience methods ----------

        public Task<TResp> Get<TResp>(string path) =>
            SendJson<object, TResp>(UnityWebRequest.kHttpVerbGET, path, null);

        public Task<TResp> PostJson<TReq, TResp>(string path, TReq body) =>
            SendJson<TReq, TResp>(UnityWebRequest.kHttpVerbPOST, path, body);

        public Task<TResp> Post<TResp>(string path, object body) =>
            SendJson<object, TResp>(UnityWebRequest.kHttpVerbPOST, path, body);

        public Task<TResp> Delete<TResp>(string path) =>
            SendJson<object, TResp>(UnityWebRequest.kHttpVerbDELETE, path, null);

        // ---------- Core ----------

        async Task<TResp> SendJson<TReq, TResp>(string method, string path, TReq body)
        {
            string url = ResolveUrl(path);
            using UnityWebRequest req = new UnityWebRequest(url, method)
            {
                downloadHandler = new DownloadHandlerBuffer()
            };

            if (body != null)
            {
                string json = JsonUtilityWrap.Serialize(body);
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                req.uploadHandler = new UploadHandlerRaw(bytes) { contentType = "application/json" };
                req.SetRequestHeader("Content-Type", "application/json");
            }
            req.SetRequestHeader("Accept", "application/json");
            ApplyHeaders(req);

            await req.SendAsTask();

            string respBody = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
            long code = req.responseCode;

            bool ok = req.result == UnityWebRequest.Result.Success && code >= 200 && code < 300;
            if (!ok)
            {
                throw new HubApiException
                {
                    StatusCode = code,
                    Body = respBody,
                    Url = url,
                    Method = method
                };
            }

            if (typeof(TResp) == typeof(string))
            {
                return (TResp)(object)respBody;
            }
            if (string.IsNullOrEmpty(respBody))
            {
                return default;
            }
            return JsonUtilityWrap.Deserialize<TResp>(respBody);
        }

        void ApplyHeaders(UnityWebRequest req)
        {
            string source = SecureStorage.Get(FlowDotConfig.StoreSourceFallback) == "1"
                ? FlowDotConfig.FlowDotSourceFallback
                : FlowDotConfig.FlowDotSourcePreferred;
            req.SetRequestHeader("X-FlowDot-Source", source);
            req.SetRequestHeader("x-flowdot-mode", string.IsNullOrEmpty(FlowDotMode) ? "agent" : FlowDotMode);

            if (!string.IsNullOrEmpty(AuthToken))
            {
                req.SetRequestHeader("Authorization", $"Bearer {AuthToken}");
            }
            if (!string.IsNullOrEmpty(UserId))
            {
                req.SetRequestHeader("x-user-id", UserId);
            }
            if (!string.IsNullOrEmpty(UserEmail))
            {
                req.SetRequestHeader("x-user-email", UserEmail);
            }
        }

        string ResolveUrl(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new ArgumentException("path required");
            }
            if (path.StartsWith("http://") || path.StartsWith("https://"))
            {
                return path;
            }
            string baseUrl = FlowDotConfig.HubBaseUrl;
            if (path.StartsWith("/"))
            {
                return baseUrl + path;
            }
            return baseUrl + "/" + path;
        }

        // ============================================================
        // TRUST P4 PANIC — Docs/DevGuides/PANIC.md §5.8
        //
        // CRITICAL: paths MUST NOT include the `/api` prefix.
        // FlowDotConfig.HubBaseUrl already terminates in `/api` — see existing
        // call sites: AuthService uses `/cli/auth/initiate`, AgentCharacterApi
        // uses `/hub/agent-characters`. Doubling up to `/api/api/hub/panic`
        // returns 404 "route api/api/hub/panic could not be found".
        // ============================================================

        public Task<PanicInvokeResponse> PanicAsync()
        {
            return PostJson<PanicInvokeRequest, PanicInvokeResponse>(
                "/hub/panic", new PanicInvokeRequest());
        }

        public Task<PanicClearResponse> ClearPanicAsync(string password)
        {
            return PostJson<PanicClearRequest, PanicClearResponse>(
                "/hub/panic/clear",
                new PanicClearRequest { password = password });
        }

        public Task<PanicStatusResponse> PanicStatusAsync()
        {
            return Get<PanicStatusResponse>("/hub/panic/status");
        }
    }

    /// <summary>
    /// JsonUtility round-trips public fields only. We need to serialize
    /// anonymous-typed and Dictionary bodies, so for outbound payloads we
    /// only ever pass [Serializable] DTOs. For deserialization we accept
    /// either a [Serializable] type or string.
    /// </summary>
    internal static class JsonUtilityWrap
    {
        public static string Serialize(object obj)
        {
            if (obj == null) return "{}";
            // Anonymous types and Dictionaries are NOT supported by JsonUtility.
            // Everywhere we POST a body, we use a DTO class declared at the
            // call site. If you find yourself wanting a Dictionary here,
            // declare a DTO class instead — that's the project convention.
            return UnityEngine.JsonUtility.ToJson(obj);
        }

        public static T Deserialize<T>(string json)
        {
            if (string.IsNullOrEmpty(json)) return default;
            return UnityEngine.JsonUtility.FromJson<T>(json);
        }
    }
}
