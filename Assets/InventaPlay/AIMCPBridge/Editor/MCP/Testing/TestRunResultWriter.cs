using System;
using System.IO;
using UnityEngine;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Testing
{
    /// <summary>
    /// Atomic sidecar JSON writer/reader for full test-run failure detail.
    /// Summary counters live in SessionState (survives domain reload, size-limited);
    /// unbounded detail (stack traces, messages) lives here under Library/MCPBridge/testruns/.
    /// </summary>
    public static class TestRunResultWriter
    {
        private static string Root => Path.Combine("Library", "MCPBridge", "testruns");

        private static string PathFor(string runId)
            => Path.Combine(Root, runId + ".json");

        public static void Write(string runId, TestRunDetail detail)
        {
            if (string.IsNullOrEmpty(runId) || detail == null) return;
            try
            {
                Directory.CreateDirectory(Root);
                var tmp = PathFor(runId) + ".tmp";
                var final = PathFor(runId);
                File.WriteAllText(tmp, JsonUtility.ToJson(detail));
                if (File.Exists(final)) File.Delete(final);
                File.Move(tmp, final);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MCP] Failed to write test run sidecar {runId}: {ex.Message}");
            }
        }

        public static TestRunDetail Read(string runId)
        {
            if (string.IsNullOrEmpty(runId)) return null;
            var path = PathFor(runId);
            if (!File.Exists(path)) return null;
            try
            {
                return JsonUtility.FromJson<TestRunDetail>(File.ReadAllText(path));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MCP] Failed to read test run sidecar {runId}: {ex.Message}");
                return null;
            }
        }

        public static void Delete(string runId)
        {
            if (string.IsNullOrEmpty(runId)) return;
            try
            {
                var path = PathFor(runId);
                if (File.Exists(path)) File.Delete(path);
            }
            catch { }
        }
    }

    /// <summary>
    /// Sidecar-persisted detail for a single test run. Only failures are stored here;
    /// everything else lives in SessionState via TestRunRegistry.
    /// </summary>
    [Serializable]
    public class TestRunDetail
    {
        public string runId;
        public System.Collections.Generic.List<TestFailureDetail> failures
            = new System.Collections.Generic.List<TestFailureDetail>();
    }
}
