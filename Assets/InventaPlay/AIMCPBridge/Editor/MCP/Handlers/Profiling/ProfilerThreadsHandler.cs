using System;
using System.Threading.Tasks;
using UnityEditor.Profiling;
using UnityEditorInternal;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Returns every thread captured in a given profiler frame along with its
    /// sample count and frame time in ms. Wraps <c>ProfilerDriver.GetThreads</c>
    /// and <c>ProfilerDriver.GetRawFrameDataView</c> per thread.
    /// Used by agents to discover worker threads (render thread, job workers)
    /// before drilling into <c>profiler_raw_frame</c>.
    /// </summary>
    public class ProfilerThreadsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_threads";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ProfilerThreadsParams>(request.parameters);
                int first = ProfilerDriver.firstFrameIndex;
                int last = ProfilerDriver.lastFrameIndex;
                int frame = p.frame < 0 ? last : p.frame;

                if (frame < first || frame > last)
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        $"Frame {frame} out of range [{first}..{last}]."));
                }

                var result = new ProfilerThreadsResult
                {
                    frame = frame,
                    firstFrame = first,
                    lastFrame = last
                };

                // ProfilerDriver.GetThreads removed in Unity 6; iterate by index until invalid.
                for (int i = 0; i < 64; i++)
                {
                    ProfilerThreadInfo info = null;
                    try
                    {
                        using (var raw = ProfilerDriver.GetRawFrameDataView(frame, i))
                        {
                            if (raw == null || !raw.valid) break;
                            info = new ProfilerThreadInfo
                            {
                                threadIndex = i,
                                name = raw.threadName ?? string.Empty,
                                frameTimeMs = raw.frameTimeMs,
                                sampleCount = raw.sampleCount
                            };
                            try { info.groupName = raw.threadGroupName ?? string.Empty; } catch { }
                        }
                    }
                    catch { break; }

                    if (info != null) result.threads.Add(info);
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
