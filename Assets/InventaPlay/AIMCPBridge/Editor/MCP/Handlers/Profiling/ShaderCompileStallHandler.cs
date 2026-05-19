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
    /// Scans a frame range for shader-compile / asset-compile stall samples
    /// (<c>Shader.CreateGPUProgram</c>, <c>Shader.Parse</c>,
    /// <c>AssetCompilationContext</c>, <c>ShaderCompilerProcess</c>),
    /// aggregating total time and occurrences per sample name. This is the
    /// canonical "why is my game hitching mid-run" diagnostic.
    /// </summary>
    public class ShaderCompileStallHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_shader_stalls";

        private static readonly string[] DefaultNeedles = new[]
        {
            "Shader.CreateGPUProgram",
            "Shader.Parse",
            "ShaderCompilerProcess"
        };
        private static readonly string[] AssetCompileNeedles = new[]
        {
            "AssetCompilationContext",
            "CompileScriptAssemblies",
            "Shader.CompileShaderVariants"
        };

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ShaderCompileStallParams>(request.parameters);
                int first = ProfilerDriver.firstFrameIndex;
                int last = ProfilerDriver.lastFrameIndex;
                int start = p.startFrame < 0 ? first : Math.Max(first, p.startFrame);
                int end = p.endFrame < 0 ? last : Math.Min(last, p.endFrame);
                if (end < start)
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        $"Invalid range [{start}..{end}]."));
                }

                // Cap frame scan to avoid runaway cost / payload
                int maxFrames = 500;
                if (end - start + 1 > maxFrames) end = start + maxFrames - 1;

                var needles = new List<string>(DefaultNeedles);
                if (p.includeAssetCompile) needles.AddRange(AssetCompileNeedles);

                var agg = new Dictionary<string, (double ns, int count, List<int> frames)>();

                for (int f = start; f <= end; f++)
                {
                    for (int ti = 0; ti < 64; ti++)
                    {
                        try
                        {
                            using (var view = ProfilerDriver.GetRawFrameDataView(f, ti))
                            {
                                if (view == null || !view.valid) break;
                                int sc = view.sampleCount;
                                for (int i = 0; i < sc; i++)
                                {
                                    string name = view.GetSampleName(i);
                                    if (string.IsNullOrEmpty(name)) continue;
                                    bool hit = false;
                                    for (int n = 0; n < needles.Count; n++)
                                    {
                                        if (name.IndexOf(needles[n], StringComparison.Ordinal) >= 0) { hit = true; break; }
                                    }
                                    if (!hit) continue;
                                    long dur = (long)view.GetSampleTimeNs(i);
                                    if (!agg.TryGetValue(name, out var cur))
                                    {
                                        cur = (0.0, 0, new List<int>());
                                    }
                                    cur.ns += dur;
                                    cur.count += 1;
                                    if (cur.frames.Count < 10 && (cur.frames.Count == 0 || cur.frames[cur.frames.Count - 1] != f))
                                        cur.frames.Add(f);
                                    agg[name] = cur;
                                }
                            }
                        }
                        catch { }
                    }
                }

                var res = new ShaderCompileStallResult
                {
                    startFrame = start,
                    endFrame = end,
                    framesScanned = end - start + 1,
                    stalls = agg
                        .Select(kv => new ShaderStallEntry
                        {
                            sampleName = kv.Key,
                            totalMs = kv.Value.ns / 1_000_000.0,
                            occurrences = kv.Value.count,
                            frameIndices = kv.Value.frames
                        })
                        .OrderByDescending(e => e.totalMs)
                        .Take(100)
                        .ToList()
                };

                return Task.FromResult(SuccessResponse(request.id, res));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
