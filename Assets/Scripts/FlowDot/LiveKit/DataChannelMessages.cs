using System;

namespace FlowDot.VR.LiveKit
{
    /// <summary>
    /// Wire-format JSON shapes for the LiveKit data-channel frames our voice
    /// agent worker publishes and consumes. Mirrors mobile CALLING.md §4.2
    /// 1-for-1; do NOT diverge — mobile and VR share the worker.
    ///
    /// Three server→client kinds:
    ///   - tool_permission_request — gated tool wants permission to run
    ///   - tool_event              — fire-and-forget telemetry (started/completed/failed)
    ///   - error                   — agent worker bailed; surface to UI
    ///
    /// One client→server kind:
    ///   - tool_permission_decision — user's answer (approve/deny + scope)
    ///
    /// JsonUtility can deserialize each into its own DTO once we know the
    /// `kind`. Use DataChannelParser to peek the kind without throwing.
    /// </summary>
    public static class DataChannelKinds
    {
        public const string ToolPermissionRequest = "tool_permission_request";
        public const string ToolEvent = "tool_event";
        public const string ToolPermissionDecision = "tool_permission_decision";
        public const string Error = "error";
    }

    public static class CacheKeyStrategies
    {
        public const string Tool = "tool";          // default
        public const string ToolPlusQuery = "tool+query"; // research tools
    }

    public static class ToolEventPhases
    {
        public const string Started = "started";
        public const string Completed = "completed";
        public const string Failed = "failed";
    }

    public static class PermissionDecisions
    {
        public const string Approve = "approve";
        public const string Deny = "deny";
    }

    public static class PermissionScopes
    {
        public const string Once = "once";
        public const string Session = "session";
        public const string Tool = "tool";
        public const string Toolkit = "toolkit";
    }

    /// <summary>Lightweight envelope used by DataChannelParser to peek the
    /// kind field before committing to a typed deserialization.</summary>
    [Serializable]
    public class DataChannelEnvelope
    {
        public string kind;
    }

    [Serializable]
    public class ToolPermissionRequest
    {
        public string kind;
        public string requestId;
        public string toolkitName;
        public string toolkitTitle;
        public string toolName;
        public string toolTitle;
        public string toolDescription;
        // inputs is a free-form object on the wire — JsonUtility can't
        // deserialize it without a typed class; we expose the raw JSON
        // sub-string instead via DataChannelParser.ExtractInputsJson.
        public string cacheKey;
        public string cacheKeyStrategy;
    }

    [Serializable]
    public class ToolEvent
    {
        public string kind;
        public string phase; // started | completed | failed
        public string eventId;
        public string toolkitName;
        public string toolName;
        public string toolTitle;
        public long ts;
        public string inputsPreview;
        public string cacheKey;
        public string cacheKeyStrategy;
        public string error;
    }

    [Serializable]
    public class ToolPermissionDecision
    {
        public string kind;
        public string requestId;
        public string decision; // approve | deny
        public string scope;    // once | session | tool | toolkit

        public static ToolPermissionDecision Approve(string requestId, string scope) =>
            new ToolPermissionDecision
            {
                kind = DataChannelKinds.ToolPermissionDecision,
                requestId = requestId,
                decision = PermissionDecisions.Approve,
                scope = scope,
            };

        public static ToolPermissionDecision Deny(string requestId) =>
            new ToolPermissionDecision
            {
                kind = DataChannelKinds.ToolPermissionDecision,
                requestId = requestId,
                decision = PermissionDecisions.Deny,
                scope = PermissionScopes.Once,
            };
    }

    [Serializable]
    public class ErrorFrame
    {
        public string kind;
        public string message;
        public string source;
    }
}
