using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for profiler data commands (enhanced with batching/memory stats)
    /// </summary>
    public class ProfilerHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_profiler_data";

        private static float _lastFrameTime;
        private static int _frameCount;
        private static float _fpsUpdateTime;
        private static float _currentFps;

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            UpdateFPS();

            var result = new ProfilerSnapshot
            {
                fps = _currentFps,
                frameTimeMs = Time.deltaTime * 1000f,
                totalAllocatedMemoryMB = Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024),
                totalReservedMemoryMB = Profiler.GetTotalReservedMemoryLong() / (1024 * 1024),
                monoUsedMemoryMB = Profiler.GetMonoUsedSizeLong() / (1024 * 1024),
                monoHeapMB = Profiler.GetMonoHeapSizeLong() / (1024 * 1024),
                graphicsDriverMemoryMB = GetGraphicsDriverMemory(),
                drawCalls = GetUnityStatInt("drawCalls"),
                batches = GetUnityStatInt("batches"),
                setPassCalls = GetUnityStatInt("setPassCalls"),
                triangles = GetUnityStatInt("triangles"),
                vertices = GetUnityStatInt("vertices"),
                timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private void UpdateFPS()
        {
            float currentTime = Time.realtimeSinceStartup;

            if (currentTime - _fpsUpdateTime >= 0.5f)
            {
                _currentFps = _frameCount / (currentTime - _fpsUpdateTime);
                _fpsUpdateTime = currentTime;
                _frameCount = 0;
            }

            _frameCount++;
        }

        private long GetGraphicsDriverMemory()
        {
            try
            {
                return Profiler.GetAllocatedMemoryForGraphicsDriver() / (1024 * 1024);
            }
            catch
            {
                return -1;
            }
        }

        /// <summary>
        /// Reflection helper to read any int property from UnityEditor.UnityStats
        /// </summary>
        internal static int GetUnityStatInt(string propertyName)
        {
            try
            {
                var statsType = Type.GetType("UnityEditor.UnityStats,UnityEditor");
                if (statsType != null)
                {
                    var prop = statsType.GetProperty(propertyName,
                        System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                    if (prop != null)
                    {
                        var val = prop.GetValue(null);
                        return Convert.ToInt32(val);
                    }
                }
            }
            catch { }

            return -1;
        }

        /// <summary>
        /// Reflection helper to read any long property from UnityEditor.UnityStats
        /// </summary>
        internal static long GetUnityStatLong(string propertyName)
        {
            try
            {
                var statsType = Type.GetType("UnityEditor.UnityStats,UnityEditor");
                if (statsType != null)
                {
                    var prop = statsType.GetProperty(propertyName,
                        System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                    if (prop != null)
                    {
                        var val = prop.GetValue(null);
                        return Convert.ToInt64(val);
                    }
                }
            }
            catch { }

            return -1;
        }

        /// <summary>
        /// Reflection helper to read any string property from UnityEditor.UnityStats
        /// </summary>
        internal static string GetUnityStatString(string propertyName)
        {
            try
            {
                var statsType = Type.GetType("UnityEditor.UnityStats,UnityEditor");
                if (statsType != null)
                {
                    var prop = statsType.GetProperty(propertyName,
                        System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                    if (prop != null)
                    {
                        return prop.GetValue(null)?.ToString() ?? "";
                    }
                }
            }
            catch { }

            return "";
        }
    }

    /// <summary>
    /// Handler for toggle_profiler command
    /// </summary>
    public class ToggleProfilerHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "toggle_profiler";

        [Serializable]
        private class ToggleParams
        {
            public bool enabled = true;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<ToggleParams>(request.parameters);

            Profiler.enabled = parameters.enabled;

            return Task.FromResult(SuccessResponse(request.id, new SuccessResult
            {
                success = true,
                message = parameters.enabled ? "Profiler enabled" : "Profiler disabled"
            }));
        }
    }
}
