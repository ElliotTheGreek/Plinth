using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Profiling.Detectors
{
    /// <summary>
    /// Factory + per-event-type detector implementations. One file per request,
    /// one small class per detector. Each detector emits `ProfilerEventDto`s
    /// via `ProfilerWatcher.EmitEvent`.
    /// </summary>
    public static class AllDetectors
    {
        public static List<IProfilerEventDetector> CreateAll()
        {
            // Touching DomainReloadDetector / PlayModeDetector here ensures their
            // static ctors run (they hook editor events rather than per-frame).
            DomainReloadDetector.Touch();
            PlayModeDetector.Touch();

            return new List<IProfilerEventDetector>
            {
                new FrameSpikeDetector(),
                new GCAllocDetector(),
                new ShaderCompileDetector(),
                new AssetLoadStallDetector(),
                new PhysicsSpikeDetector(),
                new UIRebuildDetector(),
                new MemoryGrowthDetector(),
                new GPUBoundDetector(),
                new RenderThreadBoundDetector(),
                new CustomMarkerDetector(),
                // DomainReloadDetector / PlayModeDetector are event-driven, not per-frame.
            };
        }

        // -----------------------------------------------------------
        // Hierarchy-walk utility shared by sample-name detectors.
        // -----------------------------------------------------------
        internal static class Hierarchy
        {
            /// <summary>
            /// Walk the main-thread hierarchy view for `frame` and invoke `onMatch`
            /// for every sample whose name is in `targets`. Returns total matches.
            /// Guarded against domain-reload races.
            /// </summary>
            public static int Find(int frame, HashSet<string> targets,
                Action<string, float /*selfMs*/, float /*totalMs*/> onMatch)
            {
                int hits = 0;
                try
                {
                    using (var view = ProfilerDriver.GetHierarchyFrameDataView(
                        frame, 0,
                        HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                        HierarchyFrameDataView.columnTotalTime, false))
                    {
                        if (view == null || !view.valid) return 0;
                        int root = view.GetRootItemID();
                        var stack = new Stack<int>();
                        var children = new List<int>();
                        view.GetItemChildren(root, children);
                        foreach (int c in children) stack.Push(c);
                        while (stack.Count > 0)
                        {
                            int id = stack.Pop();
                            string name = view.GetItemName(id);
                            if (!string.IsNullOrEmpty(name) && targets.Contains(name))
                            {
                                float self = view.GetItemColumnDataAsSingle(id, HierarchyFrameDataView.columnSelfTime);
                                float total = view.GetItemColumnDataAsSingle(id, HierarchyFrameDataView.columnTotalTime);
                                onMatch(name, self, total);
                                hits++;
                            }
                            var cs = new List<int>();
                            view.GetItemChildren(id, cs);
                            foreach (int cc in cs) stack.Push(cc);
                        }
                    }
                }
                catch { }
                return hits;
            }

            public static int FindPrefix(int frame, string prefix,
                Action<string, float, float> onMatch)
            {
                int hits = 0;
                try
                {
                    using (var view = ProfilerDriver.GetHierarchyFrameDataView(
                        frame, 0,
                        HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                        HierarchyFrameDataView.columnTotalTime, false))
                    {
                        if (view == null || !view.valid) return 0;
                        int root = view.GetRootItemID();
                        var stack = new Stack<int>();
                        var children = new List<int>();
                        view.GetItemChildren(root, children);
                        foreach (int c in children) stack.Push(c);
                        while (stack.Count > 0)
                        {
                            int id = stack.Pop();
                            string name = view.GetItemName(id);
                            if (!string.IsNullOrEmpty(name) && name.StartsWith(prefix, StringComparison.Ordinal))
                            {
                                float self = view.GetItemColumnDataAsSingle(id, HierarchyFrameDataView.columnSelfTime);
                                float total = view.GetItemColumnDataAsSingle(id, HierarchyFrameDataView.columnTotalTime);
                                onMatch(name, self, total);
                                hits++;
                            }
                            var cs = new List<int>();
                            view.GetItemChildren(id, cs);
                            foreach (int cc in cs) stack.Push(cc);
                        }
                    }
                }
                catch { }
                return hits;
            }
        }
    }

    // -----------------------------------------------------------
    // FrameSpikeDetector
    // -----------------------------------------------------------
    public class FrameSpikeDetector : IProfilerEventDetector
    {
        public string Id => "frame_spike";
        public void OnFrame(ProfilerWatcher.WatchSession s, ProfilerWatcher.FrameSummary cur,
                            IList<ProfilerWatcher.FrameSummary> recent)
        {
            if (cur.frameTimeMs <= 0.01f) return;
            float thresh = s.parameters?.spikeThresholdMs ?? 33.3f;
            // Rolling median of last 60 frames, cheap approximation: sort a copy.
            float median = 0f;
            int take = Math.Min(60, recent.Count);
            if (take >= 4)
            {
                var arr = new List<float>(take);
                for (int i = recent.Count - take; i < recent.Count; i++) arr.Add(recent[i].frameTimeMs);
                arr.Sort();
                median = arr[arr.Count / 2];
            }
            bool spike = cur.frameTimeMs > thresh || (median > 0 && cur.frameTimeMs > 2f * median);
            if (!spike) return;
            string severity = cur.frameTimeMs > thresh * 2f ? "critical" : "warn";
            ProfilerWatcher.EmitEvent(s, new ProfilerEventDto
            {
                frameIndex = cur.frameIndex, category = "cpu", severity = severity,
                name = "frame_spike",
                message = $"Frame {cur.frameIndex}: {cur.frameTimeMs:F1}ms (median {median:F1}ms, threshold {thresh:F1}ms)",
                valueMs = cur.frameTimeMs,
            });
        }
    }

    // -----------------------------------------------------------
    // GCAllocDetector
    // -----------------------------------------------------------
    public class GCAllocDetector : IProfilerEventDetector
    {
        public string Id => "gc_alloc";
        public void OnFrame(ProfilerWatcher.WatchSession s, ProfilerWatcher.FrameSummary cur, IList<ProfilerWatcher.FrameSummary> recent)
        {
            long thresh = s.parameters?.gcAllocThresholdBytes ?? 1024;
            if (cur.gcAllocBytes < thresh) return;
            string sev = cur.gcAllocBytes > thresh * 8 ? "critical" : "warn";
            ProfilerWatcher.EmitEvent(s, new ProfilerEventDto
            {
                frameIndex = cur.frameIndex, category = "gc", severity = sev,
                name = "gc_alloc",
                message = $"GC alloc {cur.gcAllocBytes} bytes on frame {cur.frameIndex}",
                valueBytes = cur.gcAllocBytes,
            });
        }
    }

    // -----------------------------------------------------------
    // ShaderCompileDetector
    // -----------------------------------------------------------
    public class ShaderCompileDetector : IProfilerEventDetector
    {
        public string Id => "shader_compile";
        private static readonly HashSet<string> Targets = new HashSet<string>
        {
            "Shader.CreateGPUProgram", "Shader.Parse", "Shader.CreateGPUProgramInternal"
        };
        public void OnFrame(ProfilerWatcher.WatchSession s, ProfilerWatcher.FrameSummary cur, IList<ProfilerWatcher.FrameSummary> recent)
        {
            if (cur.frameIndex % 5 != 0) return; // hierarchy walk is only done every 5th frame anyway.
            AllDetectors.Hierarchy.Find(cur.frameIndex, Targets, (name, self, total) =>
            {
                ProfilerWatcher.EmitEvent(s, new ProfilerEventDto
                {
                    frameIndex = cur.frameIndex, category = "shader", severity = "warn",
                    name = "shader_compile",
                    message = $"{name} stall {total:F2}ms on frame {cur.frameIndex}",
                    valueMs = total,
                });
            });
        }
    }

    // -----------------------------------------------------------
    // AssetLoadStallDetector
    // -----------------------------------------------------------
    public class AssetLoadStallDetector : IProfilerEventDetector
    {
        public string Id => "asset_load_stall";
        private static readonly HashSet<string> Targets = new HashSet<string>
        {
            "Loading.UpdatePreloading", "AsyncUploadManager.ScheduleAsyncRead",
            "Loading.ReadObject", "AssetBundle.LoadAsset"
        };
        public void OnFrame(ProfilerWatcher.WatchSession s, ProfilerWatcher.FrameSummary cur, IList<ProfilerWatcher.FrameSummary> recent)
        {
            if (cur.frameIndex % 5 != 0) return;
            AllDetectors.Hierarchy.Find(cur.frameIndex, Targets, (name, self, total) =>
            {
                if (total < 0.5f) return;
                ProfilerWatcher.EmitEvent(s, new ProfilerEventDto
                {
                    frameIndex = cur.frameIndex, category = "loading", severity = "warn",
                    name = "asset_load_stall",
                    message = $"{name} {total:F2}ms on frame {cur.frameIndex}",
                    valueMs = total,
                });
            });
        }
    }

    // -----------------------------------------------------------
    // PhysicsSpikeDetector
    // -----------------------------------------------------------
    public class PhysicsSpikeDetector : IProfilerEventDetector
    {
        public string Id => "physics_spike";
        private static readonly HashSet<string> Targets = new HashSet<string>
        {
            "Physics.Simulate", "Physics2D.Simulate", "FixedUpdate.PhysicsFixedUpdate"
        };
        public void OnFrame(ProfilerWatcher.WatchSession s, ProfilerWatcher.FrameSummary cur, IList<ProfilerWatcher.FrameSummary> recent)
        {
            if (cur.frameIndex % 5 != 0) return;
            float threshold = s.parameters?.physicsThresholdMs ?? 4f;
            AllDetectors.Hierarchy.Find(cur.frameIndex, Targets, (name, self, total) =>
            {
                if (total < threshold) return;
                ProfilerWatcher.EmitEvent(s, new ProfilerEventDto
                {
                    frameIndex = cur.frameIndex, category = "physics", severity = "warn",
                    name = "physics_spike",
                    message = $"{name} {total:F2}ms exceeds {threshold:F1}ms budget",
                    valueMs = total,
                });
            });
        }
    }

    // -----------------------------------------------------------
    // UIRebuildDetector
    // -----------------------------------------------------------
    public class UIRebuildDetector : IProfilerEventDetector
    {
        public string Id => "ui_rebuild";
        private static readonly HashSet<string> Targets = new HashSet<string>
        {
            "Canvas.SendWillRenderCanvases", "Canvas.BuildBatch", "Canvas.SendWillRenderCanvases()"
        };
        public void OnFrame(ProfilerWatcher.WatchSession s, ProfilerWatcher.FrameSummary cur, IList<ProfilerWatcher.FrameSummary> recent)
        {
            if (cur.frameIndex % 5 != 0) return;
            float threshold = s.parameters?.uiRebuildThresholdMs ?? 2f;
            AllDetectors.Hierarchy.Find(cur.frameIndex, Targets, (name, self, total) =>
            {
                if (total < threshold) return;
                ProfilerWatcher.EmitEvent(s, new ProfilerEventDto
                {
                    frameIndex = cur.frameIndex, category = "ui", severity = "warn",
                    name = "ui_rebuild",
                    message = $"{name} {total:F2}ms over {threshold:F1}ms",
                    valueMs = total,
                });
            });
        }
    }

    // -----------------------------------------------------------
    // MemoryGrowthDetector
    // -----------------------------------------------------------
    public class MemoryGrowthDetector : IProfilerEventDetector
    {
        public string Id => "memory_growth";
        public void OnFrame(ProfilerWatcher.WatchSession s, ProfilerWatcher.FrameSummary cur, IList<ProfilerWatcher.FrameSummary> recent)
        {
            // Look for frame ~5 seconds (~300 frames @ 60fps) in the past.
            int window = Math.Min(300, recent.Count - 1);
            if (window < 60) return;
            var past = recent[recent.Count - 1 - window];
            long deltaBytes = cur.totalUsedMemoryBytes - past.totalUsedMemoryBytes;
            float deltaMB = deltaBytes / (1024f * 1024f);
            float threshold = s.parameters?.memoryGrowthMB ?? 20f;
            if (deltaMB < threshold) return;
            // Debounce: only fire every 300 frames.
            if (!s.counters.TryGetValue("mem_last_fire", out int lastFire) || cur.frameIndex - lastFire > 300)
            {
                s.counters["mem_last_fire"] = cur.frameIndex;
                ProfilerWatcher.EmitEvent(s, new ProfilerEventDto
                {
                    frameIndex = cur.frameIndex, category = "memory", severity = "critical",
                    name = "memory_growth",
                    message = $"Total memory grew {deltaMB:F1}MB over last {window} frames",
                    valueBytes = deltaBytes,
                });
            }
        }
    }

    // -----------------------------------------------------------
    // GPUBoundDetector
    // -----------------------------------------------------------
    public class GPUBoundDetector : IProfilerEventDetector
    {
        public string Id => "gpu_bound";
        public void OnFrame(ProfilerWatcher.WatchSession s, ProfilerWatcher.FrameSummary cur, IList<ProfilerWatcher.FrameSummary> recent)
        {
            if (cur.gpuFrameTimeMs <= 0.01f || cur.frameTimeMs <= 0.01f) return;
            bool isGpu = cur.gpuFrameTimeMs > cur.frameTimeMs * 0.95f;
            int streak = s.counters.TryGetValue("gpu_streak", out int v) ? v : 0;
            streak = isGpu ? streak + 1 : 0;
            s.counters["gpu_streak"] = streak;
            if (streak == 30)
            {
                ProfilerWatcher.EmitEvent(s, new ProfilerEventDto
                {
                    frameIndex = cur.frameIndex, category = "gpu", severity = "warn",
                    name = "gpu_bound",
                    message = $"GPU-bound for 30 consecutive frames (gpu {cur.gpuFrameTimeMs:F1}ms vs frame {cur.frameTimeMs:F1}ms)",
                    valueMs = cur.gpuFrameTimeMs,
                });
            }
        }
    }

    // -----------------------------------------------------------
    // RenderThreadBoundDetector
    // -----------------------------------------------------------
    public class RenderThreadBoundDetector : IProfilerEventDetector
    {
        public string Id => "render_thread_bound";
        public void OnFrame(ProfilerWatcher.WatchSession s, ProfilerWatcher.FrameSummary cur, IList<ProfilerWatcher.FrameSummary> recent)
        {
            bool bound = cur.renderThreadMs >= cur.mainThreadMs && cur.renderThreadMs > 8f;
            int streak = s.counters.TryGetValue("rt_streak", out int v) ? v : 0;
            streak = bound ? streak + 1 : 0;
            s.counters["rt_streak"] = streak;
            if (streak == 30)
            {
                ProfilerWatcher.EmitEvent(s, new ProfilerEventDto
                {
                    frameIndex = cur.frameIndex, category = "cpu", severity = "warn",
                    name = "render_thread_bound",
                    message = $"Render thread {cur.renderThreadMs:F1}ms ≥ main {cur.mainThreadMs:F1}ms for 30 frames",
                    valueMs = cur.renderThreadMs,
                });
            }
        }
    }

    // -----------------------------------------------------------
    // DomainReloadDetector — emits into all active sessions after a reload.
    // -----------------------------------------------------------
    public static class DomainReloadDetector
    {
        public const string DetectorId = "domain_reload";
        static DomainReloadDetector()
        {
            AssemblyReloadEvents.afterAssemblyReload += () =>
            {
                foreach (var s in ProfilerWatcher.AllSessions)
                {
                    if (!s.active) continue;
                    ProfilerWatcher.EmitEvent(s, new ProfilerEventDto
                    {
                        frameIndex = -1, category = "lifecycle", severity = "info",
                        name = DetectorId,
                        message = "Editor assembly reload completed.",
                    });
                }
            };
        }
        public static void Touch() { }
    }

    // -----------------------------------------------------------
    // PlayModeDetector — emits playmode segment markers.
    // -----------------------------------------------------------
    public static class PlayModeDetector
    {
        public const string DetectorId = "playmode";
        static PlayModeDetector()
        {
            EditorApplication.playModeStateChanged += (PlayModeStateChange change) =>
            {
                foreach (var s in ProfilerWatcher.AllSessions)
                {
                    if (!s.active) continue;
                    ProfilerWatcher.EmitEvent(s, new ProfilerEventDto
                    {
                        frameIndex = -1, category = "lifecycle", severity = "info",
                        name = DetectorId,
                        message = $"PlayMode: {change}",
                    });
                }
            };
        }
        public static void Touch() { }
    }

    // -----------------------------------------------------------
    // CustomMarkerDetector — surfaces samples with name prefix "MCP.".
    // -----------------------------------------------------------
    public class CustomMarkerDetector : IProfilerEventDetector
    {
        public string Id => "custom_marker";
        public void OnFrame(ProfilerWatcher.WatchSession s, ProfilerWatcher.FrameSummary cur, IList<ProfilerWatcher.FrameSummary> recent)
        {
            if (cur.frameIndex % 5 != 0) return;
            AllDetectors.Hierarchy.FindPrefix(cur.frameIndex, "MCP.", (name, self, total) =>
            {
                ProfilerWatcher.EmitEvent(s, new ProfilerEventDto
                {
                    frameIndex = cur.frameIndex, category = "marker", severity = "info",
                    name = "custom_marker",
                    message = $"{name} ({total:F2}ms)",
                    valueMs = total,
                });
            });
        }
    }
}
