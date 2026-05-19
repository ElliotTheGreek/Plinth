using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    // =====================================================================
    // GetEnvironmentSettingsHandler — get_environment_settings
    // Reads active-scene RenderSettings: skybox, ambient, reflection, fog.
    // =====================================================================
    public class GetEnvironmentSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_environment_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var r = new EnvironmentSettingsResult
                {
                    skyboxMaterialPath = RenderSettings.skybox != null ? AssetDatabase.GetAssetPath(RenderSettings.skybox) : null,
                    sunSourceName = RenderSettings.sun != null ? RenderSettings.sun.name : null,
                    sunSourceInstanceId = RenderSettings.sun != null ? RenderSettings.sun.gameObject.GetInstanceID().ToString() : null,

                    ambientMode = RenderSettings.ambientMode.ToString(),
                    ambientLight = new ColorData(RenderSettings.ambientLight),
                    ambientSkyColor = new ColorData(RenderSettings.ambientSkyColor),
                    ambientEquatorColor = new ColorData(RenderSettings.ambientEquatorColor),
                    ambientGroundColor = new ColorData(RenderSettings.ambientGroundColor),
                    ambientIntensity = RenderSettings.ambientIntensity,

                    defaultReflectionMode = RenderSettings.defaultReflectionMode.ToString(),
                    customReflectionPath = GetCustomReflectionPath(),
                    defaultReflectionResolution = RenderSettings.defaultReflectionResolution,
                    reflectionIntensity = RenderSettings.reflectionIntensity,
                    reflectionBounces = RenderSettings.reflectionBounces,

                    fogEnabled = RenderSettings.fog,
                    fogMode = RenderSettings.fogMode.ToString(),
                    fogColor = new ColorData(RenderSettings.fogColor),
                    fogDensity = RenderSettings.fogDensity,
                    fogStartDistance = RenderSettings.fogStartDistance,
                    fogEndDistance = RenderSettings.fogEndDistance,

                    haloStrength = RenderSettings.haloStrength,
                    flareStrength = RenderSettings.flareStrength,
                    flareFadeSpeed = RenderSettings.flareFadeSpeed,
                };

                return Task.FromResult(SuccessResponse(request.id, r));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private static string GetCustomReflectionPath()
        {
            try
            {
                // URP 12+ uses customReflectionTexture (Texture), older uses customReflection (Cubemap).
                var tex = RenderSettings.customReflectionTexture;
                if (tex != null) return AssetDatabase.GetAssetPath(tex);
            }
            catch { /* property may not exist in older URP */ }
            return null;
        }
    }

    // =====================================================================
    // SetEnvironmentSettingsHandler — set_environment_settings
    // Writes RenderSettings on the active scene. Marks the scene dirty and
    // calls DynamicGI.UpdateEnvironment() so skybox ambient propagates.
    // =====================================================================
    public class SetEnvironmentSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_environment_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var p = ParseParameters<SetEnvironmentSettingsParams>(request.parameters);
                var raw = request.parameters ?? string.Empty;
                var changes = new List<string>();

                if (JsonHasKey(raw, "skyboxMaterialPath"))
                {
                    if (string.IsNullOrEmpty(p.skyboxMaterialPath))
                    {
                        RenderSettings.skybox = null;
                        changes.Add("skybox=null");
                    }
                    else
                    {
                        var mat = AssetDatabase.LoadAssetAtPath<Material>(p.skyboxMaterialPath);
                        if (mat == null)
                        {
                            return Task.FromResult(ErrorResponse(request.id,
                                MCPAssetErrorCodes.AssetNotFound,
                                $"Skybox material not found at {p.skyboxMaterialPath}"));
                        }
                        RenderSettings.skybox = mat;
                        changes.Add($"skybox={mat.name}");
                    }
                }

                if (JsonHasKey(raw, "sunSourceInstanceId"))
                {
                    if (string.IsNullOrEmpty(p.sunSourceInstanceId))
                    {
                        RenderSettings.sun = null;
                        changes.Add("sun=null");
                    }
                    else if (int.TryParse(p.sunSourceInstanceId, out var id))
                    {
                        var obj = EditorUtility.InstanceIDToObject(id) as GameObject;
                        var light = obj != null ? obj.GetComponent<Light>() : null;
                        if (light == null)
                        {
                            return Task.FromResult(ErrorResponse(request.id,
                                MCPErrorCodes.GameObjectNotFound,
                                $"No Light component on instance {p.sunSourceInstanceId}"));
                        }
                        RenderSettings.sun = light;
                        changes.Add($"sun={light.name}");
                    }
                }

                if (JsonHasKey(raw, "ambientMode") && !string.IsNullOrEmpty(p.ambientMode)
                    && Enum.TryParse<AmbientMode>(p.ambientMode, true, out var am))
                {
                    RenderSettings.ambientMode = am;
                    changes.Add($"ambientMode={am}");
                }

                if (JsonHasKey(raw, "ambientLight") && p.ambientLight != null) { RenderSettings.ambientLight = p.ambientLight.ToColor(); changes.Add("ambientLight"); }
                if (JsonHasKey(raw, "ambientSkyColor") && p.ambientSkyColor != null) { RenderSettings.ambientSkyColor = p.ambientSkyColor.ToColor(); changes.Add("ambientSkyColor"); }
                if (JsonHasKey(raw, "ambientEquatorColor") && p.ambientEquatorColor != null) { RenderSettings.ambientEquatorColor = p.ambientEquatorColor.ToColor(); changes.Add("ambientEquatorColor"); }
                if (JsonHasKey(raw, "ambientGroundColor") && p.ambientGroundColor != null) { RenderSettings.ambientGroundColor = p.ambientGroundColor.ToColor(); changes.Add("ambientGroundColor"); }
                if (JsonHasKey(raw, "ambientIntensity") && p.ambientIntensity >= 0f) { RenderSettings.ambientIntensity = p.ambientIntensity; changes.Add($"ambientIntensity={p.ambientIntensity}"); }

                if (JsonHasKey(raw, "defaultReflectionMode") && !string.IsNullOrEmpty(p.defaultReflectionMode)
                    && Enum.TryParse<DefaultReflectionMode>(p.defaultReflectionMode, true, out var dr))
                {
                    RenderSettings.defaultReflectionMode = dr;
                    changes.Add($"defaultReflectionMode={dr}");
                }

                if (JsonHasKey(raw, "customReflectionPath"))
                {
                    try
                    {
                        if (string.IsNullOrEmpty(p.customReflectionPath))
                        {
                            RenderSettings.customReflectionTexture = null;
                            changes.Add("customReflectionTexture=null");
                        }
                        else
                        {
                            var tex = AssetDatabase.LoadAssetAtPath<Texture>(p.customReflectionPath);
                            if (tex == null)
                            {
                                return Task.FromResult(ErrorResponse(request.id,
                                    MCPAssetErrorCodes.AssetNotFound,
                                    $"Reflection texture not found at {p.customReflectionPath}"));
                            }
                            RenderSettings.customReflectionTexture = tex;
                            changes.Add($"customReflectionTexture={tex.name}");
                        }
                    }
                    catch (Exception rex)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InternalError,
                            $"Failed to set customReflectionTexture: {rex.Message}"));
                    }
                }

                if (JsonHasKey(raw, "defaultReflectionResolution") && p.defaultReflectionResolution > 0) { RenderSettings.defaultReflectionResolution = p.defaultReflectionResolution; changes.Add($"defaultReflectionResolution={p.defaultReflectionResolution}"); }
                if (JsonHasKey(raw, "reflectionIntensity") && p.reflectionIntensity >= 0f) { RenderSettings.reflectionIntensity = p.reflectionIntensity; changes.Add($"reflectionIntensity={p.reflectionIntensity}"); }
                if (JsonHasKey(raw, "reflectionBounces") && p.reflectionBounces > 0) { RenderSettings.reflectionBounces = p.reflectionBounces; changes.Add($"reflectionBounces={p.reflectionBounces}"); }

                if (JsonHasKey(raw, "fogEnabled")) { RenderSettings.fog = p.fogEnabled; changes.Add($"fog={p.fogEnabled}"); }
                if (JsonHasKey(raw, "fogMode") && !string.IsNullOrEmpty(p.fogMode) && Enum.TryParse<FogMode>(p.fogMode, true, out var fm)) { RenderSettings.fogMode = fm; changes.Add($"fogMode={fm}"); }
                if (JsonHasKey(raw, "fogColor") && p.fogColor != null) { RenderSettings.fogColor = p.fogColor.ToColor(); changes.Add("fogColor"); }
                if (JsonHasKey(raw, "fogDensity") && p.fogDensity >= 0f) { RenderSettings.fogDensity = p.fogDensity; changes.Add($"fogDensity={p.fogDensity}"); }
                if (JsonHasKey(raw, "fogStartDistance") && !float.IsNaN(p.fogStartDistance)) { RenderSettings.fogStartDistance = p.fogStartDistance; changes.Add($"fogStartDistance={p.fogStartDistance}"); }
                if (JsonHasKey(raw, "fogEndDistance") && !float.IsNaN(p.fogEndDistance)) { RenderSettings.fogEndDistance = p.fogEndDistance; changes.Add($"fogEndDistance={p.fogEndDistance}"); }

                if (changes.Count > 0)
                {
                    DynamicGI.UpdateEnvironment();
                    EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                }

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
    // GetLightmapSettingsHandler — get_lightmap_settings
    // Reads LightmapEditorSettings (static class; reflection-only in
    // older Unity versions) + current lightmap data.
    // =====================================================================
    public class GetLightmapSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_lightmap_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var r = new LightmapSettingsResult
                {
                    currentLightmapCount = LightmapSettings.lightmaps != null ? LightmapSettings.lightmaps.Length : 0,
                    isBakingInProgress = Lightmapping.isRunning,
                    lightmapsMode = LightmapSettings.lightmapsMode.ToString(),
                };

                long vram = 0;
                if (LightmapSettings.lightmaps != null)
                {
                    foreach (var lm in LightmapSettings.lightmaps)
                    {
                        if (lm != null && lm.lightmapColor != null)
                            vram += TextureAuditHandler.EstimateTextureVram(lm.lightmapColor);
                    }
                }
                r.estimatedLightmapVramBytes = vram;

                // Most LightmapEditorSettings fields are static properties; read via reflection
                // so we don't hard-bind to a specific Unity version.
                var lmeType = typeof(LightmapEditorSettings);
                r.lightmapper = GetStaticEnumName(lmeType, "lightmapper");
                r.mixedLightingMode = GetStaticEnumName(lmeType, "mixedBakeMode");
                r.maxLightmapSize = GetStaticInt(lmeType, "maxAtlasSize");
                r.compressLightmaps = GetStaticBool(lmeType, "textureCompression");
                r.directSamples = GetStaticInt(lmeType, "directSampleCount");
                r.indirectSamples = GetStaticInt(lmeType, "indirectSampleCount");
                r.environmentSamples = GetStaticInt(lmeType, "environmentSampleCount");
                r.bounces = GetStaticInt(lmeType, "bounces");
                r.filteringMode = GetStaticEnumName(lmeType, "filteringMode");
                r.denoiserTypeDirect = GetStaticEnumName(lmeType, "denoiserTypeDirect");
                r.denoiserTypeIndirect = GetStaticEnumName(lmeType, "denoiserTypeIndirect");
                r.denoiserTypeAO = GetStaticEnumName(lmeType, "denoiserTypeAO");
                r.prioritizeView = GetStaticBool(lmeType, "prioritizeView");

                r.message = $"{r.currentLightmapCount} lightmap(s); lightmapper={r.lightmapper}; bakeInProgress={r.isBakingInProgress}";
                return Task.FromResult(SuccessResponse(request.id, r));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private static int GetStaticInt(Type t, string name)
        {
            try
            {
                var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
                if (p != null) { var v = p.GetValue(null); if (v is int i) return i; }
            }
            catch { }
            return 0;
        }

        private static bool GetStaticBool(Type t, string name)
        {
            try
            {
                var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
                if (p != null) { var v = p.GetValue(null); if (v is bool b) return b; }
            }
            catch { }
            return false;
        }

        private static string GetStaticEnumName(Type t, string name)
        {
            try
            {
                var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
                if (p != null) { var v = p.GetValue(null); return v != null ? v.ToString() : null; }
            }
            catch { }
            return null;
        }
    }

    // =====================================================================
    // SetLightmapSettingsHandler — set_lightmap_settings
    // =====================================================================
    public class SetLightmapSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_lightmap_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var p = ParseParameters<SetLightmapSettingsParams>(request.parameters);
                var raw = request.parameters ?? string.Empty;
                var changes = new List<string>();
                var lmeType = typeof(LightmapEditorSettings);

                if (JsonHasKey(raw, "lightmapper") && !string.IsNullOrEmpty(p.lightmapper))
                {
                    if (TrySetStaticEnum(lmeType, "lightmapper", p.lightmapper)) changes.Add($"lightmapper={p.lightmapper}");
                }
                if (JsonHasKey(raw, "mixedLightingMode") && !string.IsNullOrEmpty(p.mixedLightingMode))
                {
                    if (TrySetStaticEnum(lmeType, "mixedBakeMode", p.mixedLightingMode)) changes.Add($"mixedLightingMode={p.mixedLightingMode}");
                }
                if (JsonHasKey(raw, "maxLightmapSize") && p.maxLightmapSize > 0)
                {
                    if (TrySetStaticInt(lmeType, "maxAtlasSize", p.maxLightmapSize)) changes.Add($"maxLightmapSize={p.maxLightmapSize}");
                }
                if (JsonHasKey(raw, "compressLightmaps"))
                {
                    if (TrySetStaticBool(lmeType, "textureCompression", p.compressLightmaps)) changes.Add($"compressLightmaps={p.compressLightmaps}");
                }
                if (JsonHasKey(raw, "directSamples") && p.directSamples > 0)
                {
                    if (TrySetStaticInt(lmeType, "directSampleCount", p.directSamples)) changes.Add($"directSamples={p.directSamples}");
                }
                if (JsonHasKey(raw, "indirectSamples") && p.indirectSamples > 0)
                {
                    if (TrySetStaticInt(lmeType, "indirectSampleCount", p.indirectSamples)) changes.Add($"indirectSamples={p.indirectSamples}");
                }
                if (JsonHasKey(raw, "environmentSamples") && p.environmentSamples > 0)
                {
                    if (TrySetStaticInt(lmeType, "environmentSampleCount", p.environmentSamples)) changes.Add($"environmentSamples={p.environmentSamples}");
                }
                if (JsonHasKey(raw, "bounces") && p.bounces >= 0)
                {
                    if (TrySetStaticInt(lmeType, "bounces", p.bounces)) changes.Add($"bounces={p.bounces}");
                }
                if (JsonHasKey(raw, "prioritizeView"))
                {
                    if (TrySetStaticBool(lmeType, "prioritizeView", p.prioritizeView)) changes.Add($"prioritizeView={p.prioritizeView}");
                }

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

        private static bool TrySetStaticInt(Type t, string name, int value)
        {
            var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
            if (p == null || !p.CanWrite) return false;
            p.SetValue(null, value);
            return true;
        }

        private static bool TrySetStaticBool(Type t, string name, bool value)
        {
            var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
            if (p == null || !p.CanWrite) return false;
            p.SetValue(null, value);
            return true;
        }

        private static bool TrySetStaticEnum(Type t, string name, string enumName)
        {
            var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
            if (p == null || !p.CanWrite) return false;
            try
            {
                var enumVal = Enum.Parse(p.PropertyType, enumName, true);
                p.SetValue(null, enumVal);
                return true;
            }
            catch { return false; }
        }
    }

    // =====================================================================
    // BakeLightmapsHandler — bake_lightmaps
    // Kicks off Lightmapping.BakeAsync. Returns immediately in async mode.
    // =====================================================================
    public class BakeLightmapsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "bake_lightmaps";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var p = ParseParameters<BakeLightmapsParams>(request.parameters);
                if (Lightmapping.isRunning)
                {
                    return Task.FromResult(SuccessResponse(request.id, new BakeLightmapsResult
                    {
                        status = "running",
                        progress = Lightmapping.buildProgress,
                        message = "Bake already in progress"
                    }));
                }

                bool started = p.asyncBake ? Lightmapping.BakeAsync() : Lightmapping.Bake();
                return Task.FromResult(SuccessResponse(request.id, new BakeLightmapsResult
                {
                    status = started ? (p.asyncBake ? "started" : "completed") : "failed",
                    progress = Lightmapping.buildProgress,
                    message = started ? (p.asyncBake ? "Async bake started" : "Synchronous bake completed") : "Bake failed to start"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // ClearBakedDataHandler — clear_baked_data
    // Clears baked lightmaps and reflection probes.
    // =====================================================================
    public class ClearBakedDataHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "clear_baked_data";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                Lightmapping.Clear();
                Lightmapping.ClearDiskCache();
                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = "Cleared baked lightmaps and GI cache"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // GetBakeStatusHandler — get_bake_status
    // =====================================================================
    public class GetBakeStatusHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_bake_status";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                return Task.FromResult(SuccessResponse(request.id, new BakeLightmapsResult
                {
                    status = Lightmapping.isRunning ? "running" : "idle",
                    progress = Lightmapping.buildProgress,
                    message = $"isRunning={Lightmapping.isRunning}, progress={Lightmapping.buildProgress:P0}"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
