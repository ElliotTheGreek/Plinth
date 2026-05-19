using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.Profiling;
using UnityEngine;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Profiling
{
    /// <summary>
    /// Aggregates a live/completed `WatchSession` into a `ProfilerReportResult`.
    /// Writes the full structured report to disk and returns a capped, wire-
    /// sized payload (topN per list) so the response fits the ~100KB WS ceiling.
    /// </summary>
    public static class ReportSynthesizer
    {
        public static ProfilerReportResult Synthesize(ProfilerWatcher.WatchSession s, ProfilerReportParams p)
        {
            if (p == null) p = new ProfilerReportParams();
            int topN = Mathf.Clamp(p.topN <= 0 ? 10 : p.topN, 1, 200);

            var r = new ProfilerReportResult
            {
                sessionId = s.id,
                sessionName = s.name,
                frameCount = s.frames.Count,
                editorVersion = Application.unityVersion,
                playMode = UnityEditor.EditorApplication.isPlaying ? "playing" : "editor",
                verdict = new VerdictDto(),
                frameBudget = new FrameBudgetDto { targetMs = 16.6f },
                rendering = new RenderingSummaryDto(),
                memory = new MemorySummaryDto(),
                gc = new GcSummaryDto(),
            };

            if (s.frames.Count == 0)
            {
                r.narrative = "No frames captured. Make sure the profiler is recording during the watch session.";
                r.recommendations = new List<RecommendationDto>();
                r.nextSteps = new List<string> { "Call unity_profiler_recording action=start, then re-run." };
                return r;
            }

            var framesList = s.frames.ToList();
            r.durationSec = (float)((s.endedAt ?? DateTime.Now) - s.startedAt).TotalSeconds;

            // --- Frame budget percentiles ---
            var sortedTimes = framesList.Where(f => f.frameTimeMs > 0).Select(f => f.frameTimeMs).OrderBy(t => t).ToList();
            if (sortedTimes.Count > 0)
            {
                r.frameBudget.p50Ms = Percentile(sortedTimes, 0.50f);
                r.frameBudget.p95Ms = Percentile(sortedTimes, 0.95f);
                r.frameBudget.p99Ms = Percentile(sortedTimes, 0.99f);
                r.frameBudget.avgMs = sortedTimes.Average();
                float worst = 0; int worstIdx = framesList[0].frameIndex;
                foreach (var f in framesList)
                    if (f.frameTimeMs > worst) { worst = f.frameTimeMs; worstIdx = f.frameIndex; }
                r.frameBudget.worstMs = worst;
                r.frameBudget.worstFrameIndex = worstIdx;
                r.frameBudget.framesOverBudget = sortedTimes.Count(t => t > r.frameBudget.targetMs);
            }

            // --- Verdict via FrameTimingManager averages ---
            float avgMain = framesList.Average(f => f.mainThreadMs);
            float avgRender = framesList.Average(f => f.renderThreadMs);
            float avgGpu = framesList.Where(f => f.gpuFrameTimeMs > 0).DefaultIfEmpty(new ProfilerWatcher.FrameSummary()).Average(f => f.gpuFrameTimeMs);
            r.verdict.evidence.Add($"avgMainMs={avgMain:F2}");
            r.verdict.evidence.Add($"avgRenderMs={avgRender:F2}");
            r.verdict.evidence.Add($"avgGpuMs={avgGpu:F2}");
            float avgCpuTotal = Math.Max(avgMain, avgRender);
            if (avgMain <= 0.01f && avgRender <= 0.01f && avgGpu <= 0.01f)
            {
                r.verdict.boundBy = "unknown";
            }
            else if (avgGpu > 0 && Mathf.Abs(avgGpu - avgCpuTotal) / Mathf.Max(avgCpuTotal, 0.01f) <= 0.10f)
            {
                r.verdict.boundBy = "mixed";
            }
            else
            {
                float m = Mathf.Max(avgMain, Mathf.Max(avgRender, avgGpu));
                if (m == avgGpu && avgGpu > 0) r.verdict.boundBy = "gpu";
                else if (m == avgRender) r.verdict.boundBy = "cpu-render";
                else r.verdict.boundBy = "cpu-main";
            }

            // --- Rendering averages ---
            r.rendering.avgDrawCalls = (float)framesList.Average(f => f.drawCalls);
            r.rendering.avgBatches = (float)framesList.Average(f => f.batches);
            r.rendering.avgSetPassCalls = (float)framesList.Average(f => f.setPassCalls);
            r.rendering.avgTriangles = (float)framesList.Average(f => f.triangles);
            r.rendering.avgVertices = (float)framesList.Average(f => f.vertices);

            // --- Memory ---
            long peakMem = framesList.Max(f => f.totalUsedMemoryBytes);
            long finalMem = framesList[framesList.Count - 1].totalUsedMemoryBytes;
            long firstMem = framesList[0].totalUsedMemoryBytes;
            r.memory.peakTotalMB = peakMem / (1024f * 1024f);
            r.memory.finalTotalMB = finalMem / (1024f * 1024f);
            r.memory.growthMB = (finalMem - firstMem) / (1024f * 1024f);

            // --- GC ---
            long totalAlloc = framesList.Sum(f => f.gcAllocBytes);
            r.gc.totalAllocBytes = totalAlloc;
            r.gc.allocsPerSecond = r.durationSec > 0.01f ? totalAlloc / r.durationSec : 0;
            long worstAlloc = 0; int worstAllocIdx = 0;
            foreach (var f in framesList)
                if (f.gcAllocBytes > worstAlloc) { worstAlloc = f.gcAllocBytes; worstAllocIdx = f.frameIndex; }
            r.gc.worstFrameAllocBytes = worstAlloc;
            r.gc.worstFrameIndex = worstAllocIdx;

            // --- Hotspots: walk hierarchy view on a sparse frame sample set ---
            var mainAgg = new Dictionary<string, HotspotAcc>();
            int stride = Math.Max(1, framesList.Count / 30); // ~30 frame samples total
            for (int i = 0; i < framesList.Count; i += stride)
            {
                var f = framesList[i];
                TryAggregateHierarchy(f.frameIndex, mainAgg);
            }
            r.hotspotsByMainSelfTime = mainAgg.Values
                .Select(a => a.ToDto())
                .OrderByDescending(h => h.totalMs)
                .Take(topN)
                .ToList();
            r.hotspotsByGcAlloc = mainAgg.Values
                .Where(a => a.totalBytes > 0)
                .Select(a => a.ToDto())
                .OrderByDescending(h => h.totalBytes)
                .Take(topN)
                .ToList();
            r.gc.topAllocators = new List<HotspotDto>(r.hotspotsByGcAlloc.Take(Math.Min(10, topN)));

            // --- Event-derived hotspot lists ---
            r.shaderCompileStalls = EventsToHotspots(s.events, "shader_compile", topN);
            r.assetLoadStalls = EventsToHotspots(s.events, "asset_load_stall", topN);

            // --- Advisor ---
            if (p.includeRecommendations)
            {
                r.recommendations = OptimizationAdvisor.Generate(s, r);
            }

            // --- Next steps ---
            r.nextSteps = BuildNextSteps(r);

            // --- Narrative ---
            if (p.includeNarrative)
            {
                r.narrative = BuildNarrative(r);
            }

            // --- Write full JSON to disk; wire response already capped at topN. ---
            try
            {
                string reportPath = Path.Combine(ProfilerWatcher.GetSessionFolder(s.id), "report.json");
                Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
                File.WriteAllText(reportPath, JsonUtility.ToJson(r, true));
                r.reportJsonPath = reportPath;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ReportSynthesizer] write failed: {ex.Message}");
            }

            return r;
        }

        // -----------------------------------------------------------
        // Helpers
        // -----------------------------------------------------------

        private class HotspotAcc
        {
            public string name;
            public float totalMs;
            public float maxMs;
            public int frameCount;
            public long totalBytes;
            public int callCount;
            public HotspotDto ToDto() => new HotspotDto
            {
                name = name, totalMs = totalMs, maxMs = maxMs,
                avgMs = frameCount > 0 ? totalMs / frameCount : 0,
                frameCount = frameCount, totalBytes = totalBytes, callCount = callCount,
            };
        }

        private static void TryAggregateHierarchy(int frame, Dictionary<string, HotspotAcc> agg)
        {
            try
            {
                using (var view = UnityEditorInternal.ProfilerDriver.GetHierarchyFrameDataView(
                    frame, 0,
                    HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                    HierarchyFrameDataView.columnSelfTime, false))
                {
                    if (view == null || !view.valid) return;
                    int root = view.GetRootItemID();
                    var children = new List<int>();
                    view.GetItemChildren(root, children);
                    var stack = new Stack<int>();
                    foreach (int c in children) stack.Push(c);
                    int visited = 0;
                    while (stack.Count > 0 && visited < 500)
                    {
                        int id = stack.Pop(); visited++;
                        string name = view.GetItemName(id);
                        float self = view.GetItemColumnDataAsSingle(id, HierarchyFrameDataView.columnSelfTime);
                        long gcBytes = (long)view.GetItemColumnDataAsSingle(id, HierarchyFrameDataView.columnGcMemory);
                        int calls = (int)view.GetItemColumnDataAsSingle(id, HierarchyFrameDataView.columnCalls);
                        if (!string.IsNullOrEmpty(name) && (self >= 0.1f || gcBytes > 0))
                        {
                            if (!agg.TryGetValue(name, out var a)) { a = new HotspotAcc { name = name }; agg[name] = a; }
                            a.totalMs += self;
                            if (self > a.maxMs) a.maxMs = self;
                            a.frameCount++;
                            a.totalBytes += gcBytes;
                            a.callCount += calls;
                        }
                        // Only descend if this looks heavy; prevents blowing the stack budget.
                        if (self > 0.5f)
                        {
                            var cs = new List<int>();
                            view.GetItemChildren(id, cs);
                            foreach (int cc in cs) stack.Push(cc);
                        }
                    }
                }
            }
            catch { }
        }

        private static List<HotspotDto> EventsToHotspots(List<ProfilerEventDto> events, string eventName, int topN)
        {
            if (events == null) return new List<HotspotDto>();
            return events
                .Where(e => e.name == eventName)
                .GroupBy(e => e.message ?? eventName)
                .Select(g => new HotspotDto
                {
                    name = g.Key,
                    totalMs = g.Sum(e => e.valueMs),
                    maxMs = g.Max(e => e.valueMs),
                    avgMs = g.Average(e => e.valueMs),
                    frameCount = g.Count(),
                    callCount = g.Count(),
                })
                .OrderByDescending(h => h.totalMs)
                .Take(topN)
                .ToList();
        }

        private static float Percentile(List<float> sortedAsc, float q)
        {
            if (sortedAsc.Count == 0) return 0;
            int idx = Mathf.Clamp(Mathf.RoundToInt(q * (sortedAsc.Count - 1)), 0, sortedAsc.Count - 1);
            return sortedAsc[idx];
        }

        private static List<string> BuildNextSteps(ProfilerReportResult r)
        {
            var steps = new List<string>();
            if (r.verdict?.boundBy == "cpu-main")
                steps.Add("Call unity_profiler_cpu_frame with sortBy=selfTime to drill into top main-thread callers.");
            if (r.verdict?.boundBy == "cpu-render")
                steps.Add("Call unity_get_profiler_rendering, then unity_profiler_analyze_frames to isolate render-thread offenders.");
            if (r.verdict?.boundBy == "gpu")
                steps.Add("Enable FrameDebugger and investigate overdraw / post-processing stack.");
            if (r.gc != null && r.gc.allocsPerSecond > 1024)
                steps.Add("Call unity_profiler_cpu_frame sortBy=gcAlloc to identify per-frame allocators.");
            if (r.memory != null && r.memory.growthMB > 50)
                steps.Add("Call unity_memory_snapshot, play the scenario, snapshot again, then unity_memory_diff.");
            if (steps.Count == 0)
                steps.Add("Call unity_profiler_analyze_frames for a full spike + offender summary.");
            if (steps.Count > 5) steps = steps.Take(5).ToList();
            return steps;
        }

        private static string BuildNarrative(ProfilerReportResult r)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Profiler session '{r.sessionName}' captured {r.frameCount} frames over {r.durationSec:F1}s.");
            if (r.frameBudget != null)
            {
                sb.AppendLine($"Frame time: p50={r.frameBudget.p50Ms:F1}ms p95={r.frameBudget.p95Ms:F1}ms p99={r.frameBudget.p99Ms:F1}ms worst={r.frameBudget.worstMs:F1}ms (frame {r.frameBudget.worstFrameIndex}).");
                sb.AppendLine($"{r.frameBudget.framesOverBudget} frames exceeded the {r.frameBudget.targetMs:F1}ms target.");
            }
            if (r.verdict != null)
                sb.AppendLine($"Verdict: {r.verdict.boundBy}. Evidence: {string.Join("; ", r.verdict.evidence)}.");
            if (r.rendering != null)
                sb.AppendLine($"Rendering: draws={r.rendering.avgDrawCalls:F0} batches={r.rendering.avgBatches:F0} setpass={r.rendering.avgSetPassCalls:F0}.");
            if (r.memory != null)
                sb.AppendLine($"Memory: peak={r.memory.peakTotalMB:F1}MB growth={r.memory.growthMB:F1}MB.");
            if (r.gc != null)
                sb.AppendLine($"GC: {r.gc.totalAllocBytes} bytes ({r.gc.allocsPerSecond:F0}/s); worst frame {r.gc.worstFrameIndex} at {r.gc.worstFrameAllocBytes} bytes.");
            if (r.recommendations != null && r.recommendations.Count > 0)
            {
                sb.AppendLine("Top recommendations:");
                foreach (var rec in r.recommendations.Take(5))
                    sb.AppendLine($"- [{rec.severity}] {rec.finding}");
            }
            string s = sb.ToString();
            if (s.Length > 2000) s = s.Substring(0, 2000);
            return s;
        }
    }
}
