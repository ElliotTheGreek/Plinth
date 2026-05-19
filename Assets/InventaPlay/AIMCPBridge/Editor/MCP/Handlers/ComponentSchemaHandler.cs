using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for get_component_schema command - provides reflection info about components
    /// </summary>
    public class GetComponentSchemaHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_component_schema";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<GetComponentSchemaParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.componentType))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "componentType is required"));
            }

            // Find the component type
            Type componentType = MCPHandlerUtilities.FindComponentType(parameters.componentType);
            if (componentType == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ComponentNotFound,
                    $"Component type '{parameters.componentType}' not found"));
            }

            var schema = new ComponentSchemaResult
            {
                componentType = componentType.Name,
                fullTypeName = componentType.FullName
            };

            try
            {
                // Get public methods
                var methods = componentType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
                foreach (var method in methods)
                {
                    // Skip property getters/setters and special methods
                    if (method.IsSpecialName) continue;

                    var methodSchema = new MethodSchema
                    {
                        name = method.Name,
                        returnType = method.ReturnType.Name,
                        isPublic = method.IsPublic,
                        isStatic = method.IsStatic
                    };

                    // Get parameters
                    var methodParams = method.GetParameters();
                    foreach (var param in methodParams)
                    {
                        methodSchema.parameters.Add(new ParameterSchema
                        {
                            name = param.Name,
                            type = param.ParameterType.Name,
                            hasDefaultValue = param.HasDefaultValue,
                            defaultValue = param.HasDefaultValue ? param.DefaultValue?.ToString() : null
                        });
                    }

                    schema.methods.Add(methodSchema);
                }

                // Get serializable properties using SerializedObject
                // Create a temporary instance to inspect
                var tempGO = new GameObject("__TempSchemaInspection__");
                try
                {
                    var tempComponent = tempGO.AddComponent(componentType);
                    var serializedObject = new SerializedObject(tempComponent);
                    var iterator = serializedObject.GetIterator();

                    if (iterator.NextVisible(true))
                    {
                        do
                        {
                            // Skip script reference
                            if (iterator.name == "m_Script") continue;

                            var propertySchema = new PropertySchema
                            {
                                name = iterator.name,
                                type = iterator.propertyType.ToString(),
                                isReadOnly = !iterator.editable,
                                isArray = iterator.isArray
                            };

                            // Try to get the actual field type
                            var fieldType = MCPHandlerUtilities.GetPropertyExpectedType(iterator);
                            if (fieldType != null)
                            {
                                propertySchema.type = fieldType.Name;
                            }

                            schema.properties.Add(propertySchema);
                        }
                        while (iterator.NextVisible(false));
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(tempGO);
                }

                return Task.FromResult(SuccessResponse(request.id, schema));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to get component schema: {ex.Message}"));
            }
        }
    }
}
