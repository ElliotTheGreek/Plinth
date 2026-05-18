using System;
using System.Text;

namespace FlowDot.VR.LiveKit
{
    /// <summary>
    /// Parses raw <see cref="PermissionCache"/> grant keys into a display-
    /// friendly (toolkit, tool, badge) tuple. Mirrors the mobile parser at
    /// <c>FlowDotMobile/src/components/Agent/ToolPermissionsManager.tsx::parseKey</c>
    /// so a grant string written by either client renders identically on
    /// both surfaces. The four key formats handled (CALLING.md §4.5):
    ///
    ///   - <c>${toolkit}__${tool}</c>              — tool-level grant
    ///   - <c>${toolkit}__${tool}__${digest12}</c> — research per-query grant
    ///                                                (digest is 12 hex chars)
    ///   - <c>${toolkit}__*</c>                    — toolkit wildcard
    ///   - <c>installed:${hash}__${tool}</c>       — installed-toolkit dynamic
    ///                                                key (synthetic toolkit
    ///                                                name)
    /// </summary>
    public static class PermissionKeyParser
    {
        public struct Parsed
        {
            /// <summary>Display name of the toolkit, e.g. "Core" or "Installed: 7d3f...".</summary>
            public string Toolkit;
            /// <summary>Display name of the tool, e.g. "List Workflows" or
            /// "Every tool in this toolkit" for wildcards.</summary>
            public string Tool;
            /// <summary>Optional badge: "toolkit-wide" or "per-query", or null
            /// for plain tool grants.</summary>
            public string Badge;
        }

        public static Parsed Parse(string key)
        {
            if (string.IsNullOrEmpty(key))
                return new Parsed { Toolkit = "Unknown", Tool = "" };

            // Toolkit wildcard: `${toolkit}__*` — granted via "Always allow this toolkit".
            if (key.EndsWith("__*", StringComparison.Ordinal))
            {
                return new Parsed
                {
                    Toolkit = PrettifyToolkit(key.Substring(0, key.Length - 3)),
                    Tool = "Every tool in this toolkit",
                    Badge = "toolkit-wide",
                };
            }

            string[] parts = key.Split(new[] { "__" }, StringSplitOptions.None);
            if (parts.Length < 2)
                return new Parsed { Toolkit = "Unknown", Tool = key };

            string toolkit = PrettifyToolkit(parts[0]);

            // Per-query research grant has 3 parts: toolkit, tool, 12-char hex.
            // Hide the digest from the user but flag the badge so they
            // understand the grant is scoped to one specific query.
            if (parts.Length == 3 && IsTwelveHex(parts[2]))
            {
                return new Parsed
                {
                    Toolkit = toolkit,
                    Tool = PrettifyTool(parts[1]),
                    Badge = "per-query",
                };
            }

            // Two-part: standard tool grant.
            if (parts.Length == 2)
                return new Parsed { Toolkit = toolkit, Tool = PrettifyTool(parts[1]) };

            // 3+ parts where the last isn't a digest: join them as the tool
            // name (some tools have `__` in their internal name — rare, but
            // be safe). Mirrors mobile's parts.slice(1).join('__') fallback.
            string joined = string.Join("__", parts, 1, parts.Length - 1);
            return new Parsed { Toolkit = toolkit, Tool = PrettifyTool(joined) };
        }

        public static string PrettifyToolkit(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Unknown";
            // Synthetic toolkitName for installed (user-installed) toolkits.
            // The dynamic-toolkit gate uses `installed:${toolkit_hash}`. Strip
            // the prefix so the user sees the hash alone — they can match it
            // against `list_agent_toolkits` output in voice mode.
            if (raw.StartsWith("installed:", StringComparison.Ordinal))
                return "Installed: " + raw.Substring("installed:".Length);
            // Built-in toolkits use names like `flowdot-core`, `flowdot-knowledge`,
            // `flowdot-email`, `flowdot-research`. Strip the `flowdot-` prefix
            // and title-case the rest for display.
            string stripped = raw.StartsWith("flowdot-", StringComparison.Ordinal)
                ? raw.Substring("flowdot-".Length)
                : raw;
            return TitleCaseDashesUnderscores(stripped);
        }

        public static string PrettifyTool(string raw) => TitleCaseDashesUnderscores(raw);

        static string TitleCaseDashesUnderscores(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            var sb = new StringBuilder(s.Length);
            bool startNewWord = true;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '-' || c == '_')
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] != ' ') sb.Append(' ');
                    startNewWord = true;
                    continue;
                }
                sb.Append(startNewWord ? char.ToUpperInvariant(c) : c);
                startNewWord = false;
            }
            return sb.ToString();
        }

        static bool IsTwelveHex(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != 12) return false;
            for (int i = 0; i < 12; i++)
            {
                char c = s[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok) return false;
            }
            return true;
        }
    }
}
