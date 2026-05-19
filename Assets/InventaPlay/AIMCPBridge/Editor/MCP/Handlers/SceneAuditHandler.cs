using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    // -----------------------------------------------------------------------
    // Shared path utility
    // -----------------------------------------------------------------------
    internal static class HierarchyPathHelper
    {
        internal static string GetPath(GameObject go)
        {
            var parts = new List<string>();
            var t = go.transform;
            while (t != null)
            {
                parts.Insert(0, t.name);
                t = t.parent;
            }
            return string.Join("/", parts);
        }
    }

    // -----------------------------------------------------------------------
    // SceneStatsHandler  —  scene_stats
    // -----------------------------------------------------------------------
    public class SceneStatsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "scene_stats";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<SceneStatsParams>(request.parameters);
                bool includeInactive = JsonHasKey(request.parameters, "includeInactive") && p.includeInactive;

                var inactive = includeInactive ? FindObjectsInactive.Include : FindObjectsInactive.Exclude;
                var sort = FindObjectsSortMode.None;

                var allGOs = UnityEngine.Object.FindObjectsByType<GameObject>(inactive, sort);
                var mfs = UnityEngine.Object.FindObjectsByType<MeshFilter>(inactive, sort);
                var smrs = UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(inactive, sort);
                var lights = UnityEngine.Object.FindObjectsByType<Light>(inactive, sort);
                var reflProbes = UnityEngine.Object.FindObjectsByType<ReflectionProbe>(inactive, sort);
                var lightProbeGroups = UnityEngine.Object.FindObjectsByType<LightProbeGroup>(inactive, sort);
                var lodGroups = UnityEngine.Object.FindObjectsByType<LODGroup>(inactive, sort);
                var rigidbodies = UnityEngine.Object.FindObjectsByType<Rigidbody>(inactive, sort);
                var colliders = UnityEngine.Object.FindObjectsByType<Collider>(inactive, sort);
                var audioSources = UnityEngine.Object.FindObjectsByType<AudioSource>(inactive, sort);
                var particleSystems = UnityEngine.Object.FindObjectsByType<ParticleSystem>(inactive, sort);
                var animators = UnityEngine.Object.FindObjectsByType<Animator>(inactive, sort);

                int totalVerts = 0, totalTris = 0;
                int staticCount = 0, dynamicCount = 0, transparentCount = 0;
                var uniqueMats = new HashSet<int>();
                var uniqueMeshes = new HashSet<int>();
                int meshRendererCount = 0;

                foreach (var mf in mfs)
                {
                    var mesh = mf.sharedMesh;
                    if (mesh != null)
                    {
                        totalVerts += mesh.vertexCount;
                        totalTris += mesh.triangles.Length / 3;
                        uniqueMeshes.Add(mesh.GetInstanceID());
                    }

                    var mr = mf.GetComponent<MeshRenderer>();
                    if (mr != null)
                    {
                        meshRendererCount++;
                        foreach (var mat in mr.sharedMaterials)
                            if (mat != null) uniqueMats.Add(mat.GetInstanceID());

                        bool isBatchingStatic = (GameObjectUtility.GetStaticEditorFlags(mf.gameObject) & StaticEditorFlags.BatchingStatic) != 0;
                        if (isBatchingStatic) staticCount++; else dynamicCount++;

                        if (mr.sharedMaterial != null && mr.sharedMaterial.renderQueue > 2500)
                            transparentCount++;
                    }
                }

                foreach (var smr in smrs)
                {
                    var mesh = smr.sharedMesh;
                    if (mesh != null)
                    {
                        totalVerts += mesh.vertexCount;
                        totalTris += mesh.triangles.Length / 3;
                        uniqueMeshes.Add(mesh.GetInstanceID());
                    }
                    foreach (var mat in smr.sharedMaterials)
                        if (mat != null) uniqueMats.Add(mat.GetInstanceID());
                }

                int realtimeLights = 0, bakedLights = 0, mixedLights = 0, shadowLights = 0;
                var lightEntries = new List<LightStatEntry>();
                foreach (var l in lights)
                {
                    switch (l.lightmapBakeType)
                    {
                        case LightmapBakeType.Realtime: realtimeLights++; break;
                        case LightmapBakeType.Baked: bakedLights++; break;
                        case LightmapBakeType.Mixed: mixedLights++; break;
                    }
                    if (l.shadows != LightShadows.None) shadowLights++;

                    lightEntries.Add(new LightStatEntry
                    {
                        lightType = l.type.ToString(),
                        lightMode = l.lightmapBakeType.ToString(),
                        shadowsEnabled = l.shadows != LightShadows.None,
                        intensity = l.intensity
                    });
                }

                var scene = SceneManager.GetActiveScene();
                var result = new SceneStatsResult
                {
                    sceneName = scene.name,
                    totalGameObjects = allGOs.Length,
                    activeGameObjects = allGOs.Count(go => go.activeInHierarchy),
                    meshRendererCount = meshRendererCount,
                    skinnedMeshRendererCount = smrs.Length,
                    totalVertexCount = totalVerts,
                    totalTriangleCount = totalTris,
                    uniqueMaterialCount = uniqueMats.Count,
                    uniqueMeshCount = uniqueMeshes.Count,
                    staticRendererCount = staticCount,
                    dynamicRendererCount = dynamicCount,
                    transparentRendererCount = transparentCount,
                    particleSystemCount = particleSystems.Length,
                    animatorCount = animators.Length,
                    lightCount = lights.Length,
                    realtimeLightCount = realtimeLights,
                    bakedLightCount = bakedLights,
                    mixedLightCount = mixedLights,
                    shadowCastingLightCount = shadowLights,
                    reflectionProbeCount = reflProbes.Length,
                    lightProbeGroupCount = lightProbeGroups.Length,
                    lodGroupCount = lodGroups.Length,
                    rigidbodyCount = rigidbodies.Length,
                    colliderCount = colliders.Length,
                    audioSourceCount = audioSources.Length,
                    lights = lightEntries,
                    message = $"Scene '{scene.name}': {allGOs.Length} GameObjects, {meshRendererCount} mesh renderers, {totalTris:N0} triangles"
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // -----------------------------------------------------------------------
    // BatchingAuditHandler  —  batching_audit
    // -----------------------------------------------------------------------
    public class BatchingAuditHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "batching_audit";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<BatchingAuditParams>(request.parameters);
                int limit = p.limit > 0 ? p.limit : 100;

                MeshRenderer[] renderers;
                if (!string.IsNullOrEmpty(p.parentInstanceId) && int.TryParse(p.parentInstanceId, out int parentId))
                {
                    var parent = EditorUtility.InstanceIDToObject(parentId) as GameObject;
                    if (parent == null)
                        return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.GameObjectNotFound, $"Parent GameObject not found: {p.parentInstanceId}"));
                    renderers = parent.GetComponentsInChildren<MeshRenderer>(true);
                }
                else
                {
                    renderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                }

                // Build material usage count map
                var matUsageCount = new Dictionary<int, int>();
                foreach (var mr in renderers)
                {
                    foreach (var mat in mr.sharedMaterials)
                        if (mat != null)
                        {
                            int mid = mat.GetInstanceID();
                            matUsageCount[mid] = matUsageCount.TryGetValue(mid, out int c) ? c + 1 : 1;
                        }
                }

                var entries = new List<BatchingIssueEntry>();
                foreach (var mr in renderers)
                {
                    var mf = mr.GetComponent<MeshFilter>();
                    var issues = new List<string>();
                    var flags = GameObjectUtility.GetStaticEditorFlags(mr.gameObject);

                    if ((flags & StaticEditorFlags.BatchingStatic) == 0)
                        issues.Add("NOT_BATCHING_STATIC");

                    if (mr.sharedMaterial != null && !mr.sharedMaterial.enableInstancing)
                        issues.Add("GPU_INSTANCING_OFF");

                    var s = mr.transform.lossyScale;
                    if (Mathf.Abs(s.x - s.y) > 0.001f || Mathf.Abs(s.y - s.z) > 0.001f)
                        issues.Add("NON_UNIFORM_SCALE");

                    int verts = mf?.sharedMesh?.vertexCount ?? 0;
                    if (verts > 900)
                        issues.Add("DYNAMIC_BATCH_TOO_LARGE");

                    if (mf?.sharedMesh != null && mf.sharedMesh.subMeshCount > 1)
                        issues.Add("MULTIPLE_SUBMESHES");

                    if (mr.sharedMaterial != null)
                    {
                        int mid = mr.sharedMaterial.GetInstanceID();
                        if (matUsageCount.TryGetValue(mid, out int cnt) && cnt <= 1)
                            issues.Add("MATERIAL_NOT_SHARED");
                    }

                    if (issues.Count > 0)
                    {
                        entries.Add(new BatchingIssueEntry
                        {
                            gameObjectName = mr.gameObject.name,
                            instanceId = mr.gameObject.GetInstanceID(),
                            hierarchyPath = HierarchyPathHelper.GetPath(mr.gameObject),
                            vertexCount = verts,
                            issues = issues
                        });
                    }
                }

                var limited = entries.Take(limit).ToList();
                var result = new BatchingAuditResult
                {
                    totalScanned = renderers.Length,
                    withIssues = entries.Count,
                    entries = limited,
                    message = $"Scanned {renderers.Length} renderers; {entries.Count} have batching issues"
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // -----------------------------------------------------------------------
    // FindMissingComponentsHandler  —  find_missing_components
    // -----------------------------------------------------------------------
    public class FindMissingComponentsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "find_missing_components";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<FindMissingComponentsParams>(request.parameters);

                GameObject[] gameObjects;
                if (!string.IsNullOrEmpty(p.parentInstanceId) && int.TryParse(p.parentInstanceId, out int parentId))
                {
                    var parent = EditorUtility.InstanceIDToObject(parentId) as GameObject;
                    if (parent == null)
                        return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.GameObjectNotFound, $"Parent GameObject not found: {p.parentInstanceId}"));
                    gameObjects = parent.GetComponentsInChildren<Transform>(true).Select(t => t.gameObject).ToArray();
                }
                else
                {
                    gameObjects = UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                }

                var entries = new List<MissingComponentEntry>();
                foreach (var go in gameObjects)
                {
                    int missing = go.GetComponents<Component>().Count(c => c == null);
                    if (missing > 0)
                    {
                        entries.Add(new MissingComponentEntry
                        {
                            gameObjectName = go.name,
                            instanceId = go.GetInstanceID(),
                            hierarchyPath = HierarchyPathHelper.GetPath(go),
                            missingCount = missing
                        });
                    }
                }

                var result = new FindMissingComponentsResult
                {
                    totalScanned = gameObjects.Length,
                    gameObjectsWithMissing = entries.Count,
                    entries = entries,
                    message = $"Scanned {gameObjects.Length} GameObjects; {entries.Count} have missing component(s)"
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // -----------------------------------------------------------------------
    // HierarchyDepthReportHandler  —  hierarchy_depth_report
    // -----------------------------------------------------------------------
    public class HierarchyDepthReportHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "hierarchy_depth_report";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<HierarchyDepthParams>(request.parameters);
                int threshold = p.depthThreshold > 0 ? p.depthThreshold : 7;
                int limit = p.limit > 0 ? p.limit : 100;

                int maxDepth = 0;
                var entries = new List<HierarchyDepthEntry>();

                if (!string.IsNullOrEmpty(p.parentInstanceId) && int.TryParse(p.parentInstanceId, out int parentId))
                {
                    var parent = EditorUtility.InstanceIDToObject(parentId) as GameObject;
                    if (parent == null)
                        return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.GameObjectNotFound, $"Parent GameObject not found: {p.parentInstanceId}"));
                    Traverse(parent.transform, 0, threshold, entries, ref maxDepth);
                }
                else
                {
                    var scene = SceneManager.GetActiveScene();
                    foreach (var root in scene.GetRootGameObjects())
                        Traverse(root.transform, 0, threshold, entries, ref maxDepth);
                }

                entries.Sort((a, b) => b.depth.CompareTo(a.depth));
                var limited = entries.Take(limit).ToList();

                var result = new HierarchyDepthResult
                {
                    maxDepthFound = maxDepth,
                    objectsExceedingThreshold = entries.Count,
                    entries = limited,
                    message = $"Max hierarchy depth: {maxDepth}; {entries.Count} object(s) exceed threshold of {threshold}"
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private static void Traverse(Transform t, int depth, int threshold, List<HierarchyDepthEntry> entries, ref int maxDepth)
        {
            if (depth > maxDepth) maxDepth = depth;
            if (depth > threshold)
            {
                entries.Add(new HierarchyDepthEntry
                {
                    gameObjectName = t.name,
                    instanceId = t.gameObject.GetInstanceID(),
                    hierarchyPath = HierarchyPathHelper.GetPath(t.gameObject),
                    depth = depth
                });
            }
            foreach (Transform child in t)
                Traverse(child, depth + 1, threshold, entries, ref maxDepth);
        }
    }
}
