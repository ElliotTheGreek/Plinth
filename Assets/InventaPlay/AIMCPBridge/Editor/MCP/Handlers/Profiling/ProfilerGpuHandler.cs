using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.Profiling.LowLevel;
using UnityEngine;
using UnityEditor.Profiling;
using UnityEditorInternal;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Aggregates GPU-marked samples across every thread in a given frame by
    /// filtering <see cref="RawFrameDataView"/> samples with
    /// <c>MarkerFlags.SampleGPU</c>, summing durations per sample name, and
    /// returning the top-N. Also reports <c>FrameTimingManager.gpuFrameTime</c>
    /// for the latest frame as overall GPU budget context.
    /// </summary>
    public class ProfilerGpuHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_gpu";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ProfilerGpuParams>(request.parameters);
                int first = ProfilerDriver.firstFrameIndex;
                int last = ProfilerDriver.lastFrameIndex;
                int frame = p.frame < 0 ? last : p.frame;
                if (frame < first || frame > last)
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        $"Frame {frame} out of range [{first}..{last}]."));
                }
                int topN = Math.Max(1, Math.Min(p.topN <= 0 ? 20 : p.topN, 100));

                var agg = new Dictionary<string, (double ns, int count, int thread)>();
                int totalGpu = 0;

                // ProfilerDriver.GetThreads removed in Unity 6; iterate by index until invalid.
                for (int ti = 0; ti < 64; ti++)
                {
                    try
                    {
                        using (var view = ProfilerDriver.GetRawFrameDataView(frame, ti))
                        {
                            if (view == null || !view.valid) break;
                            int sc = view.sampleCount;
                            for (int i = 0; i < sc; i++)
                            {
                                var flags = view.GetSampleFlags(i);
                                if (((int)flags & (int)MarkerFlags.SampleGPU) == 0) continue;
                                totalGpu++;
                                string name = view.GetSampleName(i) ?? "<gpu>";
                                long dur = (long)view.GetSampleTimeNs(i);
                                if (agg.TryGetValue(name, out var cur))
                                    agg[name] = (cur.ns + dur, cur.count + 1, cur.thread);
                                else
                                    agg[name] = (dur, 1, ti);
                            }
                        }
                    }
                    catch { }
                }

                var res = new ProfilerGpuResult
                {
                    frame = frame,
                    totalGpuSamples = totalGpu
                };

                try
                {
                    FrameTimingManager.CaptureFrameTimings();
                    var arr = new FrameTiming[1];
                    if (FrameTimingManager.GetLatestTimings(1, arr) > 0)
                        res.gpuFrameTimeMs = arr[0].gpuFrameTime;
                }
                catch { }

                res.topSamples = agg
                    .Select(kv => new ProfilerGpuSample
                    {
                        name = kv.Key,
                        totalMs = kv.Value.ns / 1_000_000.0,
                        sampleCount = kv.Value.count,
                        threadIndex = kv.Value.thread
                    })
                    .OrderByDescending(s => s.totalMs)
                    .Take(topN)
                    .ToList();

                return Task.FromResult(SuccessResponse(request.id, res));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
