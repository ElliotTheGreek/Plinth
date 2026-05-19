using System;
using System.Collections.Generic;

namespace InventaPlay.MCP
{
    // ==============================
    // Optimization Tool Data Types
    // ==============================

    #region LOD

    [Serializable]
    public class LodLevelParams
    {
        public List<string> rendererInstanceIds = new List<string>();
        public float screenHeight;
    }

    [Serializable]
    public class CreateLodGroupParams
    {
        public string instanceId;
        public List<LodLevelParams> levels = new List<LodLevelParams>();
        public string fadeMode;
        public bool animateCrossFading;
        public bool recalculateBounds = true;
    }

    [Serializable]
    public class LodGroupResult
    {
        public string gameObjectName;
        public int instanceId;
        public int lodLevelCount;
        public string message;
    }

    [Serializable]
    public class LodAuditParams
    {
        public string parentInstanceId;
        public int minVertexCount;
        public int limit;
    }

    [Serializable]
    public class LodAuditEntry
    {
        public string gameObjectName;
        public int instanceId;
        public string hierarchyPath;
        public int vertexCount;
        public int triangleCount;
        public bool isSkinnedMesh;
    }

    [Serializable]
    public class LodAuditResult
    {
        public int totalMeshRenderersScanned;
        public int missingLodCount;
        public List<LodAuditEntry> entries = new List<LodAuditEntry>();
        public string message;
    }

    [Serializable]
    public class AutoLodLevel
    {
        public float targetRatio;
        public float screenHeight;
    }

    [Serializable]
    public class AutoLodParams
    {
        public string instanceId;
        public List<AutoLodLevel> levels = new List<AutoLodLevel>();
        public bool saveMeshAssets;
        public string meshAssetFolder;
        public bool disableSourceRenderer;
        public string fadeMode;
    }

    [Serializable]
    public class AutoLodResult
    {
        public string gameObjectName;
        public int instanceId;
        public int lodLevelsCreated;
        public List<string> levelMeshAssetPaths = new List<string>();
        public string message;
    }

    #endregion

    #region Mesh Decimate

    [Serializable]
    public class DecimateMeshParams
    {
        public string instanceId;
        public string assetPath;
        public float targetRatio;
        public string outputAssetPath;
        public string outputInstanceId;
        public bool createNewGameObject;
        public string outputName;
    }

    [Serializable]
    public class DecimateMeshResult
    {
        public int originalVertexCount;
        public int resultVertexCount;
        public int originalTriangleCount;
        public int resultTriangleCount;
        public float actualRatio;
        public string outputAssetPath;
        public int outputInstanceId;
        public string message;
    }

    #endregion

    #region Scene Audit

    [Serializable]
    public class SceneStatsParams
    {
        public bool includeInactive;
    }

    [Serializable]
    public class LightStatEntry
    {
        public string lightType;
        public string lightMode;
        public bool shadowsEnabled;
        public float intensity;
    }

    [Serializable]
    public class SceneStatsResult
    {
        public string sceneName;
        public int totalGameObjects;
        public int activeGameObjects;
        public int meshRendererCount;
        public int skinnedMeshRendererCount;
        public int totalVertexCount;
        public int totalTriangleCount;
        public int uniqueMaterialCount;
        public int uniqueMeshCount;
        public int staticRendererCount;
        public int dynamicRendererCount;
        public int transparentRendererCount;
        public int particleSystemCount;
        public int animatorCount;
        public int lightCount;
        public int realtimeLightCount;
        public int bakedLightCount;
        public int mixedLightCount;
        public int shadowCastingLightCount;
        public int reflectionProbeCount;
        public int lightProbeGroupCount;
        public int lodGroupCount;
        public int rigidbodyCount;
        public int colliderCount;
        public int audioSourceCount;
        public List<LightStatEntry> lights = new List<LightStatEntry>();
        public string message;
    }

    [Serializable]
    public class BatchingAuditParams
    {
        public string parentInstanceId;
        public int limit;
    }

    [Serializable]
    public class BatchingIssueEntry
    {
        public string gameObjectName;
        public int instanceId;
        public string hierarchyPath;
        public int vertexCount;
        public List<string> issues = new List<string>();
    }

    [Serializable]
    public class BatchingAuditResult
    {
        public int totalScanned;
        public int withIssues;
        public List<BatchingIssueEntry> entries = new List<BatchingIssueEntry>();
        public string message;
    }

    [Serializable]
    public class FindMissingComponentsParams
    {
        public string parentInstanceId;
    }

    [Serializable]
    public class MissingComponentEntry
    {
        public string gameObjectName;
        public int instanceId;
        public string hierarchyPath;
        public int missingCount;
    }

    [Serializable]
    public class FindMissingComponentsResult
    {
        public int totalScanned;
        public int gameObjectsWithMissing;
        public List<MissingComponentEntry> entries = new List<MissingComponentEntry>();
        public string message;
    }

    [Serializable]
    public class HierarchyDepthParams
    {
        public int depthThreshold;
        public string parentInstanceId;
        public int limit;
    }

    [Serializable]
    public class HierarchyDepthEntry
    {
        public string gameObjectName;
        public int instanceId;
        public string hierarchyPath;
        public int depth;
    }

    [Serializable]
    public class HierarchyDepthResult
    {
        public int maxDepthFound;
        public int objectsExceedingThreshold;
        public List<HierarchyDepthEntry> entries = new List<HierarchyDepthEntry>();
        public string message;
    }

    #endregion

    #region Asset Audit

    [Serializable]
    public class TextureAuditParams
    {
        public string parentInstanceId;
        public bool includeUnreferenced;
        public int limit;
        public int oversizedThreshold;  // default 2048
    }

    [Serializable]
    public class TextureAuditEntry
    {
        public string name;
        public string assetPath;
        public int width;
        public int height;
        public string format;
        public bool mipmapsEnabled;
        public bool isReadable;
        public bool sRGB;
        public long estimatedVramBytes;
        public List<string> issues = new List<string>();
    }

    [Serializable]
    public class TextureAuditResult
    {
        public int totalTexturesScanned;
        public int withIssues;
        public long totalEstimatedVramBytes;
        public List<TextureAuditEntry> entries = new List<TextureAuditEntry>();
        public string message;
    }

    [Serializable]
    public class MeshStatsParams
    {
        public string instanceId;
        public string assetPath;
        public string searchPath;
        public int limit;
        public int minVertexCount;
    }

    [Serializable]
    public class MeshStatEntry
    {
        public string name;
        public string assetPath;
        public int instanceId;
        public int vertexCount;
        public int triangleCount;
        public int subMeshCount;
        public int uvChannelCount;
        public bool hasNormals;
        public bool hasTangents;
        public bool hasColors;
        public bool hasBlendShapes;
        public bool isSkinnedMesh;
        public long estimatedVramBytes;
        public float boundsVolume;
    }

    [Serializable]
    public class MeshStatsResult
    {
        public int totalMeshesScanned;
        public int totalVertexCount;
        public int totalTriangleCount;
        public long totalEstimatedVramBytes;
        public List<MeshStatEntry> entries = new List<MeshStatEntry>();
        public string message;
    }

    [Serializable]
    public class FindDuplicateAssetsParams
    {
        public string assetType;
        public string searchPath;
    }

    [Serializable]
    public class DuplicateAssetGroup
    {
        public string contentKey;
        public List<string> assetPaths = new List<string>();
        public long wastedBytes;
    }

    [Serializable]
    public class FindDuplicateAssetsResult
    {
        public int totalScanned;
        public int duplicateGroupCount;
        public List<DuplicateAssetGroup> groups = new List<DuplicateAssetGroup>();
        public string message;
    }

    #endregion

    #region Physics Audit

    [Serializable]
    public class PhysicsAuditParams
    {
        public string parentInstanceId;
        public int highPolyColliderThreshold;
    }

    [Serializable]
    public class PhysicsIssueEntry
    {
        public string gameObjectName;
        public int instanceId;
        public string hierarchyPath;
        public string colliderType;
        public int triangleCount;
        public bool isConvex;
        public bool isTrigger;
        public bool hasRigidbody;
        public List<string> issues = new List<string>();
    }

    [Serializable]
    public class PhysicsAuditResult
    {
        public int totalCollidersScanned;
        public int totalRigidbodiesScanned;
        public int withIssues;
        public List<PhysicsIssueEntry> entries = new List<PhysicsIssueEntry>();
        public string message;
    }

    #endregion

    #region Lighting Audit

    [Serializable]
    public class LightingAuditParams
    {
        public bool includeInactive;
    }

    [Serializable]
    public class LightAuditEntry
    {
        public string gameObjectName;
        public int instanceId;
        public string lightType;
        public string lightMode;
        public string shadowType;
        public float intensity;
        public float range;
        public bool isActive;
    }

    [Serializable]
    public class LightingAuditResult
    {
        public string ambientMode;
        public string ambientColor;
        public bool fogEnabled;
        public string fogMode;
        public int totalLights;
        public int realtimeLights;
        public int bakedLights;
        public int mixedLights;
        public int shadowCastingLights;
        public int reflectionProbeCount;
        public int lightProbeGroupCount;
        public int lightmapCount;
        public long lightmapEstimatedVramBytes;
        public List<LightAuditEntry> lights = new List<LightAuditEntry>();
        public List<string> warnings = new List<string>();
        public string message;
    }

    #endregion

    #region Material Consolidation

    [Serializable]
    public class ConsolidateMaterialsParams
    {
        public string parentInstanceId;
        public bool dryRun;
        public bool saveConsolidated;
        public string outputFolder;
    }

    [Serializable]
    public class MaterialConsolidationGroup
    {
        public string canonicalMaterialName;
        public string canonicalAssetPath;
        public int renderersUpdated;
        public List<string> originalMaterialNames = new List<string>();
    }

    [Serializable]
    public class ConsolidateMaterialsResult
    {
        public int totalMaterialsScanned;
        public int uniqueGroupsFound;
        public int materialInstancesRemoved;
        public int renderersUpdated;
        public List<MaterialConsolidationGroup> groups = new List<MaterialConsolidationGroup>();
        public bool dryRun;
        public string message;
    }

    #endregion
}
