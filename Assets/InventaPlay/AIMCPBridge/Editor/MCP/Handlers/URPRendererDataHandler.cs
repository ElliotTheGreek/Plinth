using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    // =====================================================================
    // URP Renderer Data — extended read/write for URP 12+ renderer data
    // assets (UniversalRendererData). The existing RenderPipelineHandler
    // only covers URP asset + flat renderer feature list (read-only);
    // these handlers go deeper into renderer-level config + mutations.
    // =====================================================================

    internal static class URPRendererDataUtil
    {
        internal const string FeatureArrayProp = "m_RendererFeatures";
        internal const string FeatureMapProp = "m_RendererFeatureMap";

        internal static ScriptableObject LoadRendererData(string path, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(path)) { error = "rendererDataPath is required"; return null; }
            var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            if (asset == null) { error = $"Renderer data not found at {path}"; return null; }
            var typeName = asset.GetType().FullName ?? "";
            if (!typeName.Contains("Universal") || !typeName.Contains("RendererData"))
            {
                error = $"Asset is not a UniversalRendererData (got {typeName})";
                return null;
            }
            return asset;
        }

        internal static IList GetRendererFeaturesList(ScriptableObject rendererData)
        {
            var prop = rendererData.GetType().GetProperty("rendererFeatures", BindingFlags.Public | BindingFlags.Instance);
            if (prop != null) return prop.GetValue(rendererData) as IList;
            var field = rendererData.GetType().GetField("m_RendererFeatures", BindingFlags.NonPublic | BindingFlags.Instance);
            if (field != null) return field.GetValue(rendererData) as IList;
            return null;
        }

        internal static int FindFeatureIndex(IList features, int index, string name)
        {
            if (features == null || features.Count == 0) return -1;
            if (index >= 0 && index < features.Count) return index;
            if (!string.IsNullOrEmpty(name))
            {
                for (int i = 0; i < features.Count; i++)
                {
                    var f = features[i] as ScriptableObject;
                    if (f == null) continue;
                    if (f.name == name || f.GetType().Name == name || f.GetType().FullName == name) return i;
                }
            }
            return -1;
        }

        internal static URPRendererFeatureDetail BuildFeatureDetail(int idx, UnityEngine.Object feature)
        {
            var detail = new URPRendererFeatureDetail
            {
                index = idx,
                name = feature != null ? feature.name : "Unknown",
                typeName = feature != null ? feature.GetType().Name : "Unknown",
                fullTypeName = feature != null ? feature.GetType().FullName : "Unknown",
            };

            if (feature == null) return detail;

            var isActiveProp = feature.GetType().GetProperty("isActive", BindingFlags.Public | BindingFlags.Instance);
            if (isActiveProp != null)
            {
                try { detail.isActive = (bool)isActiveProp.GetValue(feature); } catch { }
            }

            var so = new SerializedObject(feature);
            var it = so.GetIterator();
            if (it.NextVisible(true))
            {
                do
                {
                    if (it.name == "m_Script" || it.name == "m_Active") continue;
                    detail.properties.Add(new URPRendererFeatureProperty
                    {
                        name = it.name,
                        type = it.propertyType.ToString(),
                        value = SerializePropertyValue(it),
                    });
                } while (it.NextVisible(false));
            }
            return detail;
        }

        internal static string SerializePropertyValue(SerializedProperty p)
        {
            try
            {
                switch (p.propertyType)
                {
                    case SerializedPropertyType.Boolean: return p.boolValue ? "true" : "false";
                    case SerializedPropertyType.Integer: return p.intValue.ToString();
                    case SerializedPropertyType.Float: return p.floatValue.ToString();
                    case SerializedPropertyType.String: return p.stringValue;
                    case SerializedPropertyType.LayerMask: return p.intValue.ToString();
                    case SerializedPropertyType.Enum:
                        return p.enumValueIndex >= 0 && p.enumValueIndex < p.enumNames.Length
                            ? p.enumNames[p.enumValueIndex] : p.enumValueIndex.ToString();
                    case SerializedPropertyType.Color:
                        var c = p.colorValue;
                        return $"#{Mathf.RoundToInt(c.r * 255):X2}{Mathf.RoundToInt(c.g * 255):X2}{Mathf.RoundToInt(c.b * 255):X2}{Mathf.RoundToInt(c.a * 255):X2}";
                    case SerializedPropertyType.ObjectReference:
                        return p.objectReferenceValue != null ? AssetDatabase.GetAssetPath(p.objectReferenceValue) : null;
                    case SerializedPropertyType.Vector3:
                        var v3 = p.vector3Value; return $"{v3.x},{v3.y},{v3.z}";
                    case SerializedPropertyType.Vector2:
                        var v2 = p.vector2Value; return $"{v2.x},{v2.y}";
                    default:
                        return "[unsupported]";
                }
            }
            catch { return "[error]"; }
        }

        internal static bool ApplyPropertyValue(SerializedProperty p, URPRendererFeaturePropertyValue src, out string error)
        {
            error = null;
            try
            {
                switch (p.propertyType)
                {
                    case SerializedPropertyType.Boolean:
                        p.boolValue = src.value == "true" || src.value == "1"; return true;
                    case SerializedPropertyType.Integer:
                    case SerializedPropertyType.LayerMask:
                        if (int.TryParse(src.value, out var i)) { p.intValue = i; return true; }
                        error = $"not an int: {src.value}"; return false;
                    case SerializedPropertyType.Float:
                        if (float.TryParse(src.value, out var f)) { p.floatValue = f; return true; }
                        error = $"not a float: {src.value}"; return false;
                    case SerializedPropertyType.String:
                        p.stringValue = src.value ?? ""; return true;
                    case SerializedPropertyType.Enum:
                        var idx = Array.IndexOf(p.enumNames, src.value);
                        if (idx < 0 && int.TryParse(src.value, out var ei)) idx = ei;
                        if (idx >= 0) { p.enumValueIndex = idx; return true; }
                        error = $"unknown enum value: {src.value}"; return false;
                    case SerializedPropertyType.Color:
                        if (ColorUtility.TryParseHtmlString(src.value, out var c)) { p.colorValue = c; return true; }
                        error = $"bad color: {src.value}"; return false;
                    case SerializedPropertyType.ObjectReference:
                        if (string.IsNullOrEmpty(src.value)) { p.objectReferenceValue = null; return true; }
                        var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(src.value);
                        if (obj == null) { error = $"asset not found: {src.value}"; return false; }
                        p.objectReferenceValue = obj; return true;
                    default:
                        error = $"property type {p.propertyType} not supported"; return false;
                }
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }
    }

    // =====================================================================
    // GetURPRendererDataHandler — get_urp_renderer_data
    // =====================================================================
    public class GetURPRendererDataHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_urp_renderer_data";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<GetURPRendererDataParams>(request.parameters);
                var asset = URPRendererDataUtil.LoadRendererData(p.rendererDataPath, out var err);
                if (asset == null) return Task.FromResult(ErrorResponse(request.id, MCPAssetErrorCodes.AssetNotFound, err));

                var result = new URPRendererDataResult
                {
                    rendererDataPath = p.rendererDataPath,
                    rendererName = asset.name,
                    rendererTypeName = asset.GetType().FullName,
                };

                var so = new SerializedObject(asset);

                // Rendering path / deferred / forward+ — stored as m_RenderingMode enum on UniversalRendererData (URP 12+).
                var renderingModeProp = so.FindProperty("m_RenderingMode");
                if (renderingModeProp != null && renderingModeProp.propertyType == SerializedPropertyType.Enum)
                    result.renderingPath = renderingModeProp.enumDisplayNames[Mathf.Clamp(renderingModeProp.enumValueIndex, 0, renderingModeProp.enumDisplayNames.Length - 1)];

                var depthPrimingProp = so.FindProperty("m_DepthPrimingMode");
                if (depthPrimingProp != null && depthPrimingProp.propertyType == SerializedPropertyType.Enum)
                    result.depthPrimingMode = depthPrimingProp.enumDisplayNames[Mathf.Clamp(depthPrimingProp.enumValueIndex, 0, depthPrimingProp.enumDisplayNames.Length - 1)];

                var intermediateProp = so.FindProperty("m_IntermediateTextureMode");
                if (intermediateProp != null && intermediateProp.propertyType == SerializedPropertyType.Enum)
                    result.intermediateTextureMode = intermediateProp.enumDisplayNames[Mathf.Clamp(intermediateProp.enumValueIndex, 0, intermediateProp.enumDisplayNames.Length - 1)];

                var opaqueMask = so.FindProperty("m_OpaqueLayerMask");
                if (opaqueMask != null) result.opaqueLayerMask = opaqueMask.intValue;

                var transparentMask = so.FindProperty("m_TransparentLayerMask");
                if (transparentMask != null) result.transparentLayerMask = transparentMask.intValue;

                var defaultStencil = so.FindProperty("m_DefaultStencilState");
                if (defaultStencil != null) result.defaultStencilState = defaultStencil.displayName ?? "present";

                var postProcessData = so.FindProperty("postProcessData");
                if (postProcessData != null && postProcessData.objectReferenceValue != null)
                    result.postProcessDataPath = AssetDatabase.GetAssetPath(postProcessData.objectReferenceValue);

                var accurateGNorm = so.FindProperty("m_AccurateGbufferNormals");
                if (accurateGNorm != null) result.accurateGbufferNormals = accurateGNorm.boolValue;

                var useNative = so.FindProperty("m_UseNativeRenderPass");
                if (useNative != null) result.useNativeRenderPass = useNative.boolValue;

                // Renderer features
                var featuresList = URPRendererDataUtil.GetRendererFeaturesList(asset);
                if (featuresList != null)
                {
                    for (int i = 0; i < featuresList.Count; i++)
                    {
                        result.rendererFeatures.Add(URPRendererDataUtil.BuildFeatureDetail(i, featuresList[i] as UnityEngine.Object));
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

    // =====================================================================
    // SetURPRendererDataHandler — set_urp_renderer_data
    // =====================================================================
    public class SetURPRendererDataHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_urp_renderer_data";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var p = ParseParameters<SetURPRendererDataParams>(request.parameters);
                var raw = request.parameters ?? string.Empty;
                var asset = URPRendererDataUtil.LoadRendererData(p.rendererDataPath, out var err);
                if (asset == null) return Task.FromResult(ErrorResponse(request.id, MCPAssetErrorCodes.AssetNotFound, err));

                Undo.RecordObject(asset, "MCP Set URP Renderer Data");
                var so = new SerializedObject(asset);
                var changes = new List<string>();

                if (JsonHasKey(raw, "renderingPath") && !string.IsNullOrEmpty(p.renderingPath))
                {
                    var prop = so.FindProperty("m_RenderingMode");
                    if (prop != null) { if (TrySetEnum(prop, p.renderingPath)) changes.Add($"renderingPath={p.renderingPath}"); }
                }
                if (JsonHasKey(raw, "depthPrimingMode") && !string.IsNullOrEmpty(p.depthPrimingMode))
                {
                    var prop = so.FindProperty("m_DepthPrimingMode");
                    if (prop != null) { if (TrySetEnum(prop, p.depthPrimingMode)) changes.Add($"depthPrimingMode={p.depthPrimingMode}"); }
                }
                if (JsonHasKey(raw, "intermediateTextureMode") && !string.IsNullOrEmpty(p.intermediateTextureMode))
                {
                    var prop = so.FindProperty("m_IntermediateTextureMode");
                    if (prop != null) { if (TrySetEnum(prop, p.intermediateTextureMode)) changes.Add($"intermediateTextureMode={p.intermediateTextureMode}"); }
                }
                if (JsonHasKey(raw, "opaqueLayerMask") && p.opaqueLayerMask != int.MinValue)
                {
                    var prop = so.FindProperty("m_OpaqueLayerMask");
                    if (prop != null) { prop.intValue = p.opaqueLayerMask; changes.Add($"opaqueLayerMask={p.opaqueLayerMask}"); }
                }
                if (JsonHasKey(raw, "transparentLayerMask") && p.transparentLayerMask != int.MinValue)
                {
                    var prop = so.FindProperty("m_TransparentLayerMask");
                    if (prop != null) { prop.intValue = p.transparentLayerMask; changes.Add($"transparentLayerMask={p.transparentLayerMask}"); }
                }
                if (JsonHasKey(raw, "accurateGbufferNormals"))
                {
                    var prop = so.FindProperty("m_AccurateGbufferNormals");
                    if (prop != null) { prop.boolValue = p.accurateGbufferNormals; changes.Add($"accurateGbufferNormals={p.accurateGbufferNormals}"); }
                }
                if (JsonHasKey(raw, "useNativeRenderPass"))
                {
                    var prop = so.FindProperty("m_UseNativeRenderPass");
                    if (prop != null) { prop.boolValue = p.useNativeRenderPass; changes.Add($"useNativeRenderPass={p.useNativeRenderPass}"); }
                }

                if (changes.Count > 0)
                {
                    so.ApplyModifiedProperties();
                    EditorUtility.SetDirty(asset);
                    AssetDatabase.SaveAssets();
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

        private static bool TrySetEnum(SerializedProperty p, string value)
        {
            if (p == null || p.propertyType != SerializedPropertyType.Enum) return false;
            int idx = Array.IndexOf(p.enumNames, value);
            if (idx < 0) idx = Array.IndexOf(p.enumDisplayNames, value);
            if (idx < 0 && int.TryParse(value, out var ei)) idx = ei;
            if (idx < 0) return false;
            p.enumValueIndex = idx;
            return true;
        }
    }

    // =====================================================================
    // SetURPRendererFeatureHandler — set_urp_renderer_feature
    // Writes individual properties on one feature in the list.
    // =====================================================================
    public class SetURPRendererFeatureHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_urp_renderer_feature";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var p = ParseParameters<SetURPRendererFeatureParams>(request.parameters);
                var asset = URPRendererDataUtil.LoadRendererData(p.rendererDataPath, out var err);
                if (asset == null) return Task.FromResult(ErrorResponse(request.id, MCPAssetErrorCodes.AssetNotFound, err));

                var features = URPRendererDataUtil.GetRendererFeaturesList(asset);
                int idx = URPRendererDataUtil.FindFeatureIndex(features, p.featureIndex, p.featureName);
                if (idx < 0)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPProjectSettingsErrorCodes.RendererFeatureNotFound,
                        $"Renderer feature not found (index={p.featureIndex}, name={p.featureName})"));
                }

                var feature = features[idx] as UnityEngine.Object;
                if (feature == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPProjectSettingsErrorCodes.RendererFeatureNotFound,
                        $"Feature at index {idx} is null"));
                }

                Undo.RecordObject(feature, "MCP Set URP Renderer Feature");
                var so = new SerializedObject(feature);
                var changes = new List<string>();
                var errors = new List<string>();

                if (!string.IsNullOrEmpty(p.setActive))
                {
                    // ScriptableRendererFeature stores active flag as `m_Active`
                    var active = so.FindProperty("m_Active");
                    if (active != null)
                    {
                        active.boolValue = p.setActive.Equals("true", StringComparison.OrdinalIgnoreCase);
                        changes.Add($"isActive={active.boolValue}");
                    }
                }

                if (p.properties != null)
                {
                    foreach (var prop in p.properties)
                    {
                        if (prop == null || string.IsNullOrEmpty(prop.name)) continue;
                        var sp = so.FindProperty(prop.name);
                        if (sp == null) { errors.Add($"{prop.name}: not found"); continue; }
                        if (URPRendererDataUtil.ApplyPropertyValue(sp, prop, out var e)) changes.Add($"{prop.name}={prop.value}");
                        else errors.Add($"{prop.name}: {e}");
                    }
                }

                if (changes.Count > 0)
                {
                    so.ApplyModifiedProperties();
                    EditorUtility.SetDirty(feature);
                    EditorUtility.SetDirty(asset);
                    AssetDatabase.SaveAssets();
                }

                var msg = changes.Count == 0 ? "No changes applied" : "Applied: " + string.Join(", ", changes);
                if (errors.Count > 0) msg += "; errors: " + string.Join("; ", errors);
                return Task.FromResult(SuccessResponse(request.id, new URPRendererFeatureResult
                {
                    index = idx,
                    name = feature.name,
                    typeName = feature.GetType().Name,
                    message = msg
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // AddURPRendererFeatureHandler — add_urp_renderer_feature
    // Creates a new ScriptableRendererFeature sub-asset and appends it.
    // Mirrors what the URP Inspector's "Add Renderer Feature" button does.
    // =====================================================================
    public class AddURPRendererFeatureHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "add_urp_renderer_feature";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var p = ParseParameters<AddURPRendererFeatureParams>(request.parameters);
                var asset = URPRendererDataUtil.LoadRendererData(p.rendererDataPath, out var err);
                if (asset == null) return Task.FromResult(ErrorResponse(request.id, MCPAssetErrorCodes.AssetNotFound, err));
                if (string.IsNullOrEmpty(p.featureType))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "featureType is required"));
                }

                // Resolve type via TypeCache so we find subclasses across all loaded assemblies.
                var baseType = Type.GetType("UnityEngine.Rendering.Universal.ScriptableRendererFeature, Unity.RenderPipelines.Universal.Runtime");
                if (baseType == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.URPNotInstalled,
                        "ScriptableRendererFeature type not found — is URP installed?"));
                }

                Type featureType = null;
                var candidates = TypeCache.GetTypesDerivedFrom(baseType);
                foreach (var t in candidates)
                {
                    if (t.IsAbstract) continue;
                    if (t.Name == p.featureType || t.FullName == p.featureType) { featureType = t; break; }
                }
                if (featureType == null)
                {
                    var names = string.Join(", ", candidates.Where(t => !t.IsAbstract).Select(t => t.Name).Distinct().Take(20));
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPProjectSettingsErrorCodes.RendererFeatureTypeUnknown,
                        $"Unknown feature type '{p.featureType}'. First 20 available: {names}"));
                }

                Undo.RecordObject(asset, "MCP Add URP Renderer Feature");
                var feature = ScriptableObject.CreateInstance(featureType);
                feature.name = string.IsNullOrEmpty(p.featureName) ? featureType.Name : p.featureName;
                feature.hideFlags = HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(feature, asset);

                var so = new SerializedObject(asset);
                var featuresProp = so.FindProperty(URPRendererDataUtil.FeatureArrayProp);
                if (featuresProp == null || !featuresProp.isArray)
                {
                    UnityEngine.Object.DestroyImmediate(feature, true);
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InternalError,
                        $"Renderer data has no '{URPRendererDataUtil.FeatureArrayProp}' array"));
                }

                int newIndex = featuresProp.arraySize;
                featuresProp.arraySize++;
                featuresProp.GetArrayElementAtIndex(newIndex).objectReferenceValue = feature;

                // FeatureMap stores GUIDs parallel to the array — keep it in sync.
                var mapProp = so.FindProperty(URPRendererDataUtil.FeatureMapProp);
                if (mapProp != null && mapProp.isArray)
                {
                    mapProp.arraySize = featuresProp.arraySize;
                    // Assign a deterministic pseudo-GUID from the instance id
                    var longProp = mapProp.GetArrayElementAtIndex(newIndex);
                    if (longProp != null && longProp.propertyType == SerializedPropertyType.Integer)
                        longProp.longValue = feature.GetInstanceID();
                }

                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(p.rendererDataPath);

                return Task.FromResult(SuccessResponse(request.id, new URPRendererFeatureResult
                {
                    index = newIndex,
                    name = feature.name,
                    typeName = featureType.Name,
                    message = $"Added {featureType.Name} at index {newIndex}"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // RemoveURPRendererFeatureHandler — remove_urp_renderer_feature
    // =====================================================================
    public class RemoveURPRendererFeatureHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "remove_urp_renderer_feature";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var p = ParseParameters<RemoveURPRendererFeatureParams>(request.parameters);
                var asset = URPRendererDataUtil.LoadRendererData(p.rendererDataPath, out var err);
                if (asset == null) return Task.FromResult(ErrorResponse(request.id, MCPAssetErrorCodes.AssetNotFound, err));

                var features = URPRendererDataUtil.GetRendererFeaturesList(asset);
                int idx = URPRendererDataUtil.FindFeatureIndex(features, p.featureIndex, p.featureName);
                if (idx < 0)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPProjectSettingsErrorCodes.RendererFeatureNotFound,
                        $"Renderer feature not found (index={p.featureIndex}, name={p.featureName})"));
                }

                var feature = features[idx] as UnityEngine.Object;

                Undo.RecordObject(asset, "MCP Remove URP Renderer Feature");
                var so = new SerializedObject(asset);
                var featuresProp = so.FindProperty(URPRendererDataUtil.FeatureArrayProp);
                if (featuresProp != null && featuresProp.isArray)
                {
                    // Clear reference first, then delete the slot to avoid leaving a null stub.
                    var elem = featuresProp.GetArrayElementAtIndex(idx);
                    if (elem != null) elem.objectReferenceValue = null;
                    featuresProp.DeleteArrayElementAtIndex(idx);
                }
                var mapProp = so.FindProperty(URPRendererDataUtil.FeatureMapProp);
                if (mapProp != null && mapProp.isArray && idx < mapProp.arraySize)
                {
                    mapProp.DeleteArrayElementAtIndex(idx);
                }
                so.ApplyModifiedProperties();

                if (feature != null)
                {
                    UnityEngine.Object.DestroyImmediate(feature, true);
                }

                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(p.rendererDataPath);

                return Task.FromResult(SuccessResponse(request.id, new URPRendererFeatureResult
                {
                    index = idx,
                    name = feature != null ? feature.name : "null",
                    typeName = feature != null ? feature.GetType().Name : "null",
                    message = $"Removed feature at index {idx}"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
