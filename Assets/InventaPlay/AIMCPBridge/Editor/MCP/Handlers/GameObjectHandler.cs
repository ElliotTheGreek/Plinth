using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for GameObject-related commands
    /// </summary>
    public class GameObjectHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_gameobject";

        [Serializable]
        private class GetGameObjectParams
        {
            public string instanceId;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<GetGameObjectParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            var go = FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, $"GameObject with instance ID '{parameters.instanceId}' not found"));
            }

            var info = BuildGameObjectInfo(go);
            return Task.FromResult(SuccessResponse(request.id, info));
        }

        public static GameObject FindGameObjectByInstanceId(string instanceIdStr)
        {
            if (!int.TryParse(instanceIdStr, out int instanceId))
                return null;

            // Search all objects in the scene
            var allObjects = UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None);
            foreach (var go in allObjects)
            {
                if (go.GetInstanceID() == instanceId)
                    return go;
            }

            // Also try EditorUtility for prefabs and inactive objects
            var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
            return obj;
        }

        public static GameObjectInfo BuildGameObjectInfo(GameObject go)
        {
            var info = new GameObjectInfo
            {
                instanceId = go.GetInstanceID().ToString(),
                name = go.name,
                activeSelf = go.activeSelf,
                activeInHierarchy = go.activeInHierarchy,
                tag = go.tag,
                layer = go.layer,
                isStatic = go.isStatic,
                transform = new TransformInfo
                {
                    position = new Vector3Data(go.transform.position),
                    rotation = new Vector3Data(go.transform.eulerAngles),
                    localScale = new Vector3Data(go.transform.localScale),
                    localPosition = new Vector3Data(go.transform.localPosition),
                    localRotation = new Vector3Data(go.transform.localEulerAngles)
                },
                components = new List<ComponentSummary>()
            };

            foreach (var component in go.GetComponents<Component>())
            {
                if (component == null) continue;

                var summary = new ComponentSummary
                {
                    typeName = component.GetType().Name,
                    fullTypeName = component.GetType().FullName,
                    enabled = true
                };

                // Check if component has enabled property
                if (component is Behaviour behaviour)
                {
                    summary.enabled = behaviour.enabled;
                }
                else if (component is Renderer renderer)
                {
                    summary.enabled = renderer.enabled;
                }
                else if (component is Collider collider)
                {
                    summary.enabled = collider.enabled;
                }

                info.components.Add(summary);
            }

            return info;
        }
    }

    /// <summary>
    /// Handler for get_component command - gets detailed component info
    /// </summary>
    public class GetComponentHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_component";

        [Serializable]
        private class GetComponentParams
        {
            public string instanceId;
            public string componentType;
        }

        [Serializable]
        private class ComponentDetailResult
        {
            public string typeName;
            public string fullTypeName;
            public bool enabled;
            public List<PropertyData> properties = new List<PropertyData>();
        }

        [Serializable]
        private class PropertyData
        {
            public string name;
            public string type;
            public string value;
            public bool isReadOnly;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<GetComponentParams>(request.parameters);

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, $"GameObject with instance ID '{parameters.instanceId}' not found"));
            }

            // Find the component by type name
            Component targetComponent = null;
            foreach (var component in go.GetComponents<Component>())
            {
                if (component != null && MCPHandlerUtilities.ComponentTypeMatches(component.GetType(), parameters.componentType))
                {
                    targetComponent = component;
                    break;
                }
            }

            if (targetComponent == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ComponentNotFound, $"Component '{parameters.componentType}' not found on GameObject"));
            }

            var result = new ComponentDetailResult
            {
                typeName = targetComponent.GetType().Name,
                fullTypeName = targetComponent.GetType().FullName,
                enabled = true
            };

            // Check enabled state
            if (targetComponent is Behaviour behaviour)
            {
                result.enabled = behaviour.enabled;
            }

            // Get serialized properties using SerializedObject for better Unity integration
            var serializedObject = new SerializedObject(targetComponent);
            var iterator = serializedObject.GetIterator();

            if (iterator.NextVisible(true))
            {
                do
                {
                    // Skip script reference
                    if (iterator.name == "m_Script") continue;

                    var propData = new PropertyData
                    {
                        name = iterator.name,
                        type = iterator.propertyType.ToString(),
                        value = GetPropertyValueString(iterator),
                        isReadOnly = !iterator.editable
                    };

                    result.properties.Add(propData);
                }
                while (iterator.NextVisible(false));
            }

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private string GetPropertyValueString(SerializedProperty prop)
        {
            // Arrays/Lists of primitives: show indexed content so agents can edit them.
            // Non-primitive element types fall through to a summary count to avoid flooding.
            if (prop.isArray && prop.propertyType != SerializedPropertyType.String)
            {
                return SummarizeArrayProperty(prop);
            }

            switch (prop.propertyType)
            {
                case SerializedPropertyType.Integer:
                    return prop.intValue.ToString();
                case SerializedPropertyType.Float:
                    return prop.floatValue.ToString("F4");
                case SerializedPropertyType.Boolean:
                    return prop.boolValue.ToString();
                case SerializedPropertyType.String:
                    return prop.stringValue;
                case SerializedPropertyType.Vector2:
                    return $"({prop.vector2Value.x:F2}, {prop.vector2Value.y:F2})";
                case SerializedPropertyType.Vector3:
                    return $"({prop.vector3Value.x:F2}, {prop.vector3Value.y:F2}, {prop.vector3Value.z:F2})";
                case SerializedPropertyType.Vector4:
                    var v4 = prop.vector4Value;
                    return $"({v4.x:F2}, {v4.y:F2}, {v4.z:F2}, {v4.w:F2})";
                case SerializedPropertyType.Color:
                    var c = prop.colorValue;
                    return $"RGBA({c.r:F2}, {c.g:F2}, {c.b:F2}, {c.a:F2})";
                case SerializedPropertyType.Quaternion:
                    var q = prop.quaternionValue;
                    return $"({q.x:F2}, {q.y:F2}, {q.z:F2}, {q.w:F2})";
                case SerializedPropertyType.ObjectReference:
                    return prop.objectReferenceValue != null ? prop.objectReferenceValue.name : "null";
                case SerializedPropertyType.Enum:
                    return prop.enumDisplayNames.Length > prop.enumValueIndex && prop.enumValueIndex >= 0
                        ? prop.enumDisplayNames[prop.enumValueIndex]
                        : prop.enumValueIndex.ToString();
                case SerializedPropertyType.Bounds:
                    var b = prop.boundsValue;
                    return $"Center: {b.center}, Size: {b.size}";
                case SerializedPropertyType.Rect:
                    var r = prop.rectValue;
                    return $"(x:{r.x:F2}, y:{r.y:F2}, w:{r.width:F2}, h:{r.height:F2})";
                case SerializedPropertyType.LayerMask:
                    return prop.intValue.ToString();
                default:
                    return $"[{prop.propertyType}]";
            }
        }

        /// <summary>
        /// Builds a human + LLM readable summary of an array/list property. Primitive
        /// element types emit every entry with its index so an agent can call
        /// set_array_element(index, value) confidently. Complex element types fall back
        /// to a count so we don't overflow a single-line value field.
        /// </summary>
        private static string SummarizeArrayProperty(SerializedProperty prop)
        {
            int size = prop.arraySize;
            if (size == 0) return "[] (size=0)";

            // Peek first element to decide if element type is trivially printable.
            var first = prop.GetArrayElementAtIndex(0);
            bool printable = first.propertyType == SerializedPropertyType.String
                          || first.propertyType == SerializedPropertyType.Integer
                          || first.propertyType == SerializedPropertyType.Float
                          || first.propertyType == SerializedPropertyType.Boolean
                          || first.propertyType == SerializedPropertyType.ObjectReference;

            if (!printable) return $"[Array size={size}]";

            var sb = new System.Text.StringBuilder();
            sb.Append('[').Append(size).Append("] ");
            const int maxPreview = 32;
            int limit = System.Math.Min(size, maxPreview);
            for (int i = 0; i < limit; i++)
            {
                var el = prop.GetArrayElementAtIndex(i);
                string v;
                switch (el.propertyType)
                {
                    case SerializedPropertyType.String:
                        v = "\"" + (el.stringValue ?? string.Empty).Replace("\"", "\\\"") + "\"";
                        break;
                    case SerializedPropertyType.Integer: v = el.intValue.ToString(); break;
                    case SerializedPropertyType.Float: v = el.floatValue.ToString("F4"); break;
                    case SerializedPropertyType.Boolean: v = el.boolValue.ToString(); break;
                    case SerializedPropertyType.ObjectReference:
                        v = el.objectReferenceValue != null ? el.objectReferenceValue.name : "null"; break;
                    default: v = "?"; break;
                }
                if (i > 0) sb.Append(" | ");
                sb.Append(i).Append(": ").Append(v);
            }
            if (size > maxPreview) sb.Append(" | \u2026(").Append(size - maxPreview).Append(" more)");
            return sb.ToString();
        }
    }

    /// <summary>
    /// Handler for create_gameobject command
    /// </summary>
    public class CreateGameObjectHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "create_gameobject";

        [Serializable]
        private class CreateParams
        {
            public string name = "New GameObject";
            public string parentId;
            public Vector3Data position;
            public Vector3Data rotation;
            public Vector3Data scale;
            public int? layer;
            public List<string> components = new List<string>();
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<CreateParams>(request.parameters);

            // Create the GameObject
            var go = new GameObject(parameters.name);
            Undo.RegisterCreatedObjectUndo(go, "MCP Create GameObject");

            // Set parent if specified
            GameObject parentGO = null;
            if (!string.IsNullOrEmpty(parameters.parentId))
            {
                parentGO = GameObjectHandler.FindGameObjectByInstanceId(parameters.parentId);
                if (parentGO != null)
                {
                    // If parent is a UI element, add RectTransform before parenting
                    if (parentGO.GetComponent<RectTransform>() != null || parentGO.GetComponent<Canvas>() != null)
                    {
                        if (go.GetComponent<RectTransform>() == null)
                            go.AddComponent<RectTransform>();
                    }

                    go.transform.SetParent(parentGO.transform, false);

                    // Inherit parent layer
                    go.layer = parentGO.layer;
                }
            }

            // JsonUtility instantiates Vector3Data fields to (0,0,0) even when
            // absent from the JSON, so we must test presence against the raw
            // payload — otherwise missing `scale` silently zeros the object.
            string raw = request.parameters;

            if (JsonHasKey(raw, "position") && parameters.position != null)
            {
                go.transform.localPosition = parameters.position.ToVector3();
            }

            if (JsonHasKey(raw, "rotation") && parameters.rotation != null)
            {
                go.transform.localEulerAngles = parameters.rotation.ToVector3();
            }

            // Scale defaults to 1,1,1 when not explicitly provided.
            if (JsonHasKey(raw, "scale") && parameters.scale != null)
                go.transform.localScale = parameters.scale.ToVector3();
            else
                go.transform.localScale = Vector3.one;

            // Set layer explicitly if provided
            if (parameters.layer.HasValue)
                go.layer = parameters.layer.Value;

            // Add components
            foreach (var componentName in parameters.components)
            {
                var type = FindComponentType(componentName);
                if (type != null)
                {
                    go.AddComponent(type);
                }
            }

            EditorUtility.SetDirty(go);

            var result = new CreateGameObjectResult
            {
                instanceId = go.GetInstanceID().ToString(),
                name = go.name
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private Type FindComponentType(string typeName)
        {
            // Try common Unity namespaces first
            var namespaces = new[] { "UnityEngine.", "UnityEngine.UI.", "" };

            foreach (var ns in namespaces)
            {
                var type = Type.GetType($"{ns}{typeName}, UnityEngine");
                if (type != null && typeof(Component).IsAssignableFrom(type))
                    return type;

                type = Type.GetType($"{ns}{typeName}, UnityEngine.UI");
                if (type != null && typeof(Component).IsAssignableFrom(type))
                    return type;
            }

            // Search all loaded assemblies for custom component types
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                // Try exact match first
                foreach (var type in assembly.GetTypes())
                {
                    if (!typeof(Component).IsAssignableFrom(type)) continue;

                    // Match by full type name or just class name
                    if (type.FullName == typeName || type.Name == typeName)
                    {
                        return type;
                    }
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Handler for modify_gameobject command
    /// </summary>
    public class ModifyGameObjectHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "modify_gameobject";

        [Serializable]
        private class ModifyParams
        {
            public string instanceId;
            public string name;
            public bool? active;
            public string parentId;
            public Vector3Data position;
            public Vector3Data rotation;
            public Vector3Data scale;
            public int? layer;
            public string space;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<ModifyParams>(request.parameters);

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, $"GameObject not found"));
            }

            Undo.RecordObject(go, "MCP Modify GameObject");
            Undo.RecordObject(go.transform, "MCP Modify Transform");

            // Handle name and active state first (no transform impact)
            if (!string.IsNullOrEmpty(parameters.name))
            {
                go.name = parameters.name;
            }

            if (parameters.active.HasValue)
            {
                go.SetActive(parameters.active.Value);
            }

            // JsonUtility instantiates Vector3Data fields to (0,0,0) even when
            // absent from the JSON, so we test presence against the raw payload.
            string raw = request.parameters;
            bool hasPosition = JsonHasKey(raw, "position") && parameters.position != null;
            bool hasRotation = JsonHasKey(raw, "rotation") && parameters.rotation != null;
            bool hasScale    = JsonHasKey(raw, "scale")    && parameters.scale    != null;

            // Determine if explicit transforms are being set
            bool hasExplicitTransforms = hasPosition || hasRotation || hasScale;

            // Save localScale before reparent so we can restore it
            Vector3 preReparentScale = go.transform.localScale;

            // Handle parent change BEFORE explicit transforms
            if (parameters.parentId != null)
            {
                if (string.IsNullOrEmpty(parameters.parentId))
                {
                    go.transform.SetParent(null, worldPositionStays: !hasExplicitTransforms);
                }
                else
                {
                    var parent = GameObjectHandler.FindGameObjectByInstanceId(parameters.parentId);
                    if (parent != null)
                    {
                        // If new parent is UI, ensure child has RectTransform
                        if (parent.GetComponent<RectTransform>() != null && go.GetComponent<RectTransform>() == null)
                            go.AddComponent<RectTransform>();

                        go.transform.SetParent(parent.transform, worldPositionStays: !hasExplicitTransforms);
                    }
                }

                // Restore localScale if no explicit scale was provided
                // (SetParent with worldPositionStays can distort localScale)
                if (!hasScale)
                    go.transform.localScale = preReparentScale;
            }

            // Apply explicit transforms AFTER parent change
            if (hasPosition)
            {
                go.transform.localPosition = parameters.position.ToVector3();
            }

            if (hasRotation)
            {
                go.transform.localEulerAngles = parameters.rotation.ToVector3();
            }

            if (hasScale)
            {
                go.transform.localScale = parameters.scale.ToVector3();
            }

            if (parameters.layer.HasValue)
            {
                go.layer = parameters.layer.Value;
            }

            EditorUtility.SetDirty(go);

            return Task.FromResult(SuccessResponse(request.id, new SuccessResult
            {
                success = true,
                message = "GameObject modified successfully"
            }));
        }
    }

    /// <summary>
    /// Handler for delete_gameobject command
    /// </summary>
    public class DeleteGameObjectHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "delete_gameobject";

        [Serializable]
        private class DeleteParams
        {
            public string instanceId;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<DeleteParams>(request.parameters);

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, $"GameObject not found"));
            }

            Undo.DestroyObjectImmediate(go);

            return Task.FromResult(SuccessResponse(request.id, new SuccessResult
            {
                success = true,
                message = "GameObject deleted successfully"
            }));
        }
    }

    /// <summary>
    /// Handler for set_component_value command
    /// </summary>
    public class SetComponentValueHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_component_value";

        [Serializable]
        private class SetValueParams
        {
            public string instanceId;
            public string componentType;
            public string propertyName;
            public string value;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<SetValueParams>(request.parameters);

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "GameObject not found"));
            }

            // Find the component
            Component targetComponent = null;
            foreach (var component in go.GetComponents<Component>())
            {
                if (component != null && MCPHandlerUtilities.ComponentTypeMatches(component.GetType(), parameters.componentType))
                {
                    targetComponent = component;
                    break;
                }
            }

            if (targetComponent == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ComponentNotFound, $"Component '{parameters.componentType}' not found"));
            }

            // Use SerializedObject to set the value
            var serializedObject = new SerializedObject(targetComponent);
            var property = serializedObject.FindProperty(parameters.propertyName);

            if (property == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.PropertyNotFound, $"Property '{parameters.propertyName}' not found"));
            }

            if (!property.editable)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.PropertyReadOnly, $"Property '{parameters.propertyName}' is read-only"));
            }

            Undo.RecordObject(targetComponent, "MCP Set Component Value");

            try
            {
                SetPropertyValue(property, parameters.value);
                serializedObject.ApplyModifiedProperties();
                EditorUtility.SetDirty(targetComponent);

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = $"Property '{parameters.propertyName}' set successfully"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private void SetPropertyValue(SerializedProperty prop, string valueStr)
        {
            switch (prop.propertyType)
            {
                case SerializedPropertyType.Integer:
                    prop.intValue = int.Parse(valueStr);
                    break;
                case SerializedPropertyType.Float:
                    prop.floatValue = float.Parse(valueStr);
                    break;
                case SerializedPropertyType.Boolean:
                    prop.boolValue = bool.Parse(valueStr);
                    break;
                case SerializedPropertyType.String:
                    prop.stringValue = valueStr;
                    break;
                case SerializedPropertyType.Vector3:
                    // Parse format: (x, y, z) or x,y,z
                    var v3 = ParseVector3(valueStr);
                    prop.vector3Value = v3;
                    break;
                case SerializedPropertyType.Vector2:
                    var v2 = ParseVector2(valueStr);
                    prop.vector2Value = v2;
                    break;
                case SerializedPropertyType.ObjectReference:
                    SetObjectReferenceValue(prop, valueStr);
                    break;
                case SerializedPropertyType.Enum:
                    // Try parsing as int index first, then as enum name
                    if (int.TryParse(valueStr, out int enumIndex))
                    {
                        prop.enumValueIndex = enumIndex;
                    }
                    else
                    {
                        // Try to find enum value by name
                        var enumNames = prop.enumNames;
                        for (int i = 0; i < enumNames.Length; i++)
                        {
                            if (enumNames[i].Equals(valueStr, StringComparison.OrdinalIgnoreCase))
                            {
                                prop.enumValueIndex = i;
                                break;
                            }
                        }
                    }
                    break;
                case SerializedPropertyType.Color:
                    var color = ParseColor(valueStr);
                    prop.colorValue = color;
                    break;
                default:
                    throw new ArgumentException($"Cannot set property of type {prop.propertyType}");
            }
        }

        private void SetObjectReferenceValue(SerializedProperty prop, string valueStr)
        {
            // Handle null/clear case
            if (string.IsNullOrEmpty(valueStr) || valueStr.ToLower() == "null")
            {
                prop.objectReferenceValue = null;
                return;
            }

            // Try as instanceId first (for scene objects like GameObjects, Components)
            if (int.TryParse(valueStr, out int instanceId))
            {
                var obj = EditorUtility.InstanceIDToObject(instanceId);
                if (obj != null)
                {
                    prop.objectReferenceValue = obj;
                    return;
                }
            }

            // Try as asset path (for assets like Materials, ScriptableObjects, Textures, etc.)
            var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(valueStr);
            if (asset != null)
            {
                prop.objectReferenceValue = asset;
                return;
            }

            throw new ArgumentException($"Could not resolve object reference: '{valueStr}'. Provide a valid instanceId (for scene objects) or asset path (for assets).");
        }

        private Color ParseColor(string str)
        {
            // Support formats: "r,g,b,a" or "r,g,b" or "RGBA(r,g,b,a)"
            str = str.Replace("RGBA", "").Replace("(", "").Replace(")", "").Trim();
            var parts = str.Split(',');
            float r = float.Parse(parts[0].Trim());
            float g = float.Parse(parts[1].Trim());
            float b = float.Parse(parts[2].Trim());
            float a = parts.Length > 3 ? float.Parse(parts[3].Trim()) : 1f;
            return new Color(r, g, b, a);
        }

        private Vector3 ParseVector3(string str)
        {
            str = str.Replace("(", "").Replace(")", "").Trim();
            var parts = str.Split(',');
            return new Vector3(
                float.Parse(parts[0].Trim()),
                float.Parse(parts[1].Trim()),
                float.Parse(parts[2].Trim())
            );
        }

        private Vector2 ParseVector2(string str)
        {
            str = str.Replace("(", "").Replace(")", "").Trim();
            var parts = str.Split(',');
            return new Vector2(
                float.Parse(parts[0].Trim()),
                float.Parse(parts[1].Trim())
            );
        }
    }

    /// <summary>
    /// Handler for add_component command - adds a component to a GameObject
    /// </summary>
    public class AddComponentHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "add_component";

        [Serializable]
        private class AddComponentParams
        {
            public string instanceId;
            public string componentType;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<AddComponentParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            if (string.IsNullOrEmpty(parameters.componentType))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "componentType is required"));
            }

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, $"GameObject with instance ID '{parameters.instanceId}' not found"));
            }

            var type = FindComponentType(parameters.componentType);
            if (type == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ComponentNotFound, $"Component type '{parameters.componentType}' not found"));
            }

            Undo.RecordObject(go, "MCP Add Component");
            var component = go.AddComponent(type);
            EditorUtility.SetDirty(go);

            return Task.FromResult(SuccessResponse(request.id, new
            {
                success = true,
                message = $"Component '{parameters.componentType}' added successfully",
                instanceId = component.GetInstanceID().ToString()
            }));
        }

        private Type FindComponentType(string typeName)
        {
            var namespaces = new[] { "UnityEngine.", "UnityEngine.UI.", "" };
            foreach (var ns in namespaces)
            {
                var type = Type.GetType($"{ns}{typeName}, UnityEngine");
                if (type != null && typeof(Component).IsAssignableFrom(type)) return type;
                type = Type.GetType($"{ns}{typeName}, UnityEngine.UI");
                if (type != null && typeof(Component).IsAssignableFrom(type)) return type;
            }
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                foreach (var type in assembly.GetTypes())
                {
                    if (!typeof(Component).IsAssignableFrom(type)) continue;
                    if (type.FullName == typeName || type.Name == typeName) return type;
                }
            }
            return null;
        }
    }

    /// <summary>
    /// Handler for remove_component command - removes a component from a GameObject
    /// </summary>
    public class RemoveComponentHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "remove_component";

        [Serializable]
        private class RemoveComponentParams
        {
            public string instanceId;
            public string componentType;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<RemoveComponentParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            if (string.IsNullOrEmpty(parameters.componentType))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "componentType is required"));
            }

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, $"GameObject with instance ID '{parameters.instanceId}' not found"));
            }

            Component targetComponent = null;
            foreach (var component in go.GetComponents<Component>())
            {
                if (component != null && MCPHandlerUtilities.ComponentTypeMatches(component.GetType(), parameters.componentType))
                {
                    targetComponent = component;
                    break;
                }
            }

            if (targetComponent == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ComponentNotFound, $"Component '{parameters.componentType}' not found on GameObject"));
            }

            Undo.DestroyObjectImmediate(targetComponent);
            EditorUtility.SetDirty(go);

            return Task.FromResult(SuccessResponse(request.id, new SuccessResult
            {
                success = true,
                message = $"Component '{parameters.componentType}' removed successfully"
            }));
        }
    }

    /// <summary>
    /// Handler for set_object_reference command - dedicated tool for setting object references
    /// Provides a clearer API for linking GameObjects, Components, Materials, ScriptableObjects, etc.
    /// </summary>
    public class SetObjectReferenceHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_object_reference";

        [Serializable]
        private class SetObjectReferenceParams
        {
            public string targetInstanceId;
            public string componentType;
            public string propertyName;
            public string referenceType; // "instanceId" or "assetPath"
            public string referenceValue; // Can be null or empty to clear
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<SetObjectReferenceParams>(request.parameters);

            // Validate required parameters
            if (string.IsNullOrEmpty(parameters.targetInstanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "targetInstanceId is required"));
            }

            if (string.IsNullOrEmpty(parameters.componentType))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "componentType is required"));
            }

            if (string.IsNullOrEmpty(parameters.propertyName))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "propertyName is required"));
            }

            // Find the target GameObject
            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.targetInstanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "Target GameObject not found"));
            }

            // Find the component
            Component targetComponent = null;
            foreach (var component in go.GetComponents<Component>())
            {
                if (component != null && MCPHandlerUtilities.ComponentTypeMatches(component.GetType(), parameters.componentType))
                {
                    targetComponent = component;
                    break;
                }
            }

            if (targetComponent == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ComponentNotFound, $"Component '{parameters.componentType}' not found on target GameObject"));
            }

            // Get the property using SerializedObject
            var serializedObject = new SerializedObject(targetComponent);
            var property = serializedObject.FindProperty(parameters.propertyName);

            if (property == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.PropertyNotFound, $"Property '{parameters.propertyName}' not found on component"));
            }

            if (property.propertyType != SerializedPropertyType.ObjectReference)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters,
                    $"Property '{parameters.propertyName}' is not an ObjectReference type (it's {property.propertyType})"));
            }

            Undo.RecordObject(targetComponent, "MCP Set Object Reference");

            try
            {
                // Handle null/clear case
                if (string.IsNullOrEmpty(parameters.referenceValue))
                {
                    property.objectReferenceValue = null;
                }
                else if (parameters.referenceType == "instanceId")
                {
                    if (!int.TryParse(parameters.referenceValue, out int instanceId))
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InvalidParameters, "Invalid instanceId format - must be an integer"));
                    }

                    var referencedObj = EditorUtility.InstanceIDToObject(instanceId);
                    if (referencedObj == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.GameObjectNotFound,
                            $"Object with instanceId '{instanceId}' not found"));
                    }

                    property.objectReferenceValue = referencedObj;
                }
                else if (parameters.referenceType == "assetPath")
                {
                    var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(parameters.referenceValue);
                    if (asset == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.AssetNotFound,
                            $"Asset not found at path: {parameters.referenceValue}"));
                    }

                    property.objectReferenceValue = asset;
                }
                else
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters,
                        $"Invalid referenceType: '{parameters.referenceType}'. Use 'instanceId' or 'assetPath'"));
                }

                serializedObject.ApplyModifiedProperties();
                EditorUtility.SetDirty(targetComponent);

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = $"Object reference '{parameters.propertyName}' set successfully"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
