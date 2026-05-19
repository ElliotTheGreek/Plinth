using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Capture a Memory Profiler snapshot via Unity.Profiling.Memory.MemoryProfiler.
    /// Uses reflection so this compiles without the com.unity.memoryprofiler package.
    /// If the API is unavailable, returns success=false with a clear install hint.
    /// </summary>
    public class MemorySnapshotHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "memory_snapshot";

        private static MethodInfo _takeSnapshotMethod;
        private static Type _captureFlagsType;
        private static bool _resolved;

        private static void ResolveApi()
        {
            if (_resolved) return;
            _resolved = true;
            try
            {
                var memProfiler = Type.GetType("Unity.Profiling.Memory.MemoryProfiler, UnityEngine.CoreModule")
                    ?? Type.GetType("UnityEngine.Profiling.Memory.Experimental.MemoryProfiler, UnityEngine.CoreModule");
                if (memProfiler == null) return;
                _captureFlagsType = Type.GetType("Unity.Profiling.Memory.CaptureFlags, UnityEngine.CoreModule")
                    ?? Type.GetType("UnityEngine.Profiling.Memory.Experimental.CaptureFlags, UnityEngine.CoreModule");
                foreach (var m in memProfiler.GetMethods(BindingFlags.Static | BindingFlags.Public))
                {
                    if (m.Name == "TakeSnapshot" && m.GetParameters().Length >= 2)
                    {
                        _takeSnapshotMethod = m;
                        break;
                    }
                }
            }
            catch { }
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<MemorySnapshotParams>(request.parameters);
                ResolveApi();

                string path = string.IsNullOrEmpty(p.path)
                    ? Path.Combine(Application.persistentDataPath, "MCPProfiler", $"snapshot_{DateTime.UtcNow.Ticks}.snap")
                    : p.path;
                Directory.CreateDirectory(Path.GetDirectoryName(path));

                if (_takeSnapshotMethod == null)
                {
                    return Task.FromResult(SuccessResponse(request.id, new MemorySnapshotResult
                    {
                        path = path,
                        success = false,
                        message = "Memory Profiler API not found. Install com.unity.memoryprofiler via Package Manager."
                    }));
                }

                var tcs = new TaskCompletionSource<bool>();
                Action<string, bool> cb = (resultPath, ok) => tcs.TrySetResult(ok);

                object flags = ResolveFlags(p.captureFlags);
                var args = _takeSnapshotMethod.GetParameters().Length == 3
                    ? new object[] { path, cb, flags }
                    : new object[] { path, cb };
                _takeSnapshotMethod.Invoke(null, args);

                return Task.Run(async () =>
                {
                    var done = await Task.WhenAny(tcs.Task, Task.Delay(30000));
                    bool ok = done == tcs.Task && tcs.Task.Result;
                    long size = 0;
                    try { if (File.Exists(path)) size = new FileInfo(path).Length; } catch { }
                    return SuccessResponse(request.id, new MemorySnapshotResult
                    {
                        path = path,
                        success = ok,
                        sizeBytes = size,
                        message = ok ? "Snapshot captured" : "Snapshot timed out or failed"
                    });
                });
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private object ResolveFlags(string spec)
        {
            if (_captureFlagsType == null) return null;
            try
            {
                long mask = 0;
                string s = (spec ?? "full").ToLower();
                if (s == "managed")
                {
                    mask = (long)Enum.Parse(_captureFlagsType, "ManagedObjects");
                }
                else if (s == "native")
                {
                    foreach (var n in new[] { "NativeObjects", "NativeAllocations" })
                    {
                        try { mask |= (long)Enum.Parse(_captureFlagsType, n); } catch { }
                    }
                }
                else // full
                {
                    foreach (var n in new[] { "ManagedObjects", "NativeObjects", "NativeAllocations", "NativeAllocationSites", "NativeStackTraces" })
                    {
                        try { mask |= (long)Enum.Parse(_captureFlagsType, n); } catch { }
                    }
                }
                return Enum.ToObject(_captureFlagsType, mask);
            }
            catch { return null; }
        }
    }
}
