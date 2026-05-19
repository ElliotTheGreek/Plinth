using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for getting texture information and import settings
    /// </summary>
    public class GetTextureHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_texture";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<GetTextureParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.assetPath))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "assetPath is required"));
                }

                var texture = AssetDatabase.LoadAssetAtPath<Texture>(parameters.assetPath);
                if (texture == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.TextureNotFound,
                        $"Texture not found at path: {parameters.assetPath}"));
                }

                var result = BuildTextureInfo(texture, parameters.assetPath);
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private TextureInfo BuildTextureInfo(Texture texture, string assetPath)
        {
            var info = new TextureInfo
            {
                name = texture.name,
                assetPath = assetPath,
                width = texture.width,
                height = texture.height,
                filterMode = texture.filterMode.ToString(),
                wrapMode = texture.wrapMode.ToString(),
                anisoLevel = texture.anisoLevel
            };

            // Get Texture2D specific properties
            if (texture is Texture2D tex2D)
            {
                info.format = tex2D.format.ToString();
                info.mipmapCount = tex2D.mipmapCount;
                info.isReadable = tex2D.isReadable;
            }
            else if (texture is RenderTexture rt)
            {
                info.format = rt.format.ToString();
                info.mipmapCount = rt.useMipMap ? -1 : 1;
                info.isReadable = false;
            }

            // Get import settings
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                info.importSettings = new TextureImportSettingsData
                {
                    textureType = importer.textureType.ToString(),
                    textureShape = importer.textureShape.ToString(),
                    sRGBTexture = importer.sRGBTexture,
                    alphaSource = importer.alphaSource.ToString(),
                    alphaIsTransparency = importer.alphaIsTransparency,
                    maxTextureSize = importer.maxTextureSize,
                    textureCompression = importer.textureCompression.ToString(),
                    crunchedCompression = importer.crunchedCompression,
                    compressionQuality = importer.compressionQuality,
                    generateMipMaps = importer.mipmapEnabled,
                    streamingMipmaps = importer.streamingMipmaps,
                    streamingMipmapsPriority = importer.streamingMipmapsPriority,
                    filteringMode = importer.filterMode.ToString()
                };

                // Sprite-specific settings
                if (importer.textureType == TextureImporterType.Sprite)
                {
                    info.importSettings.spriteMode = importer.spriteImportMode.ToString();
                    info.importSettings.pixelsPerUnit = importer.spritePixelsPerUnit;
                }

                // Normal map settings
                if (importer.textureType == TextureImporterType.NormalMap)
                {
                    info.importSettings.createFromGrayscale = importer.convertToNormalmap;
                    info.importSettings.bumpiness = importer.heightmapScale;
                }
            }

            return info;
        }
    }

    /// <summary>
    /// Handler for setting texture import settings
    /// </summary>
    public class SetTextureImportSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_texture_import_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<SetTextureImportParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.assetPath))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "assetPath is required"));
                }

                var importer = AssetImporter.GetAtPath(parameters.assetPath) as TextureImporter;
                if (importer == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.TextureNotFound,
                        $"Texture importer not found at path: {parameters.assetPath}"));
                }

                bool modified = false;

                // Apply texture type
                if (!string.IsNullOrEmpty(parameters.textureType))
                {
                    if (Enum.TryParse<TextureImporterType>(parameters.textureType, out var type))
                    {
                        importer.textureType = type;
                        modified = true;
                    }
                }

                // Apply sRGB setting
                if (parameters.sRGBTexture)
                {
                    importer.sRGBTexture = parameters.sRGBTexture;
                    modified = true;
                }

                // Apply max texture size
                if (parameters.maxTextureSize > 0)
                {
                    importer.maxTextureSize = parameters.maxTextureSize;
                    modified = true;
                }

                // Apply compression
                if (!string.IsNullOrEmpty(parameters.textureCompression))
                {
                    if (Enum.TryParse<TextureImporterCompression>(parameters.textureCompression, out var compression))
                    {
                        importer.textureCompression = compression;
                        modified = true;
                    }
                }

                // Apply mipmap settings
                if (parameters.generateMipMaps)
                {
                    importer.mipmapEnabled = parameters.generateMipMaps;
                    modified = true;
                }

                // Apply readable setting
                if (parameters.isReadable)
                {
                    importer.isReadable = parameters.isReadable;
                    modified = true;
                }

                // Apply filter mode
                if (!string.IsNullOrEmpty(parameters.filterMode))
                {
                    if (Enum.TryParse<FilterMode>(parameters.filterMode, out var filterMode))
                    {
                        importer.filterMode = filterMode;
                        modified = true;
                    }
                }

                // Apply wrap mode
                if (!string.IsNullOrEmpty(parameters.wrapMode))
                {
                    if (Enum.TryParse<TextureWrapMode>(parameters.wrapMode, out var wrapMode))
                    {
                        importer.wrapMode = wrapMode;
                        modified = true;
                    }
                }

                // Apply aniso level
                if (parameters.anisoLevel > 0)
                {
                    importer.anisoLevel = parameters.anisoLevel;
                    modified = true;
                }

                // Sprite-specific settings
                if (!string.IsNullOrEmpty(parameters.spriteMode))
                {
                    if (Enum.TryParse<SpriteImportMode>(parameters.spriteMode, out var spriteMode))
                    {
                        importer.spriteImportMode = spriteMode;
                        modified = true;
                    }
                }

                if (parameters.pixelsPerUnit > 0)
                {
                    importer.spritePixelsPerUnit = parameters.pixelsPerUnit;
                    modified = true;
                }

                // Normal map settings
                if (parameters.createFromGrayscale)
                {
                    importer.convertToNormalmap = parameters.createFromGrayscale;
                    modified = true;
                }

                if (parameters.bumpiness > 0)
                {
                    importer.heightmapScale = parameters.bumpiness;
                    modified = true;
                }

                if (modified)
                {
                    importer.SaveAndReimport();
                }

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = modified ? "Texture import settings updated" : "No changes applied"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>
    /// Handler for assigning texture to material property
    /// </summary>
    public class AssignTextureHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "assign_texture";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<AssignTextureParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.materialPath))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "materialPath is required"));
                }

                if (string.IsNullOrEmpty(parameters.propertyName))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "propertyName is required"));
                }

                var material = AssetDatabase.LoadAssetAtPath<Material>(parameters.materialPath);
                if (material == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.MaterialNotFound,
                        $"Material not found at path: {parameters.materialPath}"));
                }

                // Check if property exists
                if (!material.HasProperty(parameters.propertyName))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.PropertyNotSupported,
                        $"Material does not have property: {parameters.propertyName}"));
                }

                Undo.RecordObject(material, "MCP Assign Texture");

                // Assign texture (or null to clear)
                Texture texture = null;
                if (!string.IsNullOrEmpty(parameters.texturePath))
                {
                    texture = AssetDatabase.LoadAssetAtPath<Texture>(parameters.texturePath);
                    if (texture == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPAssetErrorCodes.TextureNotFound,
                            $"Texture not found at path: {parameters.texturePath}"));
                    }
                }

                material.SetTexture(parameters.propertyName, texture);

                // Apply scale if provided
                if (parameters.scale != null)
                {
                    material.SetTextureScale(parameters.propertyName,
                        new Vector2(parameters.scale.x, parameters.scale.y));
                }

                // Apply offset if provided
                if (parameters.offset != null)
                {
                    material.SetTextureOffset(parameters.propertyName,
                        new Vector2(parameters.offset.x, parameters.offset.y));
                }

                EditorUtility.SetDirty(material);

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = texture != null
                        ? $"Assigned texture '{texture.name}' to {parameters.propertyName}"
                        : $"Cleared texture from {parameters.propertyName}"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
