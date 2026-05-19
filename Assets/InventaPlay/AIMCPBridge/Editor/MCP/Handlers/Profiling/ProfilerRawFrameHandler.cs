using System;
using System.Threading.Tasks;
using Unity.Profiling.LowLevel;
using UnityEditor.Profiling;
using UnityEditorInternal;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Walks <see cref="RawFrameDataView"/> samples flat for a single thread in a
    /// given frame. Emits per-sample marker id, timing in nanoseconds, flags
    /// (including GPU detection), optional callstacks and metadata counts.
    /// Pagination via <c>sampleStart</c> + <c>maxSamples</c>. Hard cap 2000
    /// samples per response to stay under the 100KB websocket ceiling.
    /// </summary>
    public class ProfilerRawFrameHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_raw_frame";

        private const int HardCap = 2000;

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ProfilerRawFrameParams>(request.parameters);
                int first = ProfilerDriver.firstFrameIndex;
                int last = ProfilerDriver.lastFrameIndex;
                int frame = p.frame < 0 ? last : p.frame;

                if (frame < first || frame > last)
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        $"Frame {frame} out of range [{first}..{last}]."));
                }

                int maxSamples = Math.Max(1, Math.Min(p.maxSamples <= 0 ? 500 : p.maxSamples, HardCap));
                int sampleStart = Math.Max(0, p.sampleStart);

                var result = new ProfilerRawFrameResult
                {
                    frame = frame,
                    threadIndex = p.threadIndex,
                    sampleStart = sampleStart
                };

                using (var view = ProfilerDriver.GetRawFrameDataView(frame, p.threadIndex))
                {
                    if (view == null || !view.valid)
                    {
                        return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError,
                            $"No valid raw frame data for frame {frame} thread {p.threadIndex}."));
                    }

                    result.threadName = view.threadName ?? string.Empty;
                    result.threadGroup = view.threadGroupName ?? string.Empty;
                    result.frameTimeMs = view.frameTimeMs;
                    result.totalSamples = view.sampleCount;

                    int end = Math.Min(view.sampleCount, sampleStart + maxSamples);
                    for (int i = sampleStart; i < end; i++)
                    {
                        var s = new ProfilerRawSample { index = i };
                        try
                        {
                            s.name = view.GetSampleName(i) ?? string.Empty;
                            s.markerId = view.GetSampleMarkerId(i);
                            s.startNs = (long)view.GetSampleStartTimeNs(i);
                            s.durationNs = (long)view.GetSampleTimeNs(i);
                            s.childCount = view.GetSampleChildrenCount(i);
                            s.depth = 0; // GetSampleMarkerMetadataCount removed in Unity 6
                            var flags = view.GetSampleFlags(i);
                            s.flagsBits = (int)flags;
                            s.isGpu = ((int)flags & (int)MarkerFlags.SampleGPU) != 0;
                            try { s.metadataCount = view.GetSampleMetadataCount(i); } catch { s.metadataCount = 0; }

                            if (p.includeCallstacks)
                            {
                                try
                                {
                                    var csFrames = new System.Collections.Generic.List<ulong>();
                                    view.GetSampleCallstack(i, csFrames);
                                    s.callstack = csFrames.Count > 0
                                        ? string.Join(",", csFrames.ConvertAll(a => "0x" + a.ToString("X")))
                                        : string.Empty;
                                }
                                catch { s.callstack = string.Empty; }
                            }
                            else s.callstack = string.Empty;
                        }
                        catch (Exception exi)
                        {
                            s.name = $"<err:{exi.GetType().Name}>";
                        }
                        result.samples.Add(s);
                    }
                    result.returnedSamples = result.samples.Count;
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
