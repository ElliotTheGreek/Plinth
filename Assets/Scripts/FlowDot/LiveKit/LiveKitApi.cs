using System;
using System.Threading;
using System.Threading.Tasks;
using FlowDot.VR.Config;
using FlowDot.VR.OAuth;
using FlowDot.VR.Services;

namespace FlowDot.VR.LiveKit
{
    /// <summary>
    /// HTTP client for /hub/livekit-token + /hub/livekit-end-session. Mirrors
    /// mobile's livekitApi.ts surface 1-for-1 — same payload, same error
    /// codes, same end-session contract.
    ///
    /// This file contains no LiveKit-room-SDK references; the actual room
    /// connect/disconnect lives behind #if FLOWDOT_LIVEKIT in CallView so
    /// the project compiles even before the Unity LiveKit package is added.
    ///
    /// IMPORTANT — OAuth pass-through:
    ///   When OAuth is attached and active, we attach a fresh bearer to the
    ///   mint payload so the voice agent worker can route the LLM leg
    ///   through the user's subscription. Failing to attach is non-fatal —
    ///   we fall back to the aggregator path. Never block the call on a
    ///   bearer-fetch failure.
    /// </summary>
    public class LiveKitApi
    {
        readonly HubApiClient _hub;
        readonly OAuthService _oauth;

        public LiveKitApi(HubApiClient hub, OAuthService oauth)
        {
            _hub = hub;
            _oauth = oauth;
        }

        public async Task<LiveKitTokenResponse> IssueTokenAsync(
            LiveKitTokenRequest req, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (req == null) throw new ArgumentNullException(nameof(req));

            // Set source if the caller didn't.
            if (string.IsNullOrEmpty(req.flowdot_source))
            {
                req.flowdot_source = FlowDotConfig.FlowDotSourcePreferred;
            }

            // OAuth pass-through. Same fall-through behavior as mobile —
            // bearer-fetch failure disables OAuth for this mint and we let
            // the call still go through the aggregator path.
            try
            {
                if (_oauth != null && _oauth.IsAttached)
                {
                    string bearer = await _oauth.GetAccessTokenAsync(ct);
                    if (!string.IsNullOrEmpty(bearer))
                    {
                        req.oauth_bearer = bearer;
                        req.oauth_provider = _oauth.Provider;
                        req.oauth_model = _oauth.Model ?? FlowDotConfig.OpenAIDefaultModel;
                    }
                }
            }
            catch (Exception ex)
            {
                TelemetryLogger.Warn("LiveKitApi",
                    $"Failed to attach OAuth bearer to mint; falling back to aggregator: {ex.Message}");
            }

            // Hub uses x-flowdot-mode=voice for live calls. Save and restore so
            // we don't mutate the shared client's mode permanently.
            string previousMode = _hub.FlowDotMode;
            _hub.FlowDotMode = "voice";
            try
            {
                LiveKitTokenResponse resp;
                try
                {
                    resp = await _hub.PostJson<LiveKitTokenRequest, LiveKitTokenResponse>(
                        "/hub/livekit-token", req);
                }
                catch (HubApiClient.HubApiException ex)
                {
                    // Hub returns the structured error fields in the body even
                    // on 422/429. Try to deserialize and surface the typed
                    // exception so UI can render targeted banners.
                    var detail = TryParseErrorBody(ex.Body);
                    if (detail != null)
                    {
                        ThrowTypedIfRecognized(detail);
                    }
                    throw;
                }

                if (resp != null && !string.IsNullOrEmpty(resp.code))
                {
                    ThrowTypedIfRecognized(resp);
                }
                if (resp == null || !resp.success ||
                    string.IsNullOrEmpty(resp.token) || string.IsNullOrEmpty(resp.url))
                {
                    throw new Exception(resp?.error ?? "Hub returned no LiveKit token");
                }
                return resp;
            }
            finally
            {
                _hub.FlowDotMode = previousMode;
            }
        }

        public async Task EndSessionAsync(string roomName, CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(roomName)) return;
            ct.ThrowIfCancellationRequested();
            string previousMode = _hub.FlowDotMode;
            _hub.FlowDotMode = "voice";
            try
            {
                await _hub.PostJson<LiveKitEndSessionRequest, LiveKitEndSessionResponse>(
                    "/hub/livekit-end-session",
                    new LiveKitEndSessionRequest { room = roomName });
            }
            catch (Exception ex)
            {
                // Mobile says: fire-and-forget at the call site. UI shouldn't
                // hang on this. We log and swallow so the explicit-end signal
                // is best-effort.
                TelemetryLogger.Warn("LiveKitApi", $"end-session failed (ignored): {ex.Message}");
            }
            finally
            {
                _hub.FlowDotMode = previousMode;
            }
        }

        static LiveKitTokenResponse TryParseErrorBody(string body)
        {
            if (string.IsNullOrEmpty(body)) return null;
            try { return UnityEngine.JsonUtility.FromJson<LiveKitTokenResponse>(body); }
            catch { return null; }
        }

        static void ThrowTypedIfRecognized(LiveKitTokenResponse r)
        {
            if (r == null) return;
            if (r.code == "CHARACTER_VOICE_CONFIG_INCOMPLETE")
            {
                throw new CharacterVoiceConfigIncompleteException(r.missing);
            }
            if (r.code == "LIVE_007")
            {
                throw new LiveCallQuotaExceededException(
                    string.IsNullOrEmpty(r.error) ? "Maximum concurrent live sessions reached." : r.error,
                    r.limit, r.current, r.tier, r.is_paid,
                    string.IsNullOrEmpty(r.upgrade_url) ? "/subscriptions" : r.upgrade_url);
            }
        }
    }
}
