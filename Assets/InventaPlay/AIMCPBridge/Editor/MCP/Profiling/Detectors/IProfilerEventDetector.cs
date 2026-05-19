using System.Collections.Generic;

namespace InventaPlay.Editor.MCP.Profiling.Detectors
{
    /// <summary>
    /// Pluggable per-frame detector. Invoked by ProfilerWatcher once per new
    /// frame per active watch session. Detectors call `ProfilerWatcher.EmitEvent`
    /// when they observe something worth cataloging.
    /// </summary>
    public interface IProfilerEventDetector
    {
        string Id { get; }
        void OnFrame(ProfilerWatcher.WatchSession session,
                     ProfilerWatcher.FrameSummary current,
                     IList<ProfilerWatcher.FrameSummary> recentBuffer);
    }
}
