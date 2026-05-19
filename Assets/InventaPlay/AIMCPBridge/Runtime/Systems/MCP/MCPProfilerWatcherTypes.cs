using System;
using System.Collections.Generic;

namespace InventaPlay.MCP
{
    // ==============================
    // Profiler Watcher / Live Streaming DTOs
    // Phase 4-5 of the Ultimate Profiler plan.
    // All types here are Unity JsonUtility-compatible (no Dictionary<,>,
    // no polymorphic refs, all fields public / [Serializable]).
    // ==============================

    [Serializable]
    public class ProfilerWatchStartParams
    {
        public string sessionName = "";
        public int durationSec = -1;
        public bool captureCounters = true;
        public bool enableDeepProfiling = false;
        public float spikeThresholdMs = 33.3f;
        public long gcAllocThresholdBytes = 1024;
        public float uiRebuildThresholdMs = 2f;
        public float physicsThresholdMs = 4f;
        public float memoryGrowthMB = 20f;
        public int maxBufferedFrames = 3600;
        public int maxBufferedEvents = 5000;
        // Empty list = enable every detector. Otherwise only detector Ids in this list fire.
        public List<string> detectors = new List<string>();
    }

    [Serializable]
    public class ProfilerWatchStartResult
    {
        public string sessionId;
        public string sessionName;
        public string sessionFolderPath;
        public string startedAt;
        public int framesBuffered;
        public string message;
    }

    [Serializable]
    public class ProfilerWatchTailParams
    {
        public string sessionId;
        public int sinceEventId = 0;
        public int maxEvents = 200;
    }

    [Serializable]
    public class ProfilerWatchTailResult
    {
        public string sessionId;
        public string status;
        public int lastEventId;
        public List<ProfilerEventDto> events = new List<ProfilerEventDto>();
        public int framesBuffered;
        public bool isActive;
    }

    [Serializable]
    public class ProfilerWatchStopParams
    {
        public string sessionId;
        public bool saveCapture = true;
    }

    [Serializable]
    public class ProfilerWatchStopResult
    {
        public string sessionId;
        public int framesCaptured;
        public int eventsCaptured;
        public float durationSec;
        public string summaryPath;
        public string capturePath;
        public string message;
    }

    [Serializable]
    public class ProfilerEventDto
    {
        public int eventId;
        public int frameIndex;
        public string category;
        public string severity; // info | warn | critical
        public string name;
        public string message;
        public float valueMs;
        public long valueBytes;
        public double timestampMs;
        public List<string> tags = new List<string>();
    }

    [Serializable]
    public class ProfilerReportParams
    {
        public string sessionId;
        public string focus = "auto";
        public int topN = 10;
        public bool includeRecommendations = true;
        public bool includeNarrative = true;
    }

    [Serializable]
    public class ProfilerReportResult
    {
        public string sessionId;
        public string sessionName;
        public int frameCount;
        public float durationSec;
        public string editorVersion;
        public string playMode;
        public string narrative;
        public string reportJsonPath;
        public VerdictDto verdict;
        public FrameBudgetDto frameBudget;
        public List<HotspotDto> hotspotsByMainSelfTime = new List<HotspotDto>();
        public List<HotspotDto> hotspotsByRenderSelfTime = new List<HotspotDto>();
        public List<HotspotDto> hotspotsByGpu = new List<HotspotDto>();
        public List<HotspotDto> hotspotsByGcAlloc = new List<HotspotDto>();
        public RenderingSummaryDto rendering;
        public MemorySummaryDto memory;
        public GcSummaryDto gc;
        public List<HotspotDto> shaderCompileStalls = new List<HotspotDto>();
        public List<HotspotDto> assetLoadStalls = new List<HotspotDto>();
        public List<RecommendationDto> recommendations = new List<RecommendationDto>();
        public List<string> nextSteps = new List<string>();
    }

    [Serializable]
    public class VerdictDto
    {
        // cpu-main | cpu-render | gpu | present-wait | mixed | unknown
        public string boundBy = "unknown";
        public List<string> evidence = new List<string>();
    }

    [Serializable]
    public class FrameBudgetDto
    {
        public float targetMs;
        public float p50Ms;
        public float p95Ms;
        public float p99Ms;
        public float worstMs;
        public int worstFrameIndex;
        public float avgMs;
        public int framesOverBudget;
    }

    [Serializable]
    public class HotspotDto
    {
        public string name;
        public float totalMs;
        public float avgMs;
        public float maxMs;
        public int frameCount;
        public long totalBytes;
        public int callCount;
    }

    [Serializable]
    public class RenderingSummaryDto
    {
        public float avgDrawCalls;
        public float avgBatches;
        public float avgSetPassCalls;
        public float avgTriangles;
        public float avgVertices;
        public int srpBatched;
        public int srpNotBatched;
    }

    [Serializable]
    public class MemorySummaryDto
    {
        public float peakTotalMB;
        public float peakManagedMB;
        public float peakGraphicsMB;
        public float finalTotalMB;
        public float growthMB;
    }

    [Serializable]
    public class GcSummaryDto
    {
        public long totalAllocBytes;
        public float allocsPerSecond;
        public long worstFrameAllocBytes;
        public int worstFrameIndex;
        public List<HotspotDto> topAllocators = new List<HotspotDto>();
    }

    [Serializable]
    public class RecommendationDto
    {
        public string severity; // info | warn | critical
        public string category;
        public string finding;
        public string rationale;
        public string suggestedTool;
        public string suggestedArgs; // serialized JSON
        public string why;
    }

    [Serializable]
    public class ProfilerSessionListResult
    {
        public List<ProfilerSessionInfo> sessions = new List<ProfilerSessionInfo>();
    }

    [Serializable]
    public class ProfilerSessionInfo
    {
        public string sessionId;
        public string name;
        public bool isActive;
        public string startedAt;
        public int framesBuffered;
        public int eventsBuffered;
        public string sessionFolderPath;
    }

    [Serializable]
    public class ProfilerWatchListParams { }

    [Serializable]
    public class ProfilerSubscribeParams
    {
        public string sessionId;
    }

    /// <summary>
    /// Envelope for reverse-RPC push of live profiler events to MCP clients.
    /// `eventJson` is the JsonUtility-serialized ProfilerEventDto (nested object
    /// serialization is flat in JsonUtility, so keeping the inner payload as a
    /// pre-serialized string matches the existing editor_response pattern and
    /// sidesteps double-wrapping surprises).
    /// </summary>
    [Serializable]
    public class ProfilerPushEnvelope
    {
        public string type = "profiler_event";
        public string sessionId;
        public string eventJson;
    }

    // ==============================
    // On-disk session summary payload (what StopSession writes).
    // Kept out of ProfilerWatcher.cs so JsonUtility can find the [Serializable]
    // types via the Runtime asmdef at serialization time.
    // ==============================

    [Serializable]
    public class ProfilerFrameSummaryDto
    {
        public int frameIndex;
        public float frameTimeMs;
        public float mainThreadMs;
        public float renderThreadMs;
        public float gpuFrameTimeMs;
        public int drawCalls;
        public int batches;
        public int setPassCalls;
        public int triangles;
        public long gcAllocBytes;
        public long totalUsedMemoryBytes;
        public List<string> top3Names = new List<string>();
        public List<float> top3Ms = new List<float>();
    }

    [Serializable]
    public class ProfilerSessionSummaryFile
    {
        public string sessionId;
        public string sessionName;
        public string startedAt;
        public string endedAt;
        public ProfilerWatchStartParams startParams;
        public List<ProfilerFrameSummaryDto> frames = new List<ProfilerFrameSummaryDto>();
        public List<ProfilerEventDto> events = new List<ProfilerEventDto>();
    }
}
