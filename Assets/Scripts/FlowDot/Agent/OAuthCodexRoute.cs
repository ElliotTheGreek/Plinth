using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.Networking;
using FlowDot.VR.Config;
using FlowDot.VR.OAuth;
using FlowDot.VR.Services;

namespace FlowDot.VR.Agent
{
    /// <summary>
    /// Direct-to-OpenAI Codex Responses API. MVP cut: non-streamed,
    /// no tools, no JSON action wrapper — just `message` field as prose.
    /// Tool-calling via the prompt-driven ReAct contract is Phase 2.
    ///
    /// Endpoint: POST https://chatgpt.com/backend-api/codex/responses
    /// Headers:
    ///   Authorization: Bearer {oauth.access}
    ///   chatgpt-account-id: {extracted from JWT}
    ///   x-codex-installation-id: {persisted UUID}
    ///   x-client-request-id: {new UUID per call}
    ///   Accept: text/event-stream     (server still accepts stream:false)
    /// Body: { model, stream:false, store:false, input: [...], instructions }
    /// </summary>
    public class OAuthCodexRoute : IAgentRoute
    {
        readonly OAuthService _oauth;

        public string ProviderChain =>
            ProviderChainFormatter.Format("oauth-openai", _oauth.Model ?? FlowDotConfig.OpenAIDefaultModel);

        public OAuthCodexRoute(OAuthService oauth) { _oauth = oauth; }

        public async Task<string> SendAsync(
            ConversationModel history,
            string userMessage,
            LlmTier tier,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            string accessToken = await _oauth.GetAccessTokenAsync(ct);
            string accountId = ExtractAccountId(accessToken);
            string installationId = ResolveInstallationId();

            string instructions = BuildSystemPrompt();
            string inputJson = BuildInputJson(history, userMessage);

            // Codex Responses API REQUIRES stream:true (verified — server
            // returns HTTP 400 {"detail":"Stream must be set to true"} on
            // stream:false). UnityWebRequest buffers the full SSE stream
            // until the connection closes; we then parse the buffered body
            // as Server-Sent Events. Mirrors FlowDotMobile/src/services/
            // codexService.ts:67 which also sends stream:true.
            string body = "{"
                + $"\"model\":{Quote(_oauth.Model ?? FlowDotConfig.OpenAIDefaultModel)},"
                + "\"stream\":true,"
                + "\"store\":false,"
                + $"\"input\":{inputJson},"
                + $"\"instructions\":{Quote(instructions)}"
                + "}";

            using UnityWebRequest req = new UnityWebRequest(FlowDotConfig.CodexResponsesUrl, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)) { contentType = "application/json" },
                downloadHandler = new DownloadHandlerBuffer()
            };
            req.SetRequestHeader("Content-Type", "application/json");
            req.SetRequestHeader("Authorization", $"Bearer {accessToken}");
            req.SetRequestHeader("chatgpt-account-id", accountId);
            req.SetRequestHeader("x-codex-installation-id", installationId);
            req.SetRequestHeader("x-client-request-id", Guid.NewGuid().ToString());
            req.SetRequestHeader("Accept", "text/event-stream");

            await req.SendAsTask();

            string respBody = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
            if (req.result != UnityWebRequest.Result.Success || req.responseCode < 200 || req.responseCode >= 300)
            {
                throw new Exception($"Codex API {req.responseCode}: {respBody}");
            }
            return ExtractAssistantText(respBody);
        }

        // ---------- System prompt + input shaping ----------

        static string BuildSystemPrompt() =>
            "You are the FlowDot agent embedded in a mixed-reality headset. "
            + "Reply in plain conversational prose. Keep answers short — VR users "
            + "are reading floating text. Tools are not yet wired in this client.";

        /// <summary>
        /// Build the Codex Responses `input` array. Per the OpenAI Codex
        /// public-client contract, each turn is a `message` with role + content
        /// parts. We use input_text parts only for MVP.
        /// </summary>
        static string BuildInputJson(ConversationModel history, string userMessage)
        {
            var sb = new StringBuilder("[");
            bool first = true;
            if (history != null)
            {
                foreach (var msg in history.Messages)
                {
                    if (msg.role == ChatRole.System) continue;
                    AppendMessage(sb, ref first, msg.role == ChatRole.User ? "user" : "assistant", msg.content);
                }
            }
            AppendMessage(sb, ref first, "user", userMessage);
            sb.Append("]");
            return sb.ToString();
        }

        static void AppendMessage(StringBuilder sb, ref bool first, string role, string content)
        {
            if (!first) sb.Append(',');
            first = false;
            sb.Append("{\"type\":\"message\",\"role\":")
              .Append(Quote(role))
              .Append(",\"content\":[{\"type\":\"input_text\",\"text\":")
              .Append(Quote(content))
              .Append("}]}");
        }

        static string Quote(string s)
        {
            if (s == null) return "\"\"";
            var sb = new StringBuilder("\"", s.Length + 2);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        // ---------- Response extraction (SSE) ----------

        /// <summary>
        /// Parse Codex Responses SSE body and return the assistant text.
        ///
        /// The body is a sequence of "data: {json}\n\n" events terminated by
        /// "data: [DONE]". We mirror the mobile reference implementation at
        /// FlowDotMobile/src/services/codexService.ts:113-138:
        ///
        ///   - Accumulate `response.output_text.delta` events into fullText.
        ///   - When `response.output_text.done` arrives, prefer its `text`
        ///     if it's longer than what we accumulated (handles the case
        ///     where a delta got dropped mid-stream).
        ///   - Ignore everything else (response.created / response.completed
        ///     / reasoning summaries / etc.).
        ///
        /// If nothing parseable is found, return the raw body so the chat
        /// panel surfaces the unexpected payload visibly.
        /// </summary>
        static string ExtractAssistantText(string body)
        {
            if (string.IsNullOrEmpty(body)) return "(empty)";

            var fullText = new StringBuilder();
            string doneText = null;

            // Split on '\n' (lines); each "data: ..." line is one SSE event.
            // Empty lines between events are normal (\n\n separator).
            int eventsSeen = 0;
            foreach (string rawLine in body.Split('\n'))
            {
                string line = rawLine.TrimEnd('\r');
                if (line.Length == 0) continue;
                if (!line.StartsWith("data: ", StringComparison.Ordinal)) continue;

                string data = line.Substring(6).Trim();
                if (data.Length == 0 || data == "[DONE]") continue;

                eventsSeen++;

                string type = ExtractJsonString(data, "\"type\":\"");
                if (type == null) continue;

                if (type == "response.output_text.delta"
                    || type == "response.content_part.delta")
                {
                    string delta = ExtractJsonString(data, "\"delta\":\"");
                    if (!string.IsNullOrEmpty(delta)) fullText.Append(delta);
                }
                else if (type == "response.output_text.done")
                {
                    string t = ExtractJsonString(data, "\"text\":\"");
                    if (!string.IsNullOrEmpty(t)) doneText = t;
                }
                // Other event types (response.created, response.completed,
                // response.in_progress, response.reasoning_summary_*, etc.)
                // are informational; ignore.
            }

            // Mobile's tie-breaker: prefer doneText if it's longer than the
            // accumulated deltas (covers dropped-delta edge case).
            string accumulated = fullText.ToString();
            if (!string.IsNullOrEmpty(doneText) && doneText.Length > accumulated.Length)
            {
                return doneText;
            }
            if (accumulated.Length > 0) return accumulated;

            // Nothing parseable — return raw body so the surface shows the
            // actual payload rather than swallowing it.
            return $"(no assistant text in {eventsSeen} SSE events; raw body length {body.Length})";
        }

        /// <summary>
        /// Extract a string value from a JSON fragment given a key prefix
        /// like '"type":"' — returns the unescaped value up to the next
        /// unescaped quote, or null if the prefix is not found.
        ///
        /// Sufficient for Codex SSE events because each event is a flat
        /// JSON object on a single line; we don't need a full JSON parser.
        /// Handles backslash escapes including \\u####.
        /// </summary>
        static string ExtractJsonString(string json, string keyPrefix)
        {
            int start = json.IndexOf(keyPrefix, StringComparison.Ordinal);
            if (start < 0) return null;
            start += keyPrefix.Length;

            var sb = new StringBuilder();
            for (int i = start; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '\\' && i + 1 < json.Length)
                {
                    char n = json[i + 1];
                    switch (n)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 5 < json.Length
                                && int.TryParse(
                                    json.Substring(i + 2, 4),
                                    System.Globalization.NumberStyles.HexNumber,
                                    System.Globalization.CultureInfo.InvariantCulture,
                                    out int code))
                            {
                                sb.Append((char)code);
                                i += 4;
                            }
                            break;
                        default: sb.Append(n); break;
                    }
                    i++;
                }
                else if (c == '"')
                {
                    return sb.ToString();
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        // ---------- JWT helpers ----------

        /// <summary>
        /// Decode a JWT payload (no signature verification — we trust the
        /// IdP-issued token because we just received it over TLS) and return
        /// the chatgpt_account_id claim.
        /// </summary>
        static string ExtractAccountId(string jwt)
        {
            try
            {
                int firstDot = jwt.IndexOf('.');
                int secondDot = firstDot >= 0 ? jwt.IndexOf('.', firstDot + 1) : -1;
                if (firstDot < 0 || secondDot < 0) return string.Empty;
                string payload = jwt.Substring(firstDot + 1, secondDot - firstDot - 1);
                payload = payload.Replace('-', '+').Replace('_', '/');
                int pad = payload.Length % 4;
                if (pad > 0) payload = payload.PadRight(payload.Length + (4 - pad), '=');
                byte[] bytes = Convert.FromBase64String(payload);
                string json = Encoding.UTF8.GetString(bytes);

                const string key = "\"chatgpt_account_id\":\"";
                int k = json.IndexOf(key, StringComparison.Ordinal);
                if (k < 0) return string.Empty;
                k += key.Length;
                int end = json.IndexOf('"', k);
                return end > k ? json.Substring(k, end - k) : string.Empty;
            }
            catch (Exception ex)
            {
                TelemetryLogger.Warn("Codex", $"ExtractAccountId failed: {ex.Message}");
                return string.Empty;
            }
        }

        /// <summary>
        /// Persist a stable per-install UUID (matches the worker's
        /// resolveInstallationId() pattern from OAUTH_GUIDE §5.1).
        /// </summary>
        static string ResolveInstallationId()
        {
            string id = SecureStorage.Get(FlowDotConfig.StoreCodexInstallationId);
            if (string.IsNullOrEmpty(id))
            {
                id = Guid.NewGuid().ToString();
                SecureStorage.Set(FlowDotConfig.StoreCodexInstallationId, id);
            }
            return id;
        }
    }
}
