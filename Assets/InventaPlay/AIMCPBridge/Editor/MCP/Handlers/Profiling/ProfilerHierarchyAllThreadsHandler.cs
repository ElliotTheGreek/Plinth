using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor.Profiling;
using UnityEditorInternal;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Builds a top-N hierarchy snippet for every thread in the requested frame.
    /// Uses the same <c>HierarchyFrameDataView</c> traversal as
    /// <see cref="ProfilerCPUFrameHandler"/>'s <c>BuildFrameItem</c>, but iterated
    /// per thread so render-thread / job-worker hotspots are surfaced alongside
    /// the main thread in a single round trip.
    /// </summary>
    public class ProfilerHierarchyAllThreadsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_hierarchy_all";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ProfilerHierarchyAllParams>(request.parameters);
                int first = ProfilerDriver.firstFrameIndex;
                int last = ProfilerDriver.lastFrameIndex;
                int frame = p.frame < 0 ? last : p.frame;

                if (frame < first || frame > last)
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        $"Frame {frame} out of range [{first}..{last}]."));
                }

                int topN = Math.Max(1, Math.Min(p.topNPerThread <= 0 ? 15 : p.topNPerThread, 100));
                var viewMode = p.viewMode == "raw"
                    ? HierarchyFrameDataView.ViewModes.Default
                    : HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName;

                var result = new ProfilerHierarchyAllResult { frame = frame };

                // ProfilerDriver.GetThreads was removed in Unity 6; iterate by index
                // until GetHierarchyFrameDataView returns an invalid view.
                const int kMaxThreads = 64;
                for (int ti = 0; ti < kMaxThreads; ti++)
                {
                    ProfilerThreadHierarchy th = null;
                    try
                    {
                        using (var view = ProfilerDriver.GetHierarchyFrameDataView(
                            frame, ti, viewMode, HierarchyFrameDataView.columnTotalTime, false))
                        {
                            if (view == null || !view.valid) break;

                            th = new ProfilerThreadHierarchy
                            {
                                threadIndex = ti,
                                name = view.threadName ?? string.Empty,
                                frameTimeMs = view.frameTimeMs,
                            };
                            try { th.groupName = view.threadGroupName ?? string.Empty; } catch { }

                            int rootId = view.GetRootItemID();
                            var rootChildren = new List<int>();
                            view.GetItemChildren(rootId, rootChildren);

                            var items = new List<ProfilerFrameItem>();
                            foreach (int cid in rootChildren)
                            {
                                var it = ProfilerCPUFrameHandler.BuildFrameItem(view, cid, 0, 2, p.minSelfTimeMs);
                                if (it != null) items.Add(it);
                            }
                            th.items = items
                                .OrderByDescending(i => i.totalTimeMs)
                                .Take(topN)
                                .ToList();
                        }
                    }
                    catch { break; /* view failure = no more threads */ }

                    if (th != null) result.threads.Add(th);
                }

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
