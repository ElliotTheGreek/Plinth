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
    // ConsolidateMaterialsHandler  —  consolidate_materials
    // -----------------------------------------------------------------------
    public class ConsolidateMaterialsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "consolidate_materials";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ConsolidateMaterialsParams>(request.parameters);
                bool dryRun = JsonHasKey(request.parameters, "dryRun") && p.dryRun;

                Renderer[] renderers;
                if (!string.IsNullOrEmpty(p.parentInstanceId) && int.TryParse(p.parentInstanceId, out int parentId))
                {
                    var parent = EditorUtility.InstanceIDToObject(parentId) as GameObject;
                    if (parent == null)
                        return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.GameObjectNotFound, $"Parent GameObject not found: {p.parentInstanceId}"));
                    renderers = parent.GetComponentsInChildren<Renderer>(true);
                }
                else
                {
                    renderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                }

                // Collect all unique materials with renderer references
                var matToRenderers = new Dictionary<int, List<(Renderer renderer, int slot)>>();
                var instanceIdToMat = new Dictionary<int, Material>();
                var allMats = new HashSet<int>();

                foreach (var r in renderers)
                {
                    var mats = r.sharedMaterials;
                    for (int slot = 0; slot < mats.Length; slot++)
                    {
                        var mat = mats[slot];
                        if (mat == null) continue;
                        int mid = mat.GetInstanceID();
                        allMats.Add(mid);
                        instanceIdToMat[mid] = mat;
                        if (!matToRenderers.ContainsKey(mid)) matToRenderers[mid] = new List<(Renderer, int)>();
                        matToRenderers[mid].Add((r, slot));
                    }
                }

                // Group materials by content fingerprint
                var fingerprintGroups = new Dictionary<string, List<int>>();
                foreach (var mid in allMats)
                {
                    var mat = instanceIdToMat[mid];
                    string fp = MaterialFingerprint(mat);
                    if (!fingerprintGroups.ContainsKey(fp)) fingerprintGroups[fp] = new List<int>();
                    fingerprintGroups[fp].Add(mid);
                }

                var groups = new List<MaterialConsolidationGroup>();
                int totalRemoved = 0, totalRenderersUpdated = 0;

                if (!dryRun && p.saveConsolidated && !string.IsNullOrEmpty(p.outputFolder))
                {
                    EnsureOutputFolder(p.outputFolder);
                }

                if (!dryRun)
                {
                    Undo.IncrementCurrentGroup();
                    Undo.SetCurrentGroupName("MCP Consolidate Materials");
                }

                foreach (var kvp in fingerprintGroups)
                {
                    if (kvp.Value.Count < 2) continue;

                    // Pick canonical: prefer asset-backed material (has a valid asset path)
                    int canonicalId = kvp.Value[0];
                    foreach (var mid in kvp.Value)
                    {
                        string path = AssetDatabase.GetAssetPath(instanceIdToMat[mid]);
                        if (!string.IsNullOrEmpty(path))
                        {
                            canonicalId = mid;
                            break;
                        }
                    }

                    var canonicalMat = instanceIdToMat[canonicalId];
                    string canonicalPath = AssetDatabase.GetAssetPath(canonicalMat);

                    if (!dryRun && p.saveConsolidated && string.IsNullOrEmpty(canonicalPath) && !string.IsNullOrEmpty(p.outputFolder))
                    {
                        canonicalPath = $"{p.outputFolder}/{canonicalMat.name}.mat";
                        AssetDatabase.CreateAsset(UnityEngine.Object.Instantiate(canonicalMat), canonicalPath);
                        canonicalMat = AssetDatabase.LoadAssetAtPath<Material>(canonicalPath);
                        canonicalId = canonicalMat.GetInstanceID();
                        instanceIdToMat[canonicalId] = canonicalMat;
                    }

                    int renderersUpdated = 0;
                    var originalNames = new List<string>();

                    foreach (var mid in kvp.Value)
                    {
                        if (mid == canonicalId) continue;
                        var nonCanonical = instanceIdToMat[mid];
                        originalNames.Add(nonCanonical.name);

                        if (!matToRenderers.TryGetValue(mid, out var refs)) continue;

                        foreach (var (renderer, slot) in refs)
                        {
                            if (!dryRun)
                            {
                                Undo.RecordObject(renderer, "MCP Consolidate Materials");
                                var mats = renderer.sharedMaterials;
                                if (slot < mats.Length)
                                {
                                    mats[slot] = canonicalMat;
                                    renderer.sharedMaterials = mats;
                                    EditorUtility.SetDirty(renderer);
                                }
                            }
                            renderersUpdated++;
                        }
                        totalRemoved++;
                    }

                    totalRenderersUpdated += renderersUpdated;
                    groups.Add(new MaterialConsolidationGroup
                    {
                        canonicalMaterialName = canonicalMat.name,
                        canonicalAssetPath = canonicalPath,
                        renderersUpdated = renderersUpdated,
                        originalMaterialNames = originalNames
                    });
                }

                if (!dryRun)
                {
                    // Mark all open scenes dirty
                    for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                    {
                        var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                        if (scene.isLoaded) EditorSceneManager.MarkSceneDirty(scene);
                    }
                    AssetDatabase.SaveAssets();
                }

                var result = new ConsolidateMaterialsResult
                {
                    totalMaterialsScanned = allMats.Count,
                    uniqueGroupsFound = groups.Count,
                    materialInstancesRemoved = totalRemoved,
                    renderersUpdated = totalRenderersUpdated,
                    groups = groups,
                    dryRun = dryRun,
                    message = dryRun
                        ? $"DRY RUN: would consolidate {totalRemoved} material(s) across {groups.Count} group(s)"
                        : $"Consolidated {totalRemoved} material(s) across {groups.Count} group(s); updated {totalRenderersUpdated} renderer(s)"
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private static string MaterialFingerprint(Material mat)
        {
            var sb = new System.Text.StringBuilder(mat.shader.name);
            int propCount = ShaderUtil.GetPropertyCount(mat.shader);
            for (int i = 0; i < propCount; i++)
            {
                string pname = ShaderUtil.GetPropertyName(mat.shader, i);
                var ptype = ShaderUtil.GetPropertyType(mat.shader, i);
                sb.Append('|').Append(pname).Append('=');
                switch (ptype)
                {
                    case ShaderUtil.ShaderPropertyType.Float:
                    case ShaderUtil.ShaderPropertyType.Range:
                        sb.Append(mat.GetFloat(pname).ToString("F4")); break;
                    case ShaderUtil.ShaderPropertyType.Color:
                        sb.Append(mat.GetColor(pname)); break;
                    case ShaderUtil.ShaderPropertyType.TexEnv:
                        sb.Append(mat.GetTexture(pname)?.GetInstanceID()); break;
                    case ShaderUtil.ShaderPropertyType.Vector:
                        sb.Append(mat.GetVector(pname)); break;
                }
            }
            return sb.ToString();
        }

        private static void EnsureOutputFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            string parent = Path.GetDirectoryName(folderPath)?.Replace('\\', '/');
            string name = Path.GetFileName(folderPath);
            if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(name))
                AssetDatabase.CreateFolder(parent, name);
        }
    }
}
