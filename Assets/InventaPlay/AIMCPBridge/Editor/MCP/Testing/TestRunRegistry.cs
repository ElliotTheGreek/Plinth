using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Testing
{
    /// <summary>
    /// Static registry of Unity test runs, surviving domain reloads via SessionState.
    /// Summary counters + status persist here; full failure detail lives in the sidecar
    /// file managed by TestRunResultWriter.
    /// </summary>
    [InitializeOnLoad]
    public static class TestRunRegistry
    {
        private const string IndexKey = "MCPBridge.TestRuns.Index";
        private const string HeartbeatKey = "MCPBridge.TestRuns.Heartbeats";
        private const string RunKeyPrefix = "MCPBridge.TestRuns.Run.";
        private const int MaxHistory = 50;
        private const int StaleHeartbeatSeconds = 30;

        private static readonly Dictionary<string, TestResult> _runs = new Dictionary<string, TestResult>();
        private static readonly Dictionary<string, long> _heartbeats = new Dictionary<string, long>();
        private static readonly List<string> _order = new List<string>(); // oldest-first

        static TestRunRegistry()
        {
            LoadFromSessionState();
            SweepStale();
        }

        public static long NowUnixMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public static bool HasActiveRun(out string activeRunId)
        {
            foreach (var kv in _runs)
            {
                if (IsActive(kv.Value.status))
                {
                    activeRunId = kv.Key;
                    return true;
                }
            }
            activeRunId = null;
            return false;
        }

        public static bool IsActive(string status)
        {
            return status == "starting" || status == "running" || status == "cancelling";
        }

        public static bool IsTerminal(string status)
        {
            return status == "passed" || status == "failed" || status == "cancelled"
                || status == "interrupted" || status == "timeout";
        }

        public static TestResult StartRun(string runId, string mode, string buildTarget, float timeoutSeconds)
        {
            var now = NowUnixMs();
            var result = new TestResult
            {
                runId = runId,
                status = "starting",
                mode = mode,
                buildTarget = buildTarget,
                startedAtUnixMs = now,
                failedTestNames = new List<string>(),
                failures = new List<TestFailureDetail>(),
            };
            _runs[runId] = result;
            _heartbeats[runId] = now;
            if (!_order.Contains(runId)) _order.Add(runId);
            EvictIfOverCap();
            PersistRun(runId);
            PersistHeartbeats();
            PersistIndex();
            return result;
        }

        public static TestResult Get(string runId)
        {
            if (string.IsNullOrEmpty(runId)) return null;
            _runs.TryGetValue(runId, out var r);
            return r;
        }

        /// <summary>Merges full failure detail from the sidecar into a cloned copy.</summary>
        public static TestResult GetWithDetail(string runId)
        {
            var r = Get(runId);
            if (r == null) return null;
            var detail = TestRunResultWriter.Read(runId);
            var clone = Clone(r);
            if (detail != null && detail.failures != null)
            {
                clone.failures = detail.failures;
            }
            else
            {
                clone.partialDetail = IsTerminal(clone.status) && clone.failedTests > 0
                    && (clone.failures == null || clone.failures.Count == 0);
            }
            return clone;
        }

        public static List<TestResult> List(int limit)
        {
            if (limit <= 0) limit = MaxHistory;
            // newest-first: reverse _order (oldest-first)
            return _order.AsEnumerable().Reverse()
                .Take(limit)
                .Select(id => Clone(_runs[id]))
                .ToList();
        }

        public static void UpdateStatus(string runId, string status)
        {
            if (!_runs.TryGetValue(runId, out var r)) return;
            r.status = status;
            Heartbeat(runId);
            if (IsTerminal(status) && r.finishedAtUnixMs == 0)
            {
                r.finishedAtUnixMs = NowUnixMs();
                if (r.startedAtUnixMs > 0)
                {
                    r.duration = (r.finishedAtUnixMs - r.startedAtUnixMs) / 1000f;
                }
            }
            PersistRun(runId);
        }

        public static void SetCounts(string runId, int total, int passed, int failed, int skipped, int inconclusive)
        {
            if (!_runs.TryGetValue(runId, out var r)) return;
            r.totalTests = total;
            r.passedTests = passed;
            r.failedTests = failed;
            r.skippedTests = skipped;
            r.inconclusiveTests = inconclusive;
            Heartbeat(runId);
            PersistRun(runId);
        }

        public static void SetError(string runId, string errorMessage)
        {
            if (!_runs.TryGetValue(runId, out var r)) return;
            r.errorMessage = errorMessage;
            PersistRun(runId);
        }

        public static void AppendFailure(string runId, TestFailureDetail failure)
        {
            if (failure == null) return;
            if (!_runs.TryGetValue(runId, out var r)) return;
            if (r.failedTestNames == null) r.failedTestNames = new List<string>();
            r.failedTestNames.Add(failure.fullName);
            PersistRun(runId);

            // Append to sidecar (read-modify-write; acceptable for modest failure counts).
            var detail = TestRunResultWriter.Read(runId) ?? new TestRunDetail { runId = runId };
            if (detail.failures == null) detail.failures = new List<TestFailureDetail>();
            detail.failures.Add(failure);
            TestRunResultWriter.Write(runId, detail);
        }

        public static void Heartbeat(string runId)
        {
            if (!_runs.ContainsKey(runId)) return;
            _heartbeats[runId] = NowUnixMs();
            PersistHeartbeats();
        }

        public static long GetHeartbeat(string runId)
        {
            _heartbeats.TryGetValue(runId, out var hb);
            return hb;
        }

        public static IEnumerable<TestResult> ActiveRuns()
        {
            foreach (var r in _runs.Values)
            {
                if (IsActive(r.status)) yield return r;
            }
        }

        // ---------- persistence ----------

        private static void LoadFromSessionState()
        {
            _runs.Clear();
            _heartbeats.Clear();
            _order.Clear();

            var indexJson = SessionState.GetString(IndexKey, null);
            if (!string.IsNullOrEmpty(indexJson))
            {
                var index = JsonUtility.FromJson<StringList>(indexJson);
                if (index?.items != null)
                {
                    foreach (var id in index.items)
                    {
                        var runJson = SessionState.GetString(RunKeyPrefix + id, null);
                        if (string.IsNullOrEmpty(runJson)) continue;
                        try
                        {
                            var r = JsonUtility.FromJson<TestResult>(runJson);
                            if (r != null && !string.IsNullOrEmpty(r.runId))
                            {
                                _runs[r.runId] = r;
                                _order.Add(r.runId);
                            }
                        }
                        catch { /* skip corrupt entry */ }
                    }
                }
            }

            var hbJson = SessionState.GetString(HeartbeatKey, null);
            if (!string.IsNullOrEmpty(hbJson))
            {
                var hb = JsonUtility.FromJson<HeartbeatMap>(hbJson);
                if (hb?.entries != null)
                {
                    foreach (var e in hb.entries)
                    {
                        _heartbeats[e.runId] = e.unixMs;
                    }
                }
            }
        }

        private static void SweepStale()
        {
            var nowMs = NowUnixMs();
            foreach (var id in _runs.Keys.ToList())
            {
                var r = _runs[id];
                if (!IsActive(r.status)) continue;
                _heartbeats.TryGetValue(id, out var hb);
                if (hb == 0) hb = r.startedAtUnixMs;
                if (nowMs - hb > StaleHeartbeatSeconds * 1000L)
                {
                    r.status = "interrupted";
                    r.errorMessage = "Editor restart or crash detected during run";
                    if (r.finishedAtUnixMs == 0) r.finishedAtUnixMs = nowMs;
                    if (r.startedAtUnixMs > 0 && r.duration <= 0f)
                    {
                        r.duration = (r.finishedAtUnixMs - r.startedAtUnixMs) / 1000f;
                    }
                    PersistRun(id);
                }
            }
        }

        private static void EvictIfOverCap()
        {
            while (_order.Count > MaxHistory)
            {
                var oldest = _order[0];
                _order.RemoveAt(0);
                _runs.Remove(oldest);
                _heartbeats.Remove(oldest);
                SessionState.EraseString(RunKeyPrefix + oldest);
                TestRunResultWriter.Delete(oldest);
            }
        }

        private static void PersistRun(string runId)
        {
            if (!_runs.TryGetValue(runId, out var r)) return;
            SessionState.SetString(RunKeyPrefix + runId, JsonUtility.ToJson(r));
        }

        private static void PersistIndex()
        {
            SessionState.SetString(IndexKey, JsonUtility.ToJson(new StringList { items = _order.ToList() }));
        }

        private static void PersistHeartbeats()
        {
            var map = new HeartbeatMap();
            foreach (var kv in _heartbeats)
            {
                map.entries.Add(new HeartbeatEntry { runId = kv.Key, unixMs = kv.Value });
            }
            SessionState.SetString(HeartbeatKey, JsonUtility.ToJson(map));
        }

        private static TestResult Clone(TestResult src)
        {
            // JsonUtility round-trip for a cheap deep-ish copy of the summary fields.
            return JsonUtility.FromJson<TestResult>(JsonUtility.ToJson(src));
        }

        [Serializable]
        private class StringList
        {
            public List<string> items = new List<string>();
        }

        [Serializable]
        private class HeartbeatMap
        {
            public List<HeartbeatEntry> entries = new List<HeartbeatEntry>();
        }

        [Serializable]
        private class HeartbeatEntry
        {
            public string runId;
            public long unixMs;
        }
    }
}
