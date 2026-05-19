using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for getting shader information
    /// </summary>
    public class GetShaderHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_shader";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<GetShaderParams>(request.parameters);
                Shader shader = null;

                // Find shader by name
                if (!string.IsNullOrEmpty(parameters.shaderName))
                {
                    shader = Shader.Find(parameters.shaderName);
                }
                // Load shader from asset path
                else if (!string.IsNullOrEmpty(parameters.assetPath))
                {
                    shader = AssetDatabase.LoadAssetAtPath<Shader>(parameters.assetPath);
                }

                if (shader == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.ShaderNotFound,
                        $"Shader not found: {parameters.shaderName ?? parameters.assetPath}"));
                }

                var result = BuildShaderInfo(shader);
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private InventaPlay.MCP.ShaderInfo BuildShaderInfo(Shader shader)
        {
            var info = new InventaPlay.MCP.ShaderInfo
            {
                name = shader.name,
                assetPath = AssetDatabase.GetAssetPath(shader),
                renderQueue = shader.renderQueue,
                isSupported = shader.isSupported,
                passCount = shader.passCount,
                propertyCount = ShaderUtil.GetPropertyCount(shader)
            };

            // Determine render pipeline tag
            info.renderPipelineTag = DetermineRenderPipelineTag(shader.name);

            // Get properties
            for (int i = 0; i < info.propertyCount; i++)
            {
                var propInfo = new ShaderPropertyInfo
                {
                    name = ShaderUtil.GetPropertyName(shader, i),
                    displayName = ShaderUtil.GetPropertyDescription(shader, i),
                    type = ShaderUtil.GetPropertyType(shader, i).ToString(),
                    attributes = new ShaderPropertyAttributes()
                };

                var propType = ShaderUtil.GetPropertyType(shader, i);

                // Get type-specific attributes
                if (propType == ShaderUtil.ShaderPropertyType.Range)
                {
                    propInfo.attributes.rangeMin = ShaderUtil.GetRangeLimits(shader, i, 1);
                    propInfo.attributes.rangeMax = ShaderUtil.GetRangeLimits(shader, i, 2);
                    propInfo.attributes.defaultValue = ShaderUtil.GetRangeLimits(shader, i, 0);
                }
                else if (propType == ShaderUtil.ShaderPropertyType.TexEnv)
                {
                    propInfo.attributes.textureDimension = ShaderUtil.GetTexDim(shader, i).ToString();
                }

                // Check for HDR flag and other attributes
                if (ShaderUtil.IsShaderPropertyHidden(shader, i))
                {
                    propInfo.attributes.flags.Add("Hidden");
                }
                if (ShaderUtil.IsShaderPropertyNonModifiableTexureProperty(shader, i))
                {
                    propInfo.attributes.flags.Add("NonModifiable");
                }

                info.properties.Add(propInfo);
            }

            // Get pass information
            for (int i = 0; i < shader.passCount; i++)
            {
                var passInfo = new ShaderPassInfo
                {
                    index = i,
                    name = $"Pass {i}"
                };

                info.passes.Add(passInfo);
            }

            // Get global keywords
            var globalKeywords = Shader.globalKeywords;
            foreach (var keyword in globalKeywords)
            {
                info.globalKeywords.Add(keyword.name);
            }

            return info;
        }

        private string DetermineRenderPipelineTag(string shaderName)
        {
            if (shaderName.StartsWith("Universal Render Pipeline") ||
                shaderName.StartsWith("Shader Graphs/") ||
                shaderName.Contains("URP"))
            {
                return "UniversalPipeline";
            }
            else if (shaderName.StartsWith("HDRP/") ||
                     shaderName.Contains("HDRenderPipeline"))
            {
                return "HDRenderPipeline";
            }
            else if (shaderName.StartsWith("Standard") ||
                     shaderName.StartsWith("Legacy Shaders/") ||
                     shaderName.StartsWith("Mobile/") ||
                     shaderName.StartsWith("Particles/") ||
                     shaderName.StartsWith("Skybox/"))
            {
                return "BuiltIn";
            }
            return "Unknown";
        }
    }

    /// <summary>
    /// Handler for listing shaders by category
    /// </summary>
    public class ListShadersHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "list_shaders";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<ListShadersParams>(request.parameters);

                string category = parameters.category?.ToLower() ?? "all";
                bool includeHidden = parameters.includeHidden;

                var result = new ShaderListResult();

                // Get all shader info
                var shaderInfos = ShaderUtil.GetAllShaderInfo();

                foreach (var info in shaderInfos)
                {
                    // Skip hidden shaders unless requested
                    if (!includeHidden && info.name.StartsWith("Hidden/"))
                    {
                        continue;
                    }

                    // Apply name filter
                    if (!string.IsNullOrEmpty(parameters.nameFilter))
                    {
                        if (!MatchesWildcard(info.name, parameters.nameFilter))
                        {
                            continue;
                        }
                    }

                    // Determine shader category
                    string shaderCategory = DetermineCategory(info.name);

                    // Filter by category
                    if (category != "all")
                    {
                        if (category == "urp" && shaderCategory != "URP") continue;
                        if (category == "hdrp" && shaderCategory != "HDRP") continue;
                        if (category == "standard" && shaderCategory != "Standard") continue;
                        if (category == "unlit" && shaderCategory != "Unlit") continue;
                        if (category == "custom" && shaderCategory != "Custom") continue;
                    }

                    // Find shader to get more info
                    var shader = Shader.Find(info.name);

                    result.shaders.Add(new ShaderListItem
                    {
                        name = info.name,
                        assetPath = shader != null ? AssetDatabase.GetAssetPath(shader) : "",
                        category = shaderCategory,
                        isSupported = info.supported,
                        renderQueue = shader?.renderQueue ?? 2000
                    });
                }

                result.totalCount = result.shaders.Count;

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private string DetermineCategory(string shaderName)
        {
            if (shaderName.StartsWith("Universal Render Pipeline") ||
                shaderName.StartsWith("Shader Graphs/"))
            {
                return "URP";
            }
            else if (shaderName.StartsWith("HDRP/"))
            {
                return "HDRP";
            }
            else if (shaderName.StartsWith("Standard") ||
                     shaderName.StartsWith("Legacy Shaders/"))
            {
                return "Standard";
            }
            else if (shaderName.Contains("Unlit") ||
                     shaderName.StartsWith("Unlit/"))
            {
                return "Unlit";
            }
            else if (shaderName.StartsWith("Hidden/"))
            {
                return "Hidden";
            }
            else
            {
                return "Custom";
            }
        }

        private bool MatchesWildcard(string text, string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) return true;
            if (string.IsNullOrEmpty(text)) return false;

            pattern = pattern.ToLower();
            text = text.ToLower();

            if (pattern == "*") return true;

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

    /// <summary>
    /// Handler for finding shaders with fuzzy matching
    /// </summary>
    public class FindShaderHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "find_shader";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<FindShaderParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.query))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "query is required"));
                }

                string query = parameters.query.ToLower();
                string pipelineFilter = parameters.renderPipeline?.ToLower() ?? "any";
                int limit = parameters.limit > 0 ? parameters.limit : 20;

                var result = new ShaderListResult();
                var scoredShaders = new List<(ShaderListItem shader, int score)>();

                // Get all shader info
                var shaderInfos = ShaderUtil.GetAllShaderInfo();

                foreach (var info in shaderInfos)
                {
                    // Skip hidden shaders
                    if (info.name.StartsWith("Hidden/")) continue;

                    string nameLower = info.name.ToLower();
                    string category = DetermineCategory(info.name);

                    // Filter by render pipeline
                    if (pipelineFilter != "any")
                    {
                        if (pipelineFilter == "urp" && category != "URP") continue;
                        if (pipelineFilter == "hdrp" && category != "HDRP") continue;
                        if (pipelineFilter == "builtin" && category != "Standard" && category != "Unlit") continue;
                    }

                    // Calculate match score
                    int score = CalculateMatchScore(nameLower, query);
                    if (score > 0)
                    {
                        var shader = Shader.Find(info.name);
                        scoredShaders.Add((new ShaderListItem
                        {
                            name = info.name,
                            assetPath = shader != null ? AssetDatabase.GetAssetPath(shader) : "",
                            category = category,
                            isSupported = info.supported,
                            renderQueue = shader?.renderQueue ?? 2000
                        }, score));
                    }
                }

                // Sort by score (descending) and take top results
                scoredShaders.Sort((a, b) => b.score.CompareTo(a.score));

                foreach (var (shader, _) in scoredShaders)
                {
                    if (result.shaders.Count >= limit) break;
                    result.shaders.Add(shader);
                }

                result.totalCount = result.shaders.Count;

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private int CalculateMatchScore(string shaderName, string query)
        {
            int score = 0;

            // Exact match
            if (shaderName == query) return 1000;

            // Name contains query
            if (shaderName.Contains(query)) score += 100;

            // Query terms match
            string[] queryTerms = query.Split(new[] { ' ', '/', '_', '-' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var term in queryTerms)
            {
                if (shaderName.Contains(term))
                {
                    score += 50;
                }
            }

            // Partial word matches
            string[] shaderParts = shaderName.Split(new[] { '/', ' ', '_', '-' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in shaderParts)
            {
                if (part.StartsWith(query)) score += 30;
                foreach (var term in queryTerms)
                {
                    if (part.Contains(term)) score += 10;
                }
            }

            return score;
        }

        private string DetermineCategory(string shaderName)
        {
            if (shaderName.StartsWith("Universal Render Pipeline") ||
                shaderName.StartsWith("Shader Graphs/"))
            {
                return "URP";
            }
            else if (shaderName.StartsWith("HDRP/"))
            {
                return "HDRP";
            }
            else if (shaderName.StartsWith("Standard") ||
                     shaderName.StartsWith("Legacy Shaders/"))
            {
                return "Standard";
            }
            else if (shaderName.Contains("Unlit"))
            {
                return "Unlit";
            }
            else
            {
                return "Custom";
            }
        }
    }
}
