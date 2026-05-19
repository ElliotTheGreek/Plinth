using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for getting volume profile information
    /// </summary>
    public class GetVolumeProfileHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_volume_profile";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<GetVolumeProfileParams>(request.parameters);

                VolumeProfile profile = null;

                // Get profile from volume component on GameObject
                if (!string.IsNullOrEmpty(parameters.volumeInstanceId))
                {
                    if (!int.TryParse(parameters.volumeInstanceId, out int instanceId))
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InvalidParameters, "Invalid volumeInstanceId format"));
                    }

                    var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
                    if (obj == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.GameObjectNotFound, $"GameObject not found with instanceId: {instanceId}"));
                    }

                    var volume = obj.GetComponent<Volume>();
                    if (volume == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPAssetErrorCodes.VolumeNotFound,
                            "GameObject does not have a Volume component"));
                    }

                    profile = volume.sharedProfile;
                }
                // Load profile from asset path
                else if (!string.IsNullOrEmpty(parameters.profilePath))
                {
                    profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(parameters.profilePath);
                }

                if (profile == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.VolumeProfileNotFound,
                        "Volume profile not found"));
                }

                var result = BuildVolumeProfileInfo(profile);
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private VolumeProfileInfo BuildVolumeProfileInfo(VolumeProfile profile)
        {
            var info = new VolumeProfileInfo
            {
                profileName = profile.name,
                assetPath = AssetDatabase.GetAssetPath(profile)
            };

            foreach (var component in profile.components)
            {
                if (component == null) continue;

                var componentInfo = new VolumeComponentInfo
                {
                    typeName = component.GetType().Name,
                    isActive = component.active
                };

                // Get all volume parameters via reflection
                var type = component.GetType();
                var fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);

                foreach (var field in fields)
                {
                    // Check if field is a VolumeParameter
                    if (!typeof(VolumeParameter).IsAssignableFrom(field.FieldType))
                        continue;

                    var param = field.GetValue(component) as VolumeParameter;
                    if (param == null) continue;

                    var paramInfo = new VolumeParameterInfo
                    {
                        name = field.Name,
                        type = field.FieldType.Name,
                        overrideState = param.overrideState
                    };

                    // Get the value using reflection
                    try
                    {
                        var valueProperty = param.GetType().GetProperty("value");
                        if (valueProperty != null)
                        {
                            var value = valueProperty.GetValue(param);
                            paramInfo.value = FormatParameterValue(value);
                        }
                    }
                    catch { }

                    componentInfo.parameters.Add(paramInfo);
                }

                info.components.Add(componentInfo);
            }

            return info;
        }

        private string FormatParameterValue(object value)
        {
            if (value == null) return "null";

            if (value is Color color)
            {
                return $"({color.r:F3}, {color.g:F3}, {color.b:F3}, {color.a:F3})";
            }
            else if (value is Vector2 v2)
            {
                return $"({v2.x:F3}, {v2.y:F3})";
            }
            else if (value is Vector3 v3)
            {
                return $"({v3.x:F3}, {v3.y:F3}, {v3.z:F3})";
            }
            else if (value is Vector4 v4)
            {
                return $"({v4.x:F3}, {v4.y:F3}, {v4.z:F3}, {v4.w:F3})";
            }
            else if (value is float f)
            {
                return f.ToString("F3");
            }

            return value.ToString();
        }
    }

    /// <summary>
    /// Handler for setting volume override parameters
    /// </summary>
    public class SetVolumeOverrideHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_volume_override";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<SetVolumeOverrideParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.profilePath))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "profilePath is required"));
                }

                if (string.IsNullOrEmpty(parameters.componentType))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "componentType is required"));
                }

                if (string.IsNullOrEmpty(parameters.parameterName))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "parameterName is required"));
                }

                var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(parameters.profilePath);
                if (profile == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.VolumeProfileNotFound,
                        $"Volume profile not found at path: {parameters.profilePath}"));
                }

                // Find the component
                VolumeComponent targetComponent = null;
                foreach (var component in profile.components)
                {
                    if (MCPHandlerUtilities.ComponentTypeMatches(component.GetType(), parameters.componentType))
                    {
                        targetComponent = component;
                        break;
                    }
                }

                if (targetComponent == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.PropertyNotSupported,
                        $"Component type '{parameters.componentType}' not found in profile"));
                }

                Undo.RecordObject(profile, "MCP Set Volume Override");

                // Find the parameter field
                var type = targetComponent.GetType();
                var field = type.GetField(parameters.parameterName, BindingFlags.Public | BindingFlags.Instance);

                if (field == null || !typeof(VolumeParameter).IsAssignableFrom(field.FieldType))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.PropertyNotSupported,
                        $"Parameter '{parameters.parameterName}' not found on component"));
                }

                var param = field.GetValue(targetComponent) as VolumeParameter;
                if (param == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.PropertyNotSupported,
                        $"Could not get parameter '{parameters.parameterName}'"));
                }

                // Set override state if specified
                if (parameters.overrideState)
                {
                    param.overrideState = parameters.overrideState;
                }

                // Set the value if provided
                if (!string.IsNullOrEmpty(parameters.value))
                {
                    var valueProperty = param.GetType().GetProperty("value");
                    if (valueProperty != null)
                    {
                        object convertedValue = ConvertValue(parameters.value, valueProperty.PropertyType);
                        if (convertedValue != null)
                        {
                            valueProperty.SetValue(param, convertedValue);
                        }
                    }
                }

                EditorUtility.SetDirty(profile);

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = $"Set {parameters.componentType}.{parameters.parameterName}"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private object ConvertValue(string value, Type targetType)
        {
            try
            {
                if (targetType == typeof(float))
                {
                    return float.Parse(value);
                }
                else if (targetType == typeof(int))
                {
                    return int.Parse(value);
                }
                else if (targetType == typeof(bool))
                {
                    return bool.Parse(value);
                }
                else if (targetType == typeof(Color))
                {
                    // Parse color from "(r, g, b, a)" or "r,g,b,a" format
                    value = value.Trim('(', ')');
                    var parts = value.Split(',');
                    if (parts.Length >= 3)
                    {
                        float r = float.Parse(parts[0].Trim());
                        float g = float.Parse(parts[1].Trim());
                        float b = float.Parse(parts[2].Trim());
                        float a = parts.Length >= 4 ? float.Parse(parts[3].Trim()) : 1f;
                        return new Color(r, g, b, a);
                    }
                }
                else if (targetType == typeof(Vector2))
                {
                    value = value.Trim('(', ')');
                    var parts = value.Split(',');
                    if (parts.Length >= 2)
                    {
                        float x = float.Parse(parts[0].Trim());
                        float y = float.Parse(parts[1].Trim());
                        return new Vector2(x, y);
                    }
                }
                else if (targetType == typeof(Vector3))
                {
                    value = value.Trim('(', ')');
                    var parts = value.Split(',');
                    if (parts.Length >= 3)
                    {
                        float x = float.Parse(parts[0].Trim());
                        float y = float.Parse(parts[1].Trim());
                        float z = float.Parse(parts[2].Trim());
                        return new Vector3(x, y, z);
                    }
                }
                else if (targetType == typeof(Vector4))
                {
                    value = value.Trim('(', ')');
                    var parts = value.Split(',');
                    if (parts.Length >= 4)
                    {
                        float x = float.Parse(parts[0].Trim());
                        float y = float.Parse(parts[1].Trim());
                        float z = float.Parse(parts[2].Trim());
                        float w = float.Parse(parts[3].Trim());
                        return new Vector4(x, y, z, w);
                    }
                }
                else if (targetType.IsEnum)
                {
                    return Enum.Parse(targetType, value);
                }
            }
            catch { }

            return null;
        }
    }
}
