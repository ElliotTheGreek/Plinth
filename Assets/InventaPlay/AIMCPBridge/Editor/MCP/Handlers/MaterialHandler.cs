using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for getting material information
    /// </summary>
    public class GetMaterialHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_material";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<GetMaterialParams>(request.parameters);
                Material material = null;

                // Get material from asset path
                if (!string.IsNullOrEmpty(parameters.assetPath))
                {
                    material = AssetDatabase.LoadAssetAtPath<Material>(parameters.assetPath);
                    if (material == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPAssetErrorCodes.MaterialNotFound,
                            $"Material not found at: {parameters.assetPath}"));
                    }
                }
                // Get material from renderer on GameObject
                else if (!string.IsNullOrEmpty(parameters.instanceId))
                {
                    var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
                    if (go == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.GameObjectNotFound,
                            $"GameObject not found with ID: {parameters.instanceId}"));
                    }

                    var renderer = go.GetComponent<Renderer>();
                    if (renderer == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPAssetErrorCodes.RendererNotFound,
                            "GameObject does not have a Renderer component"));
                    }

                    int index = parameters.materialIndex;
                    if (index < 0 || index >= renderer.sharedMaterials.Length)
                    {
                        index = 0;
                    }

                    material = renderer.sharedMaterials[index];
                    if (material == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPAssetErrorCodes.MaterialNotFound,
                            $"Material at index {index} is null"));
                    }
                }
                else
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters,
                        "Either assetPath or instanceId is required"));
                }

                var result = BuildMaterialInfo(material);
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private MaterialInfo BuildMaterialInfo(Material material)
        {
            var info = new MaterialInfo
            {
                name = material.name,
                assetPath = AssetDatabase.GetAssetPath(material),
                shaderName = material.shader != null ? material.shader.name : "None",
                shaderPath = material.shader != null ? AssetDatabase.GetAssetPath(material.shader) : "",
                renderQueue = material.renderQueue,
                renderQueueName = GetRenderQueueName(material.renderQueue),
                enableInstancing = material.enableInstancing,
                doubleSidedGI = material.doubleSidedGI
            };

            // Get shader keywords
            info.enabledKeywords = new List<string>(material.shaderKeywords);

            // Get shader passes
            if (material.shader != null)
            {
                int passCount = material.passCount;
                for (int i = 0; i < passCount; i++)
                {
                    string passName = material.GetPassName(i);
                    if (!string.IsNullOrEmpty(passName))
                    {
                        info.shaderPassNames.Add(passName);
                    }
                }
            }

            // Get properties from shader
            if (material.shader != null)
            {
                int propertyCount = ShaderUtil.GetPropertyCount(material.shader);
                for (int i = 0; i < propertyCount; i++)
                {
                    string propName = ShaderUtil.GetPropertyName(material.shader, i);
                    var propType = ShaderUtil.GetPropertyType(material.shader, i);
                    string displayName = ShaderUtil.GetPropertyDescription(material.shader, i);

                    var propInfo = new MaterialPropertyInfo
                    {
                        name = propName,
                        displayName = displayName,
                        type = propType.ToString(),
                        details = new MaterialPropertyDetails()
                    };

                    // Get value based on type
                    switch (propType)
                    {
                        case ShaderUtil.ShaderPropertyType.Float:
                            propInfo.value = material.GetFloat(propName).ToString("F4");
                            break;

                        case ShaderUtil.ShaderPropertyType.Range:
                            propInfo.value = material.GetFloat(propName).ToString("F4");
                            propInfo.details.rangeMin = ShaderUtil.GetRangeLimits(material.shader, i, 1);
                            propInfo.details.rangeMax = ShaderUtil.GetRangeLimits(material.shader, i, 2);
                            break;

                        case ShaderUtil.ShaderPropertyType.Color:
                            var color = material.GetColor(propName);
                            propInfo.value = $"({color.r:F3}, {color.g:F3}, {color.b:F3}, {color.a:F3})";
                            propInfo.details.color = new ColorData(color);
                            break;

                        case ShaderUtil.ShaderPropertyType.Vector:
                            var vector = material.GetVector(propName);
                            propInfo.value = $"({vector.x:F3}, {vector.y:F3}, {vector.z:F3}, {vector.w:F3})";
                            propInfo.details.vector = new Vector4Data(vector);
                            break;

                        case ShaderUtil.ShaderPropertyType.TexEnv:
                            var texture = material.GetTexture(propName);
                            propInfo.value = texture != null ? texture.name : "None";
                            propInfo.details.texturePath = texture != null ? AssetDatabase.GetAssetPath(texture) : "";
                            propInfo.details.textureType = texture != null ? texture.GetType().Name : "";
                            propInfo.details.textureScale = new Vector2Data(material.GetTextureScale(propName));
                            propInfo.details.textureOffset = new Vector2Data(material.GetTextureOffset(propName));
                            break;
                    }

                    info.properties.Add(propInfo);
                }
            }

            return info;
        }

        private string GetRenderQueueName(int renderQueue)
        {
            if (renderQueue < 2000) return "Background";
            if (renderQueue < 2450) return "Geometry";
            if (renderQueue < 2500) return "AlphaTest";
            if (renderQueue < 3000) return "Transparent";
            return "Overlay";
        }
    }

    /// <summary>
    /// Handler for creating a new material
    /// </summary>
    public class CreateMaterialHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "create_material";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<CreateMaterialParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.shaderName))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "shaderName is required"));
                }

                if (string.IsNullOrEmpty(parameters.savePath))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "savePath is required"));
                }

                // Find shader
                var shader = Shader.Find(parameters.shaderName);
                if (shader == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.ShaderNotFound,
                        $"Shader not found: {parameters.shaderName}"));
                }

                // Create material
                var material = new Material(shader);
                material.name = !string.IsNullOrEmpty(parameters.materialName)
                    ? parameters.materialName
                    : System.IO.Path.GetFileNameWithoutExtension(parameters.savePath);

                // Apply initial properties
                if (parameters.initialProperties != null)
                {
                    // Set floats
                    if (parameters.initialProperties.floats != null)
                    {
                        foreach (var prop in parameters.initialProperties.floats)
                        {
                            if (material.HasProperty(prop.name))
                            {
                                material.SetFloat(prop.name, prop.value);
                            }
                        }
                    }

                    // Set colors
                    if (parameters.initialProperties.colors != null)
                    {
                        foreach (var prop in parameters.initialProperties.colors)
                        {
                            if (material.HasProperty(prop.name) && prop.value != null)
                            {
                                material.SetColor(prop.name, prop.value.ToColor());
                            }
                        }
                    }

                    // Enable keywords
                    if (parameters.initialProperties.keywords != null)
                    {
                        foreach (var keyword in parameters.initialProperties.keywords)
                        {
                            material.EnableKeyword(keyword);
                        }
                    }
                }

                // Ensure directory exists
                string directory = System.IO.Path.GetDirectoryName(parameters.savePath);
                if (!AssetDatabase.IsValidFolder(directory))
                {
                    // Create directory structure
                    string[] parts = directory.Replace("\\", "/").Split('/');
                    string currentPath = parts[0];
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

                // Save material
                AssetDatabase.CreateAsset(material, parameters.savePath);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                var result = new CreateMaterialResult
                {
                    assetPath = parameters.savePath,
                    name = material.name,
                    message = "Material created successfully"
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>
    /// Handler for setting material property
    /// </summary>
    public class SetMaterialPropertyHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_material_property";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<SetMaterialPropertyParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.assetPath))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "assetPath is required"));
                }

                var material = AssetDatabase.LoadAssetAtPath<Material>(parameters.assetPath);
                if (material == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.MaterialNotFound,
                        $"Material not found at: {parameters.assetPath}"));
                }

                Undo.RecordObject(material, "MCP Set Material Property");

                string propType = parameters.propertyType?.ToLower() ?? "float";

                switch (propType)
                {
                    case "float":
                        if (float.TryParse(parameters.value, out float floatVal))
                        {
                            material.SetFloat(parameters.propertyName, floatVal);
                        }
                        break;

                    case "int":
                        if (int.TryParse(parameters.value, out int intVal))
                        {
                            material.SetInt(parameters.propertyName, intVal);
                        }
                        break;

                    case "color":
                        var colorData = JsonUtility.FromJson<ColorData>(parameters.value);
                        if (colorData != null)
                        {
                            material.SetColor(parameters.propertyName, colorData.ToColor());
                        }
                        break;

                    case "vector":
                        var vectorData = JsonUtility.FromJson<Vector4Data>(parameters.value);
                        if (vectorData != null)
                        {
                            material.SetVector(parameters.propertyName, vectorData.ToVector4());
                        }
                        break;

                    case "texture":
                        var texture = AssetDatabase.LoadAssetAtPath<Texture>(parameters.value);
                        material.SetTexture(parameters.propertyName, texture);
                        break;

                    case "texturescale":
                        var scaleData = JsonUtility.FromJson<Vector2Data>(parameters.value);
                        if (scaleData != null)
                        {
                            material.SetTextureScale(parameters.propertyName, scaleData.ToVector2());
                        }
                        break;

                    case "textureoffset":
                        var offsetData = JsonUtility.FromJson<Vector2Data>(parameters.value);
                        if (offsetData != null)
                        {
                            material.SetTextureOffset(parameters.propertyName, offsetData.ToVector2());
                        }
                        break;

                    case "keyword":
                        if (parameters.keywordEnabled)
                        {
                            material.EnableKeyword(parameters.propertyName);
                        }
                        else
                        {
                            material.DisableKeyword(parameters.propertyName);
                        }
                        break;

                    default:
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPAssetErrorCodes.InvalidPropertyTypeAsset,
                            $"Unknown property type: {propType}"));
                }

                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssets();

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = $"Property '{parameters.propertyName}' set successfully"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>
    /// Handler for assigning material to renderer
    /// </summary>
    public class AssignMaterialHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "assign_material";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<AssignMaterialParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                if (string.IsNullOrEmpty(parameters.materialPath))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "materialPath is required"));
                }

                var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
                if (go == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.GameObjectNotFound,
                        $"GameObject not found with ID: {parameters.instanceId}"));
                }

                Renderer renderer = null;

                // Find specific renderer type or default to any Renderer
                if (!string.IsNullOrEmpty(parameters.rendererType))
                {
                    switch (parameters.rendererType.ToLower())
                    {
                        case "meshrenderer":
                            renderer = go.GetComponent<MeshRenderer>();
                            break;
                        case "skinnedmeshrenderer":
                            renderer = go.GetComponent<SkinnedMeshRenderer>();
                            break;
                        case "spriterenderer":
                            renderer = go.GetComponent<SpriteRenderer>();
                            break;
                        case "linerenderer":
                            renderer = go.GetComponent<LineRenderer>();
                            break;
                        case "trailrenderer":
                            renderer = go.GetComponent<TrailRenderer>();
                            break;
                        default:
                            renderer = go.GetComponent<Renderer>();
                            break;
                    }
                }
                else
                {
                    renderer = go.GetComponent<Renderer>();
                }

                if (renderer == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.RendererNotFound,
                        "GameObject does not have a Renderer component"));
                }

                var material = AssetDatabase.LoadAssetAtPath<Material>(parameters.materialPath);
                if (material == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.MaterialNotFound,
                        $"Material not found at: {parameters.materialPath}"));
                }

                Undo.RecordObject(renderer, "MCP Assign Material");

                int index = parameters.materialIndex;
                if (index < 0 || index >= renderer.sharedMaterials.Length)
                {
                    index = 0;
                }

                var materials = renderer.sharedMaterials;
                materials[index] = material;
                renderer.sharedMaterials = materials;

                EditorUtility.SetDirty(renderer);

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = $"Material assigned to {renderer.GetType().Name} at index {index}"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>
    /// Handler for listing materials in project
    /// </summary>
    public class ListMaterialsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "list_materials";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<ListMaterialsParams>(request.parameters);

                string searchPath = !string.IsNullOrEmpty(parameters.searchPath) ? parameters.searchPath : "Assets";
                int limit = parameters.limit > 0 ? parameters.limit : 100;

                // Build search filter
                string filter = "t:Material";

                // Find all materials
                string[] guids = AssetDatabase.FindAssets(filter, new[] { searchPath });

                var result = new MaterialListResult();
                int count = 0;

                foreach (string guid in guids)
                {
                    if (count >= limit) break;

                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var material = AssetDatabase.LoadAssetAtPath<Material>(path);

                    if (material == null) continue;

                    // Apply name filter
                    if (!string.IsNullOrEmpty(parameters.nameFilter))
                    {
                        if (!MatchesWildcard(material.name, parameters.nameFilter))
                        {
                            continue;
                        }
                    }

                    // Apply shader filter
                    if (!string.IsNullOrEmpty(parameters.shaderNameFilter))
                    {
                        string shaderName = material.shader != null ? material.shader.name : "";
                        if (!MatchesWildcard(shaderName, parameters.shaderNameFilter))
                        {
                            continue;
                        }
                    }

                    result.materials.Add(new MaterialListItem
                    {
                        name = material.name,
                        assetPath = path,
                        shaderName = material.shader != null ? material.shader.name : "None",
                        renderQueue = material.renderQueue
                    });

                    count++;
                }

                result.totalCount = result.materials.Count;

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private bool MatchesWildcard(string text, string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) return true;
            if (string.IsNullOrEmpty(text)) return false;

            // Simple wildcard matching
            if (pattern == "*") return true;

            pattern = pattern.ToLower();
            text = text.ToLower();

            if (pattern.StartsWith("*") && pattern.EndsWith("*"))
            {
                return text.Contains(pattern.Trim('*'));
            }
            else if (pattern.StartsWith("*"))
            {
                return text.EndsWith(pattern.TrimStart('*'));
            }
            else if (pattern.EndsWith("*"))
            {
                return text.StartsWith(pattern.TrimEnd('*'));
            }
            else
            {
                return text.Contains(pattern);
            }
        }
    }
}
