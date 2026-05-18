using System;

namespace FlowDot.VR.LiveKit
{
    /// <summary>
    /// Decides whether an incoming `tool_permission_request` should be
    /// auto-approved against the user's persistent grants list. Mirrors
    /// mobile useLiveCall.matchPersistentGrant (CALLING.md §4.6) exactly:
    ///
    ///   1. Compute exactKey = req.cacheKey ?? "{toolkit}__{tool}".
    ///   2. If exactKey is in the cache → approve, scope = "tool".
    ///   3. If cacheKeyStrategy != "tool+query"
    ///        AND "{toolkit}__*" is in the cache → approve, scope = "toolkit".
    ///   4. Otherwise → No match (caller should show the dialog).
    ///
    /// **Toolkit wildcards never match `tool+query` requests** — a
    /// toolkit-wide grant doesn't compose with per-query gating; the
    /// research tools must re-prompt for new topics.
    /// </summary>
    public static class CacheKeyMatcher
    {
        public enum Decision { ShowDialog, AutoApproveTool, AutoApproveToolkit }

        public readonly struct Result
        {
            public readonly Decision Decision;
            public readonly string Scope;
            public Result(Decision d, string scope) { Decision = d; Scope = scope; }
        }

        public static Result Match(ToolPermissionRequest req, PermissionCache cache)
        {
            if (req == null || cache == null)
                return new Result(Decision.ShowDialog, null);

            string exactKey = !string.IsNullOrEmpty(req.cacheKey)
                ? req.cacheKey
                : BuildToolKey(req.toolkitName, req.toolName);

            if (!string.IsNullOrEmpty(exactKey) && cache.Contains(exactKey))
            {
                return new Result(Decision.AutoApproveTool, PermissionScopes.Tool);
            }

            // Toolkit wildcard only applies when the request is NOT a
            // per-query strategy. Mobile parity: matching CALLING.md §4.6.3.
            bool isPerQuery = string.Equals(req.cacheKeyStrategy,
                CacheKeyStrategies.ToolPlusQuery, StringComparison.Ordinal);

            if (!isPerQuery && !string.IsNullOrEmpty(req.toolkitName))
            {
                string wildcard = BuildToolkitWildcard(req.toolkitName);
                if (cache.Contains(wildcard))
                {
                    return new Result(Decision.AutoApproveToolkit, PermissionScopes.Toolkit);
                }
            }

            return new Result(Decision.ShowDialog, null);
        }

        public static string BuildToolKey(string toolkitName, string toolName)
        {
            if (string.IsNullOrEmpty(toolkitName) || string.IsNullOrEmpty(toolName)) return null;
            return toolkitName + "__" + toolName;
        }

        public static string BuildToolkitWildcard(string toolkitName)
        {
            if (string.IsNullOrEmpty(toolkitName)) return null;
            return toolkitName + "__*";
        }
    }
}
