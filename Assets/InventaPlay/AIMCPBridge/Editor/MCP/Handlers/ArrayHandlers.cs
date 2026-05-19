using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Shared helpers for array/list SerializedProperty operations. All four array
    /// handlers below funnel through ResolveArrayProperty so component lookup,
    /// property validation, and undo/dirty bookkeeping live in one place.
    /// </summary>
    internal static class ArrayHandlerUtils
    {
        [Serializable]
        internal class ArrayParamsBase
        {
            public string instanceId;
            public string componentType;
            public string propertyPath;
        }

        /// <summary>Returned when resolution fails; handlers turn this into an ErrorResponse.</summary>
        internal struct ResolveError { public string code; public string message; }

        /// <summary>
        /// Validates parameters, locates the target component + SerializedProperty, and
        /// confirms it's an editable array. Returns null on success; otherwise a
        /// ResolveError that the calling handler converts to MCPResponse via ErrorResponse.
        /// </summary>
        internal static ResolveError? Resolve(
            ArrayParamsBase p,
            out Component component,
            out SerializedObject serialized,
            out SerializedProperty property)
        {
            component = null; serialized = null; property = null;

            if (!MCPSettings.Instance.EnableSceneModification)
                return new ResolveError { code = MCPErrorCodes.EditorBusy,
                    message = "Scene modification is disabled in MCP settings" };

            if (string.IsNullOrEmpty(p.instanceId) || string.IsNullOrEmpty(p.componentType)
                || string.IsNullOrEmpty(p.propertyPath))
                return new ResolveError { code = MCPErrorCodes.InvalidParameters,
                    message = "instanceId, componentType, and propertyPath are all required" };

            var go = GameObjectHandler.FindGameObjectByInstanceId(p.instanceId);
            if (go == null)
                return new ResolveError { code = MCPErrorCodes.GameObjectNotFound,
                    message = $"GameObject with instance ID '{p.instanceId}' not found" };

            foreach (var c in go.GetComponents<Component>())
            {
                if (c != null && MCPHandlerUtilities.ComponentTypeMatches(c.GetType(), p.componentType))
                {
                    component = c; break;
                }
            }
            if (component == null)
                return new ResolveError { code = MCPErrorCodes.ComponentNotFound,
                    message = $"Component '{p.componentType}' not found on GameObject" };

            serialized = new SerializedObject(component);
            property = serialized.FindProperty(p.propertyPath);
            if (property == null)
                return new ResolveError { code = MCPErrorCodes.PropertyNotFound,
                    message = $"Property '{p.propertyPath}' not found" };
            if (!property.isArray)
                return new ResolveError { code = MCPErrorCodes.InvalidParameters,
                    message = $"Property '{p.propertyPath}' is not an array/list" };
            if (!property.editable)
                return new ResolveError { code = MCPErrorCodes.PropertyReadOnly,
                    message = $"Property '{p.propertyPath}' is read-only" };
            return null;
        }

        /// <summary>
        /// Assign a string value into a SerializedProperty. Supports String / Integer /
        /// Float / Boolean / ObjectReference element types — enough for typical
        /// List&lt;string&gt; / List&lt;int&gt; / List&lt;Button&gt; fields. Throws for types
        /// we don't handle (caller turns it into an ErrorResponse).
        /// </summary>
        internal static void AssignPrimitive(SerializedProperty el, string valueStr)
        {
            switch (el.propertyType)
            {
                case SerializedPropertyType.String:
                    el.stringValue = valueStr ?? string.Empty; break;
                case SerializedPropertyType.Integer:
                    el.intValue = int.Parse(valueStr); break;
                case SerializedPropertyType.Float:
                    el.floatValue = float.Parse(valueStr); break;
                case SerializedPropertyType.Boolean:
                    el.boolValue = bool.Parse(valueStr); break;
                case SerializedPropertyType.ObjectReference:
                    if (string.IsNullOrEmpty(valueStr) || valueStr.ToLower() == "null")
                    {
                        el.objectReferenceValue = null; break;
                    }
                    if (int.TryParse(valueStr, out int iid))
                    {
                        var obj = EditorUtility.InstanceIDToObject(iid);
                        if (obj != null) { el.objectReferenceValue = obj; break; }
                    }
                    var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(valueStr);
                    if (asset == null)
                        throw new ArgumentException($"Could not resolve object reference: '{valueStr}'");
                    el.objectReferenceValue = asset;
                    break;
                default:
                    throw new ArgumentException(
                        $"Array element type '{el.propertyType}' not supported by array handlers. " +
                        "Use a typed command or populate the field in the Inspector.");
            }
        }

        internal static void Commit(Component c, SerializedObject so, string undoLabel)
        {
            Undo.RecordObject(c, undoLabel);
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(c);
        }
    }

    /// <summary>add_array_element: append (or insert at index) an element.</summary>
    public class AddArrayElementHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "add_array_element";

        [Serializable]
        private class Params : ArrayHandlerUtils.ArrayParamsBase
        {
            public int index = -1;   // -1 = append
            public string value;     // optional initial value for primitive element types
        }

        [Serializable]
        private class Result { public bool success; public string message; public int index; public int newSize; }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var p = ParseParameters<Params>(request.parameters);
            var err = ArrayHandlerUtils.Resolve(p, out var comp, out var so, out var prop);
            if (err.HasValue) return Task.FromResult(ErrorResponse(request.id, err.Value.code, err.Value.message));

            int insertAt = p.index < 0 || p.index > prop.arraySize ? prop.arraySize : p.index;
            try
            {
                prop.InsertArrayElementAtIndex(insertAt);
                if (p.value != null)
                {
                    var el = prop.GetArrayElementAtIndex(insertAt);
                    ArrayHandlerUtils.AssignPrimitive(el, p.value);
                }
                ArrayHandlerUtils.Commit(comp, so, "MCP Add Array Element");
                return Task.FromResult(SuccessResponse(request.id, new Result
                {
                    success = true,
                    message = $"Inserted element at [{insertAt}]",
                    index = insertAt,
                    newSize = prop.arraySize
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>set_array_element: overwrite element at index with a primitive value.</summary>
    public class SetArrayElementHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_array_element";

        [Serializable]
        private class Params : ArrayHandlerUtils.ArrayParamsBase
        {
            public int index;
            public string value;
        }

        [Serializable]
        private class Result { public bool success; public string message; public int index; }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var p = ParseParameters<Params>(request.parameters);
            var err = ArrayHandlerUtils.Resolve(p, out var comp, out var so, out var prop);
            if (err.HasValue) return Task.FromResult(ErrorResponse(request.id, err.Value.code, err.Value.message));

            if (p.index < 0 || p.index >= prop.arraySize)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                    $"index {p.index} out of range for array of size {prop.arraySize}"));
            }

            try
            {
                var el = prop.GetArrayElementAtIndex(p.index);
                ArrayHandlerUtils.AssignPrimitive(el, p.value);
                ArrayHandlerUtils.Commit(comp, so, "MCP Set Array Element");
                return Task.FromResult(SuccessResponse(request.id, new Result
                {
                    success = true,
                    message = $"Set element at [{p.index}]",
                    index = p.index
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>remove_array_element: delete element at index.</summary>
    public class RemoveArrayElementHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "remove_array_element";

        [Serializable]
        private class Params : ArrayHandlerUtils.ArrayParamsBase
        {
            public int index;
        }

        [Serializable]
        private class Result { public bool success; public string message; public int newSize; }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var p = ParseParameters<Params>(request.parameters);
            var err = ArrayHandlerUtils.Resolve(p, out var comp, out var so, out var prop);
            if (err.HasValue) return Task.FromResult(ErrorResponse(request.id, err.Value.code, err.Value.message));

            if (p.index < 0 || p.index >= prop.arraySize)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                    $"index {p.index} out of range for array of size {prop.arraySize}"));
            }

            try
            {
                // For ObjectReference elements DeleteArrayElementAtIndex first nulls the
                // reference then a second call removes the slot. For primitives a single
                // call removes the slot. Unify by looping until size decreases.
                int before = prop.arraySize;
                int guard = 0;
                while (prop.arraySize == before && guard++ < 4)
                    prop.DeleteArrayElementAtIndex(p.index);

                ArrayHandlerUtils.Commit(comp, so, "MCP Remove Array Element");
                return Task.FromResult(SuccessResponse(request.id, new Result
                {
                    success = true,
                    message = $"Removed element at [{p.index}]",
                    newSize = prop.arraySize
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>clear_array: empty the list.</summary>
    public class ClearArrayHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "clear_array";

        [Serializable]
        private class Params : ArrayHandlerUtils.ArrayParamsBase { }

        [Serializable]
        private class Result { public bool success; public string message; public int previousSize; }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var p = ParseParameters<Params>(request.parameters);
            var err = ArrayHandlerUtils.Resolve(p, out var comp, out var so, out var prop);
            if (err.HasValue) return Task.FromResult(ErrorResponse(request.id, err.Value.code, err.Value.message));

            int prev = prop.arraySize;
            try
            {
                prop.ClearArray();
                ArrayHandlerUtils.Commit(comp, so, "MCP Clear Array");
                return Task.FromResult(SuccessResponse(request.id, new Result
                {
                    success = true,
                    message = $"Cleared array (was size {prev})",
                    previousSize = prev
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
