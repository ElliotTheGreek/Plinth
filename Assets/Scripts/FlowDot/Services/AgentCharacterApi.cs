using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace FlowDot.VR.Services
{
    /// <summary>
    /// HTTP wrapper around /hub/agent-characters endpoints. Mirrors the
    /// mobile agentCharacterApi.ts surface, scoped to what VR needs today:
    /// list + get. Create/update/delete/duplicate are not exposed yet — those
    /// flows live on the desktop/mobile authoring surfaces.
    ///
    /// The Hub list endpoint returns either {success, data: [...]} OR
    /// {success, data: {items: [...]}} depending on whether the controller
    /// went through the new pagination wrapper. JsonUtility cannot ingest a
    /// top-level array under `data`, so we pre-wrap the bare-array shape into
    /// the items envelope before deserializing.
    /// </summary>
    public class AgentCharacterApi
    {
        readonly HubApiClient _hub;

        public AgentCharacterApi(HubApiClient hub) { _hub = hub; }

        public async Task<List<AgentCharacter>> ListAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            string raw;
            try
            {
                raw = await _hub.Get<string>("/hub/agent-characters");
            }
            catch (HubApiClient.HubApiException ex)
            {
                if (ex.StatusCode == 404)
                {
                    TelemetryLogger.Warn("Characters", $"404 from {ex.Url} — returning empty");
                    return new List<AgentCharacter>();
                }
                throw;
            }

            string normalized = NormalizeListJson(raw);
            var resp = UnityEngine.JsonUtility.FromJson<AgentCharacterListResponse>(normalized);
            var result = new List<AgentCharacter>();
            if (resp?.data?.items == null) return result;
            foreach (var dto in resp.data.items)
            {
                var c = AgentCharacter.FromDto(dto);
                if (c != null) result.Add(c);
            }
            return result;
        }

        public async Task<AgentCharacter> GetAsync(string id, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(id)) return null;
            try
            {
                string raw = await _hub.Get<string>($"/hub/agent-characters/{id}");
                var resp = UnityEngine.JsonUtility.FromJson<AgentCharacterDetailResponse>(raw);
                return AgentCharacter.FromDto(resp?.data);
            }
            catch (HubApiClient.HubApiException ex)
            {
                if (ex.StatusCode == 404) return null;
                throw;
            }
        }

        /// <summary>
        /// If the body is {"success":true,"data":[...]} rewrite to
        /// {"success":true,"data":{"items":[...]}}. Otherwise pass through.
        /// JsonUtility chokes on top-level arrays inside named fields.
        /// </summary>
        public static string NormalizeListJson(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            int dataIdx = raw.IndexOf("\"data\"", StringComparison.Ordinal);
            if (dataIdx < 0) return raw;
            int colon = raw.IndexOf(':', dataIdx);
            if (colon < 0) return raw;
            int firstNonWs = colon + 1;
            while (firstNonWs < raw.Length && char.IsWhiteSpace(raw[firstNonWs])) firstNonWs++;
            if (firstNonWs >= raw.Length || raw[firstNonWs] != '[') return raw;

            // Find the matching ']' for the array under data, accounting for
            // strings + nested brackets. Cheap balanced-bracket scan.
            int depth = 0;
            int end = -1;
            bool inStr = false;
            bool esc = false;
            for (int i = firstNonWs; i < raw.Length; i++)
            {
                char c = raw[i];
                if (esc) { esc = false; continue; }
                if (c == '\\') { esc = true; continue; }
                if (c == '"') { inStr = !inStr; continue; }
                if (inStr) continue;
                if (c == '[') depth++;
                else if (c == ']') { depth--; if (depth == 0) { end = i; break; } }
            }
            if (end < 0) return raw;
            string before = raw.Substring(0, firstNonWs);
            string arr = raw.Substring(firstNonWs, end - firstNonWs + 1);
            string after = raw.Substring(end + 1);
            return before + "{\"items\":" + arr + "}" + after;
        }
    }
}
