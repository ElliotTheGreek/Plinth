using System;
using System.Collections.Generic;

namespace InventaPlay.MCP
{
    // ==============================
    // Project-wide Settings DTOs
    // Graphics, Quality, Environment, Lightmaps,
    // URP Renderer Data, Build, PlayerSettings, XR.
    // ==============================

    #region Graphics Settings

    [Serializable]
    public class GetGraphicsSettingsParams { }

    [Serializable]
    public class GraphicsSettingsResult
    {
        public string currentRenderPipelineAssetPath;
        public string defaultRenderPipelineAssetPath;
        public string colorSpace; // Linear | Gamma (mirror of PlayerSettings.colorSpace)
        public bool lightmapStreamingEnabled;
        public int lightmapStreamingPriority;
        public string videoShaderStripping;
        public string lightmapEncodingQuality;
        public List<string> alwaysIncludedShaders = new List<string>();
        public List<string> preloadedShaders = new List<string>();
        public string message;
    }

    [Serializable]
    public class SetGraphicsSettingsParams
    {
        public string defaultRenderPipelineAssetPath;
        public string colorSpace; // "Linear" | "Gamma" (triggers full reimport!)
        public bool lightmapStreamingEnabled;
        public int lightmapStreamingPriority;
    }

    #endregion

    #region Quality Settings

    [Serializable]
    public class GetQualitySettingsParams { }

    [Serializable]
    public class QualitySettingsResult
    {
        public int currentLevel;
        public List<QualityLevelInfo> levels = new List<QualityLevelInfo>();
    }

    [Serializable]
    public class QualityLevelInfo
    {
        public int index;
        public string name;
        public int vSyncCount;
        public int antiAliasing;
        public string shadows;              // ShadowQuality enum name
        public string shadowResolution;     // ShadowResolution enum name
        public float shadowDistance;
        public int shadowCascades;
        public float lodBias;
        public int maximumLODLevel;
        public int globalTextureMipmapLimit;
        public string anisotropicFiltering; // AnisotropicFiltering enum name
        public int particleRaycastBudget;
        public int pixelLightCount;
        public string skinWeights;          // SkinWeights enum name
        public bool realtimeReflectionProbes;
        public int asyncUploadTimeSlice;
        public int asyncUploadBufferSize;
        public string renderPipelineAssetPath;
    }

    [Serializable]
    public class SetQualitySettingsParams
    {
        public int index = -1;              // -1 = current level
        public int vSyncCount = -1;
        public int antiAliasing = -1;
        public string shadows;
        public string shadowResolution;
        public float shadowDistance = -1f;
        public int shadowCascades = -1;
        public float lodBias = -1f;
        public int maximumLODLevel = -1;
        public int globalTextureMipmapLimit = -1;
        public string anisotropicFiltering;
        public int particleRaycastBudget = -1;
        public int pixelLightCount = -1;
        public string skinWeights;
        public string renderPipelineAssetPath;
    }

    [Serializable]
    public class SetQualityLevelParams
    {
        public int index = -1;
        public bool applyExpensiveChanges = true;
    }

    [Serializable]
    public class QualityLevelResult
    {
        public int index;
        public string name;
        public string message;
    }

    #endregion

    #region Environment / Lighting Settings

    [Serializable]
    public class GetEnvironmentSettingsParams { }

    [Serializable]
    public class EnvironmentSettingsResult
    {
        public string skyboxMaterialPath;
        public string sunSourceName;
        public string sunSourceInstanceId;

        public string ambientMode;          // AmbientMode enum name
        public ColorData ambientLight;
        public ColorData ambientSkyColor;
        public ColorData ambientEquatorColor;
        public ColorData ambientGroundColor;
        public float ambientIntensity;

        public string defaultReflectionMode;
        public string customReflectionPath;
        public int defaultReflectionResolution;
        public float reflectionIntensity;
        public int reflectionBounces;

        public bool fogEnabled;
        public string fogMode;
        public ColorData fogColor;
        public float fogDensity;
        public float fogStartDistance;
        public float fogEndDistance;

        public float haloStrength;
        public float flareStrength;
        public float flareFadeSpeed;
    }

    [Serializable]
    public class SetEnvironmentSettingsParams
    {
        public string skyboxMaterialPath;
        public string sunSourceInstanceId;

        public string ambientMode;
        public ColorData ambientLight;
        public ColorData ambientSkyColor;
        public ColorData ambientEquatorColor;
        public ColorData ambientGroundColor;
        public float ambientIntensity = -1f;

        public string defaultReflectionMode;
        public string customReflectionPath;
        public int defaultReflectionResolution = -1;
        public float reflectionIntensity = -1f;
        public int reflectionBounces = -1;

        public bool fogEnabled;
        public string fogMode;
        public ColorData fogColor;
        public float fogDensity = -1f;
        public float fogStartDistance = float.NaN;
        public float fogEndDistance = float.NaN;
    }

    #endregion

    #region Lightmap Settings

    [Serializable]
    public class GetLightmapSettingsParams { }

    [Serializable]
    public class LightmapSettingsResult
    {
        public string lightmapper;          // ProgressiveCPU | ProgressiveGPU | Enlighten
        public string mixedLightingMode;
        public int maxLightmapSize;
        public bool compressLightmaps;
        public string lightmapsMode;
        public int directSamples;
        public int indirectSamples;
        public int environmentSamples;
        public int bounces;
        public string filteringMode;        // None | Auto | Advanced
        public string denoiserTypeDirect;
        public string denoiserTypeIndirect;
        public string denoiserTypeAO;
        public bool prioritizeView;
        public int currentLightmapCount;
        public long estimatedLightmapVramBytes;
        public bool isBakingInProgress;
        public string message;
    }

    [Serializable]
    public class SetLightmapSettingsParams
    {
        public string lightmapper;
        public string mixedLightingMode;
        public int maxLightmapSize = -1;
        public bool compressLightmaps;
        public int directSamples = -1;
        public int indirectSamples = -1;
        public int environmentSamples = -1;
        public int bounces = -1;
        public bool prioritizeView;
    }

    [Serializable]
    public class BakeLightmapsParams
    {
        public bool asyncBake = true;
    }

    [Serializable]
    public class BakeLightmapsResult
    {
        public string status; // started | running | completed | cancelled | failed
        public float progress;
        public string message;
    }

    #endregion

    #region URP Renderer Data (extended)

    [Serializable]
    public class GetURPRendererDataParams
    {
        public string rendererDataPath;
    }

    [Serializable]
    public class URPRendererDataResult
    {
        public string rendererDataPath;
        public string rendererName;
        public string rendererTypeName;
        public string renderingPath;        // Forward | ForwardPlus | Deferred (URP 12+)
        public string depthPrimingMode;     // Disabled | Auto | Forced
        public string intermediateTextureMode; // Auto | Always
        public int opaqueLayerMask;
        public int transparentLayerMask;
        public string defaultStencilState;
        public string postProcessDataPath;
        public bool accurateGbufferNormals;
        public bool useNativeRenderPass;
        public List<URPRendererFeatureDetail> rendererFeatures = new List<URPRendererFeatureDetail>();
    }

    [Serializable]
    public class URPRendererFeatureDetail
    {
        public int index;
        public string name;
        public string typeName;
        public string fullTypeName;
        public bool isActive;
        public List<URPRendererFeatureProperty> properties = new List<URPRendererFeatureProperty>();
    }

    [Serializable]
    public class URPRendererFeatureProperty
    {
        public string name;
        public string type;                 // Bool | Int | Float | String | Color | Enum | ObjectReference | Generic
        public string value;                // stringified value; for object refs we use the asset path
    }

    [Serializable]
    public class SetURPRendererDataParams
    {
        public string rendererDataPath;
        public string renderingPath;
        public string depthPrimingMode;
        public string intermediateTextureMode;
        public int opaqueLayerMask = int.MinValue;
        public int transparentLayerMask = int.MinValue;
        public bool accurateGbufferNormals;
        public bool useNativeRenderPass;
    }

    [Serializable]
    public class AddURPRendererFeatureParams
    {
        public string rendererDataPath;
        public string featureType;          // short name (e.g. "ScreenSpaceAmbientOcclusion") or full name
        public string featureName;          // optional display name for the sub-asset
    }

    [Serializable]
    public class RemoveURPRendererFeatureParams
    {
        public string rendererDataPath;
        public int featureIndex = -1;
        public string featureName;
    }

    [Serializable]
    public class SetURPRendererFeatureParams
    {
        public string rendererDataPath;
        public int featureIndex = -1;
        public string featureName;
        public string setActive;            // "true" | "false" | null/empty = no change
        public List<URPRendererFeaturePropertyValue> properties = new List<URPRendererFeaturePropertyValue>();
    }

    [Serializable]
    public class URPRendererFeaturePropertyValue
    {
        public string name;
        public string type;                 // bool | int | float | string | enum | color | objectPath
        public string value;
    }

    [Serializable]
    public class URPRendererFeatureResult
    {
        public int index;
        public string name;
        public string typeName;
        public string message;
    }

    #endregion

    #region Build Settings

    [Serializable]
    public class GetBuildSettingsParams { }

    [Serializable]
    public class BuildSettingsResult
    {
        public string activeBuildTarget;
        public string activeBuildTargetGroup;
        public List<BuildSceneEntry> scenes = new List<BuildSceneEntry>();
        public string activeDefineSymbols;
        public string developmentBuild;     // bool, but keep string for enum-like flexibility
        public bool autoConnectProfiler;
        public bool scriptDebugging;
    }

    [Serializable]
    public class BuildSceneEntry
    {
        public string path;
        public string guid;
        public bool enabled;
    }

    [Serializable]
    public class SetBuildScenesParams
    {
        public List<BuildSceneEntry> scenes = new List<BuildSceneEntry>();
        public string mode = "replace";     // replace | append
    }

    [Serializable]
    public class SwitchBuildTargetParams
    {
        public string target;               // BuildTarget enum name (e.g. "WebGL", "StandaloneWindows64")
        public string group;                // BuildTargetGroup enum name; inferred if empty
    }

    [Serializable]
    public class BuildTargetResult
    {
        public string activeBuildTarget;
        public string activeBuildTargetGroup;
        public string message;
    }

    [Serializable]
    public class GetDefineSymbolsParams
    {
        public string group;                // BuildTargetGroup name; defaults to active
    }

    [Serializable]
    public class SetDefineSymbolsParams
    {
        public string group;
        public List<string> symbols = new List<string>();
        public string mode = "replace";     // replace | add | remove
    }

    [Serializable]
    public class DefineSymbolsResult
    {
        public string group;
        public List<string> symbols = new List<string>();
        public string message;
    }

    #endregion

    #region Player Settings (common + WebGL)

    [Serializable]
    public class GetPlayerSettingsParams
    {
        public string group;                // Standalone | WebGL | Android | iOS; defaults to active
    }

    [Serializable]
    public class PlayerSettingsResult
    {
        public string group;
        public string productName;
        public string companyName;
        public string bundleVersion;
        public string colorSpace;
        public string activeInputHandling;
        public string scriptingBackend;     // per group
        public string apiCompatibilityLevel;
        public bool useIncrementalGC;
        public string managedStrippingLevel;
        public bool stripEngineCode;
        public bool showSplashScreen;
        public bool runInBackground;
        public int defaultScreenWidth;
        public int defaultScreenHeight;
        public string fullScreenMode;
        public bool virtualRealitySupportedLegacy; // legacy XR flag (pre-XR-management)
    }

    [Serializable]
    public class SetPlayerSettingsParams
    {
        public string group;
        public string productName;
        public string companyName;
        public string bundleVersion;
        public string colorSpace;
        public string scriptingBackend;
        public string apiCompatibilityLevel;
        public bool useIncrementalGC;
        public string managedStrippingLevel;
        public bool stripEngineCode;
        public bool runInBackground;
        public bool showSplashScreen;
    }

    [Serializable]
    public class GetWebGLSettingsParams { }

    [Serializable]
    public class WebGLSettingsResult
    {
        public int memorySize;              // legacy (may be 0 on new versions)
        public int initialMemorySize;
        public int maximumMemorySize;
        public string memoryGrowthMode;
        public string linkerTarget;         // Asm | Wasm
        public string compressionFormat;    // Disabled | Brotli | Gzip
        public bool decompressionFallback;
        public string exceptionSupport;
        public bool dataCaching;
        public string template;
        public bool threadsSupport;
        public bool debugSymbols;
        public bool nameFilesAsHashes;
        public string powerPreference;
        public bool wasm2023;
        public bool wasmStreaming;
    }

    [Serializable]
    public class SetWebGLSettingsParams
    {
        public int memorySize = -1;
        public int initialMemorySize = -1;
        public int maximumMemorySize = -1;
        public string memoryGrowthMode;
        public string linkerTarget;
        public string compressionFormat;
        public bool decompressionFallback;
        public string exceptionSupport;
        public bool dataCaching;
        public string template;
        public bool threadsSupport;
        public bool debugSymbols;
        public bool nameFilesAsHashes;
        public string powerPreference;
    }

    #endregion

    #region XR / OpenXR

    [Serializable]
    public class GetXRSettingsParams
    {
        public string group;                // Standalone | Android | WebGL; defaults to active
    }

    [Serializable]
    public class XRSettingsResult
    {
        public string group;
        public bool xrManagementInstalled;
        public bool openxrInstalled;
        public bool initializeXROnStartup;
        public List<XRLoaderInfo> enabledLoaders = new List<XRLoaderInfo>();
        public List<XRLoaderInfo> availableLoaders = new List<XRLoaderInfo>();
        public string openxrRenderMode;
        public string openxrDepthSubmissionMode;
        public List<XROpenXRFeatureInfo> openxrFeatures = new List<XROpenXRFeatureInfo>();
        public List<string> enabledInteractionProfiles = new List<string>();
        public string message;
    }

    [Serializable]
    public class XRLoaderInfo
    {
        public string typeName;
        public string fullTypeName;
        public bool enabled;
    }

    [Serializable]
    public class XROpenXRFeatureInfo
    {
        public string featureId;
        public string name;
        public bool enabled;
        public bool required;
        public string company;
    }

    [Serializable]
    public class SetXRSettingsParams
    {
        public string group;
        public bool initializeXROnStartup;
        public List<string> enabledLoaders = new List<string>();
        public string openxrRenderMode;
        public List<string> enabledOpenXRFeatures = new List<string>();
    }

    [Serializable]
    public class ListXRLoadersParams
    {
        public string group;
    }

    [Serializable]
    public class ListXRLoadersResult
    {
        public string group;
        public bool xrManagementInstalled;
        public List<XRLoaderInfo> loaders = new List<XRLoaderInfo>();
        public string message;
    }

    #endregion

    #region Extended Error Codes (project settings)

    public static class MCPProjectSettingsErrorCodes
    {
        public const string XRNotInstalled = "XR_NOT_INSTALLED";
        public const string OpenXRNotInstalled = "OPENXR_NOT_INSTALLED";
        public const string QualityLevelOutOfRange = "QUALITY_LEVEL_OUT_OF_RANGE";
        public const string InvalidBuildTarget = "INVALID_BUILD_TARGET";
        public const string RendererFeatureNotFound = "RENDERER_FEATURE_NOT_FOUND";
        public const string RendererFeatureTypeUnknown = "RENDERER_FEATURE_TYPE_UNKNOWN";
    }

    #endregion
}
