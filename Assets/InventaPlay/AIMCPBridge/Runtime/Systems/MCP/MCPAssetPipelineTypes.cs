using System;
using System.Collections.Generic;

namespace InventaPlay.MCP
{
    // ==============================
    // Asset Pipeline Data Structures
    // ==============================

    #region Common Data Types

    [Serializable]
    public class Vector4Data
    {
        public float x;
        public float y;
        public float z;
        public float w;

        public Vector4Data() { }

        public Vector4Data(UnityEngine.Vector4 v)
        {
            x = v.x;
            y = v.y;
            z = v.z;
            w = v.w;
        }

        public UnityEngine.Vector4 ToVector4()
        {
            return new UnityEngine.Vector4(x, y, z, w);
        }
    }

    [Serializable]
    public class ColorData
    {
        public float r;
        public float g;
        public float b;
        public float a;

        public ColorData() { }

        public ColorData(UnityEngine.Color c)
        {
            r = c.r;
            g = c.g;
            b = c.b;
            a = c.a;
        }

        public UnityEngine.Color ToColor()
        {
            return new UnityEngine.Color(r, g, b, a);
        }
    }

    #endregion

    #region Render Pipeline

    [Serializable]
    public class RenderPipelineInfo
    {
        public string pipelineType;
        public string assetPath;
        public string assetName;
        public bool isInitialized;
        public RenderPipelineSettings settings;
    }

    [Serializable]
    public class RenderPipelineSettings
    {
        public bool supportsHDR;
        public int msaaSampleCount;
        public bool supportsDynamicBatching;
        public string rendererType;
        public bool supportsMainLightShadows;
        public bool supportsAdditionalLights;
        public int maxAdditionalLightsCount;
        public float shadowDistance;
        public int shadowCascadeCount;
        public string hdRenderingPath;
    }

    [Serializable]
    public class URPAssetInfo
    {
        public string assetPath;
        public string assetName;
        public string rendererDataPath;
        public bool supportsHDR;
        public int msaaSampleCount;
        public float renderScale;
        public bool supportsMainLightShadows;
        public string mainLightShadowResolution;
        public bool supportsAdditionalLightShadows;
        public string additionalLightShadowResolution;
        public int maxAdditionalLightsCount;
        public string colorGradingMode;
        public bool useFastSRGBLinearConversion;
        public float shadowDistance;
        public int shadowCascadeCount;
        public List<RendererFeatureInfo> rendererFeatures = new List<RendererFeatureInfo>();
    }

    [Serializable]
    public class RendererFeatureInfo
    {
        public string name;
        public string typeName;
        public bool isActive;
        public List<string> propertyNames = new List<string>();
    }

    [Serializable]
    public class GetURPAssetParams
    {
        public string assetPath;
    }

    [Serializable]
    public class SetURPAssetParams
    {
        public string assetPath;
        public URPAssetSettings settings;
    }

    [Serializable]
    public class URPAssetSettings
    {
        public bool supportsHDR;
        public int msaaSampleCount;
        public float renderScale;
        public bool supportsMainLightShadows;
        public int mainLightShadowResolution;
        public float shadowDistance;
        public int shadowCascadeCount;
        public int maxAdditionalLightsCount;
    }

    [Serializable]
    public class GetRendererFeaturesParams
    {
        public string rendererDataPath;
    }

    [Serializable]
    public class RendererFeaturesResult
    {
        public string rendererDataPath;
        public List<RendererFeatureInfo> features = new List<RendererFeatureInfo>();
    }

    #endregion

    #region Materials

    [Serializable]
    public class MaterialInfo
    {
        public string name;
        public string assetPath;
        public string shaderName;
        public string shaderPath;
        public int renderQueue;
        public string renderQueueName;
        public bool enableInstancing;
        public bool doubleSidedGI;
        public List<MaterialPropertyInfo> properties = new List<MaterialPropertyInfo>();
        public List<string> enabledKeywords = new List<string>();
        public List<string> availableKeywords = new List<string>();
        public List<string> shaderPassNames = new List<string>();
    }

    [Serializable]
    public class MaterialPropertyInfo
    {
        public string name;
        public string displayName;
        public string type;
        public string value;
        public MaterialPropertyDetails details;
    }

    [Serializable]
    public class MaterialPropertyDetails
    {
        public float rangeMin;
        public float rangeMax;
        public string texturePath;
        public string textureType;
        public Vector2Data textureScale;
        public Vector2Data textureOffset;
        public ColorData color;
        public Vector4Data vector;
    }

    [Serializable]
    public class GetMaterialParams
    {
        public string assetPath;
        public string instanceId;
        public int materialIndex;
    }

    [Serializable]
    public class CreateMaterialParams
    {
        public string shaderName;
        public string materialName;
        public string savePath;
        public MaterialInitialProperties initialProperties;
    }

    [Serializable]
    public class MaterialInitialProperties
    {
        public List<MaterialFloatProperty> floats = new List<MaterialFloatProperty>();
        public List<MaterialColorProperty> colors = new List<MaterialColorProperty>();
        public List<string> keywords = new List<string>();
    }

    [Serializable]
    public class MaterialFloatProperty
    {
        public string name;
        public float value;
    }

    [Serializable]
    public class MaterialColorProperty
    {
        public string name;
        public ColorData value;
    }

    [Serializable]
    public class CreateMaterialResult
    {
        public string assetPath;
        public string name;
        public string message;
    }

    [Serializable]
    public class SetMaterialPropertyParams
    {
        public string assetPath;
        public string propertyName;
        public string propertyType;
        public string value;
        public bool keywordEnabled;
    }

    [Serializable]
    public class AssignMaterialParams
    {
        public string instanceId;
        public string materialPath;
        public int materialIndex;
        public string rendererType;
    }

    [Serializable]
    public class ListMaterialsParams
    {
        public string searchPath;
        public string shaderNameFilter;
        public string nameFilter;
        public int limit = 100;
    }

    [Serializable]
    public class MaterialListResult
    {
        public List<MaterialListItem> materials = new List<MaterialListItem>();
        public int totalCount;
    }

    [Serializable]
    public class MaterialListItem
    {
        public string name;
        public string assetPath;
        public string shaderName;
        public int renderQueue;
    }

    #endregion

    #region Shaders

    [Serializable]
    public class ShaderInfo
    {
        public string name;
        public string assetPath;
        public int renderQueue;
        public bool isSupported;
        public int passCount;
        public int propertyCount;
        public List<ShaderPropertyInfo> properties = new List<ShaderPropertyInfo>();
        public List<ShaderPassInfo> passes = new List<ShaderPassInfo>();
        public List<string> globalKeywords = new List<string>();
        public List<string> localKeywords = new List<string>();
        public string renderPipelineTag;
    }

    [Serializable]
    public class ShaderPropertyInfo
    {
        public string name;
        public string displayName;
        public string type;
        public string description;
        public ShaderPropertyAttributes attributes;
    }

    [Serializable]
    public class ShaderPropertyAttributes
    {
        public float rangeMin;
        public float rangeMax;
        public float defaultValue;
        public string textureDimension;
        public string defaultTextureName;
        public List<string> flags = new List<string>();
    }

    [Serializable]
    public class ShaderPassInfo
    {
        public int index;
        public string name;
        public string lightMode;
        public List<string> tags = new List<string>();
    }

    [Serializable]
    public class GetShaderParams
    {
        public string shaderName;
        public string assetPath;
    }

    [Serializable]
    public class ListShadersParams
    {
        public string category;
        public string nameFilter;
        public bool includeHidden;
    }

    [Serializable]
    public class ShaderListResult
    {
        public List<ShaderListItem> shaders = new List<ShaderListItem>();
        public int totalCount;
    }

    [Serializable]
    public class ShaderListItem
    {
        public string name;
        public string assetPath;
        public string category;
        public bool isSupported;
        public int renderQueue;
    }

    [Serializable]
    public class FindShaderParams
    {
        public string query;
        public string renderPipeline;
        public int limit = 20;
    }

    #endregion

    #region Textures

    [Serializable]
    public class TextureInfo
    {
        public string name;
        public string assetPath;
        public int width;
        public int height;
        public string format;
        public int mipmapCount;
        public bool isReadable;
        public string filterMode;
        public string wrapMode;
        public int anisoLevel;
        public TextureImportSettingsData importSettings;
    }

    [Serializable]
    public class TextureImportSettingsData
    {
        public string textureType;
        public string textureShape;
        public bool sRGBTexture;
        public string alphaSource;
        public bool alphaIsTransparency;
        public int maxTextureSize;
        public string textureCompression;
        public bool crunchedCompression;
        public int compressionQuality;
        public string spriteMode;
        public float pixelsPerUnit;
        public bool generateMipMaps;
        public bool streamingMipmaps;
        public int streamingMipmapsPriority;
        public bool createFromGrayscale;
        public float bumpiness;
        public string filteringMode;
    }

    [Serializable]
    public class GetTextureParams
    {
        public string assetPath;
    }

    [Serializable]
    public class SetTextureImportParams
    {
        public string assetPath;
        public string textureType;
        public bool sRGBTexture;
        public int maxTextureSize;
        public string textureCompression;
        public bool generateMipMaps;
        public bool isReadable;
        public string filterMode;
        public string wrapMode;
        public int anisoLevel;
        public string spriteMode;
        public float pixelsPerUnit;
        public bool createFromGrayscale;
        public float bumpiness;
    }

    [Serializable]
    public class AssignTextureParams
    {
        public string materialPath;
        public string texturePath;
        public string propertyName;
        public Vector2Data scale;
        public Vector2Data offset;
    }

    #endregion

    #region Line Renderer

    [Serializable]
    public class LineRendererInfo
    {
        public int positionCount;
        public List<Vector3Data> positions = new List<Vector3Data>();
        public float startWidth;
        public float endWidth;
        public List<WidthKeyframe> widthCurve = new List<WidthKeyframe>();
        public ColorData startColor;
        public ColorData endColor;
        public List<GradientColorKey> colorGradient = new List<GradientColorKey>();
        public List<GradientAlphaKey> alphaGradient = new List<GradientAlphaKey>();
        public string materialPath;
        public string materialName;
        public int numCornerVertices;
        public int numCapVertices;
        public string alignment;
        public string textureMode;
        public bool useWorldSpace;
        public bool loop;
        public float shadowBias;
        public bool generateLightingData;
        public int sortingLayerID;
        public int sortingOrder;
    }

    [Serializable]
    public class WidthKeyframe
    {
        public float time;
        public float value;
        public float inTangent;
        public float outTangent;
    }

    [Serializable]
    public class GradientColorKey
    {
        public float time;
        public ColorData color;
    }

    [Serializable]
    public class GradientAlphaKey
    {
        public float time;
        public float alpha;
    }

    [Serializable]
    public class GetLineRendererParams
    {
        public string instanceId;
    }

    [Serializable]
    public class SetLineRendererParams
    {
        public string instanceId;
        public List<Vector3Data> positions;
        public float startWidth;
        public float endWidth;
        public List<WidthKeyframe> widthCurve;
        public ColorData startColor;
        public ColorData endColor;
        public List<GradientColorKey> colorGradient;
        public List<GradientAlphaKey> alphaGradient;
        public string materialPath;
        public int numCornerVertices;
        public int numCapVertices;
        public string alignment;
        public string textureMode;
        public bool useWorldSpace;
        public bool loop;
        public int sortingOrder;
    }

    [Serializable]
    public class AddLineRendererPointsParams
    {
        public string instanceId;
        public List<Vector3Data> points;
        public int insertAtIndex = -1;
    }

    [Serializable]
    public class LineRendererResult
    {
        public int positionCount;
        public string message;
    }

    #endregion

    #region Asset Database

    [Serializable]
    public class SearchAssetsParams
    {
        public string searchQuery;
        public string assetType;
        public string searchPath;
        public List<string> labels = new List<string>();
        public int limit = 100;
    }

    [Serializable]
    public class AssetSearchResult
    {
        public List<AssetInfo> assets = new List<AssetInfo>();
        public int totalCount;
        public string searchQuery;
    }

    [Serializable]
    public class AssetInfo
    {
        public string name;
        public string assetPath;
        public string type;
        public string guid;
        public List<string> labels = new List<string>();
        public long fileSize;
        public string lastModified;
    }

    [Serializable]
    public class CreateFolderParams
    {
        public string parentPath;
        public string folderName;
    }

    [Serializable]
    public class CreateFolderResult
    {
        public string folderPath;
        public string guid;
        public string message;
    }

    [Serializable]
    public class RefreshDatabaseParams
    {
        public string importOptions;
    }

    [Serializable]
    public class SetAssetLabelsParams
    {
        public string assetPath;
        public List<string> labels = new List<string>();
        public string mode;
    }

    [Serializable]
    public class AssetLabelsResult
    {
        public string assetPath;
        public List<string> labels = new List<string>();
        public string message;
    }

    [Serializable]
    public class SetStaticFlagsParams
    {
        public string instanceId;
        public string flags;          // "All" | "None" | named flag e.g. "BatchingStatic"
        public bool includeChildren;
    }

    [Serializable]
    public class SetStaticFlagsResult
    {
        public int objectsModified;
        public string flags;
        public string message;
    }

    [Serializable]
    public class SetModelImportSettingsParams
    {
        public string assetPath;
        public string meshCompression; // "Off" | "Low" | "Medium" | "High"
        public bool importAnimation;   // only applied when key is present (JsonHasKey)
        public bool isReadable;        // only applied when key is present (JsonHasKey)
    }

    [Serializable]
    public class SetModelImportSettingsResult
    {
        public string assetPath;
        public string meshCompression;
        public bool importAnimation;
        public bool isReadable;
        public string message;
    }

    [Serializable]
    public class DeleteAssetParams
    {
        public string assetPath;
    }

    [Serializable]
    public class DeleteAssetResult
    {
        public string assetPath;
        public bool success;
        public string message;
    }

    #endregion

    #region Volume Profiles

    [Serializable]
    public class GetVolumeProfileParams
    {
        public string volumeInstanceId;
        public string profilePath;
    }

    [Serializable]
    public class VolumeProfileInfo
    {
        public string profileName;
        public string assetPath;
        public List<VolumeComponentInfo> components = new List<VolumeComponentInfo>();
    }

    [Serializable]
    public class VolumeComponentInfo
    {
        public string typeName;
        public bool isActive;
        public List<VolumeParameterInfo> parameters = new List<VolumeParameterInfo>();
    }

    [Serializable]
    public class VolumeParameterInfo
    {
        public string name;
        public string type;
        public string value;
        public bool overrideState;
    }

    [Serializable]
    public class SetVolumeOverrideParams
    {
        public string profilePath;
        public string componentType;
        public string parameterName;
        public string value;
        public bool overrideState;
    }

    #endregion

    #region Mesh Combine

    [Serializable]
    public class CombineMeshesParams
    {
        public List<string> instanceIds = new List<string>();
        public string parentInstanceId;
        public bool includeInactive;

        public string mode;                    // "combine" | "gpu_instancing" | "srp_check"

        // combine options
        public bool mergeSubMeshes = true;
        public bool includeLineRenderers = true;
        public bool groupByMaterial;
        public bool generateLightmapUVs;
        public bool recalculateNormals;
        public string createCollider;          // "none" | "mesh" | "box"
        public string saveMeshAssetPath;
        public string outputPrefabPath;
        public string outputName;
        public string outputParentInstanceId;
        public string setStaticFlags;
        public bool destroyOriginals;
        public bool disableOriginals;

        // gpu_instancing options
        public bool enableInstancing = true;
    }

    [Serializable]
    public class MeshGroupInfo
    {
        public string name;
        public int instanceId;
        public int vertexCount;
        public int triangleCount;
        public string assetPath;
        public string prefabPath;
    }

    [Serializable]
    public class SrpShaderReport
    {
        public string gameObjectName;
        public int instanceId;
        public string shaderName;
        public bool srpCompatible;
        public bool instancedEnabled;
    }

    [Serializable]
    public class CombineMeshesResult
    {
        public string mode;
        public int sourceObjectCount;
        public int totalVerticesBefore;
        public int totalVerticesAfter;
        public List<MeshGroupInfo> outputMeshes = new List<MeshGroupInfo>();
        public List<SrpShaderReport> shaderReport = new List<SrpShaderReport>();
        public int materialsInstancingEnabled;
        public string message;
    }

    #endregion

    #region Asset Pipeline Error Codes

    public static class MCPAssetErrorCodes
    {
        public const string AssetNotFound = "ASSET_NOT_FOUND";
        public const string MaterialNotFound = "MATERIAL_NOT_FOUND";
        public const string ShaderNotFound = "SHADER_NOT_FOUND";
        public const string TextureNotFound = "TEXTURE_NOT_FOUND";
        public const string InvalidPropertyTypeAsset = "INVALID_PROPERTY_TYPE";
        public const string PropertyNotSupported = "PROPERTY_NOT_SUPPORTED";
        public const string RenderPipelineNotSupported = "RENDER_PIPELINE_NOT_SUPPORTED";
        public const string URPNotInstalled = "URP_NOT_INSTALLED";
        public const string HDRPNotInstalled = "HDRP_NOT_INSTALLED";
        public const string RendererNotFound = "RENDERER_NOT_FOUND";
        public const string LineRendererNotFound = "LINE_RENDERER_NOT_FOUND";
        public const string VolumeNotFound = "VOLUME_NOT_FOUND";
        public const string VolumeProfileNotFound = "VOLUME_PROFILE_NOT_FOUND";
        public const string FolderCreationFailed = "FOLDER_CREATION_FAILED";
        public const string AssetImportFailed = "ASSET_IMPORT_FAILED";
    }

    #endregion
}
