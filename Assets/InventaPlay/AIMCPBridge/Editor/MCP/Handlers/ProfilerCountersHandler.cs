using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Profiling;
using UnityEngine;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for reading specific profiler counters via ProfilerRecorder API.
    /// Supports persistent recorders for multi-frame sampling.
    /// </summary>
    [UnityEditor.InitializeOnLoad]
    public class ProfilerCountersHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_profiler_counters";

        // Persistent recorders for multi-frame sampling
        private static Dictionary<string, ProfilerRecorder> _activeRecorders = new Dictionary<string, ProfilerRecorder>();

        static ProfilerCountersHandler()
        {
            // Clean up recorders on domain reload
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += DisposeAllRecorders;
        }

        private static void DisposeAllRecorders()
        {
            foreach (var kvp in _activeRecorders)
            {
                if (kvp.Value.Valid)
                    kvp.Value.Dispose();
            }
            _activeRecorders.Clear();
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<ProfilerCountersParams>(request.parameters);

                if (parameters.counters == null || parameters.counters.Count == 0)
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        "counters array is required. Example counters: 'Draw Calls Count', 'Total Used Memory', 'GC Used Memory'. " +
                        "Categories: Rendering, Scripts, Physics, Animation, Audio, Memory."));
                }

                var result = new ProfilerCountersResult
                {
                    timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")
                };

                int sampleCount = Mathf.Max(1, parameters.sampleCount);

                foreach (string counterName in parameters.counters)
                {
                    var counterValue = ReadCounter(counterName, parameters.category, sampleCount);
                    result.counters.Add(counterValue);
                }

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private ProfilerCounterValue ReadCounter(string counterName, string category, int sampleCount)
        {
            var counterValue = new ProfilerCounterValue
            {
                name = counterName,
                category = category
            };

            try
            {
                // Try to get or create a persistent recorder
                if (!_activeRecorders.TryGetValue(counterName, out var recorder) || !recorder.Valid)
                {
                    // Dispose invalid recorder if exists
                    if (recorder.Valid) recorder.Dispose();
                    _activeRecorders.Remove(counterName);

                    // Create new recorder - try with specific category first, then default
                    var profilerCategory = ResolveCategory(category);
                    if (profilerCategory.HasValue)
                    {
                        recorder = ProfilerRecorder.StartNew(profilerCategory.Value, counterName, sampleCount);
                    }
                    else
                    {
                        // Try common categories
                        recorder = TryStartRecorder(counterName, sampleCount);
                    }

                    if (recorder.Valid)
                    {
                        _activeRecorders[counterName] = recorder;
                    }
                }

                if (recorder.Valid)
                {
                    counterValue.valid = true;
                    counterValue.currentValue = recorder.CurrentValue;
                    counterValue.category = recorder.CurrentValue >= 0 ? category : "unknown";

                    // Collect samples
                    int available = Mathf.Min(sampleCount, recorder.Count);
                    for (int i = 0; i < available; i++)
                    {
                        counterValue.samples.Add(recorder.GetSample(i).Value);
                    }
                }
                else
                {
                    counterValue.valid = false;
                }
            }
            catch (Exception ex)
            {
                counterValue.valid = false;
                Debug.LogWarning($"[MCP] Failed to read counter '{counterName}': {ex.Message}");
            }

            return counterValue;
        }

        private ProfilerRecorder TryStartRecorder(string counterName, int capacity)
        {
            // Try each common category
            ProfilerCategory[] categories = new[]
            {
                ProfilerCategory.Render,
                ProfilerCategory.Scripts,
                ProfilerCategory.Physics,
                ProfilerCategory.Animation,
                ProfilerCategory.Audio,
                ProfilerCategory.Memory,
                ProfilerCategory.Internal,
            };

            foreach (var cat in categories)
            {
                var recorder = ProfilerRecorder.StartNew(cat, counterName, capacity);
                if (recorder.Valid)
                    return recorder;
                recorder.Dispose();
            }

            // Last resort: try without explicit category
            return default;
        }

        private ProfilerCategory? ResolveCategory(string category)
        {
            if (string.IsNullOrEmpty(category) || category == "all")
                return null;

            switch (category.ToLower())
            {
                case "rendering": return ProfilerCategory.Render;
                case "scripts": return ProfilerCategory.Scripts;
                case "physics": return ProfilerCategory.Physics;
                case "animation": return ProfilerCategory.Animation;
                case "audio": return ProfilerCategory.Audio;
                case "memory": return ProfilerCategory.Memory;
                default: return null;
            }
        }
    }
}
