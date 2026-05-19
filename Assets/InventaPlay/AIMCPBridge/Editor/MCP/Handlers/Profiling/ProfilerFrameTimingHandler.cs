using System;
using System.Threading.Tasks;
using UnityEngine;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Wraps <c>FrameTimingManager</c> to return the canonical CPU-bound vs
    /// GPU-bound metric set (cpuFrameTime, cpuMainThreadFrameTime,
    /// cpuRenderThreadFrameTime, gpuFrameTime, etc.) for the latest N frames.
    /// Requires FrameTimingStats enabled in Player / Graphics settings.
    /// </summary>
    public class ProfilerFrameTimingHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_frame_timing";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ProfilerFrameTimingParams>(request.parameters);
                int numFrames = Math.Max(1, Math.Min(p.numFrames <= 0 ? 1 : p.numFrames, 120));

                FrameTimingManager.CaptureFrameTimings();
                var arr = new FrameTiming[numFrames];
                uint got = FrameTimingManager.GetLatestTimings((uint)numFrames, arr);

                var res = new ProfilerFrameTimingResult
                {
                    requested = numFrames,
                    returned = (int)got
                };

                for (int i = 0; i < (int)got; i++)
                {
                    var f = arr[i];
                    res.timings.Add(new ProfilerFrameTimingEntry
                    {
                        cpuFrameTime = f.cpuFrameTime,
                        cpuMainThreadFrameTime = f.cpuMainThreadFrameTime,
                        cpuRenderThreadFrameTime = f.cpuRenderThreadFrameTime,
                        gpuFrameTime = f.gpuFrameTime,
                        syncInterval = f.syncInterval,
                        cpuTimePresentCalled = f.cpuTimePresentCalled,
                        cpuTimeFrameComplete = f.cpuTimeFrameComplete,
                        heightScale = f.heightScale,
                        widthScale = f.widthScale
                    });
                }

                return Task.FromResult(SuccessResponse(request.id, res));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
