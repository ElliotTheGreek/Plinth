using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEditor.Profiling;
using UnityEditorInternal;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for analyzing profiler data across a range of frames.
    /// Supports summary stats, spike detection, top offenders, and GC pressure analysis.
    /// </summary>
    public class ProfilerAnalyzeHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "analyze_profiler_frames";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<ProfilerAnalyzeParams>(request.parameters);

                if (!Profiler.enabled && !ProfilerDriver.enabled)
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        "Profiler is not enabled. Use unity_profiler_recording to capture frames first."));
                }

                int firstAvailable = ProfilerDriver.firstFrameIndex;
                int lastAvailable = ProfilerDriver.lastFrameIndex;

                int startFrame = parameters.startFrame >= 0 ? parameters.startFrame :
                    (ProfilerRecordingHandler.IsRecording || ProfilerRecordingHandler.StartFrameIndex > 0
                        ? ProfilerRecordingHandler.StartFrameIndex : firstAvailable);
                int endFrame = parameters.endFrame >= 0 ? parameters.endFrame : lastAvailable;

                // Clamp to available range
                startFrame = Mathf.Max(startFrame, firstAvailable);
                endFrame = Mathf.Min(endFrame, lastAvailable);

                if (startFrame >= endFrame)
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        $"Invalid frame range: {startFrame}-{endFrame}. Available: {firstAvailable}-{lastAvailable}"));
                }

                var result = new ProfilerAnalyzeResult
                {
                    frameRangeStart = startFrame,
                    frameRangeEnd = endFrame,
                    totalFrames = endFrame - startFrame + 1,
                    analysisType = parameters.analysisType,
                    timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")
                };

                // Collect frame times
                var frameTimes = new List<float>();
                for (int i = startFrame; i <= endFrame; i++)
                {
                    float ft = ProfilerRecordingHandler.GetFrameTime(i);
                    if (ft > 0) frameTimes.Add(ft);
                }

                if (frameTimes.Count == 0)
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError,
                        "No valid frame data found in the specified range."));
                }

                // Basic stats (always computed)
                frameTimes.Sort();
                result.avgFrameTimeMs = frameTimes.Average();
                result.medianFrameTimeMs = frameTimes[frameTimes.Count / 2];
                result.minFrameTimeMs = frameTimes[0];
                result.maxFrameTimeMs = frameTimes[frameTimes.Count - 1];
                result.p95FrameTimeMs = frameTimes[(int)(frameTimes.Count * 0.95f)];
                result.p99FrameTimeMs = frameTimes[(int)(frameTimes.Count * 0.99f)];
                result.spikeCount = frameTimes.Count(t => t > parameters.spikeThresholdMs);

                switch (parameters.analysisType?.ToLower())
                {
                    case "spikes":
                        AnalyzeSpikes(result, startFrame, endFrame, parameters);
                        break;
                    case "top_offenders":
                        AnalyzeTopOffenders(result, startFrame, endFrame, parameters);
                        break;
                    case "gc_pressure":
                        AnalyzeGCPressure(result, startFrame, endFrame, parameters);
                        break;
                    case "summary":
                    default:
                        // Basic stats already computed above
                        break;
                }

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private void AnalyzeSpikes(ProfilerAnalyzeResult result, int startFrame, int endFrame, ProfilerAnalyzeParams parameters)
        {
            var spikes = new List<FrameSpike>();

            for (int i = startFrame; i <= endFrame; i++)
            {
                float frameTime = ProfilerRecordingHandler.GetFrameTime(i);
                if (frameTime <= parameters.spikeThresholdMs) continue;

                var spike = new FrameSpike
                {
                    frameIndex = i,
                    frameTimeMs = frameTime
                };

                // Get top contributors for this spike frame
                try
                {
                    using (var frameData = ProfilerDriver.GetHierarchyFrameDataView(
                        i, 0,
                        HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                        HierarchyFrameDataView.columnSelfTime, false))
                    {
                        if (frameData != null && frameData.valid)
                        {
                            int rootId = frameData.GetRootItemID();
                            var topItems = GetTopSelfTimeItems(frameData, rootId, 5);
                            spike.topContributors = topItems.Select(t => new SpikeContributor
                            {
                                name = t.Item1,
                                selfTimeMs = t.Item2
                            }).ToList();
                        }
                    }
                }
                catch { }

                spikes.Add(spike);
            }

            result.spikes = spikes
                .OrderByDescending(s => s.frameTimeMs)
                .Take(parameters.topN)
                .ToList();
        }

        private void AnalyzeTopOffenders(ProfilerAnalyzeResult result, int startFrame, int endFrame, ProfilerAnalyzeParams parameters)
        {
            // Accumulate per-function stats across frames
            var functionStats = new Dictionary<string, (float totalSelfTime, float maxSelfTime, long totalGcAlloc, int frameCount)>();

            for (int i = startFrame; i <= endFrame; i++)
            {
                try
                {
                    using (var frameData = ProfilerDriver.GetHierarchyFrameDataView(
                        i, 0,
                        HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                        HierarchyFrameDataView.columnSelfTime, false))
                    {
                        if (frameData == null || !frameData.valid) continue;

                        int rootId = frameData.GetRootItemID();
                        AccumulateStats(frameData, rootId, functionStats, 0, 3);
                    }
                }
                catch { }
            }

            int totalFrames = endFrame - startFrame + 1;

            // Top by self time
            result.topBySelfTime = functionStats
                .OrderByDescending(kv => kv.Value.totalSelfTime)
                .Take(parameters.topN)
                .Select(kv => new ProfilerOffender
                {
                    name = kv.Key,
                    totalSelfTimeMs = kv.Value.totalSelfTime,
                    maxSelfTimeMs = kv.Value.maxSelfTime,
                    avgSelfTimeMs = kv.Value.totalSelfTime / totalFrames,
                    totalGcAllocBytes = kv.Value.totalGcAlloc,
                    avgGcAllocBytes = kv.Value.totalGcAlloc / totalFrames,
                    frameCount = kv.Value.frameCount
                }).ToList();

            // Top by GC alloc
            result.topByGcAlloc = functionStats
                .Where(kv => kv.Value.totalGcAlloc > 0)
                .OrderByDescending(kv => kv.Value.totalGcAlloc)
                .Take(parameters.topN)
                .Select(kv => new ProfilerOffender
                {
                    name = kv.Key,
                    totalSelfTimeMs = kv.Value.totalSelfTime,
                    maxSelfTimeMs = kv.Value.maxSelfTime,
                    avgSelfTimeMs = kv.Value.totalSelfTime / totalFrames,
                    totalGcAllocBytes = kv.Value.totalGcAlloc,
                    avgGcAllocBytes = kv.Value.totalGcAlloc / totalFrames,
                    frameCount = kv.Value.frameCount
                }).ToList();
        }

        private void AnalyzeGCPressure(ProfilerAnalyzeResult result, int startFrame, int endFrame, ProfilerAnalyzeParams parameters)
        {
            // Same as top_offenders but filtered to only GC-allocating functions, plus frame-level GC spikes
            AnalyzeTopOffenders(result, startFrame, endFrame, parameters);

            // Also find frames with highest GC allocation
            var gcFrames = new List<FrameSpike>();

            for (int i = startFrame; i <= endFrame; i++)
            {
                try
                {
                    using (var frameData = ProfilerDriver.GetHierarchyFrameDataView(
                        i, 0,
                        HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                        HierarchyFrameDataView.columnGcMemory, false))
                    {
                        if (frameData == null || !frameData.valid) continue;

                        int rootId = frameData.GetRootItemID();
                        float rootGc = frameData.GetItemColumnDataAsSingle(rootId, HierarchyFrameDataView.columnGcMemory);

                        if (rootGc > 0)
                        {
                            var spike = new FrameSpike
                            {
                                frameIndex = i,
                                frameTimeMs = ProfilerRecordingHandler.GetFrameTime(i)
                            };

                            var topGc = GetTopGcItems(frameData, rootId, 5);
                            spike.topContributors = topGc.Select(t => new SpikeContributor
                            {
                                name = t.Item1,
                                selfTimeMs = t.Item2 // repurposed: this is GC bytes, not time
                            }).ToList();

                            gcFrames.Add(spike);
                        }
                    }
                }
                catch { }
            }

            result.spikes = gcFrames
                .OrderByDescending(s => s.topContributors.Sum(c => c.selfTimeMs))
                .Take(parameters.topN)
                .ToList();
        }

        private void AccumulateStats(HierarchyFrameDataView frameData, int itemId,
            Dictionary<string, (float totalSelfTime, float maxSelfTime, long totalGcAlloc, int frameCount)> stats,
            int depth, int maxDepth)
        {
            var childIds = new List<int>();
            frameData.GetItemChildren(itemId, childIds);

            foreach (int childId in childIds)
            {
                string name = frameData.GetItemName(childId);
                float selfTime = frameData.GetItemColumnDataAsSingle(childId, HierarchyFrameDataView.columnSelfTime);
                float gcAlloc = frameData.GetItemColumnDataAsSingle(childId, HierarchyFrameDataView.columnGcMemory);

                if (selfTime > 0.01f || gcAlloc > 0)
                {
                    if (stats.TryGetValue(name, out var existing))
                    {
                        stats[name] = (
                            existing.totalSelfTime + selfTime,
                            Mathf.Max(existing.maxSelfTime, selfTime),
                            existing.totalGcAlloc + (long)gcAlloc,
                            existing.frameCount + 1
                        );
                    }
                    else
                    {
                        stats[name] = (selfTime, selfTime, (long)gcAlloc, 1);
                    }
                }

                if (depth < maxDepth)
                {
                    AccumulateStats(frameData, childId, stats, depth + 1, maxDepth);
                }
            }
        }

        private List<Tuple<string, float>> GetTopSelfTimeItems(HierarchyFrameDataView frameData, int rootId, int count)
        {
            var items = new List<Tuple<string, float>>();
            CollectFlatItems(frameData, rootId, items, 0, 3,
                (fd, id) => fd.GetItemColumnDataAsSingle(id, HierarchyFrameDataView.columnSelfTime));

            return items.OrderByDescending(t => t.Item2).Take(count).ToList();
        }

        private List<Tuple<string, float>> GetTopGcItems(HierarchyFrameDataView frameData, int rootId, int count)
        {
            var items = new List<Tuple<string, float>>();
            CollectFlatItems(frameData, rootId, items, 0, 3,
                (fd, id) => fd.GetItemColumnDataAsSingle(id, HierarchyFrameDataView.columnGcMemory));

            return items.OrderByDescending(t => t.Item2).Take(count).ToList();
        }

        private void CollectFlatItems(HierarchyFrameDataView frameData, int itemId,
            List<Tuple<string, float>> items, int depth, int maxDepth,
            Func<HierarchyFrameDataView, int, float> getValue)
        {
            var childIds = new List<int>();
            frameData.GetItemChildren(itemId, childIds);

            foreach (int childId in childIds)
            {
                string name = frameData.GetItemName(childId);
                float value = getValue(frameData, childId);

                if (value > 0)
                {
                    items.Add(Tuple.Create(name, value));
                }

                if (depth < maxDepth)
                {
                    CollectFlatItems(frameData, childId, items, depth + 1, maxDepth, getValue);
                }
            }
        }
    }
}
