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
    /// <summary>
    /// Handler for unity_combine_meshes — merges MeshFilter/LineRenderer geometry,
    /// enables GPU instancing, or audits SRP Batcher shader compatibility.
    /// </summary>
    public class CombineMeshesHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "combine_meshes";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<CombineMeshesParams>(request.parameters);
            string mode = string.IsNullOrEmpty(parameters.mode) ? "combine" : parameters.mode.ToLower();

            // gpu_instancing and srp_check are read/write on materials only — still need the flag for combine
            if (mode == "combine" && !MCPSettings.Instance.EnableSceneModification)
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));

            try
            {
                // ── Collect target GameObjects ────────────────────────────────
                var gameObjects = CollectGameObjects(parameters);
                if (gameObjects.Count == 0)
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters,
                        "No GameObjects found. Provide instanceIds or parentInstanceId."));

                switch (mode)
                {
                    case "combine":        return Task.FromResult(DoCombine(request.id, parameters, gameObjects));
                    case "gpu_instancing": return Task.FromResult(DoGpuInstancing(request.id, parameters, gameObjects));
                    case "srp_check":      return Task.FromResult(DoSrpCheck(request.id, gameObjects));
                    default:
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InvalidParameters,
                            $"Unknown mode '{parameters.mode}'. Use combine, gpu_instancing, or srp_check."));
                }
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        // ── Object Collection ─────────────────────────────────────────────────

        private static List<GameObject> CollectGameObjects(CombineMeshesParams p)
        {
            var result = new List<GameObject>();

            if (p.instanceIds != null && p.instanceIds.Count > 0)
            {
                foreach (var idStr in p.instanceIds)
                {
                    if (int.TryParse(idStr, out int id))
                    {
                        var go = EditorUtility.InstanceIDToObject(id) as GameObject;
                        if (go != null) result.Add(go);
                    }
                }
            }
            else if (!string.IsNullOrEmpty(p.parentInstanceId))
            {
                if (int.TryParse(p.parentInstanceId, out int pid))
                {
                    var parent = EditorUtility.InstanceIDToObject(pid) as GameObject;
                    if (parent != null)
                    {
                        foreach (var t in parent.GetComponentsInChildren<Transform>(p.includeInactive))
                            if (t.gameObject != parent) result.Add(t.gameObject);
                    }
                }
            }

            return result;
        }

        // ── Mode: combine ─────────────────────────────────────────────────────

        private MCPResponse DoCombine(string requestId, CombineMeshesParams p, List<GameObject> gameObjects)
        {
            string outputName = string.IsNullOrEmpty(p.outputName) ? "CombinedMesh" : p.outputName;

            var meshObjects = gameObjects
                .Where(g => g.GetComponent<MeshFilter>()?.sharedMesh != null)
                .ToList();

            var lrObjects = p.includeLineRenderers
                ? gameObjects.Where(g => g.GetComponent<LineRenderer>() != null).ToList()
                : new List<GameObject>();

            if (meshObjects.Count == 0 && lrObjects.Count == 0)
                return ErrorResponse(requestId, MCPErrorCodes.InvalidParameters,
                    "No objects with MeshFilter or LineRenderer found in the selection.");

            int vertsBefore = meshObjects.Sum(g => g.GetComponent<MeshFilter>().sharedMesh.vertexCount);

            // Wrap everything in a single undoable group
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("MCP Combine Meshes");

            var outputMeshInfos = new List<MeshGroupInfo>();

            if (!p.groupByMaterial)
            {
                var go = CombineIntoOne(requestId, p, meshObjects, lrObjects, outputName,
                    out var resultMesh, out string errMsg);
                if (go == null)
                    return ErrorResponse(requestId, MCPErrorCodes.InternalError, errMsg);

                outputMeshInfos.Add(BuildMeshInfo(go, resultMesh, p.saveMeshAssetPath, p.outputPrefabPath));
            }
            else
            {
                var gos = CombineByMaterial(requestId, p, meshObjects, lrObjects, outputName,
                    out string errMsg);
                if (gos == null)
                    return ErrorResponse(requestId, MCPErrorCodes.InternalError, errMsg);

                foreach (var pair in gos)
                    outputMeshInfos.Add(BuildMeshInfo(pair.go, pair.mesh,
                        string.IsNullOrEmpty(p.saveMeshAssetPath) ? null
                            : $"{Path.GetDirectoryName(p.saveMeshAssetPath)}/{Path.GetFileNameWithoutExtension(p.saveMeshAssetPath)}_{pair.matName}{Path.GetExtension(p.saveMeshAssetPath)}",
                        null));
            }

            // Destroy or disable originals
            string origMsg = "";
            if (p.destroyOriginals)
            {
                foreach (var go in gameObjects)
                {
                    Undo.DestroyObjectImmediate(go);
                }
                origMsg = $" Destroyed {gameObjects.Count} source object(s).";
                if (p.disableOriginals)
                    origMsg += " (disableOriginals ignored because destroyOriginals was also true)";
            }
            else if (p.disableOriginals)
            {
                foreach (var go in gameObjects)
                {
                    Undo.RecordObject(go, "MCP Combine Meshes — Disable Original");
                    go.SetActive(false);
                }
                origMsg = $" Disabled {gameObjects.Count} source object(s).";
            }

            int vertsAfter = outputMeshInfos.Sum(m => m.vertexCount);

            return SuccessResponse(requestId, new CombineMeshesResult
            {
                mode             = "combine",
                sourceObjectCount = meshObjects.Count + lrObjects.Count,
                totalVerticesBefore = vertsBefore,
                totalVerticesAfter  = vertsAfter,
                outputMeshes     = outputMeshInfos,
                message          = $"Combined {meshObjects.Count} mesh object(s) and {lrObjects.Count} line renderer(s) into {outputMeshInfos.Count} output mesh(es).{origMsg}"
            });
        }

        // Single monolithic combine
        private GameObject CombineIntoOne(string requestId, CombineMeshesParams p,
            List<GameObject> meshObjects, List<GameObject> lrObjects, string outputName,
            out Mesh resultMesh, out string errMsg)
        {
            errMsg = null;
            resultMesh = null;

            var combineInstances = new List<CombineInstance>();
            var materialList     = new List<Material>();

            foreach (var go in meshObjects)
            {
                var mf   = go.GetComponent<MeshFilter>();
                var mr   = go.GetComponent<MeshRenderer>();
                var mats = mr != null ? mr.sharedMaterials : new Material[0];
                int subCount = mf.sharedMesh.subMeshCount;

                if (p.mergeSubMeshes)
                {
                    combineInstances.Add(new CombineInstance
                    {
                        mesh      = mf.sharedMesh,
                        transform = mf.transform.localToWorldMatrix
                    });
                    if (materialList.Count == 0 && mats.Length > 0)
                        materialList.Add(mats[0]);
                }
                else
                {
                    for (int s = 0; s < subCount; s++)
                    {
                        combineInstances.Add(new CombineInstance
                        {
                            mesh         = mf.sharedMesh,
                            subMeshIndex = s,
                            transform    = mf.transform.localToWorldMatrix
                        });
                        var mat = (s < mats.Length && mats[s] != null) ? mats[s]
                                  : (mats.Length > 0 ? mats[0] : null);
                        if (mat != null) materialList.Add(mat);
                    }
                }
            }

            // Bake LineRenderers into mesh geometry
            foreach (var go in lrObjects)
            {
                var lr     = go.GetComponent<LineRenderer>();
                var baked  = new Mesh();
                lr.BakeMesh(baked, true); // true = apply world transform
                combineInstances.Add(new CombineInstance
                {
                    mesh      = baked,
                    transform = Matrix4x4.identity // already world-space
                });
                if (lr.sharedMaterial != null && (p.mergeSubMeshes || materialList.Count == 0))
                {
                    if (p.mergeSubMeshes && materialList.Count == 0)
                        materialList.Add(lr.sharedMaterial);
                    else if (!p.mergeSubMeshes)
                        materialList.Add(lr.sharedMaterial);
                }
            }

            if (combineInstances.Count == 0) { errMsg = "No combinable geometry found."; return null; }

            var combined = new Mesh { name = outputName };
            combined.CombineMeshes(combineInstances.ToArray(), p.mergeSubMeshes, true);

            if (p.recalculateNormals) combined.RecalculateNormals();
            if (p.generateLightmapUVs) Unwrapping.GenerateSecondaryUVSet(combined);

            // Save mesh asset before assigning to MeshFilter
            if (!string.IsNullOrEmpty(p.saveMeshAssetPath))
            {
                EnsureDirectory(p.saveMeshAssetPath);
                AssetDatabase.CreateAsset(combined, p.saveMeshAssetPath);
                AssetDatabase.SaveAssets();
            }

            // Create output GameObject
            var resultGo = new GameObject(outputName);
            Undo.RegisterCreatedObjectUndo(resultGo, "MCP Combine Meshes");

            // Parent
            if (!string.IsNullOrEmpty(p.outputParentInstanceId)
                && int.TryParse(p.outputParentInstanceId, out int parentId))
            {
                var parentGo = EditorUtility.InstanceIDToObject(parentId) as GameObject;
                if (parentGo != null) resultGo.transform.SetParent(parentGo.transform, true);
            }

            resultGo.AddComponent<MeshFilter>().sharedMesh = combined;
            var resultMr = resultGo.AddComponent<MeshRenderer>();
            resultMr.sharedMaterials = materialList.Count > 0
                ? materialList.ToArray()
                : new Material[0];

            // Collider
            ApplyCollider(p.createCollider, resultGo, combined);

            // Static flags
            ApplyStaticFlags(p.setStaticFlags, resultGo);

            // Save as prefab
            if (!string.IsNullOrEmpty(p.outputPrefabPath))
            {
                EnsureDirectory(p.outputPrefabPath);
                PrefabUtility.SaveAsPrefabAssetAndConnect(resultGo, p.outputPrefabPath,
                    InteractionMode.AutomatedAction);
            }

            EditorSceneManager.MarkSceneDirty(resultGo.scene);

            resultMesh = combined;
            return resultGo;
        }

        // Per-material grouped combine
        private List<(GameObject go, Mesh mesh, string matName)> CombineByMaterial(
            string requestId, CombineMeshesParams p,
            List<GameObject> meshObjects, List<GameObject> lrObjects, string outputName,
            out string errMsg)
        {
            errMsg = null;
            var groups = new Dictionary<Material, List<CombineInstance>>();

            foreach (var go in meshObjects)
            {
                var mf   = go.GetComponent<MeshFilter>();
                var mr   = go.GetComponent<MeshRenderer>();
                var mats = mr != null ? mr.sharedMaterials : new Material[0];
                int subCount = mf.sharedMesh.subMeshCount;

                for (int s = 0; s < subCount; s++)
                {
                    var mat = (s < mats.Length && mats[s] != null) ? mats[s]
                              : (mats.Length > 0 ? mats[0] : null);
                    if (mat == null) continue;
                    if (!groups.ContainsKey(mat)) groups[mat] = new List<CombineInstance>();
                    groups[mat].Add(new CombineInstance
                    {
                        mesh         = mf.sharedMesh,
                        subMeshIndex = s,
                        transform    = mf.transform.localToWorldMatrix
                    });
                }
            }

            // LineRenderers grouped by their material
            foreach (var go in lrObjects)
            {
                var lr    = go.GetComponent<LineRenderer>();
                var mat   = lr.sharedMaterial;
                var baked = new Mesh();
                lr.BakeMesh(baked, true);
                var key = mat != null ? mat : (groups.Keys.FirstOrDefault());
                if (key == null) continue;
                if (!groups.ContainsKey(key)) groups[key] = new List<CombineInstance>();
                groups[key].Add(new CombineInstance
                {
                    mesh      = baked,
                    transform = Matrix4x4.identity
                });
            }

            if (groups.Count == 0) { errMsg = "No combinable geometry found."; return null; }

            var results = new List<(GameObject, Mesh, string)>();

            foreach (var kvp in groups)
            {
                string matName   = kvp.Key.name.Replace("/", "_");
                string groupName = $"{outputName}_{matName}";
                var mesh         = new Mesh { name = groupName };
                mesh.CombineMeshes(kvp.Value.ToArray(), true, true);

                if (p.recalculateNormals) mesh.RecalculateNormals();
                if (p.generateLightmapUVs) Unwrapping.GenerateSecondaryUVSet(mesh);

                var resultGo = new GameObject(groupName);
                Undo.RegisterCreatedObjectUndo(resultGo, "MCP Combine Meshes");

                if (!string.IsNullOrEmpty(p.outputParentInstanceId)
                    && int.TryParse(p.outputParentInstanceId, out int parentId))
                {
                    var parentGo = EditorUtility.InstanceIDToObject(parentId) as GameObject;
                    if (parentGo != null) resultGo.transform.SetParent(parentGo.transform, true);
                }

                resultGo.AddComponent<MeshFilter>().sharedMesh = mesh;
                resultGo.AddComponent<MeshRenderer>().sharedMaterial = kvp.Key;

                ApplyCollider(p.createCollider, resultGo, mesh);
                ApplyStaticFlags(p.setStaticFlags, resultGo);
                EditorSceneManager.MarkSceneDirty(resultGo.scene);

                results.Add((resultGo, mesh, matName));
            }

            return results;
        }

        // ── Mode: gpu_instancing ──────────────────────────────────────────────

        private MCPResponse DoGpuInstancing(string requestId, CombineMeshesParams p, List<GameObject> gameObjects)
        {
            var seenMaterials = new HashSet<Material>();
            int enabled = 0;
            int alreadyOn = 0;

            foreach (var go in gameObjects)
            {
                var rend = go.GetComponent<Renderer>();
                if (rend == null) continue;
                foreach (var mat in rend.sharedMaterials)
                {
                    if (mat == null || seenMaterials.Contains(mat)) continue;
                    seenMaterials.Add(mat);
                    if (mat.enableInstancing) { alreadyOn++; continue; }
                    Undo.RecordObject(mat, "MCP Enable GPU Instancing");
                    mat.enableInstancing = true;
                    EditorUtility.SetDirty(mat);
                    enabled++;
                }
            }

            return SuccessResponse(requestId, new CombineMeshesResult
            {
                mode                     = "gpu_instancing",
                sourceObjectCount        = gameObjects.Count,
                materialsInstancingEnabled = enabled,
                message = $"Enabled GPU instancing on {enabled} material(s). {alreadyOn} already had it on."
            });
        }

        // ── Mode: srp_check ───────────────────────────────────────────────────

        private MCPResponse DoSrpCheck(string requestId, List<GameObject> gameObjects)
        {
            var report = new List<SrpShaderReport>();
            var seenMats = new HashSet<int>();

            foreach (var go in gameObjects)
            {
                var rend = go.GetComponent<Renderer>();
                if (rend == null) continue;
                foreach (var mat in rend.sharedMaterials)
                {
                    if (mat == null) continue;
                    int matId = mat.GetInstanceID();
                    if (seenMats.Contains(matId)) continue;
                    seenMats.Add(matId);

                    string sn  = mat.shader.name;
                    bool srp   = sn.StartsWith("Universal Render Pipeline/", StringComparison.OrdinalIgnoreCase)
                              || sn.StartsWith("HDRP/", StringComparison.OrdinalIgnoreCase)
                              || sn.StartsWith("Shader Graphs/", StringComparison.OrdinalIgnoreCase);

                    report.Add(new SrpShaderReport
                    {
                        gameObjectName   = go.name,
                        instanceId       = go.GetInstanceID(),
                        shaderName       = sn,
                        srpCompatible    = srp,
                        instancedEnabled = mat.enableInstancing
                    });
                }
            }

            int compatible   = report.Count(r => r.srpCompatible);
            int incompatible = report.Count - compatible;

            return SuccessResponse(requestId, new CombineMeshesResult
            {
                mode              = "srp_check",
                sourceObjectCount = gameObjects.Count,
                shaderReport      = report,
                message           = $"Checked {report.Count} unique material(s): {compatible} SRP-compatible, {incompatible} not. No scene changes made."
            });
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static void ApplyCollider(string colliderType, GameObject go, Mesh mesh)
        {
            if (string.IsNullOrEmpty(colliderType) || colliderType.Equals("none", StringComparison.OrdinalIgnoreCase))
                return;

            if (colliderType.Equals("mesh", StringComparison.OrdinalIgnoreCase))
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
            }
            else if (colliderType.Equals("box", StringComparison.OrdinalIgnoreCase))
            {
                var bc = go.AddComponent<BoxCollider>();
                bc.center = mesh.bounds.center;
                bc.size   = mesh.bounds.size;
            }
        }

        private static void ApplyStaticFlags(string flagsStr, GameObject go)
        {
            if (string.IsNullOrEmpty(flagsStr)) return;

            StaticEditorFlags flagValue;
            if (flagsStr.Equals("All", StringComparison.OrdinalIgnoreCase))
                flagValue = StaticEditorFlags.ContributeGI
                          | StaticEditorFlags.OccluderStatic
                          | StaticEditorFlags.BatchingStatic
                          | StaticEditorFlags.NavigationStatic
                          | StaticEditorFlags.OccludeeStatic
                          | StaticEditorFlags.OffMeshLinkGeneration
                          | StaticEditorFlags.ReflectionProbeStatic;
            else if (flagsStr.Equals("None", StringComparison.OrdinalIgnoreCase))
                flagValue = (StaticEditorFlags)0;
            else if (!Enum.TryParse(flagsStr, true, out flagValue))
                return; // silently skip unknown flag strings

            GameObjectUtility.SetStaticEditorFlags(go, flagValue);
            EditorSceneManager.MarkSceneDirty(go.scene);
        }

        private static MeshGroupInfo BuildMeshInfo(GameObject go, Mesh mesh, string assetPath, string prefabPath)
        {
            return new MeshGroupInfo
            {
                name          = go.name,
                instanceId    = go.GetInstanceID(),
                vertexCount   = mesh != null ? mesh.vertexCount   : 0,
                triangleCount = mesh != null ? mesh.triangles.Length / 3 : 0,
                assetPath     = assetPath,
                prefabPath    = prefabPath
            };
        }

        private static void EnsureDirectory(string assetPath)
        {
            string fullDir = Path.GetDirectoryName(
                Path.Combine(Application.dataPath, "..", assetPath));
            if (!string.IsNullOrEmpty(fullDir) && !Directory.Exists(fullDir))
                Directory.CreateDirectory(fullDir);
        }
    }
}
