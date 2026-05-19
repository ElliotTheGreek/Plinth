using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEditor;
namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Shared utilities for MCP command handlers
    /// </summary>
    public static class MCPHandlerUtilities
    {
        /// <summary>
        /// Find a component type by name, searching all loaded assemblies
        /// </summary>
        /// <summary>
        /// True when a component instance's type matches the user-provided type
        /// name. Accepts simple name ("AudioSource"), full name with namespace
        /// ("Vertex.Core.Training.TrainingAudio"), or assembly-qualified name.
        /// Case-insensitive. Mirrors how the Inspector / prefab editor resolve
        /// type references.
        /// </summary>
        public static bool ComponentTypeMatches(Type type, string typeName)
        {
            if (type == null || string.IsNullOrEmpty(typeName)) return false;
            if (string.Equals(type.Name, typeName, StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(type.FullName) &&
                string.Equals(type.FullName, typeName, StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(type.AssemblyQualifiedName) &&
                type.AssemblyQualifiedName.StartsWith(typeName, StringComparison.OrdinalIgnoreCase)) return true;
            // Allow matching when the user passed "Namespace.Sub.Type" but the
            // type lives in a parent namespace — accept any FullName ending in
            // "." + typeName so partial qualified names work too.
            if (!string.IsNullOrEmpty(type.FullName) &&
                type.FullName.EndsWith("." + typeName, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static Type FindComponentType(string typeName)
        {
            if (string.IsNullOrEmpty(typeName))
                return null;

            // Try common Unity namespaces first for performance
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
                try
                {
                    foreach (var type in assembly.GetTypes())
                    {
                        if (!typeof(Component).IsAssignableFrom(type))
                            continue;

                        // Match by full type name, just class name, or
                        // partial-qualified suffix (e.g. "Sub.Type" matches
                        // "Root.Sub.Type"). Mirrors ComponentTypeMatches above.
                        if (ComponentTypeMatches(type, typeName))
                        {
                            return type;
                        }
                    }
                }
                catch
                {
                    // Some assemblies may throw exceptions when accessing types
                    continue;
                }
            }

            return null;
        }

        /// <summary>
        /// Set a SerializedProperty value from a string representation
        /// </summary>
        public static void SetPropertyValue(SerializedProperty prop, string valueStr)
        {
            if (prop == null)
                throw new ArgumentNullException(nameof(prop));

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
                    prop.vector3Value = ParseVector3(valueStr);
                    break;
                case SerializedPropertyType.Vector2:
                    prop.vector2Value = ParseVector2(valueStr);
                    break;
                case SerializedPropertyType.Vector4:
                    prop.vector4Value = ParseVector4(valueStr);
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
                    prop.colorValue = ParseColor(valueStr);
                    break;
                default:
                    throw new ArgumentException($"Cannot set property of type {prop.propertyType}");
            }
        }

        /// <summary>
        /// Set an object reference value on a SerializedProperty
        /// </summary>
        private static void SetObjectReferenceValue(SerializedProperty prop, string valueStr)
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

        /// <summary>
        /// Get the expected type for a SerializedProperty using reflection
        /// </summary>
        public static Type GetPropertyExpectedType(SerializedProperty property)
        {
            if (property == null)
                return null;

            // Get the serialized object's type
            var targetObject = property.serializedObject.targetObject;
            if (targetObject == null)
                return null;

            Type targetType = targetObject.GetType();
            string[] propertyPath = property.propertyPath.Split('.');

            FieldInfo fieldInfo = null;
            foreach (var pathComponent in propertyPath)
            {
                // Handle array element access (e.g., "Array.data[0]")
                if (pathComponent == "Array" || pathComponent.StartsWith("data["))
                    continue;

                fieldInfo = targetType.GetField(pathComponent, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (fieldInfo == null)
                    break;

                targetType = fieldInfo.FieldType;

                // Handle List<T> and array types
                if (targetType.IsGenericType && targetType.GetGenericTypeDefinition() == typeof(List<>))
                {
                    targetType = targetType.GetGenericArguments()[0];
                }
                else if (targetType.IsArray)
                {
                    targetType = targetType.GetElementType();
                }
            }

            return fieldInfo?.FieldType;
        }

        /// <summary>
        /// Check if a component type can only exist once per GameObject
        /// </summary>
        public static bool IsUniqueComponent(Type type)
        {
            if (type == null)
                return false;

            // Components that can only exist once per GameObject
            return type == typeof(Transform) ||
                   type == typeof(Rigidbody) ||
                   type == typeof(Rigidbody2D) ||
                   type == typeof(Camera) ||
                   type == typeof(AudioListener) ||
                   type == typeof(Animator) ||
                   type.GetCustomAttribute<RequireComponent>() != null;
        }

        /// <summary>
        /// Parse a Vector3 from string (supports formats: "x,y,z" or "(x,y,z)")
        /// </summary>
        public static Vector3 ParseVector3(string str)
        {
            str = str.Replace("(", "").Replace(")", "").Trim();
            var parts = str.Split(',');
            if (parts.Length < 3)
                throw new ArgumentException($"Invalid Vector3 format: '{str}'. Expected: 'x,y,z'");

            return new Vector3(
                float.Parse(parts[0].Trim()),
                float.Parse(parts[1].Trim()),
                float.Parse(parts[2].Trim())
            );
        }

        /// <summary>
        /// Parse a Vector2 from string (supports formats: "x,y" or "(x,y)")
        /// </summary>
        public static Vector2 ParseVector2(string str)
        {
            str = str.Replace("(", "").Replace(")", "").Trim();
            var parts = str.Split(',');
            if (parts.Length < 2)
                throw new ArgumentException($"Invalid Vector2 format: '{str}'. Expected: 'x,y'");

            return new Vector2(
                float.Parse(parts[0].Trim()),
                float.Parse(parts[1].Trim())
            );
        }

        /// <summary>
        /// Parse a Vector4 from string (supports formats: "x,y,z,w" or "(x,y,z,w)")
        /// </summary>
        public static Vector4 ParseVector4(string str)
        {
            str = str.Replace("(", "").Replace(")", "").Trim();
            var parts = str.Split(',');
            if (parts.Length < 4)
                throw new ArgumentException($"Invalid Vector4 format: '{str}'. Expected: 'x,y,z,w'");

            return new Vector4(
                float.Parse(parts[0].Trim()),
                float.Parse(parts[1].Trim()),
                float.Parse(parts[2].Trim()),
                float.Parse(parts[3].Trim())
            );
        }

        /// <summary>
        /// Parse a Color from string (supports formats: "r,g,b,a", "r,g,b", or "RGBA(r,g,b,a)")
        /// </summary>
        public static Color ParseColor(string str)
        {
            str = str.Replace("RGBA", "").Replace("RGB", "").Replace("(", "").Replace(")", "").Trim();
            var parts = str.Split(',');
            if (parts.Length < 3)
                throw new ArgumentException($"Invalid Color format: '{str}'. Expected: 'r,g,b' or 'r,g,b,a'");

            float r = float.Parse(parts[0].Trim());
            float g = float.Parse(parts[1].Trim());
            float b = float.Parse(parts[2].Trim());
            float a = parts.Length > 3 ? float.Parse(parts[3].Trim()) : 1f;

            return new Color(r, g, b, a);
        }

        /// <summary>
        /// Convert an object to the expected parameter type for method invocation
        /// </summary>
        public static object ConvertParameterValue(object value, Type targetType)
        {
            if (value == null)
                return null;

            // If already the correct type, return as-is
            if (targetType.IsAssignableFrom(value.GetType()))
                return value;

            // Handle string conversions
            if (value is string strValue)
            {
                if (targetType == typeof(int))
                    return int.Parse(strValue);
                if (targetType == typeof(float))
                    return float.Parse(strValue);
                if (targetType == typeof(bool))
                    return bool.Parse(strValue);
                if (targetType == typeof(Vector3))
                    return ParseVector3(strValue);
                if (targetType == typeof(Vector2))
                    return ParseVector2(strValue);
                if (targetType == typeof(Color))
                    return ParseColor(strValue);
            }

            // Try general conversion
            try
            {
                return Convert.ChangeType(value, targetType);
            }
            catch
            {
                throw new ArgumentException($"Cannot convert value '{value}' to type {targetType.Name}");
            }
        }
    }
}
