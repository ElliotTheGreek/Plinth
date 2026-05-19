using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Profiling;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP.Profiling.Detectors;

namespace InventaPlay.Editor.MCP.Profiling
{
    /// <summary>
    /// Static singleton that subscribes to Unity's profiler frame stream, runs
    /// event detectors per frame, buffers frame summaries, and pushes
    /// `profiler_event` reverse-RPC notifications to subscribed MCP sessions.
    ///
    /// Phase 4 of PROFILER_UPDATES.md. Threading: `ProfilerDriver` hierarchy
    /// APIs are main-thread-only, so frame indices are marshalled to the
    /// EditorApplication.update tick via a ConcurrentQueue even though the
    /// subscription in Unity 6 is already on the main thread — belt-and-
    /// braces against future Unity versions that dispatch on workers.
    /// </summary>
    [InitializeOnLoad]
    public static class ProfilerWatcher
    {
        // ----- Frame summary captured per live frame -----
        public class FrameSummary
        {
            public int frameIndex;
            public float frameTimeMs;
            public float mainThreadMs;
            public float renderThreadMs;
            public float gpuFrameTimeMs;
            public int drawCalls;
            public int batches;
            public int setPassCalls;
            public int triangles;
            public int vertices;
            public long gcAllocBytes;
            public long totalUsedMemoryBytes;
            public List<KeyValuePair<string, float>> top3MainThread = new List<KeyValuePair<string, float>>();
        }

        public class WatchSession
        {
            public string id;
            public string name;
            public ProfilerWatchStartParams parameters;
            public int startFrame;
            public int endFrame;
            public DateTime startedAt;
            public DateTime? endedAt;
            public LinkedList<FrameSummary> frames = new LinkedList<FrameSummary>();
            public List<ProfilerEventDto> events = new List<ProfilerEventDto>();
            public int nextEventId = 1;
            public bool active = true;
            public HashSet<MCPSession> subscribers = new HashSet<MCPSession>();
            public string sessionFolderPath;
            // Detector scratch state (arbitrary keyed) — detectors stash counters here.
            public Dictionary<string, int> counters = new Dictionary<string, int>();
        }

        private static readonly Dictionary<string, WatchSession> s_sessions = new Dictionary<string, WatchSession>();
        private static readonly ConcurrentQueue<int> s_pendingFrames = new ConcurrentQueue<int>();
        private static int s_lastProcessedFrame = -1;

        // Always-on recorder bank — created on first StartSession, disposed at domain reload.
        private static ProfilerRecorder s_recTotalMemory;
        private static ProfilerRecorder s_recGcAlloc;
        private static ProfilerRecorder s_recDrawCalls;
        private static ProfilerRecorder s_recBatches;
        private static ProfilerRecorder s_recSetPass;
        private static ProfilerRecorder s_recTris;
        private static ProfilerRecorder s_recVerts;
        private static ProfilerRecorder s_recMainThread;
        private static ProfilerRecorder s_recRenderThread;
        private static bool s_recordersInitialized;

        private static List<IProfilerEventDetector> s_detectors;

        public static IEnumerable<WatchSession> AllSessions
        {
            get { lock (s_sessions) return s_sessions.Values.ToList(); }
        }

        static ProfilerWatcher()
        {
            EditorApplication.update += OnEditorUpdate;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeReload;
            // NewProfilerFrameRecorded exists on Unity 6; use reflection to stay safe across versions.
            TrySubscribeFrameRecorded();
        }

        private static void TrySubscribeFrameRecorded()
        {
            try
            {
                var evt = typeof(ProfilerDriver).GetEvent("NewProfilerFrameRecorded",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (evt != null)
                {
                    var handlerType = evt.EventHandlerType;
                    var method = typeof(ProfilerWatcher).GetMethod(nameof(OnFrameRecorded),
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                    var del = Delegate.CreateDelegate(handlerType, method, throwOnBindFailure: false);
                    if (del != null)
                    {
                        evt.AddEventHandler(null, del);
                        return;
                    }
                }
            }
            catch { /* fall through to polling */ }
        }

        // Matches delegate Action<int, int> (connectionId, frameIndex) on Unity 6.
        // If signature differs, reflection binding will fail silently and we fall back to polling.
        private static void OnFrameRecorded(int connectionId, int frameIndex)
        {
            s_pendingFrames.Enqueue(frameIndex);
        }

        private static void OnEditorUpdate()
        {
            // Drain frames from the recorder callback.
            while (s_pendingFrames.TryDequeue(out int frameIndex))
            {
                ProcessFrame(frameIndex);
            }

            // Polling fallback — if NewProfilerFrameRecorded didn't bind, pick up frames by lastFrameIndex delta.
            int lastFrame = ProfilerDriver.lastFrameIndex;
            if (lastFrame > s_lastProcessedFrame && s_lastProcessedFrame >= 0)
            {
                int start = Math.Max(s_lastProcessedFrame + 1, ProfilerDriver.firstFrameIndex);
                for (int f = start; f <= lastFrame; f++)
                {
                    ProcessFrame(f);
                }
            }
            s_lastProcessedFrame = lastFrame;

            // Auto-stop sessions that hit their duration budget.
            lock (s_sessions)
            {
                foreach (var s in s_sessions.Values.ToList())
                {
                    if (!s.active) continue;
                    if (s.parameters != null && s.parameters.durationSec > 0)
                    {
                        if ((DateTime.UtcNow - s.startedAt.ToUniversalTime()).TotalSeconds >= s.parameters.durationSec)
                        {
                            try { StopSession(s.id, saveCapture: true); } catch { }
                        }
                    }
                }
            }
        }

        private static void ProcessFrame(int frameIndex)
        {
            WatchSession[] active;
            lock (s_sessions)
            {
                if (s_sessions.Count == 0) return;
                active = s_sessions.Values.Where(s => s.active).ToArray();
            }
            if (active.Length == 0) return;

            var summary = BuildFrameSummary(frameIndex);

            foreach (var s in active)
            {
                s.frames.AddLast(summary);
                int cap = s.parameters != null ? Math.Max(60, s.parameters.maxBufferedFrames) : 3600;
                while (s.frames.Count > cap) s.frames.RemoveFirst();
                s.endFrame = frameIndex;

                // Run detectors.
                if (s_detectors == null) s_detectors = AllDetectors.CreateAll();
                var enabled = (s.parameters != null && s.parameters.detectors != null && s.parameters.detectors.Count > 0)
                    ? new HashSet<string>(s.parameters.detectors)
                    : null;
                var recent = s.frames.ToList();
                foreach (var det in s_detectors)
                {
                    if (enabled != null && !enabled.Contains(det.Id)) continue;
                    try { det.OnFrame(s, summary, recent); } catch (Exception ex) { Debug.LogWarning($"[ProfilerWatcher] Detector {det.Id} threw: {ex.Message}"); }
                }
            }
        }

        private static FrameSummary BuildFrameSummary(int frameIndex)
        {
            var summary = new FrameSummary { frameIndex = frameIndex };

            // Read always-on recorders. These are latest-value snapshots, not per-frame history, but
            // since we process each frame as it arrives they correspond to roughly-current values.
            EnsureRecorders();
            summary.totalUsedMemoryBytes = SafeValue(ref s_recTotalMemory);
            summary.gcAllocBytes = SafeValue(ref s_recGcAlloc);
            summary.drawCalls = (int)SafeValue(ref s_recDrawCalls);
            summary.batches = (int)SafeValue(ref s_recBatches);
            summary.setPassCalls = (int)SafeValue(ref s_recSetPass);
            summary.triangles = (int)SafeValue(ref s_recTris);
            summary.vertices = (int)SafeValue(ref s_recVerts);
            // Recorder values for Main/Render Thread are in nanoseconds.
            summary.mainThreadMs = SafeValue(ref s_recMainThread) / 1_000_000f;
            summary.renderThreadMs = SafeValue(ref s_recRenderThread) / 1_000_000f;

            // Walk hierarchy view for frame total time + top-3 main thread. Costly; throttled to every 5th frame.
            try
            {
                if (frameIndex % 5 == 0)
                {
                    using (var hier = ProfilerDriver.GetHierarchyFrameDataView(
                        frameIndex, 0,
                        HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                        HierarchyFrameDataView.columnTotalTime, false))
                    {
                        if (hier != null && hier.valid)
                        {
                            summary.frameTimeMs = hier.frameTimeMs;
                            int root = hier.GetRootItemID();
                            var children = new List<int>();
                            hier.GetItemChildren(root, children);
                            var bucket = new List<KeyValuePair<string, float>>();
                            foreach (int id in children)
                            {
                                string n = hier.GetItemName(id);
                                float t = hier.GetItemColumnDataAsSingle(id, HierarchyFrameDataView.columnSelfTime);
                                bucket.Add(new KeyValuePair<string, float>(n, t));
                            }
                            summary.top3MainThread = bucket
                                .OrderByDescending(kv => kv.Value)
                                .Take(3)
                                .ToList();
                        }
                    }
                }
            }
            catch { /* hierarchy fetch can race domain-reload; swallow */ }

            // GPU frame time (FrameTimingManager) — often unavailable in editor. Safe default 0.
            try
            {
                UnityEngine.FrameTimingManager.CaptureFrameTimings();
                var ft = new UnityEngine.FrameTiming[1];
                uint got = UnityEngine.FrameTimingManager.GetLatestTimings(1, ft);
                if (got > 0) summary.gpuFrameTimeMs = (float)ft[0].gpuFrameTime;
            }
            catch { }

            return summary;
        }

        private static long SafeValue(ref ProfilerRecorder r)
        {
            try { return r.Valid ? r.LastValue : 0; }
            catch { return 0; }
        }

        private static void EnsureRecorders()
        {
            if (s_recordersInitialized) return;
            try
            {
                s_recTotalMemory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
                s_recGcAlloc     = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
                s_recDrawCalls   = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
                s_recBatches     = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
                s_recSetPass     = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
                s_recTris        = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
                s_recVerts       = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count");
                s_recMainThread  = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
                s_recRenderThread= ProfilerRecorder.StartNew(ProfilerCategory.Render, "Render Thread");
                s_recordersInitialized = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ProfilerWatcher] Failed to init recorders: {ex.Message}");
            }
        }

        private static void DisposeRecorders()
        {
            void Dispose(ref ProfilerRecorder r) { try { if (r.Valid) r.Dispose(); } catch { } }
            Dispose(ref s_recTotalMemory);
            Dispose(ref s_recGcAlloc);
            Dispose(ref s_recDrawCalls);
            Dispose(ref s_recBatches);
            Dispose(ref s_recSetPass);
            Dispose(ref s_recTris);
            Dispose(ref s_recVerts);
            Dispose(ref s_recMainThread);
            Dispose(ref s_recRenderThread);
            s_recordersInitialized = false;
        }

        private static void OnBeforeReload()
        {
            // Flush each active session to disk so nothing is lost.
            lock (s_sessions)
            {
                foreach (var s in s_sessions.Values)
                {
                    try { WriteSummaryFile(s); } catch { }
                }
            }
            DisposeRecorders();
        }

        // ==========================================================
        // Public API
        // ==========================================================

        public static string StartSession(ProfilerWatchStartParams p)
        {
            if (p == null) p = new ProfilerWatchStartParams();
            EnsureRecorders();

            // Start the profiler if it isn't already recording — otherwise recorders report 0.
            if (!ProfilerDriver.enabled)
            {
                ProfilerDriver.enabled = true;
            }
            if (p.enableDeepProfiling)
            {
                try { ProfilerDriver.deepProfiling = true; } catch { }
            }

            var s = new WatchSession
            {
                id = Guid.NewGuid().ToString("N").Substring(0, 16),
                name = string.IsNullOrEmpty(p.sessionName) ? $"session-{DateTime.Now:HHmmss}" : p.sessionName,
                parameters = p,
                startedAt = DateTime.Now,
                startFrame = ProfilerDriver.lastFrameIndex,
                endFrame = ProfilerDriver.lastFrameIndex,
            };
            s.sessionFolderPath = GetSessionFolder(s.id);
            try { Directory.CreateDirectory(s.sessionFolderPath); } catch { }

            lock (s_sessions) s_sessions[s.id] = s;
            return s.id;
        }

        public static WatchSession GetSession(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            lock (s_sessions) return s_sessions.TryGetValue(id, out var s) ? s : null;
        }

        public static WatchSession StopSession(string id, bool saveCapture)
        {
            WatchSession s;
            lock (s_sessions)
            {
                if (!s_sessions.TryGetValue(id, out s)) return null;
            }
            s.active = false;
            s.endedAt = DateTime.Now;

            try { WriteSummaryFile(s); } catch (Exception ex) { Debug.LogWarning($"[ProfilerWatcher] summary write failed: {ex.Message}"); }
            if (saveCapture)
            {
                try
                {
                    string capPath = Path.Combine(s.sessionFolderPath, "capture.data");
                    ProfilerDriver.SaveProfile(capPath);
                }
                catch (Exception ex) { Debug.LogWarning($"[ProfilerWatcher] SaveProfile failed: {ex.Message}"); }
            }
            return s;
        }

        public static void Subscribe(string sessionId, MCPSession mcpSession)
        {
            var s = GetSession(sessionId);
            if (s == null || mcpSession == null) return;
            lock (s.subscribers) s.subscribers.Add(mcpSession);
        }

        public static void Unsubscribe(string sessionId, MCPSession mcpSession)
        {
            var s = GetSession(sessionId);
            if (s == null || mcpSession == null) return;
            lock (s.subscribers) s.subscribers.Remove(mcpSession);
        }

        /// <summary>
        /// Subscribe every currently-connected MCP session to this watch session.
        /// Used as a pragmatic stand-in until MCPSessionManager exposes per-request
        /// session context. Fine in practice because the bridge is localhost-only
        /// and subscriptions are cheap.
        /// </summary>
        public static void SubscribeAll(string sessionId)
        {
            var s = GetSession(sessionId);
            if (s == null) return;
            foreach (var mcp in MCPSessionManager.Instance.Sessions)
            {
                lock (s.subscribers) s.subscribers.Add(mcp);
            }
        }

        /// <summary>
        /// Append an event to the session catalog + push to subscribers.
        /// Respects the maxBufferedEvents ring-buffer cap.
        /// </summary>
        public static void EmitEvent(WatchSession s, ProfilerEventDto e)
        {
            if (s == null || e == null) return;
            e.eventId = s.nextEventId++;
            if (e.tags == null) e.tags = new List<string>();
            e.timestampMs = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            s.events.Add(e);
            int cap = s.parameters != null ? Math.Max(100, s.parameters.maxBufferedEvents) : 5000;
            if (s.events.Count > cap)
            {
                s.events.RemoveRange(0, s.events.Count - cap);
            }

            // Push to subscribers.
            string json;
            try
            {
                var env = new ProfilerPushEnvelope
                {
                    type = "profiler_event",
                    sessionId = s.id,
                    eventJson = JsonUtility.ToJson(e)
                };
                json = JsonUtility.ToJson(env);
            }
            catch { return; }
            if (json.Length > 90_000) return; // 100KB ceiling; drop monstrous events.

            MCPSession[] subs;
            lock (s.subscribers) subs = s.subscribers.ToArray();
            foreach (var sub in subs)
            {
                try { sub.Send(json); } catch { /* socket may be torn down */ }
            }
        }

        // ==========================================================
        // Disk persistence
        // ==========================================================

        public static string GetSessionFolder(string sessionId)
        {
            string root;
            try
            {
                root = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "UnityMCPBridge", "Profiler");
                if (string.IsNullOrEmpty(root)) throw new Exception("no LocalAppData");
            }
            catch
            {
                root = Path.Combine(Application.persistentDataPath, "UnityMCPBridge", "Profiler");
            }
            return Path.Combine(root, sessionId);
        }

        private static void WriteSummaryFile(WatchSession s)
        {
            if (string.IsNullOrEmpty(s.sessionFolderPath)) return;
            Directory.CreateDirectory(s.sessionFolderPath);

            var payload = new ProfilerSessionSummaryFile
            {
                sessionId = s.id,
                sessionName = s.name,
                startedAt = s.startedAt.ToString("o"),
                endedAt = s.endedAt?.ToString("o") ?? "",
                startParams = s.parameters,
                events = new List<ProfilerEventDto>(s.events),
            };
            foreach (var f in s.frames)
            {
                var dto = new ProfilerFrameSummaryDto
                {
                    frameIndex = f.frameIndex,
                    frameTimeMs = f.frameTimeMs,
                    mainThreadMs = f.mainThreadMs,
                    renderThreadMs = f.renderThreadMs,
                    gpuFrameTimeMs = f.gpuFrameTimeMs,
                    drawCalls = f.drawCalls,
                    batches = f.batches,
                    setPassCalls = f.setPassCalls,
                    triangles = f.triangles,
                    gcAllocBytes = f.gcAllocBytes,
                    totalUsedMemoryBytes = f.totalUsedMemoryBytes,
                };
                foreach (var kv in f.top3MainThread)
                {
                    dto.top3Names.Add(kv.Key);
                    dto.top3Ms.Add(kv.Value);
                }
                payload.frames.Add(dto);
            }

            string path = Path.Combine(s.sessionFolderPath, "summary.json");
            File.WriteAllText(path, JsonUtility.ToJson(payload, true));
        }
    }
}
