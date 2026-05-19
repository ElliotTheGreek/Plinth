using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for create_scriptable_object command - creates ScriptableObject assets
    /// </summary>
    public class CreateScriptableObjectHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "create_scriptable_object";

        [Serializable]
        private class CreateSOParams
        {
            public string typeName;
            public string savePath;
            public string initialValues; // JSON object of property name -> value
        }

        [Serializable]
        private class CreateSOResult
        {
            public string assetPath;
            public string typeName;
            public string instanceId;
            public string message;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<CreateSOParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.typeName))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "typeName is required"));
                }

                if (string.IsNullOrEmpty(parameters.savePath))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "savePath is required"));
                }

                // Validate save path
                if (!parameters.savePath.StartsWith("Assets/"))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "savePath must start with 'Assets/'"));
                }

                if (!parameters.savePath.EndsWith(".asset"))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "savePath must end with '.asset'"));
                }

                // Find the ScriptableObject type
                Type soType = FindScriptableObjectType(parameters.typeName);
                if (soType == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters,
                        $"ScriptableObject type '{parameters.typeName}' not found. Ensure the full namespace is provided (e.g., 'Vertex.Core.Water.NozzleData')"));
                }

                // Create instance
                var instance = ScriptableObject.CreateInstance(soType);
                if (instance == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InternalError,
                        $"Failed to create instance of '{parameters.typeName}'"));
                }

                // Apply initial values if provided
                if (!string.IsNullOrEmpty(parameters.initialValues))
                {
                    ApplyInitialValues(instance, parameters.initialValues);
                }

                // Ensure directory exists
                string directory = System.IO.Path.GetDirectoryName(parameters.savePath);
                if (!string.IsNullOrEmpty(directory))
                {
                    // Convert backslashes to forward slashes for Unity
                    directory = directory.Replace("\\", "/");

                    if (!AssetDatabase.IsValidFolder(directory))
                    {
                        CreateFolderRecursive(directory);
                    }
                }

                // Check if asset already exists
                var existingAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(parameters.savePath);
                if (existingAsset != null)
                {
                    // Delete existing asset
                    AssetDatabase.DeleteAsset(parameters.savePath);
                }

                // Save as asset
                AssetDatabase.CreateAsset(instance, parameters.savePath);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                var result = new CreateSOResult
                {
                    assetPath = parameters.savePath,
                    typeName = soType.FullName,
                    instanceId = instance.GetInstanceID().ToString(),
                    message = $"ScriptableObject '{soType.Name}' created successfully at {parameters.savePath}"
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError, $"Error creating ScriptableObject: {ex.Message}"));
            }
        }

        private Type FindScriptableObjectType(string typeName)
        {
            // Search all assemblies for the type
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    // Skip dynamic assemblies
                    if (assembly.IsDynamic) continue;

                    // Try exact match first (full name with namespace)
                    var type = assembly.GetType(typeName);
                    if (type != null && typeof(ScriptableObject).IsAssignableFrom(type))
                    {
                        return type;
                    }

                    // Try partial match (just class name)
                    foreach (var t in assembly.GetTypes())
                    {
                        if (!typeof(ScriptableObject).IsAssignableFrom(t)) continue;

                        if (t.FullName == typeName || t.Name == typeName)
                        {
                            return t;
                        }
                    }
                }
                catch (System.Reflection.ReflectionTypeLoadException)
                {
                    // Skip assemblies that can't be searched
                }
                catch (Exception)
                {
                    // Skip problematic assemblies
                }
            }
            return null;
        }

        private void ApplyInitialValues(ScriptableObject instance, string initialValuesJson)
        {
            try
            {
                // Use SerializedObject for consistent Unity property handling
                var serializedObject = new SerializedObject(instance);

                // Parse the JSON into key-value pairs
                var values = ParseJsonToDictionary(initialValuesJson);

                foreach (var kvp in values)
                {
                    var property = serializedObject.FindProperty(kvp.Key);
                    if (property != null && property.editable)
                    {
                        SetPropertyValueFromString(property, kvp.Value);
                    }
                }

                serializedObject.ApplyModifiedPropertiesWithoutUndo();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[CreateScriptableObjectHandler] Failed to apply initial values: {ex.Message}");
            }
        }

        private Dictionary<string, string> ParseJsonToDictionary(string json)
        {
            var result = new Dictionary<string, string>();

            // Simple JSON parsing for flat key-value pairs
            // Strip outer braces
            json = json.Trim();
            if (json.StartsWith("{")) json = json.Substring(1);
            if (json.EndsWith("}")) json = json.Substring(0, json.Length - 1);

            // Split by commas (but not inside quotes)
            var pairs = SplitJsonPairs(json);

            foreach (var pair in pairs)
            {
                var colonIndex = pair.IndexOf(':');
                if (colonIndex > 0)
                {
                    var key = pair.Substring(0, colonIndex).Trim().Trim('"');
                    var value = pair.Substring(colonIndex + 1).Trim().Trim('"');
                    result[key] = value;
                }
            }

            return result;
        }

        private List<string> SplitJsonPairs(string json)
        {
            var pairs = new List<string>();
            int depth = 0;
            int start = 0;
            bool inQuotes = false;

            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '"' && (i == 0 || json[i - 1] != '\\'))
                {
                    inQuotes = !inQuotes;
                }
                else if (!inQuotes)
                {
                    if (c == '{' || c == '[') depth++;
                    else if (c == '}' || c == ']') depth--;
                    else if (c == ',' && depth == 0)
                    {
                        pairs.Add(json.Substring(start, i - start).Trim());
                        start = i + 1;
                    }
                }
            }

            // Add the last pair
            if (start < json.Length)
            {
                pairs.Add(json.Substring(start).Trim());
            }

            return pairs;
        }

        private void SetPropertyValueFromString(SerializedProperty prop, string valueStr)
        {
            switch (prop.propertyType)
            {
                case SerializedPropertyType.Integer:
                    if (int.TryParse(valueStr, out int intVal))
                        prop.intValue = intVal;
                    break;
                case SerializedPropertyType.Float:
                    if (float.TryParse(valueStr, out float floatVal))
                        prop.floatValue = floatVal;
                    break;
                case SerializedPropertyType.Boolean:
                    if (bool.TryParse(valueStr, out bool boolVal))
                        prop.boolValue = boolVal;
                    break;
                case SerializedPropertyType.String:
                    prop.stringValue = valueStr;
                    break;
                case SerializedPropertyType.Enum:
                    if (int.TryParse(valueStr, out int enumVal))
                        prop.enumValueIndex = enumVal;
                    else
                    {
                        // Try to find by name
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
                case SerializedPropertyType.Vector3:
                    prop.vector3Value = ParseVector3(valueStr);
                    break;
                case SerializedPropertyType.Vector2:
                    prop.vector2Value = ParseVector2(valueStr);
                    break;
                case SerializedPropertyType.Color:
                    prop.colorValue = ParseColor(valueStr);
                    break;
                // Add more types as needed
            }
        }

        private Vector3 ParseVector3(string str)
        {
            str = str.Replace("(", "").Replace(")", "").Trim();
            var parts = str.Split(',');
            if (parts.Length >= 3)
            {
                return new Vector3(
                    float.Parse(parts[0].Trim()),
                    float.Parse(parts[1].Trim()),
                    float.Parse(parts[2].Trim())
                );
            }
            return Vector3.zero;
        }

        private Vector2 ParseVector2(string str)
        {
            str = str.Replace("(", "").Replace(")", "").Trim();
            var parts = str.Split(',');
            if (parts.Length >= 2)
            {
                return new Vector2(
                    float.Parse(parts[0].Trim()),
                    float.Parse(parts[1].Trim())
                );
            }
            return Vector2.zero;
        }

        private Color ParseColor(string str)
        {
            str = str.Replace("RGBA", "").Replace("(", "").Replace(")", "").Trim();
            var parts = str.Split(',');
            float r = parts.Length > 0 ? float.Parse(parts[0].Trim()) : 0f;
            float g = parts.Length > 1 ? float.Parse(parts[1].Trim()) : 0f;
            float b = parts.Length > 2 ? float.Parse(parts[2].Trim()) : 0f;
            float a = parts.Length > 3 ? float.Parse(parts[3].Trim()) : 1f;
            return new Color(r, g, b, a);
        }

        private void CreateFolderRecursive(string folderPath)
        {
            string[] parts = folderPath.Replace("\\", "/").Split('/');
            string currentPath = parts[0]; // Should be "Assets"

            for (int i = 1; i < parts.Length; i++)
            {
                string newPath = currentPath + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(newPath))
                {
                    AssetDatabase.CreateFolder(currentPath, parts[i]);
                }
                currentPath = newPath;
            }
        }
    }
}
