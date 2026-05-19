using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    // -----------------------------------------------------------------------
    // CreateLodGroupHandler  —  create_lod_group
    // -----------------------------------------------------------------------
    public class CreateLodGroupHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "create_lod_group";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<CreateLodGroupParams>(request.parameters);

                if (string.IsNullOrEmpty(p.instanceId))
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters, "instanceId is required"));

                if (!int.TryParse(p.instanceId, out int id))
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters, "instanceId must be an integer"));

                var go = EditorUtility.InstanceIDToObject(id) as GameObject;
                if (go == null)
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.GameObjectNotFound, $"GameObject not found: {p.instanceId}"));

                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName("MCP Create LOD Group");

                var lodGroup = go.GetComponent<LODGroup>();
                if (lodGroup == null)
                    lodGroup = Undo.AddComponent<LODGroup>(go);
                else
                    Undo.RecordObject(lodGroup, "MCP Create LOD Group");

                if (p.levels != null && p.levels.Count > 0)
                {
                    var lods = new LOD[p.levels.Count];
                    for (int i = 0; i < p.levels.Count; i++)
                    {
                        var lvl = p.levels[i];
                        var renderers = new List<Renderer>();
                        if (lvl.rendererInstanceIds != null)
                        {
                            foreach (var rId in lvl.rendererInstanceIds)
                            {
                                if (int.TryParse(rId, out int rid))
                                {
                                    var r = EditorUtility.InstanceIDToObject(rid) as Renderer;
                                    if (r != null) renderers.Add(r);
                                }
                            }
                        }
                        lods[i] = new LOD(lvl.screenHeight, renderers.ToArray());
                    }
                    lodGroup.SetLODs(lods);
                }

                if (p.recalculateBounds)
                    lodGroup.RecalculateBounds();

                if (!string.IsNullOrEmpty(p.fadeMode))
                {
                    if (Enum.TryParse<LODFadeMode>(p.fadeMode, true, out var fm))
                        lodGroup.fadeMode = fm;
                }

                lodGroup.animateCrossFading = p.animateCrossFading;
                EditorUtility.SetDirty(go);
                EditorSceneManager.MarkSceneDirty(go.scene);

                var result = new LodGroupResult
                {
                    gameObjectName = go.name,
                    instanceId = go.GetInstanceID(),
                    lodLevelCount = lodGroup.lodCount,
                    message = $"LODGroup configured with {lodGroup.lodCount} level(s) on '{go.name}'"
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
    // LodAuditHandler  —  lod_audit
    // -----------------------------------------------------------------------
    public class LodAuditHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "lod_audit";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<LodAuditParams>(request.parameters);
                int minVerts = p.minVertexCount > 0 ? p.minVertexCount : 100;
                int limit = p.limit > 0 ? p.limit : 200;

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

                int totalScanned = renderers.Length;
                var entries = new List<LodAuditEntry>();

                foreach (var mr in renderers)
                {
                    if (mr.GetComponentInParent<LODGroup>() != null) continue;

                    var mf = mr.GetComponent<MeshFilter>();
                    var mesh = mf?.sharedMesh;
                    int verts = mesh?.vertexCount ?? 0;
                    if (verts < minVerts) continue;

                    entries.Add(new LodAuditEntry
                    {
                        gameObjectName = mr.gameObject.name,
                        instanceId = mr.gameObject.GetInstanceID(),
                        hierarchyPath = GetHierarchyPath(mr.gameObject),
                        vertexCount = verts,
                        triangleCount = mesh != null ? mesh.triangles.Length / 3 : 0,
                        isSkinnedMesh = false
                    });
                }

                // Also check SkinnedMeshRenderers
                SkinnedMeshRenderer[] smrs;
                if (!string.IsNullOrEmpty(p.parentInstanceId) && int.TryParse(p.parentInstanceId, out int pid2))
                {
                    var parent = EditorUtility.InstanceIDToObject(pid2) as GameObject;
                    smrs = parent != null ? parent.GetComponentsInChildren<SkinnedMeshRenderer>(true) : new SkinnedMeshRenderer[0];
                }
                else
                {
                    smrs = UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                }

                foreach (var smr in smrs)
                {
                    if (smr.GetComponentInParent<LODGroup>() != null) continue;
                    var mesh = smr.sharedMesh;
                    int verts = mesh?.vertexCount ?? 0;
                    if (verts < minVerts) continue;

                    entries.Add(new LodAuditEntry
                    {
                        gameObjectName = smr.gameObject.name,
                        instanceId = smr.gameObject.GetInstanceID(),
                        hierarchyPath = GetHierarchyPath(smr.gameObject),
                        vertexCount = verts,
                        triangleCount = mesh != null ? mesh.triangles.Length / 3 : 0,
                        isSkinnedMesh = true
                    });
                }

                entries.Sort((a, b) => b.vertexCount.CompareTo(a.vertexCount));
                var limited = entries.Take(limit).ToList();

                var result = new LodAuditResult
                {
                    totalMeshRenderersScanned = totalScanned,
                    missingLodCount = entries.Count,
                    entries = limited,
                    message = $"Found {entries.Count} renderer(s) missing LOD groups (scanned {totalScanned} MeshRenderers)"
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private static string GetHierarchyPath(GameObject go)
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
    // AutoLodHandler  —  auto_lod
    // -----------------------------------------------------------------------
    public class AutoLodHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "auto_lod";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<AutoLodParams>(request.parameters);

                if (string.IsNullOrEmpty(p.instanceId))
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters, "instanceId is required"));

                if (!int.TryParse(p.instanceId, out int id))
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters, "instanceId must be an integer"));

                var go = EditorUtility.InstanceIDToObject(id) as GameObject;
                if (go == null)
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.GameObjectNotFound, $"GameObject not found: {p.instanceId}"));

                if (p.levels == null || p.levels.Count == 0)
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters, "At least one LOD level is required"));

                // Get source mesh
                Mesh sourceMesh = null;
                Material[] sourceMaterials = null;
                MeshRenderer sourceMR = go.GetComponent<MeshRenderer>();
                MeshFilter sourceMF = go.GetComponent<MeshFilter>();

                if (sourceMF?.sharedMesh != null)
                {
                    sourceMesh = sourceMF.sharedMesh;
                    sourceMaterials = sourceMR?.sharedMaterials ?? new Material[0];
                }
                else
                {
                    var smr = go.GetComponent<SkinnedMeshRenderer>();
                    if (smr?.sharedMesh != null)
                    {
                        sourceMesh = smr.sharedMesh;
                        sourceMaterials = smr.sharedMaterials;
                    }
                }

                if (sourceMesh == null)
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters, "No mesh found on the specified GameObject"));

                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName("MCP Auto LOD");

                // Create output folder if saving meshes
                if (p.saveMeshAssets && !string.IsNullOrEmpty(p.meshAssetFolder))
                {
                    if (!AssetDatabase.IsValidFolder(p.meshAssetFolder))
                    {
                        string parent = Path.GetDirectoryName(p.meshAssetFolder).Replace('\\', '/');
                        string folderName = Path.GetFileName(p.meshAssetFolder);
                        AssetDatabase.CreateFolder(parent, folderName);
                    }
                }

                var lodRenderers = new List<Renderer>();
                var assetPaths = new List<string>();

                // LOD0 = source renderer
                if (sourceMR != null) lodRenderers.Add(sourceMR);

                // Generate LOD1..N
                for (int i = 0; i < p.levels.Count; i++)
                {
                    var lvl = p.levels[i];
                    var decimated = LodDecimateHelper.DecimateVertexClustering(sourceMesh, lvl.targetRatio);
                    decimated.name = $"{sourceMesh.name}_LOD{i + 1}";

                    string assetPath = "";
                    if (p.saveMeshAssets && !string.IsNullOrEmpty(p.meshAssetFolder))
                    {
                        assetPath = $"{p.meshAssetFolder}/{go.name}_LOD{i + 1}.asset";
                        AssetDatabase.CreateAsset(decimated, assetPath);
                        decimated = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
                        assetPaths.Add(assetPath);
                    }

                    // Create child GO
                    var childGo = new GameObject($"{go.name}_LOD{i + 1}");
                    Undo.RegisterCreatedObjectUndo(childGo, "MCP Auto LOD");
                    childGo.transform.SetParent(go.transform, false);

                    var childMF = childGo.AddComponent<MeshFilter>();
                    childMF.sharedMesh = decimated;

                    var childMR = childGo.AddComponent<MeshRenderer>();
                    childMR.sharedMaterials = sourceMaterials;
                    lodRenderers.Add(childMR);
                }

                // Build LOD array: LOD0 uses source renderer, LOD1..N use generated
                var lods = new LOD[lodRenderers.Count];
                // LOD0
                lods[0] = new LOD(1.0f, sourceMR != null ? new Renderer[] { sourceMR } : new Renderer[0]);
                for (int i = 1; i < lodRenderers.Count; i++)
                {
                    float screenHeight = i - 1 < p.levels.Count ? p.levels[i - 1].screenHeight : 0.1f / i;
                    lods[i] = new LOD(screenHeight, new Renderer[] { lodRenderers[i] });
                }
                // LOD0 screenHeight = first level's value or default
                if (p.levels.Count > 0)
                {
                    // Typical setup: LOD0 at high detail stays until screen ratio drops
                    // Keep LOD0 as full quality at 1.0, levels define thresholds for generated LODs
                    lods[0] = new LOD(1.0f, sourceMR != null ? new Renderer[] { sourceMR } : new Renderer[0]);
                }

                var lodGroup = go.GetComponent<LODGroup>() ?? Undo.AddComponent<LODGroup>(go);
                Undo.RecordObject(lodGroup, "MCP Auto LOD");
                lodGroup.SetLODs(lods);
                lodGroup.RecalculateBounds();

                if (!string.IsNullOrEmpty(p.fadeMode))
                {
                    if (Enum.TryParse<LODFadeMode>(p.fadeMode, true, out var fm))
                        lodGroup.fadeMode = fm;
                }

                if (p.disableSourceRenderer && sourceMR != null)
                {
                    Undo.RecordObject(sourceMR, "MCP Auto LOD");
                    sourceMR.enabled = false;
                }

                EditorUtility.SetDirty(go);
                EditorSceneManager.MarkSceneDirty(go.scene);
                AssetDatabase.SaveAssets();

                var result = new AutoLodResult
                {
                    gameObjectName = go.name,
                    instanceId = go.GetInstanceID(),
                    lodLevelsCreated = p.levels.Count,
                    levelMeshAssetPaths = assetPaths,
                    message = $"Created {p.levels.Count} LOD level(s) for '{go.name}'"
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
    // Shared decimation utility (used by AutoLodHandler and DecimateMeshHandler)
    // -----------------------------------------------------------------------
    internal static class LodDecimateHelper
    {
        internal static Mesh DecimateVertexClustering(Mesh src, float targetRatio)
        {
            targetRatio = Mathf.Clamp(targetRatio, 0.01f, 1.0f);
            int gridRes = Mathf.Max(2, Mathf.RoundToInt(Mathf.Pow(src.vertexCount * targetRatio, 1f / 3f)));

            var verts = src.vertices;
            var tris = src.triangles;
            var bounds = src.bounds;
            var oldNormals = src.normals;
            var oldUVs = src.uv;

            var cellMap = new Dictionary<int, List<int>>();
            for (int i = 0; i < verts.Length; i++)
            {
                var v = verts[i];
                var sz = bounds.size;
                int cx = sz.x > 0 ? Mathf.Clamp((int)(((v.x - bounds.min.x) / sz.x) * gridRes), 0, gridRes - 1) : 0;
                int cy = sz.y > 0 ? Mathf.Clamp((int)(((v.y - bounds.min.y) / sz.y) * gridRes), 0, gridRes - 1) : 0;
                int cz = sz.z > 0 ? Mathf.Clamp((int)(((v.z - bounds.min.z) / sz.z) * gridRes), 0, gridRes - 1) : 0;
                int cellIdx = cx + cy * gridRes + cz * gridRes * gridRes;
                if (!cellMap.ContainsKey(cellIdx)) cellMap[cellIdx] = new List<int>();
                cellMap[cellIdx].Add(i);
            }

            var newVerts = new List<Vector3>();
            var newNormals = new List<Vector3>();
            var newUVs = new List<Vector2>();
            var oldToNew = new int[verts.Length];

            foreach (var kvp in cellMap)
            {
                int newIdx = newVerts.Count;
                var centroid = Vector3.zero;
                foreach (var vi in kvp.Value) centroid += verts[vi];
                centroid /= kvp.Value.Count;
                newVerts.Add(centroid);

                if (oldNormals.Length > 0)
                {
                    var n = Vector3.zero;
                    foreach (var vi in kvp.Value) n += oldNormals[vi];
                    newNormals.Add((n / kvp.Value.Count).normalized);
                }

                if (oldUVs.Length > 0)
                {
                    var uv = Vector2.zero;
                    foreach (var vi in kvp.Value) uv += oldUVs[vi];
                    newUVs.Add(uv / kvp.Value.Count);
                }

                foreach (var vi in kvp.Value) oldToNew[vi] = newIdx;
            }

            var newTris = new List<int>();
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = oldToNew[tris[t]], b = oldToNew[tris[t + 1]], c = oldToNew[tris[t + 2]];
                if (a == b || b == c || a == c) continue;
                newTris.Add(a); newTris.Add(b); newTris.Add(c);
            }

            var result = new Mesh();
            result.indexFormat = newVerts.Count > 65535
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            result.vertices = newVerts.ToArray();
            if (newNormals.Count > 0) result.normals = newNormals.ToArray();
            if (newUVs.Count > 0) result.uv = newUVs.ToArray();
            result.triangles = newTris.ToArray();
            result.RecalculateBounds();
            return result;
        }
    }
}
