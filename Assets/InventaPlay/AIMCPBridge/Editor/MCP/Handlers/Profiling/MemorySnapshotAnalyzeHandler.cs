using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Load a Memory Profiler .snap file and surface top types by retained bytes.
    /// Reflection-based so it compiles without com.unity.memoryprofiler editor package.
    /// </summary>
    public class MemorySnapshotAnalyzeHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "memory_snapshot_analyze";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<MemorySnapshotAnalyzeParams>(request.parameters);
                if (string.IsNullOrEmpty(p.path) || !File.Exists(p.path))
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        $"snapshot file not found: {p.path}"));
                }

                var snap = MemorySnapshotReflection.Load(p.path);
                if (snap == null)
                {
                    return Task.FromResult(SuccessResponse(request.id, new MemorySnapshotAnalyzeResult
                    {
                        available = false,
                        path = p.path,
                        message = "Memory Profiler editor package not installed. Add com.unity.memoryprofiler to Packages."
                    }));
                }

                var summary = MemorySnapshotReflection.Summarize(snap, p.topN);
                summary.path = p.path;
                summary.available = true;
                return Task.FromResult(SuccessResponse(request.id, summary));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>
    /// Diff two snapshots; report per-type byte/count growth and shrinkage.
    /// </summary>
    public class MemoryDiffHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "memory_diff";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<MemoryDiffParams>(request.parameters);
                if (string.IsNullOrEmpty(p.snapshotA) || !File.Exists(p.snapshotA) ||
                    string.IsNullOrEmpty(p.snapshotB) || !File.Exists(p.snapshotB))
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        "snapshotA and snapshotB must point to existing .snap files"));
                }

                var a = MemorySnapshotReflection.Load(p.snapshotA);
                var b = MemorySnapshotReflection.Load(p.snapshotB);
                if (a == null || b == null)
                {
                    return Task.FromResult(SuccessResponse(request.id, new MemoryDiffResult
                    {
                        available = false,
                        message = "Memory Profiler editor package not installed."
                    }));
                }

                var sa = MemorySnapshotReflection.Summarize(a, int.MaxValue);
                var sb = MemorySnapshotReflection.Summarize(b, int.MaxValue);

                var dict = new Dictionary<string, (long bytes, int count)>();
                foreach (var e in sa.topNativeTypesByBytes.Concat(sa.topManagedTypesByBytes))
                    dict[e.typeName] = (-e.totalBytes, -e.count);
                foreach (var e in sb.topNativeTypesByBytes.Concat(sb.topManagedTypesByBytes))
                {
                    dict.TryGetValue(e.typeName, out var prev);
                    dict[e.typeName] = (prev.bytes + e.totalBytes, prev.count + e.count);
                }

                var growth = new List<MemoryDiffEntry>();
                var shrink = new List<MemoryDiffEntry>();
                foreach (var kv in dict)
                {
                    if (kv.Value.bytes > 0)
                        growth.Add(new MemoryDiffEntry { typeName = kv.Key, deltaBytes = kv.Value.bytes, deltaCount = kv.Value.count });
                    else if (kv.Value.bytes < 0)
                        shrink.Add(new MemoryDiffEntry { typeName = kv.Key, deltaBytes = kv.Value.bytes, deltaCount = kv.Value.count });
                }

                return Task.FromResult(SuccessResponse(request.id, new MemoryDiffResult
                {
                    available = true,
                    deltaNativeBytes = sb.totalNativeBytes - sa.totalNativeBytes,
                    deltaManagedBytes = sb.totalManagedBytes - sa.totalManagedBytes,
                    growth = growth.OrderByDescending(e => e.deltaBytes).Take(p.topN).ToList(),
                    shrinkage = shrink.OrderBy(e => e.deltaBytes).Take(p.topN).ToList(),
                    message = "diff complete"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    internal static class MemorySnapshotReflection
    {
        private static MethodInfo _loadMethod;
        private static bool _resolved;

        private static void Resolve()
        {
            if (_resolved) return;
            _resolved = true;
            try
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (!asm.GetName().Name.Contains("MemoryProfiler")) continue;
                    foreach (var t in asm.GetTypes())
                    {
                        if (t.Name != "PackedMemorySnapshot") continue;
                        foreach (var m in t.GetMethods(BindingFlags.Static | BindingFlags.Public))
                        {
                            if (m.Name == "Load" && m.GetParameters().Length == 1)
                            {
                                _loadMethod = m;
                                return;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        internal static object Load(string path)
        {
            Resolve();
            if (_loadMethod == null) return null;
            try { return _loadMethod.Invoke(null, new object[] { path }); }
            catch { return null; }
        }

        internal static MemorySnapshotAnalyzeResult Summarize(object snapshot, int topN)
        {
            var result = new MemorySnapshotAnalyzeResult();
            if (snapshot == null) return result;
            try
            {
                var t = snapshot.GetType();
                var nativeObjs = t.GetField("nativeObjects")?.GetValue(snapshot);
                var managedObjs = t.GetField("managedObjects")?.GetValue(snapshot);
                var typeDescs = t.GetField("typeDescriptions")?.GetValue(snapshot);
                var nativeTypes = t.GetField("nativeTypes")?.GetValue(snapshot);
                var gcHandles = t.GetField("gcHandles")?.GetValue(snapshot);

                AggregateNative(nativeObjs, nativeTypes, result, topN);
                AggregateManaged(managedObjs, typeDescs, result, topN);

                result.gcHandleCount = ArrayLen(gcHandles);
                result.message = "summarized";
            }
            catch (Exception ex)
            {
                result.message = "partial: " + ex.Message;
            }
            return result;
        }

        private static int ArrayLen(object o)
        {
            if (o == null) return 0;
            var prop = o.GetType().GetProperty("Count") ?? o.GetType().GetProperty("Length");
            if (prop != null) return Convert.ToInt32(prop.GetValue(o));
            if (o is Array a) return a.Length;
            return 0;
        }

        private static void AggregateNative(object nativeObjs, object nativeTypes, MemorySnapshotAnalyzeResult r, int topN)
        {
            if (nativeObjs == null) return;
            var t = nativeObjs.GetType();
            var sizes = t.GetField("size")?.GetValue(nativeObjs) as Array;
            var typeIdx = t.GetField("nativeTypeArrayIndex")?.GetValue(nativeObjs) as Array;
            var typeNames = nativeTypes != null ? nativeTypes.GetType().GetField("typeName")?.GetValue(nativeTypes) as Array : null;
            if (sizes == null) return;

            r.nativeObjectCount = sizes.Length;
            var agg = new Dictionary<string, (long bytes, int count)>();
            for (int i = 0; i < sizes.Length; i++)
            {
                long sz = Convert.ToInt64(sizes.GetValue(i));
                r.totalNativeBytes += sz;
                string name = "Unknown";
                if (typeIdx != null && typeNames != null && i < typeIdx.Length)
                {
                    int ti = Convert.ToInt32(typeIdx.GetValue(i));
                    if (ti >= 0 && ti < typeNames.Length) name = typeNames.GetValue(ti)?.ToString() ?? "Unknown";
                }
                agg.TryGetValue(name, out var prev);
                agg[name] = (prev.bytes + sz, prev.count + 1);
            }
            r.topNativeTypesByBytes = agg
                .OrderByDescending(kv => kv.Value.bytes)
                .Take(topN)
                .Select(kv => new MemoryTypeEntry { typeName = kv.Key, totalBytes = kv.Value.bytes, count = kv.Value.count })
                .ToList();
        }

        private static void AggregateManaged(object managedObjs, object typeDescs, MemorySnapshotAnalyzeResult r, int topN)
        {
            if (managedObjs == null) return;
            var arr = managedObjs as Array;
            if (arr == null) return;
            r.managedObjectCount = arr.Length;

            var typeNames = typeDescs != null ? typeDescs.GetType().GetField("typeDescriptionName")?.GetValue(typeDescs) as Array : null;
            var agg = new Dictionary<string, (long bytes, int count)>();
            for (int i = 0; i < arr.Length; i++)
            {
                var mo = arr.GetValue(i);
                if (mo == null) continue;
                var moT = mo.GetType();
                long sz = Convert.ToInt64(moT.GetField("size")?.GetValue(mo) ?? 0L);
                int ti = Convert.ToInt32(moT.GetField("typeIndex")?.GetValue(mo) ?? -1);
                r.totalManagedBytes += sz;
                string name = "Unknown";
                if (typeNames != null && ti >= 0 && ti < typeNames.Length)
                    name = typeNames.GetValue(ti)?.ToString() ?? "Unknown";
                agg.TryGetValue(name, out var prev);
                agg[name] = (prev.bytes + sz, prev.count + 1);
            }
            r.topManagedTypesByBytes = agg
                .OrderByDescending(kv => kv.Value.bytes)
                .Take(topN)
                .Select(kv => new MemoryTypeEntry { typeName = kv.Key, totalBytes = kv.Value.bytes, count = kv.Value.count })
                .ToList();
        }
    }
}
