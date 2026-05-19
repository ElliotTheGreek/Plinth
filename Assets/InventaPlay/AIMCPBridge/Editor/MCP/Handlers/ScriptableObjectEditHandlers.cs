using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Read all serialized inspector properties from a ScriptableObject asset.
    /// Mirrors what the Inspector window shows: every visible SerializedProperty
    /// with its current value.
    /// </summary>
    public class GetScriptableObjectHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_scriptable_object";

        [Serializable]
        private class Params
        {
            public string assetPath;
            public string instanceId;
            public bool includeArrayContents = true;
            public int maxArrayElements = 50;
        }

        [Serializable]
        public class SoPropertyInfo
        {
            public string name;
            public string propertyPath;
            public string propertyType;
            public string value;
            public bool isArray;
            public int arraySize;
        }

        [Serializable]
        public class GetScriptableObjectResult
        {
            public string assetPath;
            public string instanceId;
            public string typeName;
            public string fullTypeName;
            public List<SoPropertyInfo> properties = new List<SoPropertyInfo>();
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<Params>(request.parameters);
                var so = ResolveSO(p.assetPath, p.instanceId);
                if (so == null)
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.AssetNotFound,
                        "ScriptableObject not found (provide assetPath or instanceId)"));

                var result = new GetScriptableObjectResult
                {
                    assetPath = AssetDatabase.GetAssetPath(so),
                    instanceId = so.GetInstanceID().ToString(),
                    typeName = so.GetType().Name,
                    fullTypeName = so.GetType().FullName
                };

                var sObj = new SerializedObject(so);
                var iter = sObj.GetIterator();
                bool enterChildren = true;
                while (iter.NextVisible(enterChildren))
                {
                    enterChildren = false;
                    if (iter.propertyPath == "m_Script") continue;
                    var info = new SoPropertyInfo
                    {
                        name = iter.displayName,
                        propertyPath = iter.propertyPath,
                        propertyType = iter.propertyType.ToString(),
                        isArray = iter.isArray,
                        arraySize = iter.isArray ? iter.arraySize : 0,
                        value = SerializedPropertyToString(iter, p.includeArrayContents, p.maxArrayElements)
                    };
                    result.properties.Add(info);
                }

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        internal static ScriptableObject ResolveSO(string assetPath, string instanceId)
        {
            if (!string.IsNullOrEmpty(assetPath))
            {
                var so = AssetDatabase.LoadAssetAtPath<ScriptableObject>(assetPath);
                if (so != null) return so;
            }
            if (!string.IsNullOrEmpty(instanceId) && int.TryParse(instanceId, out int id))
            {
                var obj = EditorUtility.InstanceIDToObject(id) as ScriptableObject;
                if (obj != null) return obj;
            }
            return null;
        }

        internal static string SerializedPropertyToString(SerializedProperty p, bool includeArrayContents, int maxElems)
        {
            switch (p.propertyType)
            {
                case SerializedPropertyType.Integer: return p.intValue.ToString();
                case SerializedPropertyType.Float: return p.floatValue.ToString("R");
                case SerializedPropertyType.Boolean: return p.boolValue.ToString();
                case SerializedPropertyType.String: return p.stringValue ?? "";
                case SerializedPropertyType.Enum: return p.enumValueIndex >= 0 && p.enumValueIndex < p.enumNames.Length ? p.enumNames[p.enumValueIndex] : p.enumValueIndex.ToString();
                case SerializedPropertyType.Vector2: return $"({p.vector2Value.x},{p.vector2Value.y})";
                case SerializedPropertyType.Vector3: return $"({p.vector3Value.x},{p.vector3Value.y},{p.vector3Value.z})";
                case SerializedPropertyType.Vector4: return $"({p.vector4Value.x},{p.vector4Value.y},{p.vector4Value.z},{p.vector4Value.w})";
                case SerializedPropertyType.Color: return $"RGBA({p.colorValue.r},{p.colorValue.g},{p.colorValue.b},{p.colorValue.a})";
                case SerializedPropertyType.ObjectReference:
                    if (p.objectReferenceValue == null) return "null";
                    var path = AssetDatabase.GetAssetPath(p.objectReferenceValue);
                    return string.IsNullOrEmpty(path)
                        ? $"{p.objectReferenceValue.GetType().Name}#{p.objectReferenceValue.GetInstanceID()}"
                        : path;
                case SerializedPropertyType.AnimationCurve: return "AnimationCurve";
                case SerializedPropertyType.Rect: return $"({p.rectValue.x},{p.rectValue.y},{p.rectValue.width},{p.rectValue.height})";
                case SerializedPropertyType.Quaternion: return $"({p.quaternionValue.x},{p.quaternionValue.y},{p.quaternionValue.z},{p.quaternionValue.w})";
                default:
                    if (p.isArray && includeArrayContents)
                    {
                        int n = Math.Min(p.arraySize, maxElems);
                        return $"[Array len={p.arraySize}, showing {n}]";
                    }
                    return p.propertyType.ToString();
            }
        }
    }

    /// <summary>
    /// Set a single inspector property on a ScriptableObject asset by path or
    /// instanceId. Same value-string conventions as set_component_value.
    /// </summary>
    public class SetScriptableObjectValueHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_scriptable_object_value";

        [Serializable]
        private class Params
        {
            public string assetPath;
            public string instanceId;
            public string propertyPath;
            public string value;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.EditorBusy,
                    "Scene modification is disabled in MCP settings"));

            try
            {
                var p = ParseParameters<Params>(request.parameters);
                if (string.IsNullOrEmpty(p.propertyPath))
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        "propertyPath is required"));

                var so = GetScriptableObjectHandler.ResolveSO(p.assetPath, p.instanceId);
                if (so == null)
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.AssetNotFound,
                        "ScriptableObject not found"));

                var sObj = new SerializedObject(so);
                var prop = sObj.FindProperty(p.propertyPath);
                if (prop == null)
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.PropertyNotFound,
                        $"Property '{p.propertyPath}' not found"));
                if (!prop.editable)
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.PropertyReadOnly,
                        $"Property '{p.propertyPath}' is read-only"));

                Undo.RecordObject(so, "MCP Set ScriptableObject Value");
                MCPHandlerUtilities.SetPropertyValue(prop, p.value);
                sObj.ApplyModifiedProperties();
                EditorUtility.SetDirty(so);
                AssetDatabase.SaveAssetIfDirty(so);

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = $"ScriptableObject property '{p.propertyPath}' set"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>
    /// Find ScriptableObject assets in the project, optionally filtered by type
    /// (accepts simple, full, or partial-qualified type name — same matching
    /// rules as ComponentTypeMatches).
    /// </summary>
    public class FindScriptableObjectsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "find_scriptable_objects";

        [Serializable]
        private class Params
        {
            public string typeName; // optional filter
            public string searchInFolder; // optional Asset folder
            public int limit = 200;
        }

        [Serializable]
        public class SoEntry
        {
            public string name;
            public string assetPath;
            public string instanceId;
            public string typeName;
            public string fullTypeName;
        }

        [Serializable]
        public class FindResult
        {
            public int totalFound;
            public List<SoEntry> assets = new List<SoEntry>();
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<Params>(request.parameters);
                string filter = "t:ScriptableObject";
                string[] folders = string.IsNullOrEmpty(p.searchInFolder) ? null : new[] { p.searchInFolder };
                var guids = AssetDatabase.FindAssets(filter, folders);
                var result = new FindResult();
                foreach (var g in guids)
                {
                    var path = AssetDatabase.GUIDToAssetPath(g);
                    var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                    if (asset == null) continue;
                    if (!string.IsNullOrEmpty(p.typeName) &&
                        !MCPHandlerUtilities.ComponentTypeMatches(asset.GetType(), p.typeName))
                        continue;
                    if (result.assets.Count >= p.limit) { result.totalFound++; continue; }
                    result.assets.Add(new SoEntry
                    {
                        name = asset.name,
                        assetPath = path,
                        instanceId = asset.GetInstanceID().ToString(),
                        typeName = asset.GetType().Name,
                        fullTypeName = asset.GetType().FullName,
                    });
                    result.totalFound++;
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
