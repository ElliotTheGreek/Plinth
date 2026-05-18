using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace FlowDot.VR.Services
{
    /// <summary>
    /// HTTP wrapper around /hub/knowledge/* endpoints. Mirrors mobile
    /// knowledgeApi.ts surface, scoped to read-only v1: list categories,
    /// list documents (paginated), get document content. Upload / edit /
    /// delete / search are deferred per the plan.
    ///
    /// Two JSON quirks we work around:
    /// 1. The categories endpoint returns either {success, data: [...]}
    ///    OR {success, data: {items: [...]}} depending on controller path.
    ///    JsonUtility chokes on top-level arrays under named fields, so
    ///    we reuse <see cref="AgentCharacterApi.NormalizeListJson"/> to
    ///    rewrap the bare-array case.
    /// 2. The documents endpoint is a Laravel paginator wrapped in the
    ///    standard envelope: {success, data: {data: [...], current_page,
    ///    last_page, …}}. The inner array under data.data has the same
    ///    JsonUtility issue, so we rewrite "data" → "items" inside the
    ///    inner object before deserializing. Same approach as mobile
    ///    knowledgeApi.ts:225-251.
    /// </summary>
    public class KnowledgeApi
    {
        readonly HubApiClient _hub;

        public KnowledgeApi(HubApiClient hub) { _hub = hub; }

        // ----------------- Categories -----------------

        public async Task<List<DocumentCategory>> ListCategoriesAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            string raw;
            try
            {
                raw = await _hub.Get<string>("/hub/knowledge/categories");
            }
            catch (HubApiClient.HubApiException ex)
            {
                if (ex.StatusCode == 404)
                {
                    TelemetryLogger.Warn("KnowledgeApi", $"404 from {ex.Url} — returning empty");
                    return new List<DocumentCategory>();
                }
                throw;
            }

            // Reuse the same NormalizeListJson AgentCharacterApi exposes —
            // both endpoints have the bare-top-level-array shape.
            string normalized = AgentCharacterApi.NormalizeListJson(raw);
            var resp = UnityEngine.JsonUtility.FromJson<CategoryListResponse>(normalized);
            var result = new List<DocumentCategory>();
            if (resp?.data?.items == null) return result;
            foreach (var dto in resp.data.items)
            {
                var c = DocumentCategory.FromDto(dto);
                if (c != null) result.Add(c);
            }
            return result;
        }

        // ----------------- Documents (paginated) -----------------

        public async Task<PaginatedDocuments> ListDocumentsAsync(
            int categoryId, int page = 1, int perPage = 20, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            // Build query string. category_id is required (we don't expose
            // the all-categories listing in v1 — the wrist UI is always
            // drilled into one category before reaching this call).
            string path = $"/hub/knowledge/documents?category_id={categoryId}&page={page}&per_page={perPage}";

            string raw;
            try
            {
                raw = await _hub.Get<string>(path);
            }
            catch (HubApiClient.HubApiException ex)
            {
                if (ex.StatusCode == 404)
                {
                    TelemetryLogger.Warn("KnowledgeApi", $"404 from {ex.Url} — returning empty page");
                    return new PaginatedDocuments { CurrentPage = page, PerPage = perPage };
                }
                throw;
            }

            string normalized = NormalizePaginatorJson(raw);
            var resp = UnityEngine.JsonUtility.FromJson<PaginatedDocumentsResponse>(normalized);
            var result = new PaginatedDocuments
            {
                CurrentPage = resp?.data?.current_page ?? page,
                LastPage = resp?.data?.last_page ?? 1,
                PerPage = resp?.data?.per_page ?? perPage,
                Total = resp?.data?.total ?? 0,
            };
            if (resp?.data?.items != null)
            {
                foreach (var dto in resp.data.items)
                {
                    var d = KnowledgeDocument.FromDto(dto);
                    if (d != null) result.Data.Add(d);
                }
            }
            return result;
        }

        // ----------------- Document content -----------------

        public async Task<DocumentContent> GetContentAsync(int documentId, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            string raw;
            try
            {
                raw = await _hub.Get<string>($"/hub/knowledge/documents/{documentId}/content");
            }
            catch (HubApiClient.HubApiException ex)
            {
                if (ex.StatusCode == 404)
                {
                    TelemetryLogger.Warn("KnowledgeApi", $"404 from {ex.Url} — document not found");
                    return null;
                }
                throw;
            }
            var resp = UnityEngine.JsonUtility.FromJson<DocumentContentResponse>(raw);
            return DocumentContent.FromDto(resp?.data);
        }

        // ----------------- Helpers -----------------

        /// <summary>
        /// Rewrites the inner paginator's "data": [...] array key to
        /// "items": [...] so JsonUtility can deserialize it. The outer
        /// envelope is {success, data: {...}}; we mutate ONLY the inner
        /// data object's "data" → "items" rename, leaving every other
        /// field untouched. Performed via balanced-bracket scan to find
        /// the matching closing brackets, same trick as
        /// AgentCharacterApi.NormalizeListJson.
        /// </summary>
        public static string NormalizePaginatorJson(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;

            // Find the OUTER `"data":` followed by `{` (the inner paginator
            // object). Skip cases where the outer data is an array (some
            // 404 fallbacks return that).
            int outerData = raw.IndexOf("\"data\"", StringComparison.Ordinal);
            if (outerData < 0) return raw;
            int outerColon = raw.IndexOf(':', outerData);
            if (outerColon < 0) return raw;
            int outerStart = outerColon + 1;
            while (outerStart < raw.Length && char.IsWhiteSpace(raw[outerStart])) outerStart++;
            if (outerStart >= raw.Length || raw[outerStart] != '{') return raw;

            // Walk the inner object, balancing braces and strings, and
            // find the FIRST "data": inside it (that's the paginator's
            // array). Rewrite that one key to "items".
            int depth = 0;
            bool inStr = false;
            bool esc = false;
            int innerEnd = -1;
            int innerDataKey = -1;
            for (int i = outerStart; i < raw.Length; i++)
            {
                char c = raw[i];
                if (esc) { esc = false; continue; }
                if (c == '\\') { esc = true; continue; }
                if (c == '"')
                {
                    if (!inStr && depth == 1)
                    {
                        // Look ahead for the literal "data" key. We're at
                        // brace-depth 1 (inside the inner object) and at a
                        // quote that begins a key.
                        if (innerDataKey < 0
                            && i + 5 < raw.Length
                            && raw[i + 1] == 'd' && raw[i + 2] == 'a' && raw[i + 3] == 't' && raw[i + 4] == 'a' && raw[i + 5] == '"')
                        {
                            // Confirm this is followed by `:` then `[` (the array form)
                            int afterKey = i + 6;
                            int colon = afterKey;
                            while (colon < raw.Length && (raw[colon] == ' ' || raw[colon] == '\t')) colon++;
                            if (colon < raw.Length && raw[colon] == ':')
                            {
                                int afterColon = colon + 1;
                                while (afterColon < raw.Length && char.IsWhiteSpace(raw[afterColon])) afterColon++;
                                if (afterColon < raw.Length && raw[afterColon] == '[')
                                {
                                    innerDataKey = i;
                                }
                            }
                        }
                    }
                    inStr = !inStr;
                    continue;
                }
                if (inStr) continue;
                if (c == '{') depth++;
                else if (c == '}') { depth--; if (depth == 0) { innerEnd = i; break; } }
            }
            if (innerDataKey < 0) return raw;

            // Replace the 6 characters `"data"` at innerDataKey with `"items"`.
            // Both strings are 7 chars wrapped in quotes (5 + 2 = 7 vs 4 + 2 = 6),
            // so we need to insert one char. Use Substring + concat.
            string before = raw.Substring(0, innerDataKey);
            string after = raw.Substring(innerDataKey + 6); // skip `"data"`
            return before + "\"items\"" + after;
        }
    }
}
