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
    /// Handler for hierarchical CPU frame profiler data
    /// </summary>
    public class ProfilerCPUFrameHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_profiler_cpu_frame";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<ProfilerCPUFrameParams>(request.parameters);

                if (!Profiler.enabled && !ProfilerDriver.enabled)
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        "Profiler is not enabled. Call unity_profiler_recording with action='start' first, or use toggle_profiler to enable."));
                }

                int lastFrame = ProfilerDriver.lastFrameIndex;
                int firstFrame = ProfilerDriver.firstFrameIndex;
                int targetFrame = lastFrame + parameters.frameOffset; // frameOffset is 0 or negative

                if (targetFrame < firstFrame || targetFrame > lastFrame)
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        $"Frame {targetFrame} is out of range. Available frames: {firstFrame} to {lastFrame}. Use frameOffset 0 to {firstFrame - lastFrame}."));
                }

                var result = new ProfilerCPUFrameResult
                {
                    frameIndex = targetFrame,
                    timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")
                };

                // Get frame time from raw data
                using (var rawData = ProfilerDriver.GetRawFrameDataView(targetFrame, 0))
                {
                    if (rawData != null && rawData.valid)
                    {
                        result.frameDurationMs = rawData.frameTimeMs;
                    }
                }

                // Get hierarchical frame data (main thread = 0)
                using (var frameData = ProfilerDriver.GetHierarchyFrameDataView(
                    targetFrame,
                    0, // thread index: 0 = main thread
                    HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                    HierarchyFrameDataView.columnTotalTime,
                    false)) // descending
                {
                    if (frameData == null || !frameData.valid)
                    {
                        return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError,
                            $"No valid profiler data for frame {targetFrame}. Ensure the profiler was recording during this frame."));
                    }

                    result.cpuTimeMs = frameData.frameTimeMs;

                    // Get root item
                    int rootId = frameData.GetRootItemID();
                    var rootChildren = new List<int>();
                    frameData.GetItemChildren(rootId, rootChildren);

                    // Build hierarchy from root children
                    var items = new List<ProfilerFrameItem>();

                    foreach (int childId in rootChildren)
                    {
                        var item = BuildFrameItem(frameData, childId, 0, parameters.maxDepth, parameters.minSelfTimeMs);
                        if (item != null)
                        {
                            items.Add(item);
                        }
                    }

                    // Sort
                    items = SortItems(items, parameters.sortBy);

                    // Top N
                    result.items = items.Take(parameters.topN).ToList();
                }

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        /// <summary>
        /// Recursively build a ProfilerFrameItem from HierarchyFrameDataView
        /// </summary>
        internal static ProfilerFrameItem BuildFrameItem(
            HierarchyFrameDataView frameData, int itemId, int depth, int maxDepth, float minSelfTimeMs)
        {
            string name = frameData.GetItemName(itemId);
            float totalTime = frameData.GetItemColumnDataAsSingle(itemId, HierarchyFrameDataView.columnTotalTime);
            float selfTime = frameData.GetItemColumnDataAsSingle(itemId, HierarchyFrameDataView.columnSelfTime);
            float totalPercent = frameData.GetItemColumnDataAsSingle(itemId, HierarchyFrameDataView.columnTotalPercent);
            float selfPercent = frameData.GetItemColumnDataAsSingle(itemId, HierarchyFrameDataView.columnSelfPercent);
            int calls = (int)frameData.GetItemColumnDataAsSingle(itemId, HierarchyFrameDataView.columnCalls);
            float gcAlloc = frameData.GetItemColumnDataAsSingle(itemId, HierarchyFrameDataView.columnGcMemory);

            // Filter by minSelfTimeMs — but always include if children might be significant
            // (check totalTime instead since children may have high self time)
            if (selfTime < minSelfTimeMs && totalTime < minSelfTimeMs)
                return null;

            var item = new ProfilerFrameItem
            {
                name = name,
                totalTimeMs = totalTime,
                selfTimeMs = selfTime,
                totalPercent = totalPercent,
                selfPercent = selfPercent,
                calls = calls,
                gcAllocBytes = (long)gcAlloc,
                depth = depth
            };

            // Recurse into children if within depth limit
            if (depth < maxDepth)
            {
                var childIds = new List<int>();
                frameData.GetItemChildren(itemId, childIds);

                foreach (int childId in childIds)
                {
                    var child = BuildFrameItem(frameData, childId, depth + 1, maxDepth, minSelfTimeMs);
                    if (child != null)
                    {
                        item.children.Add(child);
                    }
                }

                // Sort children the same way
                item.children = item.children.OrderByDescending(c => c.totalTimeMs).ToList();
            }

            return item;
        }

        private List<ProfilerFrameItem> SortItems(List<ProfilerFrameItem> items, string sortBy)
        {
            switch (sortBy?.ToLower())
            {
                case "selftime":
                    return items.OrderByDescending(i => i.selfTimeMs).ToList();
                case "calls":
                    return items.OrderByDescending(i => i.calls).ToList();
                case "gcalloc":
                    return items.OrderByDescending(i => i.gcAllocBytes).ToList();
                case "totaltime":
                default:
                    return items.OrderByDescending(i => i.totalTimeMs).ToList();
            }
        }
    }
}
