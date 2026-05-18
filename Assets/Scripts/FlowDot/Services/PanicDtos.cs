using System;

namespace FlowDot.VR.Services
{
    /// <summary>
    /// TRUST P4 PANIC — DTOs for the /hub/panic, /hub/panic/clear, and
    /// /hub/panic/status round-trips. JsonUtility requires [Serializable]
    /// + public fields. snake_case wire names match the Hub PanicController
    /// response shape (no { success, data } wrapper — PanicController returns
    /// the result object directly via response()->json($result)).
    ///
    /// See Docs/DevGuides/PANIC.md and PanicController.php in FlowDot-Hub.
    /// </summary>
    [Serializable]
    public class PanicInvokeRequest
    {
        // Hub treats an empty body as the default invocation. No fields needed.
    }

    [Serializable]
    public class PanicSummary
    {
        public string[] stopped_executions;
        public string[] stopped_agents;
        public int relay_sessions_stopped;
        public int commands_drained;
        public int devices_broadcast;
        public int stopped_count;
    }

    [Serializable]
    public class PanicInvokeResponse
    {
        public bool success;
        public string panicked_at;
        public PanicSummary summary;
    }

    [Serializable]
    public class PanicClearRequest
    {
        public string password;
    }

    [Serializable]
    public class PanicClearResponse
    {
        public bool success;
        public bool was_panicked;
    }

    [Serializable]
    public class PanicStatusResponse
    {
        public bool panicked;
        public string panicked_at;
        public PanicSummary last_summary;
    }
}
