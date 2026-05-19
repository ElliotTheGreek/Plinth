using System;
using System.Collections.Generic;

namespace InventaPlay.MCP
{
    /// <summary>
    /// Request message from MCP Server to Unity
    /// </summary>
    [Serializable]
    public class MCPRequest
    {
        public string id;
        public string command;
        public string parameters; // JSON string
    }

    /// <summary>
    /// Response message from Unity to MCP Server
    /// </summary>
    [Serializable]
    public class MCPResponse
    {
        public string id;
        public bool success;
        public string result; // JSON string
        public string error;

        public static MCPResponse Success(string id, object result)
        {
            return new MCPResponse
            {
                id = id,
                success = true,
                result = UnityEngine.JsonUtility.ToJson(result),
                error = null
            };
        }

        public static MCPResponse Error(string id, string errorCode, string message)
        {
            return new MCPResponse
            {
                id = id,
                success = false,
                result = null,
                error = UnityEngine.JsonUtility.ToJson(new MCPError { code = errorCode, message = message })
            };
        }
    }

    [Serializable]
    public class MCPError
    {
        public string code;
        public string message;
    }

    /// <summary>
    /// Authentication message exchanged between MCP server (WS client) and Unity bridge (WS server).
    /// Sent from the MCP server on connect; Unity validates and replies with MCPAuthResponse.
    /// </summary>
    [Serializable]
    public class MCPAuthMessage
    {
        public string type = "auth";
        public string token;
        // Populated by Unity in the auth_success reply; ignored on incoming auth.
        public string editorVersion;
        public string projectName;
        // Identifies the MCP client process; shown in Unity's session list.
        public string clientName;
        public int pid;
        public string mcpServerVersion;
    }

    /// <summary>
    /// Authentication response sent from Unity back to the MCP server.
    /// </summary>
    [Serializable]
    public class MCPAuthResponse
    {
        public string type; // "auth_success" or "auth_failed"
        public string message;
        public string editorVersion;
        public string projectName;
    }

    /// <summary>
    /// Reverse-RPC request — Unity asks the MCP server to do something
    /// (e.g. probe an LLM provider). Companion type: MCPEditorResponse.
    /// </summary>
    [Serializable]
    public class MCPEditorRequest
    {
        public string type = "editor_request";
        public string id;
        public string command;
        public string parameters; // JSON string payload
    }

    [Serializable]
    public class MCPEditorResponse
    {
        public string type = "editor_response";
        public string id;
        public bool success;
        public string result; // JSON string (success) or null
        public string error;  // JSON string { message } or null
    }

    /// <summary>
    /// Hierarchy node representing a GameObject in the scene
    /// </summary>
    [Serializable]
    public class HierarchyNode
    {
        public string instanceId;
        public string name;
        public bool activeSelf;
        public bool activeInHierarchy;
        public string tag;
        public int layer;
        public List<string> componentTypes = new List<string>();
        public List<HierarchyNode> children = new List<HierarchyNode>();
    }

    /// <summary>
    /// Detailed information about a GameObject
    /// </summary>
    [Serializable]
    public class GameObjectInfo
    {
        public string instanceId;
        public string name;
        public bool activeSelf;
        public bool activeInHierarchy;
        public string tag;
        public int layer;
        public bool isStatic;
        public TransformInfo transform;
        public List<ComponentSummary> components = new List<ComponentSummary>();
    }

    [Serializable]
    public class TransformInfo
    {
        public Vector3Data position;
        public Vector3Data rotation;
        public Vector3Data localScale;
        public Vector3Data localPosition;
        public Vector3Data localRotation;
    }

    [Serializable]
    public class Vector3Data
    {
        public float x;
        public float y;
        public float z;

        public Vector3Data() { }

        public Vector3Data(UnityEngine.Vector3 v)
        {
            x = v.x;
            y = v.y;
            z = v.z;
        }

        public UnityEngine.Vector3 ToVector3()
        {
            return new UnityEngine.Vector3(x, y, z);
        }
    }

    [Serializable]
    public class Vector2Data
    {
        public float x;
        public float y;

        public Vector2Data() { }

        public Vector2Data(UnityEngine.Vector2 v)
        {
            x = v.x;
            y = v.y;
        }

        public UnityEngine.Vector2 ToVector2()
        {
            return new UnityEngine.Vector2(x, y);
        }
    }

    [Serializable]
    public class ComponentSummary
    {
        public string typeName;
        public string fullTypeName;
        public bool enabled;
    }

    /// <summary>
    /// Console log entry from Unity
    /// </summary>
    [Serializable]
    public class ConsoleLogEntry
    {
        public string message;
        public string stackTrace;
        public string logType; // Log, Warning, Error, Exception, Assert
        public string timestamp;
    }

    [Serializable]
    public class ConsoleLogsResult
    {
        public List<ConsoleLogEntry> logs = new List<ConsoleLogEntry>();
        public int totalCount;
    }

    /// <summary>
    /// Profiler metrics snapshot (enhanced)
    /// </summary>
    [Serializable]
    public class ProfilerSnapshot
    {
        public float fps;
        public float frameTimeMs;
        public long totalAllocatedMemoryMB;
        public long totalReservedMemoryMB;
        public long monoUsedMemoryMB;
        public long monoHeapMB;
        public long graphicsDriverMemoryMB;
        public int drawCalls;
        public int batches;
        public int setPassCalls;
        public int triangles;
        public int vertices;
        public string timestamp;
    }

    // ==============================
    // Profiler Memory Data Structures
    // ==============================

    [Serializable]
    public class ProfilerMemoryParams
    {
        public bool includeTextureDetails = false;
        public bool includeMeshDetails = false;
        public int topN = 20;
    }

    [Serializable]
    public class ProfilerMemoryResult
    {
        public float totalAllocatedMB;
        public float totalReservedMB;
        public float monoUsedMB;
        public float monoHeapMB;
        public float graphicsDriverMB;
        public float tempAllocatorMB;
        public float textureMemoryMB;
        public int textureCount;
        public float meshMemoryMB;
        public int meshCount;
        public int renderTextureCount;
        public float renderTextureMB;
        public List<TextureMemoryInfo> textureDetails = new List<TextureMemoryInfo>();
        public List<MeshMemoryInfo> meshDetails = new List<MeshMemoryInfo>();
        public string timestamp;
    }

    [Serializable]
    public class TextureMemoryInfo
    {
        public string name;
        public float sizeMB;
        public string resolution;
        public string format;
        public string assetPath;
    }

    [Serializable]
    public class MeshMemoryInfo
    {
        public string name;
        public float sizeMB;
        public int vertexCount;
        public int subMeshCount;
        public int triangleCount;
    }

    // ==============================
    // Profiler Rendering Data Structures
    // ==============================

    [Serializable]
    public class ProfilerRenderingResult
    {
        public int drawCalls;
        public int batches;
        public int setPassCalls;
        public int triangles;
        public int vertices;
        public int shadowCasters;
        public int renderTextureCount;
        public long renderTextureBytes;
        public long usedTextureMemorySize;
        public int usedTextureCount;
        public string screenRes;
        public long screenBytes;
        public int dynamicBatchedDrawCalls;
        public int dynamicBatchedTriangles;
        public int staticBatchedDrawCalls;
        public int staticBatchedTriangles;
        public int instancedBatchedDrawCalls;
        public int instancedBatchedTriangles;
        public string timestamp;
    }

    // ==============================
    // Profiler Recording Data Structures
    // ==============================

    [Serializable]
    public class ProfilerRecordingParams
    {
        public string action; // "start", "stop", "status"
        public int maxFrames = 300;
        public bool enableDeepProfiling = false;
    }

    [Serializable]
    public class ProfilerRecordingResult
    {
        public string status;
        public int startFrameIndex;
        public int endFrameIndex;
        public int totalFrames;
        public float averageFrameTimeMs;
        public float worstFrameTimeMs;
        public int worstFrameIndex;
        public float averageFps;
        public bool deepProfiling;
        public string message;
    }

    // ==============================
    // Profiler CPU Frame Data Structures
    // ==============================

    [Serializable]
    public class ProfilerCPUFrameParams
    {
        public int frameOffset = 0;
        public float minSelfTimeMs = 0.1f;
        public int maxDepth = 5;
        public string sortBy = "totalTime";
        public int topN = 30;
    }

    [Serializable]
    public class ProfilerCPUFrameResult
    {
        public int frameIndex;
        public float frameDurationMs;
        public float cpuTimeMs;
        public List<ProfilerFrameItem> items = new List<ProfilerFrameItem>();
        public string timestamp;
    }

    [Serializable]
    public class ProfilerFrameItem
    {
        public string name;
        public float totalTimeMs;
        public float selfTimeMs;
        public float totalPercent;
        public float selfPercent;
        public int calls;
        public long gcAllocBytes;
        public int depth;
        public List<ProfilerFrameItem> children = new List<ProfilerFrameItem>();
    }

    // ==============================
    // Profiler Analyze Frames Data Structures
    // ==============================

    [Serializable]
    public class ProfilerAnalyzeParams
    {
        public int startFrame = -1;
        public int endFrame = -1;
        public string analysisType = "summary"; // "summary", "spikes", "top_offenders", "gc_pressure"
        public float spikeThresholdMs = 33.3f;
        public int topN = 10;
    }

    [Serializable]
    public class ProfilerAnalyzeResult
    {
        public int frameRangeStart;
        public int frameRangeEnd;
        public int totalFrames;
        public float avgFrameTimeMs;
        public float medianFrameTimeMs;
        public float p95FrameTimeMs;
        public float p99FrameTimeMs;
        public float minFrameTimeMs;
        public float maxFrameTimeMs;
        public int spikeCount;
        public List<FrameSpike> spikes = new List<FrameSpike>();
        public List<ProfilerOffender> topBySelfTime = new List<ProfilerOffender>();
        public List<ProfilerOffender> topByGcAlloc = new List<ProfilerOffender>();
        public string analysisType;
        public string timestamp;
    }

    [Serializable]
    public class FrameSpike
    {
        public int frameIndex;
        public float frameTimeMs;
        public List<SpikeContributor> topContributors = new List<SpikeContributor>();
    }

    [Serializable]
    public class SpikeContributor
    {
        public string name;
        public float selfTimeMs;
    }

    [Serializable]
    public class ProfilerOffender
    {
        public string name;
        public float avgSelfTimeMs;
        public float maxSelfTimeMs;
        public float totalSelfTimeMs;
        public long avgGcAllocBytes;
        public long totalGcAllocBytes;
        public int frameCount;
    }

    // ==============================
    // Profiler Counters Data Structures
    // ==============================

    [Serializable]
    public class ProfilerCountersParams
    {
        public List<string> counters = new List<string>();
        public string category = "all";
        public int sampleCount = 1;
    }

    [Serializable]
    public class ProfilerCountersResult
    {
        public List<ProfilerCounterValue> counters = new List<ProfilerCounterValue>();
        public string timestamp;
    }

    [Serializable]
    public class ProfilerCounterValue
    {
        public string name;
        public string category;
        public long currentValue;
        public List<long> samples = new List<long>();
        public bool valid;
    }

    // ==============================
    // Profiler Object Stats Data Structures
    // ==============================

    [Serializable]
    public class ProfilerObjectStatsParams
    {
        public string objectType = "all"; // "texture", "mesh", "material", "shader", "animationclip", "audioclip", "all"
        public int topN = 20;
        public string sortBy = "memory"; // "memory", "name", "count"
    }

    [Serializable]
    public class ProfilerObjectStatsResult
    {
        public List<ObjectTypeStats> types = new List<ObjectTypeStats>();
        public string timestamp;
    }

    [Serializable]
    public class ObjectTypeStats
    {
        public string typeName;
        public int count;
        public float totalMemoryMB;
        public List<ObjectMemoryInfo> items = new List<ObjectMemoryInfo>();
    }

    [Serializable]
    public class ObjectMemoryInfo
    {
        public string name;
        public float memoryMB;
        public string details; // type-specific details (resolution for textures, vertex count for meshes, etc.)
        public string assetPath;
    }

    /// <summary>
    /// Screenshot result with base64 image data
    /// </summary>
    [Serializable]
    public class ScreenshotResult
    {
        public string imageBase64;
        public int width;
        public int height;
        public string viewType; // "game" or "scene"
    }

    /// <summary>
    /// Scene information
    /// </summary>
    [Serializable]
    public class SceneInfo
    {
        public string name;
        public string path;
        public int buildIndex;
        public bool isLoaded;
        public bool isDirty;
        public int rootCount;
    }

    [Serializable]
    public class SceneListResult
    {
        public List<SceneInfo> scenes = new List<SceneInfo>();
        public string activeSceneName;
    }

    /// <summary>
    /// Editor mode information
    /// </summary>
    [Serializable]
    public class EditorModeInfo
    {
        public bool isPlaying;
        public bool isPaused;
        public bool isCompiling;
    }

    /// <summary>
    /// Hierarchy result with scene info
    /// </summary>
    [Serializable]
    public class HierarchyResult
    {
        public string sceneName;
        public List<HierarchyNode> rootObjects = new List<HierarchyNode>();
    }

    /// <summary>
    /// Result when creating a new GameObject
    /// </summary>
    [Serializable]
    public class CreateGameObjectResult
    {
        public string instanceId;
        public string name;
    }

    /// <summary>
    /// Generic success result
    /// </summary>
    [Serializable]
    public class SuccessResult
    {
        public bool success = true;
        public string message;
    }

    /// <summary>
    /// Search results for find_objects
    /// </summary>
    [Serializable]
    public class FindObjectsResult
    {
        public List<GameObjectInfo> objects = new List<GameObjectInfo>();
        public int totalFound;
    }

    /// <summary>
    /// Build status result
    /// </summary>
    [Serializable]
    public class MCPBuildResult
    {
        public string buildId;
        public string status; // started, in_progress, succeeded, failed
        public string message;
        public string outputPath;
    }

    /// <summary>
    /// Test run result
    /// </summary>
    [Serializable]
    public class TestResult
    {
        public string runId;
        public string status; // starting, running, passed, failed, cancelling, cancelled, interrupted, timeout
        public int totalTests;
        public int passedTests;
        public int failedTests;
        public int skippedTests;
        public float duration;
        public List<string> failedTestNames = new List<string>();

        public string mode; // edit | play | player
        public long startedAtUnixMs;
        public long finishedAtUnixMs;
        public string buildTarget;
        public int inconclusiveTests;
        public List<TestFailureDetail> failures = new List<TestFailureDetail>();
        public bool partialDetail;
        public string errorMessage;
    }

    [Serializable]
    public class TestFailureDetail
    {
        public string fullName;
        public string message;
        public string stackTrace;
        public float duration;
        public string assemblyName;
        public List<string> categories = new List<string>();
    }

    [Serializable]
    public class RunTestsParams
    {
        public string mode = "edit";
        public string filter;
        public List<string> categories = new List<string>();
        public List<string> assemblyNames = new List<string>();
        public List<string> testNames = new List<string>();
        public string buildTarget;
        public float timeoutSeconds = 300f;
    }

    [Serializable]
    public class GetTestResultsParams
    {
        public string runId;
        public bool includeFailureDetails = true;
    }

    [Serializable]
    public class StopTestsParams
    {
        public string runId;
    }

    [Serializable]
    public class ListTestRunsParams
    {
        public int limit = 50;
    }

    [Serializable]
    public class TestRunList
    {
        public List<TestResult> runs = new List<TestResult>();
    }

    // ==============================
    // Animator Controller Data Structures
    // ==============================

    /// <summary>
    /// Parameters for getting animator controller information
    /// </summary>
    [Serializable]
    public class GetAnimatorControllerParams
    {
        public string instanceId;
        public bool includeTransitionDetails = true;
        public bool includeStateMachineDetails = true;
    }

    /// <summary>
    /// Parameters for analyzing animator controller
    /// </summary>
    [Serializable]
    public class AnalyzeAnimatorParams
    {
        public string instanceId;
        public List<string> analysisTypes = new List<string>();
    }

    /// <summary>
    /// Parameters for setting animator parameter
    /// </summary>
    [Serializable]
    public class SetAnimatorParameterParams
    {
        public string instanceId;
        public string operation; // add, update, remove, setValue
        public AnimatorParameterData parameter;
    }

    /// <summary>
    /// Animator parameter data
    /// </summary>
    [Serializable]
    public class AnimatorParameterData
    {
        public string name;
        public string type; // Float, Int, Bool, Trigger
        public string defaultValue;
        public string value; // For runtime setValue
    }

    /// <summary>
    /// Parameters for modifying animator layer
    /// </summary>
    [Serializable]
    public class ModifyAnimatorLayerParams
    {
        public string instanceId;
        public string operation; // add, update, remove
        public AnimatorLayerData layer;
    }

    /// <summary>
    /// Animator layer data
    /// </summary>
    [Serializable]
    public class AnimatorLayerData
    {
        public string name;
        public int index;
        public float weight;
        public string blendingMode; // Override, Additive
        public string avatarMask;
    }

    /// <summary>
    /// Parameters for getting animator clips
    /// </summary>
    [Serializable]
    public class GetAnimatorClipsParams
    {
        public string instanceId;
        public bool includeBlendTrees = true;
    }

    /// <summary>
    /// Parameters for getting animator runtime state
    /// </summary>
    [Serializable]
    public class GetAnimatorRuntimeStateParams
    {
        public string instanceId;
        public int layerIndex = -1; // -1 means all layers
    }

    /// <summary>
    /// Complete animator controller information
    /// </summary>
    [Serializable]
    public class AnimatorControllerInfo
    {
        public string assetPath;
        public int layerCount;
        public List<AnimatorParameterInfo> parameters = new List<AnimatorParameterInfo>();
        public List<AnimatorLayerInfo> layers = new List<AnimatorLayerInfo>();
    }

    /// <summary>
    /// Animator parameter information
    /// </summary>
    [Serializable]
    public class AnimatorParameterInfo
    {
        public string name;
        public string type;
        public string defaultValue;
        public bool isControlledByCurve;
    }

    /// <summary>
    /// Animator layer information
    /// </summary>
    [Serializable]
    public class AnimatorLayerInfo
    {
        public string name;
        public int index;
        public float weight;
        public string blendingMode;
        public string defaultState;
        public StateMachineInfo stateMachine;
    }

    /// <summary>
    /// State machine information (recursive structure)
    /// </summary>
    [Serializable]
    public class StateMachineInfo
    {
        public string name;
        public List<StateInfo> states = new List<StateInfo>();
        public List<StateMachineInfo> stateMachines = new List<StateMachineInfo>();
        public List<TransitionInfo> anyStateTransitions = new List<TransitionInfo>();
        public List<TransitionInfo> entryTransitions = new List<TransitionInfo>();
    }

    /// <summary>
    /// Animator state information
    /// </summary>
    [Serializable]
    public class StateInfo
    {
        public string name;
        public int hash;
        public MotionInfo motion;
        public float speed;
        public string speedParameter;
        public string timeParameter;
        public List<TransitionInfo> transitions = new List<TransitionInfo>();
        public List<string> behaviourTypes = new List<string>();
        public Vector3Data position; // Editor layout position

        // Additional state properties for full control
        public bool writeDefaultValues;
        public bool iKOnFeet;
        public bool mirror;
        public string tag;
        public float cycleOffset;
    }

    /// <summary>
    /// State transition information
    /// </summary>
    [Serializable]
    public class TransitionInfo
    {
        public string transitionId; // Unique identifier: "{source}_{dest}_{index}"
        public string sourceState;
        public string destinationState;
        public bool hasExitTime;
        public float exitTime;
        public bool hasFixedDuration;
        public float duration;
        public float offset;
        public List<ConditionInfo> conditions = new List<ConditionInfo>();
        public bool canTransitionToSelf;

        // Additional transition properties for full control
        public bool isExit; // True if this is an exit transition
        public bool solo; // Solo transition
        public bool mute; // Muted transition
        public string interruptionSource; // None, Source, Destination, SourceThenDestination, DestinationThenSource
        public bool orderedInterruption; // Ordered interruption flag
    }

    /// <summary>
    /// Transition condition information
    /// </summary>
    [Serializable]
    public class ConditionInfo
    {
        public string parameter;
        public string mode; // If, IfNot, Greater, Less, Equals, NotEqual
        public float threshold; // Threshold value for numeric comparisons
    }

    /// <summary>
    /// Motion information (AnimationClip or BlendTree)
    /// </summary>
    [Serializable]
    public class MotionInfo
    {
        public string type; // AnimationClip or BlendTree
        public string name;
        public string assetPath;
        public float length;
        public float frameRate;
        public bool isLooping;

        // Blend tree specific properties
        public string blendType; // Simple1D, SimpleDirectional2D, FreeformDirectional2D, FreeformCartesian2D, Direct
        public string blendParameter; // Parameter name for X-axis blending
        public string blendParameterY; // Parameter name for Y-axis blending (for 2D blend trees)
        public List<BlendTreeChildInfo> children = new List<BlendTreeChildInfo>(); // Child motions in blend tree
    }

    /// <summary>
    /// Blend tree child motion information
    /// </summary>
    [Serializable]
    public class BlendTreeChildInfo
    {
        public float threshold; // For 1D blend trees
        public Vector2Data position; // For 2D blend trees (x, y coordinates)
        public float timeScale; // Speed multiplier for this child motion
        public string motionName; // Name of the child motion (clip or nested blend tree)
        public string motionAssetPath; // Asset path if it's a clip
        public MotionInfo nestedBlendTree; // Nested blend tree if this child is a blend tree
    }

    /// <summary>
    /// Animator controller analysis result
    /// </summary>
    [Serializable]
    public class AnimatorAnalysisResult
    {
        public string summary;
        public ComplexityMetrics complexityMetrics;
        public List<AnimatorIssue> issues = new List<AnimatorIssue>();
        public List<AnimatorSuggestion> suggestions = new List<AnimatorSuggestion>();
    }

    /// <summary>
    /// Complexity metrics for animator controller
    /// </summary>
    [Serializable]
    public class ComplexityMetrics
    {
        public int totalStates;
        public int totalTransitions;
        public int totalParameters;
        public int maxTransitionsPerState;
        public int maxConditionsPerTransition;
        public float averageConditionsPerTransition;
        public int layerCount;
        public int subStateMachineDepth;
    }

    /// <summary>
    /// Issue found in animator controller
    /// </summary>
    [Serializable]
    public class AnimatorIssue
    {
        public string severity;
        public string category;
        public string message;
        public string location;
        public string suggestion;
    }

    /// <summary>
    /// Suggestion for improving animator controller
    /// </summary>
    [Serializable]
    public class AnimatorSuggestion
    {
        public string type;
        public string title;
        public string description;
        public string impact;
    }

    /// <summary>
    /// Result containing animation clips from animator controller
    /// </summary>
    [Serializable]
    public class AnimatorClipsResult
    {
        public List<AnimationClipInfo> clips = new List<AnimationClipInfo>();
    }

    /// <summary>
    /// Animation clip information
    /// </summary>
    [Serializable]
    public class AnimationClipInfo
    {
        public string name;
        public string assetPath;
        public float length;
        public float frameRate;
        public bool isLooping;
        public bool isLegacy;
        public List<string> usedInStates = new List<string>();
        public List<string> usedInBlendTrees = new List<string>();
    }

    /// <summary>
    /// Runtime state of animator
    /// </summary>
    [Serializable]
    public class AnimatorRuntimeState
    {
        public bool isInitialized;
        public List<LayerRuntimeState> layers = new List<LayerRuntimeState>();
        public List<ParameterRuntimeValue> parameters = new List<ParameterRuntimeValue>();
    }

    /// <summary>
    /// Runtime state for a specific layer
    /// </summary>
    [Serializable]
    public class LayerRuntimeState
    {
        public int layerIndex;
        public string layerName;
        public StateRuntimeInfo currentState;
        public StateRuntimeInfo nextState;
        public bool isInTransition;
        public float weight;
    }

    /// <summary>
    /// Runtime state information for a state
    /// </summary>
    [Serializable]
    public class StateRuntimeInfo
    {
        public string name;
        public int nameHash;
        public float normalizedTime;
        public float speed;
        public float length;
    }

    /// <summary>
    /// Runtime value of animator parameter
    /// </summary>
    [Serializable]
    public class ParameterRuntimeValue
    {
        public string name;
        public string type;
        public string value;
    }

    /// <summary>
    /// Error codes for MCP responses
    /// </summary>
    public static class MCPErrorCodes
    {
        public const string ConnectionClosed = "CONNECTION_CLOSED";
        public const string AuthFailed = "AUTH_FAILED";
        public const string UnknownCommand = "UNKNOWN_COMMAND";
        public const string InvalidParameters = "INVALID_PARAMETERS";
        public const string GameObjectNotFound = "GAMEOBJECT_NOT_FOUND";
        public const string ComponentNotFound = "COMPONENT_NOT_FOUND";
        public const string PropertyNotFound = "PROPERTY_NOT_FOUND";
        public const string PropertyReadOnly = "PROPERTY_READ_ONLY";
        public const string EditorBusy = "EDITOR_BUSY";
        public const string BuildFailed = "BUILD_FAILED";
        public const string TestFailed = "TEST_FAILED";
        public const string TestsAlreadyRunning = "TESTS_ALREADY_RUNNING";
        public const string TestRunNotFound = "TEST_RUN_NOT_FOUND";
        public const string BuildTargetNotSupported = "BUILD_TARGET_NOT_SUPPORTED";
        public const string SceneNotFound = "SCENE_NOT_FOUND";
        public const string Timeout = "TIMEOUT";
        public const string InternalError = "INTERNAL_ERROR";

        // Asset-related error codes
        public const string AssetNotFound = "ASSET_NOT_FOUND";

        // UI-related error codes
        public const string RectTransformNotFound = "RECT_TRANSFORM_NOT_FOUND";
        public const string CanvasNotFound = "CANVAS_NOT_FOUND";
        public const string TextNotFound = "TEXT_NOT_FOUND";
        public const string ImageNotFound = "IMAGE_NOT_FOUND";
        public const string ButtonNotFound = "BUTTON_NOT_FOUND";

        // Animator-specific error codes
        public const string AnimatorNotFound = "ANIMATOR_NOT_FOUND";
        public const string ControllerNotFound = "CONTROLLER_NOT_FOUND";
        public const string ParameterNotFound = "PARAMETER_NOT_FOUND";
        public const string ParameterExists = "PARAMETER_EXISTS";
        public const string LayerNotFound = "LAYER_NOT_FOUND";
        public const string StateNotFound = "STATE_NOT_FOUND";
        public const string StateExists = "STATE_EXISTS";
        public const string TransitionNotFound = "TRANSITION_NOT_FOUND";
        public const string TransitionExists = "TRANSITION_EXISTS";
        public const string InvalidMotion = "INVALID_MOTION";
        public const string BlendTreeNotFound = "BLEND_TREE_NOT_FOUND";
        public const string InvalidParameterType = "INVALID_PARAMETER_TYPE";
        public const string PlayModeRequired = "PLAY_MODE_REQUIRED";
    }

    /// <summary>
    /// Parameters for organizing animator states
    /// </summary>
    [Serializable]
    public class OrganizeAnimatorStatesParams
    {
        public string instanceId;
        public string layoutAlgorithm = "smart_grid";  // smart_grid, flow_hierarchical, simple_grid
        public float horizontalSpacing = 250f;
        public float verticalSpacing = 100f;
        public bool groupByStateType = true;  // Group idle/locomotion/combat/etc
        public bool preserveSubStateMachines = true;  // Keep sub-state machines intact
        public int layerIndex = 0;  // Which layer to organize (-1 for all)
    }

    /// <summary>
    /// Result of state organization
    /// </summary>
    [Serializable]
    public class OrganizeAnimatorStatesResult
    {
        public int statesOrganized;
        public int layersProcessed;
        public List<string> warnings = new List<string>();
        public string summary;
    }

    // ==============================
    // Animator State Management Parameters
    // ==============================

    /// <summary>
    /// Parameters for creating a new animator state
    /// </summary>
    [Serializable]
    public class CreateAnimatorStateParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string stateName;
        public string motionAssetPath; // Optional: asset path to animation clip
        public string motionClipName; // Optional: clip name within a multi-clip FBX
        public Vector3Data position; // Optional: editor position, auto-calculated if not provided
        public string subStateMachine; // Optional: target sub-state machine name (Phase 2)
    }

    /// <summary>
    /// Parameters for deleting an animator state
    /// </summary>
    [Serializable]
    public class DeleteAnimatorStateParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string stateName;
    }

    /// <summary>
    /// Parameters for modifying an animator state (all properties optional except instanceId/layerIndex/stateName)
    /// </summary>
    [Serializable]
    public class ModifyAnimatorStateParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string stateName;

        // Optional properties (null/empty means no change)
        public string motionAssetPath; // Change the motion
        public string motionClipName; // Optional: clip name within a multi-clip FBX
        public float? speed; // Nullable float for optional modification
        public string speedParameter;
        public string timeParameter;
        public bool? writeDefaultValues;
        public bool? iKOnFeet;
        public bool? mirror;
        public string tag;
        public float? cycleOffset;
        public Vector3Data position; // Change position
    }

    /// <summary>
    /// Result when creating/modifying a state
    /// </summary>
    [Serializable]
    public class AnimatorStateResult
    {
        public string stateName;
        public int stateHash;
        public string message;
    }

    // ==============================
    // Animator Transition Management Parameters
    // ==============================

    /// <summary>
    /// Parameters for creating a new animator transition
    /// </summary>
    [Serializable]
    public class CreateAnimatorTransitionParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string sourceState; // Use "Entry", "Any State", or actual state name
        public string destinationState; // Use "Exit" or actual state name
        public float duration = 0.25f;
        public float exitTime = 0.75f;
        public bool hasExitTime = true;
    }

    /// <summary>
    /// Parameters for deleting an animator transition
    /// </summary>
    [Serializable]
    public class DeleteAnimatorTransitionParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string transitionId; // Format: "{source}_{dest}_{index}"
    }

    /// <summary>
    /// Parameters for modifying an animator transition (all properties optional except instanceId/layerIndex/transitionId)
    /// </summary>
    [Serializable]
    public class ModifyAnimatorTransitionParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string transitionId;

        // Optional properties (null means no change)
        public float? duration;
        public float? exitTime;
        public bool? hasExitTime;
        public bool? hasFixedDuration;
        public float? offset;
        public bool? canTransitionToSelf;
        public bool? solo;
        public bool? mute;
        public string interruptionSource; // None, Source, Destination, SourceThenDestination, DestinationThenSource
        public bool? orderedInterruption;
    }

    /// <summary>
    /// Parameters for modifying transition conditions
    /// </summary>
    [Serializable]
    public class ModifyTransitionConditionsParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string transitionId;
        public List<ConditionOperation> operations = new List<ConditionOperation>();
    }

    /// <summary>
    /// A condition operation (add or remove)
    /// </summary>
    [Serializable]
    public class ConditionOperation
    {
        public string operation; // "add" or "remove"
        public string parameter;
        public string mode; // If, IfNot, Greater, Less, Equals, NotEqual
        public float threshold;
    }

    /// <summary>
    /// Result when creating/modifying a transition
    /// </summary>
    [Serializable]
    public class AnimatorTransitionResult
    {
        public string transitionId;
        public string message;
    }

    // ==============================
    // Blend Tree Management Parameters
    // ==============================

    /// <summary>
    /// Parameters for creating a blend tree
    /// </summary>
    [Serializable]
    public class CreateBlendTreeParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string stateName; // Name of the state to create/assign blend tree to
        public string blendTreeName;
        public string blendType; // Simple1D, SimpleDirectional2D, FreeformDirectional2D, FreeformCartesian2D, Direct
        public string blendParameter; // Parameter for X-axis
        public string blendParameterY; // Parameter for Y-axis (2D blend trees only)
    }

    /// <summary>
    /// Parameters for modifying a blend tree
    /// </summary>
    [Serializable]
    public class ModifyBlendTreeParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string stateName; // State containing the blend tree
        public string operation; // "addChild", "removeChild", "modifyChild"
        public BlendTreeChildData childData; // Data for the child operation
        public int childIndex; // Index for remove/modify operations
    }

    /// <summary>
    /// Data for blend tree child operations
    /// </summary>
    [Serializable]
    public class BlendTreeChildData
    {
        public string motionAssetPath; // Path to animation clip
        public float threshold; // For 1D blend trees
        public Vector2Data position; // For 2D blend trees
        public float timeScale = 1.0f; // Speed multiplier
    }

    /// <summary>
    /// Result when creating/modifying a blend tree
    /// </summary>
    [Serializable]
    public class BlendTreeResult
    {
        public string stateName;
        public string blendTreeName;
        public int childCount;
        public string message;
    }

    // ==============================
    // Phase 1: Bulk Cleanup Parameters
    // ==============================

    /// <summary>
    /// Parameters for clearing all states and transitions from a layer
    /// </summary>
    [Serializable]
    public class ClearAnimatorLayerParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public bool keepParameters = true;
    }

    /// <summary>
    /// Parameters for clearing transitions from a state
    /// </summary>
    [Serializable]
    public class ClearStateTransitionsParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string stateName;
        public string direction = "both"; // outgoing, incoming, both
    }

    /// <summary>
    /// Result when clearing a layer
    /// </summary>
    [Serializable]
    public class ClearAnimatorLayerResult
    {
        public int statesRemoved;
        public int transitionsRemoved;
        public int subStateMachinesRemoved;
        public string message;
    }

    /// <summary>
    /// Result when clearing state transitions
    /// </summary>
    [Serializable]
    public class ClearStateTransitionsResult
    {
        public int transitionsRemoved;
        public string message;
    }

    // ==============================
    // Phase 2: Sub-State Machine Parameters
    // ==============================

    /// <summary>
    /// Parameters for creating a sub-state machine
    /// </summary>
    [Serializable]
    public class CreateSubStateMachineParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string name;
        public string parentStateMachine; // Optional: parent sub-state machine name
        public Vector2Data position;
    }

    /// <summary>
    /// Parameters for deleting a sub-state machine
    /// </summary>
    [Serializable]
    public class DeleteSubStateMachineParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string name;
    }

    /// <summary>
    /// Result when creating/deleting a sub-state machine
    /// </summary>
    [Serializable]
    public class SubStateMachineResult
    {
        public string name;
        public string message;
    }

    // ==============================
    // Phase 3: Animation Import Settings Parameters
    // ==============================

    /// <summary>
    /// Parameters for getting animation import settings
    /// </summary>
    [Serializable]
    public class GetAnimationImportParams
    {
        public string assetPath;
        public string clipName; // Optional: specific clip name
    }

    /// <summary>
    /// Parameters for setting animation import settings
    /// </summary>
    [Serializable]
    public class SetAnimationImportParams
    {
        public string assetPath;
        public string clipName; // Optional: specific clip name

        // Root motion settings
        public bool? lockRootRotation;
        public bool? lockRootHeightY;
        public bool? lockRootPositionXZ;
        public bool? keepOriginalOrientation;
        public bool? keepOriginalPositionY;
        public bool? keepOriginalPositionXZ;

        // Loop settings
        public bool? loopTime;
        public bool? loopPose;
        public float? cycleOffset;

        // Other settings
        public bool? mirror;
        public string additiveReferencePoseClip;
        public float? additiveReferencePoseTime;
    }

    /// <summary>
    /// Animation clip import settings
    /// </summary>
    [Serializable]
    public class AnimationClipImportSettings
    {
        public string clipName;
        public string takeName;
        public float startTime;
        public float stopTime;

        // Root motion settings
        public bool lockRootRotation;
        public bool lockRootHeightY;
        public bool lockRootPositionXZ;
        public bool keepOriginalOrientation;
        public bool keepOriginalPositionY;
        public bool keepOriginalPositionXZ;

        // Loop settings
        public bool loopTime;
        public bool loopPose;
        public float cycleOffset;

        // Other settings
        public bool mirror;
        public string additiveReferencePoseClip;
        public float additiveReferencePoseTime;

        // Mask settings
        public bool hasBodyMask;
        public bool hasTransformMask;
    }

    /// <summary>
    /// Result containing animation import settings
    /// </summary>
    [Serializable]
    public class AnimationImportSettingsResult
    {
        public string assetPath;
        public string modelName;
        public List<AnimationClipImportSettings> clips = new List<AnimationClipImportSettings>();
        public string message;
    }

    // ==============================
    // Phase 4: Organization Parameters
    // ==============================

    /// <summary>
    /// Parameters for setting default state
    /// </summary>
    [Serializable]
    public class SetDefaultStateParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string stateName;
        public string subStateMachine; // Optional: sub-state machine name
    }

    /// <summary>
    /// Parameters for getting blend tree details
    /// </summary>
    [Serializable]
    public class GetBlendTreeParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string stateName;
    }

    /// <summary>
    /// Detailed blend tree structure result
    /// </summary>
    [Serializable]
    public class BlendTreeDetailedResult
    {
        public string stateName;
        public string blendTreeName;
        public string blendType;
        public string blendParameter;
        public string blendParameterY;
        public float minThreshold;
        public float maxThreshold;
        public bool useAutomaticThresholds;
        public List<BlendTreeChildDetailedInfo> children = new List<BlendTreeChildDetailedInfo>();
        public string message;
    }

    /// <summary>
    /// Detailed blend tree child information
    /// </summary>
    [Serializable]
    public class BlendTreeChildDetailedInfo
    {
        public int index;
        public string motionName;
        public string motionAssetPath;
        public string motionType; // AnimationClip or BlendTree
        public float threshold;
        public Vector2Data position;
        public float timeScale;
        public float cycleOffset;
        public bool mirror;
        public BlendTreeDetailedResult nestedBlendTree; // For nested blend trees
    }

    /// <summary>
    /// Enhanced modify blend tree parameters
    /// </summary>
    [Serializable]
    public class ModifyBlendTreeEnhancedParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string stateName;
        public string operation; // addChild, removeChild, modifyChild, reorderChild, setThresholds, setBlendParameter
        public BlendTreeChildData childData;
        public int childIndex;
        public int newIndex; // For reorderChild
        public float? minThreshold; // For setThresholds
        public float? maxThreshold; // For setThresholds
        public string blendParameter; // For setBlendParameter
        public string blendParameterY; // For setBlendParameter
    }

    // ==============================
    // Phase 5: Entry Transition Parameters
    // ==============================

    /// <summary>
    /// Parameters for creating an entry transition
    /// </summary>
    [Serializable]
    public class CreateEntryTransitionParams
    {
        public string instanceId;
        public int layerIndex = 0;
        public string destinationState;
        public string subStateMachine; // Optional: target sub-state machine
        public List<ConditionOperation> conditions = new List<ConditionOperation>();
    }

    /// <summary>
    /// Result when creating an entry transition
    /// </summary>
    [Serializable]
    public class EntryTransitionResult
    {
        public string transitionId;
        public string destinationState;
        public int conditionCount;
        public string message;
    }
}
