using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for getting render pipeline information
    /// </summary>
    public class GetRenderPipelineHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_render_pipeline";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var result = new RenderPipelineInfo();
                var currentPipeline = GraphicsSettings.currentRenderPipeline;

                if (currentPipeline == null)
                {
                    // Built-in render pipeline
                    result.pipelineType = "BuiltIn";
                    result.assetPath = "";
                    result.assetName = "Built-in Render Pipeline";
                    result.isInitialized = true;
                    result.settings = GetBuiltInSettings();
                }
                else
                {
                    // SRP (URP or HDRP or custom)
                    string typeName = currentPipeline.GetType().FullName;
                    result.assetPath = AssetDatabase.GetAssetPath(currentPipeline);
                    result.assetName = currentPipeline.name;
                    result.isInitialized = true;

                    if (typeName.Contains("Universal"))
                    {
                        result.pipelineType = "URP";
                        result.settings = GetURPSettings(currentPipeline);
                    }
                    else if (typeName.Contains("HDRenderPipeline"))
                    {
                        result.pipelineType = "HDRP";
                        result.settings = GetHDRPSettings(currentPipeline);
                    }
                    else
                    {
                        result.pipelineType = "Custom";
                        result.settings = GetGenericSettings(currentPipeline);
                    }
                }

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private RenderPipelineSettings GetBuiltInSettings()
        {
            return new RenderPipelineSettings
            {
                supportsHDR = true,
                msaaSampleCount = QualitySettings.antiAliasing,
                supportsDynamicBatching = true,
                rendererType = "Forward/Deferred",
                supportsMainLightShadows = QualitySettings.shadows != ShadowQuality.Disable,
                supportsAdditionalLights = true,
                maxAdditionalLightsCount = -1,
                shadowDistance = QualitySettings.shadowDistance,
                shadowCascadeCount = QualitySettings.shadowCascades
            };
        }

        private RenderPipelineSettings GetURPSettings(RenderPipelineAsset asset)
        {
            var settings = new RenderPipelineSettings();

            // Use reflection to get URP-specific properties without hard dependency
            var assetType = asset.GetType();

            settings.supportsHDR = GetPropertyValue<bool>(assetType, asset, "supportsHDR");
            settings.msaaSampleCount = GetPropertyValue<int>(assetType, asset, "msaaSampleCount");
            settings.supportsDynamicBatching = GetPropertyValue<bool>(assetType, asset, "supportsDynamicBatching");
            settings.rendererType = "Forward";
            settings.supportsMainLightShadows = GetPropertyValue<bool>(assetType, asset, "supportsMainLightShadows");
            settings.supportsAdditionalLights = true;
            settings.maxAdditionalLightsCount = GetPropertyValue<int>(assetType, asset, "maxAdditionalLightsCount");
            settings.shadowDistance = GetPropertyValue<float>(assetType, asset, "shadowDistance");
            settings.shadowCascadeCount = GetPropertyValue<int>(assetType, asset, "shadowCascadeCount");

            return settings;
        }

        private RenderPipelineSettings GetHDRPSettings(RenderPipelineAsset asset)
        {
            var settings = new RenderPipelineSettings();

            // HDRP has different property structure - use serialized object
            var serializedObject = new SerializedObject(asset);

            settings.supportsHDR = true; // HDRP always supports HDR
            settings.msaaSampleCount = 1; // HDRP uses different AA
            settings.supportsDynamicBatching = false; // Not used in HDRP
            settings.hdRenderingPath = "Deferred";
            settings.supportsMainLightShadows = true;
            settings.supportsAdditionalLights = true;

            return settings;
        }

        private RenderPipelineSettings GetGenericSettings(RenderPipelineAsset asset)
        {
            return new RenderPipelineSettings
            {
                supportsHDR = true,
                msaaSampleCount = 1,
                rendererType = "Custom"
            };
        }

        private T GetPropertyValue<T>(Type type, object obj, string propertyName)
        {
            try
            {
                var property = type.GetProperty(propertyName);
                if (property != null)
                {
                    return (T)property.GetValue(obj);
                }
            }
            catch { }
            return default;
        }
    }

    /// <summary>
    /// Handler for getting URP asset details
    /// </summary>
    public class GetURPAssetHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_urp_asset";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<GetURPAssetParams>(request.parameters);

                RenderPipelineAsset asset;

                if (!string.IsNullOrEmpty(parameters.assetPath))
                {
                    asset = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(parameters.assetPath);
                    if (asset == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPAssetErrorCodes.AssetNotFound,
                            $"URP Asset not found at path: {parameters.assetPath}"));
                    }
                }
                else
                {
                    asset = GraphicsSettings.currentRenderPipeline;
                    if (asset == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPAssetErrorCodes.RenderPipelineNotSupported,
                            "No Scriptable Render Pipeline is active. The project uses the Built-in Render Pipeline."));
                    }
                }

                // Check if it's actually URP
                string typeName = asset.GetType().FullName;
                if (!typeName.Contains("Universal"))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.URPNotInstalled,
                        $"Asset is not a URP Asset. Found: {typeName}"));
                }

                var result = BuildURPAssetInfo(asset);
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private URPAssetInfo BuildURPAssetInfo(RenderPipelineAsset asset)
        {
            var info = new URPAssetInfo();
            var assetType = asset.GetType();

            info.assetPath = AssetDatabase.GetAssetPath(asset);
            info.assetName = asset.name;

            // Use reflection to access URP properties
            info.supportsHDR = GetPropertyValue<bool>(assetType, asset, "supportsHDR");
            info.msaaSampleCount = GetPropertyValue<int>(assetType, asset, "msaaSampleCount");
            info.renderScale = GetPropertyValue<float>(assetType, asset, "renderScale");
            info.supportsMainLightShadows = GetPropertyValue<bool>(assetType, asset, "supportsMainLightShadows");
            info.maxAdditionalLightsCount = GetPropertyValue<int>(assetType, asset, "maxAdditionalLightsCount");
            info.shadowDistance = GetPropertyValue<float>(assetType, asset, "shadowDistance");
            info.shadowCascadeCount = GetPropertyValue<int>(assetType, asset, "shadowCascadeCount");

            // Get shadow resolutions as strings
            var mainLightRes = GetPropertyValue<int>(assetType, asset, "mainLightShadowmapResolution");
            info.mainLightShadowResolution = mainLightRes > 0 ? mainLightRes.ToString() : "Default";

            var additionalLightRes = GetPropertyValue<int>(assetType, asset, "additionalLightsShadowmapResolution");
            info.additionalLightShadowResolution = additionalLightRes > 0 ? additionalLightRes.ToString() : "Default";

            // Get renderer data
            try
            {
                var rendererDataListProperty = assetType.GetProperty("rendererDataList",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

                if (rendererDataListProperty != null)
                {
                    var rendererDataList = rendererDataListProperty.GetValue(asset) as ScriptableObject[];
                    if (rendererDataList != null && rendererDataList.Length > 0)
                    {
                        var firstRenderer = rendererDataList[0];
                        if (firstRenderer != null)
                        {
                            info.rendererDataPath = AssetDatabase.GetAssetPath(firstRenderer);

                            // Get renderer features
                            var rendererFeaturesProperty = firstRenderer.GetType().GetProperty("rendererFeatures");
                            if (rendererFeaturesProperty != null)
                            {
                                var features = rendererFeaturesProperty.GetValue(firstRenderer) as System.Collections.IList;
                                if (features != null)
                                {
                                    foreach (var feature in features)
                                    {
                                        if (feature != null)
                                        {
                                            var featureInfo = new RendererFeatureInfo
                                            {
                                                name = (feature as ScriptableObject)?.name ?? "Unknown",
                                                typeName = feature.GetType().Name,
                                                isActive = GetPropertyValue<bool>(feature.GetType(), feature, "isActive")
                                            };
                                            info.rendererFeatures.Add(featureInfo);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            return info;
        }

        private T GetPropertyValue<T>(Type type, object obj, string propertyName)
        {
            try
            {
                var property = type.GetProperty(propertyName);
                if (property != null)
                {
                    return (T)property.GetValue(obj);
                }
            }
            catch { }
            return default;
        }
    }

    /// <summary>
    /// Handler for setting URP asset properties
    /// </summary>
    public class SetURPAssetHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_urp_asset";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<SetURPAssetParams>(request.parameters);

                RenderPipelineAsset asset;

                if (!string.IsNullOrEmpty(parameters.assetPath))
                {
                    asset = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(parameters.assetPath);
                }
                else
                {
                    asset = GraphicsSettings.currentRenderPipeline;
                }

                if (asset == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.AssetNotFound, "URP Asset not found"));
                }

                // Check if it's actually URP
                string typeName = asset.GetType().FullName;
                if (!typeName.Contains("Universal"))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.URPNotInstalled,
                        $"Asset is not a URP Asset. Found: {typeName}"));
                }

                Undo.RecordObject(asset, "MCP Set URP Asset");

                var serializedObject = new SerializedObject(asset);
                var settings = parameters.settings;
                bool modified = false;

                if (settings.supportsHDR)
                {
                    SetSerializedProperty(serializedObject, "m_SupportsHDR", settings.supportsHDR);
                    modified = true;
                }

                if (settings.msaaSampleCount > 0)
                {
                    SetSerializedProperty(serializedObject, "m_MSAA", settings.msaaSampleCount);
                    modified = true;
                }

                if (settings.renderScale > 0)
                {
                    SetSerializedProperty(serializedObject, "m_RenderScale", settings.renderScale);
                    modified = true;
                }

                if (settings.shadowDistance > 0)
                {
                    SetSerializedProperty(serializedObject, "m_ShadowDistance", settings.shadowDistance);
                    modified = true;
                }

                if (settings.shadowCascadeCount > 0)
                {
                    SetSerializedProperty(serializedObject, "m_ShadowCascadeCount", settings.shadowCascadeCount);
                    modified = true;
                }

                if (settings.maxAdditionalLightsCount >= 0)
                {
                    SetSerializedProperty(serializedObject, "m_AdditionalLightsPerObjectLimit", settings.maxAdditionalLightsCount);
                    modified = true;
                }

                if (modified)
                {
                    serializedObject.ApplyModifiedProperties();
                    EditorUtility.SetDirty(asset);
                }

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = "URP Asset settings updated"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private void SetSerializedProperty(SerializedObject obj, string propertyName, object value)
        {
            var prop = obj.FindProperty(propertyName);
            if (prop == null) return;

            switch (value)
            {
                case bool b:
                    prop.boolValue = b;
                    break;
                case int i:
                    prop.intValue = i;
                    break;
                case float f:
                    prop.floatValue = f;
                    break;
            }
        }
    }

    /// <summary>
    /// Handler for getting URP renderer features
    /// </summary>
    public class GetURPRendererFeaturesHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_urp_renderer_features";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<GetRendererFeaturesParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.rendererDataPath))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "rendererDataPath is required"));
                }

                var rendererData = AssetDatabase.LoadAssetAtPath<ScriptableObject>(parameters.rendererDataPath);
                if (rendererData == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.AssetNotFound,
                        $"Renderer data not found at: {parameters.rendererDataPath}"));
                }

                var result = new RendererFeaturesResult
                {
                    rendererDataPath = parameters.rendererDataPath
                };

                // Get renderer features via reflection
                var featuresProperty = rendererData.GetType().GetProperty("rendererFeatures");
                if (featuresProperty != null)
                {
                    var features = featuresProperty.GetValue(rendererData) as System.Collections.IList;
                    if (features != null)
                    {
                        foreach (var feature in features)
                        {
                            if (feature != null)
                            {
                                var featureInfo = new RendererFeatureInfo
                                {
                                    name = (feature as ScriptableObject)?.name ?? "Unknown",
                                    typeName = feature.GetType().Name,
                                    isActive = true
                                };

                                // Get property names via serialized object
                                var serializedFeature = new SerializedObject(feature as UnityEngine.Object);
                                var iterator = serializedFeature.GetIterator();
                                if (iterator.NextVisible(true))
                                {
                                    do
                                    {
                                        if (iterator.name != "m_Script")
                                        {
                                            featureInfo.propertyNames.Add(iterator.name);
                                        }
                                    }
                                    while (iterator.NextVisible(false));
                                }

                                result.features.Add(featureInfo);
                            }
                        }
                    }
                }

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
