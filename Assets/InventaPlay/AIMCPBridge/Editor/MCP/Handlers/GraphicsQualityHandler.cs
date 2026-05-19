using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    // =====================================================================
    // GetGraphicsSettingsHandler — get_graphics_settings
    // Reads project-wide GraphicsSettings (render pipeline, color space,
    // lightmap streaming, preloaded shaders).
    // =====================================================================
    public class GetGraphicsSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_graphics_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var result = new GraphicsSettingsResult
                {
                    colorSpace = PlayerSettings.colorSpace.ToString(),
                    lightmapStreamingEnabled = QualitySettings.streamingMipmapsActive,
                    lightmapStreamingPriority = 0,
                };

                var current = GraphicsSettings.currentRenderPipeline;
                if (current != null) result.currentRenderPipelineAssetPath = AssetDatabase.GetAssetPath(current);

                var defaultRp = GraphicsSettings.defaultRenderPipeline;
                if (defaultRp != null) result.defaultRenderPipelineAssetPath = AssetDatabase.GetAssetPath(defaultRp);

                // Always-included shaders (Graphics Settings UI)
                var graphicsSettingsAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("ProjectSettings/GraphicsSettings.asset");
                if (graphicsSettingsAsset != null)
                {
                    var so = new SerializedObject(graphicsSettingsAsset);
                    var alwaysIncluded = so.FindProperty("m_AlwaysIncludedShaders");
                    if (alwaysIncluded != null && alwaysIncluded.isArray)
                    {
                        for (int i = 0; i < alwaysIncluded.arraySize; i++)
                        {
                            var sh = alwaysIncluded.GetArrayElementAtIndex(i).objectReferenceValue as Shader;
                            if (sh != null) result.alwaysIncludedShaders.Add(sh.name);
                        }
                    }

                    var preloaded = so.FindProperty("m_PreloadedShaders");
                    if (preloaded != null && preloaded.isArray)
                    {
                        for (int i = 0; i < preloaded.arraySize; i++)
                        {
                            var sv = preloaded.GetArrayElementAtIndex(i).objectReferenceValue;
                            if (sv != null) result.preloadedShaders.Add(AssetDatabase.GetAssetPath(sv));
                        }
                    }

                    var lmStreaming = so.FindProperty("m_LightmapStreamingEnabled");
                    if (lmStreaming != null) result.lightmapStreamingEnabled = lmStreaming.boolValue;
                    var lmStreamingPri = so.FindProperty("m_LightmapStreamingPriority");
                    if (lmStreamingPri != null) result.lightmapStreamingPriority = lmStreamingPri.intValue;

                    var videoStrip = so.FindProperty("m_VideoShadersIncludeMode");
                    if (videoStrip != null) result.videoShaderStripping = videoStrip.enumDisplayNames[Mathf.Clamp(videoStrip.enumValueIndex, 0, videoStrip.enumDisplayNames.Length - 1)];

                    var lmEncoding = so.FindProperty("m_LightmapEncodingQuality");
                    if (lmEncoding != null) result.lightmapEncodingQuality = lmEncoding.intValue.ToString();
                }

                result.message = $"Render pipeline: {(current != null ? current.name : "Built-in")}; color space: {result.colorSpace}";
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // SetGraphicsSettingsHandler — set_graphics_settings
    // Writes project-wide GraphicsSettings. Color-space flips force a full
    // shader reimport and can take minutes on large projects.
    // =====================================================================
    public class SetGraphicsSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_graphics_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var p = ParseParameters<SetGraphicsSettingsParams>(request.parameters);
                var raw = request.parameters ?? string.Empty;
                var changes = new List<string>();

                if (JsonHasKey(raw, "colorSpace") && !string.IsNullOrEmpty(p.colorSpace))
                {
                    if (Enum.TryParse<ColorSpace>(p.colorSpace, true, out var cs))
                    {
                        PlayerSettings.colorSpace = cs;
                        changes.Add($"colorSpace={cs}");
                    }
                    else
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InvalidParameters,
                            $"colorSpace must be 'Linear' or 'Gamma', got '{p.colorSpace}'"));
                    }
                }

                if (JsonHasKey(raw, "defaultRenderPipelineAssetPath"))
                {
                    if (string.IsNullOrEmpty(p.defaultRenderPipelineAssetPath))
                    {
                        GraphicsSettings.defaultRenderPipeline = null;
                        changes.Add("defaultRenderPipeline=null (Built-in)");
                    }
                    else
                    {
                        var rp = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(p.defaultRenderPipelineAssetPath);
                        if (rp == null)
                        {
                            return Task.FromResult(ErrorResponse(request.id,
                                MCPAssetErrorCodes.AssetNotFound,
                                $"Render pipeline asset not found at {p.defaultRenderPipelineAssetPath}"));
                        }
                        GraphicsSettings.defaultRenderPipeline = rp;
                        changes.Add($"defaultRenderPipeline={rp.name}");
                    }
                }

                if (JsonHasKey(raw, "lightmapStreamingEnabled") || JsonHasKey(raw, "lightmapStreamingPriority"))
                {
                    var graphicsSettingsAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("ProjectSettings/GraphicsSettings.asset");
                    if (graphicsSettingsAsset != null)
                    {
                        var so = new SerializedObject(graphicsSettingsAsset);
                        if (JsonHasKey(raw, "lightmapStreamingEnabled"))
                        {
                            var prop = so.FindProperty("m_LightmapStreamingEnabled");
                            if (prop != null) { prop.boolValue = p.lightmapStreamingEnabled; changes.Add($"lightmapStreamingEnabled={p.lightmapStreamingEnabled}"); }
                        }
                        if (JsonHasKey(raw, "lightmapStreamingPriority"))
                        {
                            var prop = so.FindProperty("m_LightmapStreamingPriority");
                            if (prop != null) { prop.intValue = p.lightmapStreamingPriority; changes.Add($"lightmapStreamingPriority={p.lightmapStreamingPriority}"); }
                        }
                        so.ApplyModifiedProperties();
                    }
                }

                AssetDatabase.SaveAssets();

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = changes.Count == 0 ? "No changes applied" : "Applied: " + string.Join(", ", changes)
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // GetQualitySettingsHandler — get_quality_settings
    // Lists all quality levels and their per-level fields. Honors Unity's
    // SerializedObject on QualitySettings since most fields are only
    // accessible per-level via the asset.
    // =====================================================================
    public class GetQualitySettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_quality_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var result = new QualitySettingsResult
                {
                    currentLevel = QualitySettings.GetQualityLevel()
                };

                var names = QualitySettings.names;
                var original = QualitySettings.GetQualityLevel();

                // Iterate by switching active level (QualitySettings' static getters read from
                // the active level — there is no public indexed accessor).
                for (int i = 0; i < names.Length; i++)
                {
                    QualitySettings.SetQualityLevel(i, false);

                    var info = new QualityLevelInfo
                    {
                        index = i,
                        name = names[i],
                        vSyncCount = QualitySettings.vSyncCount,
                        antiAliasing = QualitySettings.antiAliasing,
                        shadows = QualitySettings.shadows.ToString(),
                        shadowResolution = QualitySettings.shadowResolution.ToString(),
                        shadowDistance = QualitySettings.shadowDistance,
                        shadowCascades = QualitySettings.shadowCascades,
                        lodBias = QualitySettings.lodBias,
                        maximumLODLevel = QualitySettings.maximumLODLevel,
                        globalTextureMipmapLimit = QualitySettings.globalTextureMipmapLimit,
                        anisotropicFiltering = QualitySettings.anisotropicFiltering.ToString(),
                        particleRaycastBudget = QualitySettings.particleRaycastBudget,
                        pixelLightCount = QualitySettings.pixelLightCount,
                        skinWeights = QualitySettings.skinWeights.ToString(),
                        realtimeReflectionProbes = QualitySettings.realtimeReflectionProbes,
                        asyncUploadTimeSlice = QualitySettings.asyncUploadTimeSlice,
                        asyncUploadBufferSize = QualitySettings.asyncUploadBufferSize,
                    };

                    var rp = QualitySettings.GetRenderPipelineAssetAt(i);
                    if (rp != null) info.renderPipelineAssetPath = AssetDatabase.GetAssetPath(rp);

                    result.levels.Add(info);
                }

                QualitySettings.SetQualityLevel(original, false);
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // SetQualitySettingsHandler — set_quality_settings
    // Patches one quality level by index. Switches to that level, writes via
    // the static setters (which write to the active level), then restores.
    // =====================================================================
    public class SetQualitySettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_quality_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var p = ParseParameters<SetQualitySettingsParams>(request.parameters);
                var raw = request.parameters ?? string.Empty;
                var changes = new List<string>();

                int target = p.index >= 0 ? p.index : QualitySettings.GetQualityLevel();
                if (target < 0 || target >= QualitySettings.names.Length)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPProjectSettingsErrorCodes.QualityLevelOutOfRange,
                        $"Quality level {target} out of range (0–{QualitySettings.names.Length - 1})"));
                }

                int original = QualitySettings.GetQualityLevel();
                QualitySettings.SetQualityLevel(target, false);

                try
                {
                    if (JsonHasKey(raw, "vSyncCount")) { QualitySettings.vSyncCount = p.vSyncCount; changes.Add($"vSyncCount={p.vSyncCount}"); }
                    if (JsonHasKey(raw, "antiAliasing")) { QualitySettings.antiAliasing = p.antiAliasing; changes.Add($"antiAliasing={p.antiAliasing}"); }
                    if (JsonHasKey(raw, "shadows") && Enum.TryParse<ShadowQuality>(p.shadows, true, out var sq)) { QualitySettings.shadows = sq; changes.Add($"shadows={sq}"); }
                    if (JsonHasKey(raw, "shadowResolution") && Enum.TryParse<ShadowResolution>(p.shadowResolution, true, out var sr)) { QualitySettings.shadowResolution = sr; changes.Add($"shadowResolution={sr}"); }
                    if (JsonHasKey(raw, "shadowDistance")) { QualitySettings.shadowDistance = p.shadowDistance; changes.Add($"shadowDistance={p.shadowDistance}"); }
                    if (JsonHasKey(raw, "shadowCascades")) { QualitySettings.shadowCascades = p.shadowCascades; changes.Add($"shadowCascades={p.shadowCascades}"); }
                    if (JsonHasKey(raw, "lodBias")) { QualitySettings.lodBias = p.lodBias; changes.Add($"lodBias={p.lodBias}"); }
                    if (JsonHasKey(raw, "maximumLODLevel")) { QualitySettings.maximumLODLevel = p.maximumLODLevel; changes.Add($"maximumLODLevel={p.maximumLODLevel}"); }
                    if (JsonHasKey(raw, "globalTextureMipmapLimit")) { QualitySettings.globalTextureMipmapLimit = p.globalTextureMipmapLimit; changes.Add($"globalTextureMipmapLimit={p.globalTextureMipmapLimit}"); }
                    if (JsonHasKey(raw, "anisotropicFiltering") && Enum.TryParse<AnisotropicFiltering>(p.anisotropicFiltering, true, out var af)) { QualitySettings.anisotropicFiltering = af; changes.Add($"anisotropicFiltering={af}"); }
                    if (JsonHasKey(raw, "particleRaycastBudget")) { QualitySettings.particleRaycastBudget = p.particleRaycastBudget; changes.Add($"particleRaycastBudget={p.particleRaycastBudget}"); }
                    if (JsonHasKey(raw, "pixelLightCount")) { QualitySettings.pixelLightCount = p.pixelLightCount; changes.Add($"pixelLightCount={p.pixelLightCount}"); }
                    if (JsonHasKey(raw, "skinWeights") && Enum.TryParse<SkinWeights>(p.skinWeights, true, out var sw)) { QualitySettings.skinWeights = sw; changes.Add($"skinWeights={sw}"); }

                    if (JsonHasKey(raw, "renderPipelineAssetPath"))
                    {
                        RenderPipelineAsset rp = null;
                        if (!string.IsNullOrEmpty(p.renderPipelineAssetPath))
                            rp = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(p.renderPipelineAssetPath);
                        QualitySettings.renderPipeline = rp;
                        changes.Add($"renderPipeline={(rp != null ? rp.name : "null")}");
                    }
                }
                finally
                {
                    QualitySettings.SetQualityLevel(original, false);
                }

                var result = new QualityLevelResult
                {
                    index = target,
                    name = QualitySettings.names[target],
                    message = changes.Count == 0 ? "No changes applied" : "Applied: " + string.Join(", ", changes)
                };
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // GetQualityLevelHandler — get_quality_level
    // =====================================================================
    public class GetQualityLevelHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_quality_level";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                int level = QualitySettings.GetQualityLevel();
                var result = new QualityLevelResult
                {
                    index = level,
                    name = QualitySettings.names[level],
                    message = $"Current quality level {level}: {QualitySettings.names[level]}"
                };
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // SetQualityLevelHandler — set_quality_level
    // =====================================================================
    public class SetQualityLevelHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_quality_level";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var p = ParseParameters<SetQualityLevelParams>(request.parameters);
                if (p.index < 0 || p.index >= QualitySettings.names.Length)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPProjectSettingsErrorCodes.QualityLevelOutOfRange,
                        $"Quality level {p.index} out of range (0–{QualitySettings.names.Length - 1})"));
                }
                QualitySettings.SetQualityLevel(p.index, p.applyExpensiveChanges);
                var result = new QualityLevelResult
                {
                    index = p.index,
                    name = QualitySettings.names[p.index],
                    message = $"Set quality level to {p.index} ({QualitySettings.names[p.index]})"
                };
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
