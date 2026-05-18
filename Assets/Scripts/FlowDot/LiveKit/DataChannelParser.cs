using System;
using UnityEngine;

namespace FlowDot.VR.LiveKit
{
    /// <summary>
    /// Parses incoming JSON frames received on the LiveKit data channel.
    /// Implements the same dispatch rules as mobile useLiveCall.onData:
    ///   1. Peek `kind` via a tiny envelope deserialization.
    ///   2. If recognized, deserialize the full typed DTO.
    ///   3. Unknown kinds are returned as null (not an error — forward-compat).
    ///
    /// JsonUtility can't represent free-form objects (the `inputs` field on
    /// tool_permission_request), so we surface that as a raw JSON substring
    /// for the UI to render verbatim.
    /// </summary>
    public static class DataChannelParser
    {
        public enum Kind { Unknown, ToolPermissionRequest, ToolEvent, Error }

        public static Kind PeekKind(string json)
        {
            if (string.IsNullOrEmpty(json)) return Kind.Unknown;
            try
            {
                var env = JsonUtility.FromJson<DataChannelEnvelope>(json);
                return env?.kind switch
                {
                    DataChannelKinds.ToolPermissionRequest => Kind.ToolPermissionRequest,
                    DataChannelKinds.ToolEvent => Kind.ToolEvent,
                    DataChannelKinds.Error => Kind.Error,
                    _ => Kind.Unknown,
                };
            }
            catch { return Kind.Unknown; }
        }

        public static ToolPermissionRequest ParsePermissionRequest(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try { return JsonUtility.FromJson<ToolPermissionRequest>(json); }
            catch { return null; }
        }

        public static ToolEvent ParseToolEvent(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try { return JsonUtility.FromJson<ToolEvent>(json); }
            catch { return null; }
        }

        public static ErrorFrame ParseErrorFrame(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try { return JsonUtility.FromJson<ErrorFrame>(json); }
            catch { return null; }
        }

        /// <summary>
        /// Extract the raw JSON sub-string for `inputs` from a frame. Used
        /// by the permission dialog to render an "inputs preview" without
        /// JsonUtility's no-Dictionary limitation getting in the way.
        ///
        /// Returns null if the field is absent. Returns the JSON value
        /// string verbatim (object, array, scalar — whatever followed the
        /// colon, balanced).
        /// </summary>
        public static string ExtractInputsJson(string raw)
        {
            return ExtractFieldJson(raw, "inputs");
        }

        public static string ExtractFieldJson(string raw, string field)
        {
            if (string.IsNullOrEmpty(raw) || string.IsNullOrEmpty(field)) return null;
            string needle = "\"" + field + "\"";
            int idx = raw.IndexOf(needle, StringComparison.Ordinal);
            if (idx < 0) return null;
            int colon = raw.IndexOf(':', idx + needle.Length);
            if (colon < 0) return null;
            int p = colon + 1;
            while (p < raw.Length && char.IsWhiteSpace(raw[p])) p++;
            if (p >= raw.Length) return null;

            char first = raw[p];
            // String value
            if (first == '"')
            {
                int end = p + 1;
                bool esc = false;
                while (end < raw.Length)
                {
                    char c = raw[end];
                    if (esc) { esc = false; end++; continue; }
                    if (c == '\\') { esc = true; end++; continue; }
                    if (c == '"') { end++; break; }
                    end++;
                }
                return raw.Substring(p, end - p);
            }
            // Object or array — balanced
            if (first == '{' || first == '[')
            {
                char openCh = first;
                char closeCh = first == '{' ? '}' : ']';
                int depth = 0;
                int end = p;
                bool inStr = false;
                bool esc = false;
                for (; end < raw.Length; end++)
                {
                    char c = raw[end];
                    if (esc) { esc = false; continue; }
                    if (c == '\\') { esc = true; continue; }
                    if (c == '"') { inStr = !inStr; continue; }
                    if (inStr) continue;
                    if (c == openCh) depth++;
                    else if (c == closeCh) { depth--; if (depth == 0) { end++; break; } }
                }
                return raw.Substring(p, end - p);
            }
            // Scalar (number/bool/null)
            int scalarEnd = p;
            while (scalarEnd < raw.Length)
            {
                char c = raw[scalarEnd];
                if (c == ',' || c == '}' || c == ']' || char.IsWhiteSpace(c)) break;
                scalarEnd++;
            }
            return raw.Substring(p, scalarEnd - p);
        }

        public static string Serialize(ToolPermissionDecision decision)
        {
            if (decision == null) return null;
            return JsonUtility.ToJson(decision);
        }
    }
}
