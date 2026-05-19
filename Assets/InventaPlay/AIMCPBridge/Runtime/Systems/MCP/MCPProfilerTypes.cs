using System;
using System.Collections.Generic;

namespace InventaPlay.MCP
{
    // ==============================
    // profiler_threads
    // ==============================

    [Serializable]
    public class ProfilerThreadsParams
    {
        public int frame = -1; // -1 => last frame
    }

    [Serializable]
    public class ProfilerThreadsResult
    {
        public int frame;
        public int firstFrame;
        public int lastFrame;
        public List<ProfilerThreadInfo> threads = new List<ProfilerThreadInfo>();
    }

    [Serializable]
    public class ProfilerThreadInfo
    {
        public int threadIndex;
        public string groupName;
        public string name;
        public float frameTimeMs;
        public int sampleCount;
    }

    // ==============================
    // profiler_raw_frame
    // ==============================

    [Serializable]
    public class ProfilerRawFrameParams
    {
        public int frame = -1;
        public int threadIndex = 0;
        public bool includeCallstacks = false;
        public bool includeMetadata = false;
        public int sampleStart = 0;
        public int maxSamples = 500;
    }

    [Serializable]
    public class ProfilerRawFrameResult
    {
        public int frame;
        public int threadIndex;
        public string threadName;
        public string threadGroup;
        public float frameTimeMs;
        public int totalSamples;
        public int returnedSamples;
        public int sampleStart;
        public List<ProfilerRawSample> samples = new List<ProfilerRawSample>();
    }

    [Serializable]
    public class ProfilerRawSample
    {
        public int index;
        public string name;
        public int markerId;
        public long startNs;
        public long durationNs;
        public int childCount;
        public int depth;
        public int flagsBits;
        public bool isGpu;
        public string callstack; // empty if not requested / unavailable
        public int metadataCount;
    }

    // ==============================
    // profiler_hierarchy_all
    // ==============================

    [Serializable]
    public class ProfilerHierarchyAllParams
    {
        public int frame = -1;
        public string viewMode = "merge"; // "merge" | "raw"
        public int topNPerThread = 15;
        public float minSelfTimeMs = 0.05f;
    }

    [Serializable]
    public class ProfilerHierarchyAllResult
    {
        public int frame;
        public List<ProfilerThreadHierarchy> threads = new List<ProfilerThreadHierarchy>();
    }

    [Serializable]
    public class ProfilerThreadHierarchy
    {
        public int threadIndex;
        public string name;
        public string groupName;
        public float frameTimeMs;
        public List<ProfilerFrameItem> items = new List<ProfilerFrameItem>();
    }

    // ==============================
    // profiler_list_counters
    // ==============================

    [Serializable]
    public class ProfilerListCountersParams
    {
        public string category;
        public string query;
        public int limit = 200;
    }

    [Serializable]
    public class ProfilerListCountersResult
    {
        public int totalAvailable;
        public int returned;
        public List<ProfilerCounterDescriptor> counters = new List<ProfilerCounterDescriptor>();
    }

    [Serializable]
    public class ProfilerCounterDescriptor
    {
        public string name;
        public string category;
        public string unitType;
        public string dataType;
        public int flags;
    }

    // ==============================
    // profiler_frame_timing
    // ==============================

    [Serializable]
    public class ProfilerFrameTimingParams
    {
        public int numFrames = 1;
    }

    [Serializable]
    public class ProfilerFrameTimingResult
    {
        public int requested;
        public int returned;
        public List<ProfilerFrameTimingEntry> timings = new List<ProfilerFrameTimingEntry>();
    }

    [Serializable]
    public class ProfilerFrameTimingEntry
    {
        public double cpuFrameTime;
        public double cpuMainThreadFrameTime;
        public double cpuRenderThreadFrameTime;
        public double gpuFrameTime;
        public float syncInterval;
        public double cpuTimePresentCalled;
        public double cpuTimeFrameComplete;
        public double frameStartRealtime;
        public float heightScale;
        public float widthScale;
    }

    // ==============================
    // profiler_capture_file
    // ==============================

    [Serializable]
    public class ProfilerCaptureFileParams
    {
        public string action; // "save" | "load"
        public string path;
        public bool keepExisting = false;
    }

    [Serializable]
    public class ProfilerCaptureFileResult
    {
        public string path;
        public string action;
        public int firstFrame;
        public int lastFrame;
        public string message;
    }

    // ==============================
    // profiler_deep_profile
    // ==============================

    [Serializable]
    public class ProfilerDeepProfileParams
    {
        public bool enable;
        public bool allocationCallstacks;
        public bool gcCallstacks;
    }

    [Serializable]
    public class ProfilerDeepProfileResult
    {
        public bool deepProfiling;
        public bool allocationCallstacks;
        public bool gcCallstacks;
        public string message;
    }

    // ==============================
    // profiler_connection
    // ==============================

    [Serializable]
    public class ProfilerConnectionParams
    {
        public string action; // "list" | "connect" | "disconnect" | "status"
        public string identifier;
        public string ip;
        public int port = -1;
    }

    [Serializable]
    public class ProfilerConnectionResult
    {
        public string action;
        public int connectedProfiler;
        public string connectedIdentifier;
        public List<ProfilerConnectionTarget> available = new List<ProfilerConnectionTarget>();
        public string message;
    }

    [Serializable]
    public class ProfilerConnectionTarget
    {
        public int guid;
        public string identifier;
    }

    // ==============================
    // profiler_area
    // ==============================

    [Serializable]
    public class ProfilerAreaParams
    {
        public string action; // "set" | "get" | "list"
        public string area;
        public bool enabled;
    }

    [Serializable]
    public class ProfilerAreaResult
    {
        public string action;
        public List<ProfilerAreaState> areas = new List<ProfilerAreaState>();
        public string message;
    }

    [Serializable]
    public class ProfilerAreaState
    {
        public string area;
        public bool enabled;
    }

    // ==============================
    // profiler_marker
    // ==============================

    [Serializable]
    public class ProfilerMarkerParams
    {
        public string name;
        public string action; // "begin" | "end" | "instant"
    }

    [Serializable]
    public class ProfilerMarkerResult
    {
        public string name;
        public string action;
        public bool success;
        public string message;
    }

    // ==============================
    // framedebugger
    // ==============================

    [Serializable]
    public class FrameDebuggerParams
    {
        public string action; // "enable" | "disable" | "step" | "list" | "event" | "count"
        public int eventIndex = -1;
        public int maxEvents = 200;
    }

    [Serializable]
    public class FrameDebuggerResult
    {
        public string action;
        public bool enabled;
        public int count;
        public int currentEvent;
        public bool available;
        public string message;
        public List<FrameDebuggerEventInfo> events = new List<FrameDebuggerEventInfo>();
        public FrameDebuggerEventInfo eventDetail;
    }

    [Serializable]
    public class FrameDebuggerEventInfo
    {
        public int index;
        public string type;
        public int vertexCount;
        public int indexCount;
        public int instanceCount;
        public int drawCallCount;
        public string shaderName;
        public string passName;
        public string passLightMode;
    }

    // ==============================
    // profiler_gpu
    // ==============================

    [Serializable]
    public class ProfilerGpuParams
    {
        public int frame = -1;
        public int topN = 20;
    }

    [Serializable]
    public class ProfilerGpuResult
    {
        public int frame;
        public double gpuFrameTimeMs;
        public int totalGpuSamples;
        public List<ProfilerGpuSample> topSamples = new List<ProfilerGpuSample>();
    }

    [Serializable]
    public class ProfilerGpuSample
    {
        public string name;
        public double totalMs;
        public int sampleCount;
        public int threadIndex;
    }

    // ==============================
    // profiler_shader_stalls
    // ==============================

    [Serializable]
    public class ShaderCompileStallParams
    {
        public int startFrame = -1;
        public int endFrame = -1;
        public bool includeAssetCompile = true;
    }

    [Serializable]
    public class ShaderCompileStallResult
    {
        public int startFrame;
        public int endFrame;
        public int framesScanned;
        public List<ShaderStallEntry> stalls = new List<ShaderStallEntry>();
    }

    [Serializable]
    public class ShaderStallEntry
    {
        public string sampleName;
        public double totalMs;
        public int occurrences;
        public List<int> frameIndices = new List<int>();
    }

    // ==============================
    // memory_snapshot
    // ==============================

    [Serializable]
    public class MemorySnapshotParams
    {
        public string path;
        public string captureFlags = "full"; // "full" | "managed" | "native"
    }

    [Serializable]
    public class MemorySnapshotResult
    {
        public string path;
        public bool success;
        public long sizeBytes;
        public string message;
    }

    // ==============================
    // memory_snapshot_analyze
    // ==============================

    [Serializable]
    public class MemorySnapshotAnalyzeParams
    {
        public string path;
        public string focus = "topTypes";
        public int topN = 20;
    }

    [Serializable]
    public class MemorySnapshotAnalyzeResult
    {
        public bool available;
        public string path;
        public int nativeObjectCount;
        public int managedObjectCount;
        public int gcHandleCount;
        public long totalNativeBytes;
        public long totalManagedBytes;
        public List<MemoryTypeEntry> topNativeTypesByBytes = new List<MemoryTypeEntry>();
        public List<MemoryTypeEntry> topManagedTypesByBytes = new List<MemoryTypeEntry>();
        public string message;
    }

    [Serializable]
    public class MemoryTypeEntry
    {
        public string typeName;
        public long totalBytes;
        public int count;
    }

    // ==============================
    // memory_diff
    // ==============================

    [Serializable]
    public class MemoryDiffParams
    {
        public string snapshotA;
        public string snapshotB;
        public int topN = 20;
    }

    [Serializable]
    public class MemoryDiffResult
    {
        public bool available;
        public long deltaNativeBytes;
        public long deltaManagedBytes;
        public List<MemoryDiffEntry> growth = new List<MemoryDiffEntry>();
        public List<MemoryDiffEntry> shrinkage = new List<MemoryDiffEntry>();
        public string message;
    }

    [Serializable]
    public class MemoryDiffEntry
    {
        public string typeName;
        public long deltaBytes;
        public int deltaCount;
    }
}
