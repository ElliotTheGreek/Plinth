using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    // -----------------------------------------------------------------------
    // LightingAuditHandler  —  lighting_audit
    // -----------------------------------------------------------------------
    public class LightingAuditHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "lighting_audit";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<LightingAuditParams>(request.parameters);
                bool includeInactive = JsonHasKey(request.parameters, "includeInactive") && p.includeInactive;

                var inactive = includeInactive ? FindObjectsInactive.Include : FindObjectsInactive.Exclude;
                var sort = FindObjectsSortMode.None;

                var lights = UnityEngine.Object.FindObjectsByType<Light>(inactive, sort);
                var reflProbes = UnityEngine.Object.FindObjectsByType<ReflectionProbe>(inactive, sort);
                var lightProbeGroups = UnityEngine.Object.FindObjectsByType<LightProbeGroup>(inactive, sort);
                var animators = UnityEngine.Object.FindObjectsByType<Animator>(FindObjectsInactive.Include, sort);

                int realtimeLights = 0, bakedLights = 0, mixedLights = 0, shadowLights = 0;
                var lightEntries = new List<LightAuditEntry>();

                foreach (var l in lights)
                {
                    switch (l.lightmapBakeType)
                    {
                        case LightmapBakeType.Realtime: realtimeLights++; break;
                        case LightmapBakeType.Baked: bakedLights++; break;
                        case LightmapBakeType.Mixed: mixedLights++; break;
                    }
                    if (l.shadows != LightShadows.None) shadowLights++;

                    lightEntries.Add(new LightAuditEntry
                    {
                        gameObjectName = l.gameObject.name,
                        instanceId = l.gameObject.GetInstanceID(),
                        lightType = l.type.ToString(),
                        lightMode = l.lightmapBakeType.ToString(),
                        shadowType = l.shadows.ToString(),
                        intensity = l.intensity,
                        range = l.range,
                        isActive = l.gameObject.activeInHierarchy && l.enabled
                    });
                }

                // Lightmaps
                var lmData = LightmapSettings.lightmaps;
                int lightmapCount = lmData.Length;
                long lmVram = 0;
                foreach (var lm in lmData)
                {
                    if (lm.lightmapColor != null)
                        lmVram += TextureAuditHandler.EstimateTextureVram(lm.lightmapColor);
                }

                // Warnings
                var warnings = new List<string>();

                int realtimeShadowCasters = lights.Count(l =>
                    l.shadows != LightShadows.None &&
                    l.lightmapBakeType == LightmapBakeType.Realtime &&
                    (includeInactive || l.gameObject.activeInHierarchy));
                if (realtimeShadowCasters > 2)
                    warnings.Add("MULTIPLE_REALTIME_SHADOWS");

                bool hasDynamicObjects = animators.Length > 0;
                if (hasDynamicObjects && lightProbeGroups.Length == 0)
                    warnings.Add("NO_LIGHT_PROBES");

                // Ambient
                string ambientColor = $"#{ColorUtility.ToHtmlStringRGB(RenderSettings.ambientLight)}";

                var result = new LightingAuditResult
                {
                    ambientMode = RenderSettings.ambientMode.ToString(),
                    ambientColor = ambientColor,
                    fogEnabled = RenderSettings.fog,
                    fogMode = RenderSettings.fogMode.ToString(),
                    totalLights = lights.Length,
                    realtimeLights = realtimeLights,
                    bakedLights = bakedLights,
                    mixedLights = mixedLights,
                    shadowCastingLights = shadowLights,
                    reflectionProbeCount = reflProbes.Length,
                    lightProbeGroupCount = lightProbeGroups.Length,
                    lightmapCount = lightmapCount,
                    lightmapEstimatedVramBytes = lmVram,
                    lights = lightEntries,
                    warnings = warnings,
                    message = $"{lights.Length} light(s): {realtimeLights} realtime, {bakedLights} baked, {mixedLights} mixed; {lightmapCount} lightmap(s)"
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
