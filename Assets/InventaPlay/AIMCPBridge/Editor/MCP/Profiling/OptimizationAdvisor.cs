using System.Collections.Generic;
using System.Linq;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Profiling
{
    /// <summary>
    /// Rule-based advisor. Consumes a synthesized `ProfilerReportResult` and
    /// returns deterministic `RecommendationDto`s — no LLM inference. New rules
    /// plug in as `IRecommendationRule` entries in the `Rules` array.
    /// </summary>
    public static class OptimizationAdvisor
    {
        public interface IRecommendationRule
        {
            IEnumerable<RecommendationDto> Evaluate(ProfilerWatcher.WatchSession s, ProfilerReportResult r);
        }

        private static readonly IRecommendationRule[] Rules =
        {
            new HighSetPassRule(),
            new GcAllocRule(),
            new ShaderStallRule(),
            new GpuBoundRule(),
            new UIRebuildRule(),
            new PhysicsRule(),
            new MemoryGrowthRule(),
            new ManyDrawCallsRule(),
        };

        public static List<RecommendationDto> Generate(ProfilerWatcher.WatchSession s, ProfilerReportResult r)
        {
            var output = new List<RecommendationDto>();
            foreach (var rule in Rules)
            {
                try
                {
                    var recs = rule.Evaluate(s, r);
                    if (recs != null) output.AddRange(recs);
                }
                catch { /* a single bad rule mustn't poison the report */ }
            }
            return output;
        }

        // -----------------------------------------------------------
        // Individual rules
        // -----------------------------------------------------------

        private class HighSetPassRule : IRecommendationRule
        {
            public IEnumerable<RecommendationDto> Evaluate(ProfilerWatcher.WatchSession s, ProfilerReportResult r)
            {
                if (r.rendering != null && r.rendering.avgSetPassCalls > 200 &&
                    r.verdict != null && r.verdict.boundBy == "cpu-render")
                {
                    yield return new RecommendationDto
                    {
                        severity = "warn", category = "rendering",
                        finding = "Render thread CPU-bound with high SetPass calls.",
                        rationale = $"avgSetPassCalls={r.rendering.avgSetPassCalls:F0} and verdict=cpu-render.",
                        suggestedTool = "unity_get_profiler_rendering",
                        suggestedArgs = "{}",
                        why = "Investigate SRP Batcher eligibility, material variants, dynamic batching.",
                    };
                }
            }
        }

        private class GcAllocRule : IRecommendationRule
        {
            public IEnumerable<RecommendationDto> Evaluate(ProfilerWatcher.WatchSession s, ProfilerReportResult r)
            {
                if (r.gc == null || r.gc.allocsPerSecond <= 1024) yield break;
                var top = (r.gc.topAllocators ?? new List<HotspotDto>()).Take(3).Select(h => h.name).ToList();
                yield return new RecommendationDto
                {
                    severity = "critical", category = "gc",
                    finding = "Sustained per-frame GC allocations.",
                    rationale = $"allocs/sec={r.gc.allocsPerSecond:F0}. Top: {string.Join(", ", top)}",
                    suggestedTool = "unity_profiler_cpu_frame",
                    suggestedArgs = "{\"sortBy\":\"gcAlloc\",\"topN\":20}",
                    why = "Isolate per-frame allocators (boxing, LINQ in Update, string concat).",
                };
            }
        }

        private class ShaderStallRule : IRecommendationRule
        {
            public IEnumerable<RecommendationDto> Evaluate(ProfilerWatcher.WatchSession s, ProfilerReportResult r)
            {
                if (r.shaderCompileStalls != null && r.shaderCompileStalls.Count > 0)
                {
                    yield return new RecommendationDto
                    {
                        severity = "warn", category = "shader",
                        finding = "Shader compilation observed mid-run.",
                        rationale = $"{r.shaderCompileStalls.Count} Shader.CreateGPUProgram / Shader.Parse events.",
                        suggestedTool = "unity_learn",
                        suggestedArgs = "{\"section\":\"profiling\"}",
                        why = "Warm variants via ShaderVariantCollection before the scene starts running.",
                    };
                }
            }
        }

        private class GpuBoundRule : IRecommendationRule
        {
            public IEnumerable<RecommendationDto> Evaluate(ProfilerWatcher.WatchSession s, ProfilerReportResult r)
            {
                if (r.verdict != null && r.verdict.boundBy == "gpu")
                {
                    yield return new RecommendationDto
                    {
                        severity = "warn", category = "gpu",
                        finding = "GPU-bound workload.",
                        rationale = "gpuFrameTime dominates the frame.",
                        suggestedTool = "unity_get_profiler_rendering",
                        suggestedArgs = "{}",
                        why = "Investigate overdraw, resolution, post-processing stack, shadow cascades.",
                    };
                }
            }
        }

        private class UIRebuildRule : IRecommendationRule
        {
            public IEnumerable<RecommendationDto> Evaluate(ProfilerWatcher.WatchSession s, ProfilerReportResult r)
            {
                bool hit = s.events.Any(e => e.name == "ui_rebuild");
                if (!hit) yield break;
                yield return new RecommendationDto
                {
                    severity = "warn", category = "ui",
                    finding = "Expensive Canvas rebuilds detected.",
                    rationale = "UIRebuildDetector fired on one or more frames.",
                    suggestedTool = "unity_get_profiler_data",
                    suggestedArgs = "{}",
                    why = "Split Canvases by update frequency; disable Raycast Target on decorative graphics.",
                };
            }
        }

        private class PhysicsRule : IRecommendationRule
        {
            public IEnumerable<RecommendationDto> Evaluate(ProfilerWatcher.WatchSession s, ProfilerReportResult r)
            {
                bool hit = s.events.Any(e => e.name == "physics_spike");
                if (!hit) yield break;
                yield return new RecommendationDto
                {
                    severity = "warn", category = "physics",
                    finding = "Physics.Simulate exceeded the configured budget.",
                    rationale = "PhysicsSpikeDetector fired.",
                    suggestedTool = "unity_get_physics_settings",
                    suggestedArgs = "{}",
                    why = "Raise fixed timestep, simplify colliders, audit layer collision matrix.",
                };
            }
        }

        private class MemoryGrowthRule : IRecommendationRule
        {
            public IEnumerable<RecommendationDto> Evaluate(ProfilerWatcher.WatchSession s, ProfilerReportResult r)
            {
                if (r.memory == null || r.memory.growthMB <= 50f) yield break;
                yield return new RecommendationDto
                {
                    severity = "critical", category = "memory",
                    finding = $"Total memory grew {r.memory.growthMB:F1}MB over the session.",
                    rationale = "Potential leak or uncapped cache.",
                    suggestedTool = "unity_memory_snapshot",
                    suggestedArgs = "{}",
                    why = "Take before/after snapshots and run unity_memory_diff to find the growth.",
                };
            }
        }

        private class ManyDrawCallsRule : IRecommendationRule
        {
            public IEnumerable<RecommendationDto> Evaluate(ProfilerWatcher.WatchSession s, ProfilerReportResult r)
            {
                if (r.rendering == null || r.rendering.avgDrawCalls <= 1000) yield break;
                yield return new RecommendationDto
                {
                    severity = "warn", category = "rendering",
                    finding = $"Average draw calls {r.rendering.avgDrawCalls:F0} exceed 1000.",
                    rationale = "High draw-call count drives render-thread cost.",
                    suggestedTool = "unity_get_profiler_rendering",
                    suggestedArgs = "{}",
                    why = "Reduce draw calls via batching, texture atlasing, LODs.",
                };
            }
        }
    }
}
