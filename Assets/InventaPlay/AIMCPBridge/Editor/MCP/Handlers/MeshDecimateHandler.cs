using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    // -----------------------------------------------------------------------
    // DecimateMeshHandler  —  decimate_mesh
    // -----------------------------------------------------------------------
    public class DecimateMeshHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "decimate_mesh";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<DecimateMeshParams>(request.parameters);

                if (p.targetRatio <= 0 || p.targetRatio > 1)
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters, "targetRatio must be between 0 (exclusive) and 1 (inclusive)"));

                // Resolve source mesh
                Mesh sourceMesh = null;
                if (!string.IsNullOrEmpty(p.instanceId) && int.TryParse(p.instanceId, out int goId))
                {
                    var go = EditorUtility.InstanceIDToObject(goId) as GameObject;
                    if (go == null)
                        return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.GameObjectNotFound, $"GameObject not found: {p.instanceId}"));

                    var mf = go.GetComponent<MeshFilter>();
                    if (mf?.sharedMesh != null)
                        sourceMesh = mf.sharedMesh;
                    else
                    {
                        var smr = go.GetComponent<SkinnedMeshRenderer>();
                        if (smr?.sharedMesh != null) sourceMesh = smr.sharedMesh;
                    }
                }
                else if (!string.IsNullOrEmpty(p.assetPath))
                {
                    sourceMesh = AssetDatabase.LoadAssetAtPath<Mesh>(p.assetPath);
                }

                if (sourceMesh == null)
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters, "Could not resolve source mesh from instanceId or assetPath"));

                int origVerts = sourceMesh.vertexCount;
                int origTris = sourceMesh.triangles.Length / 3;

                // Decimate
                var decimated = LodDecimateHelper.DecimateVertexClustering(sourceMesh, p.targetRatio);
                decimated.name = string.IsNullOrEmpty(p.outputName) ? $"{sourceMesh.name}_Decimated" : p.outputName;

                int resultVerts = decimated.vertexCount;
                int resultTris = decimated.triangles.Length / 3;
                float actualRatio = origVerts > 0 ? (float)resultVerts / origVerts : 0;

                string savedPath = "";
                int outputInstanceId = 0;

                // Save as asset
                if (!string.IsNullOrEmpty(p.outputAssetPath))
                {
                    EnsureDirectory(Path.GetDirectoryName(p.outputAssetPath));
                    AssetDatabase.CreateAsset(decimated, p.outputAssetPath);
                    AssetDatabase.SaveAssets();
                    savedPath = p.outputAssetPath;
                    decimated = AssetDatabase.LoadAssetAtPath<Mesh>(savedPath);
                }

                Undo.IncrementCurrentGroup();
                Undo.SetCurrentGroupName("MCP Decimate Mesh");

                // Apply to existing GO
                if (!string.IsNullOrEmpty(p.outputInstanceId) && int.TryParse(p.outputInstanceId, out int outGoId))
                {
                    var outGo = EditorUtility.InstanceIDToObject(outGoId) as GameObject;
                    if (outGo != null)
                    {
                        var mf = outGo.GetComponent<MeshFilter>();
                        if (mf != null)
                        {
                            Undo.RecordObject(mf, "MCP Decimate Mesh");
                            mf.sharedMesh = decimated;
                            EditorUtility.SetDirty(outGo);
                            EditorSceneManager.MarkSceneDirty(outGo.scene);
                            outputInstanceId = outGo.GetInstanceID();
                        }
                    }
                }
                // Create new GO
                else if (p.createNewGameObject)
                {
                    string newName = string.IsNullOrEmpty(p.outputName) ? $"{sourceMesh.name}_Decimated" : p.outputName;
                    var newGo = new GameObject(newName);
                    Undo.RegisterCreatedObjectUndo(newGo, "MCP Decimate Mesh");

                    var mf = newGo.AddComponent<MeshFilter>();
                    mf.sharedMesh = decimated;
                    newGo.AddComponent<MeshRenderer>();

                    outputInstanceId = newGo.GetInstanceID();

                    // Position at source if available
                    if (!string.IsNullOrEmpty(p.instanceId) && int.TryParse(p.instanceId, out int srcGoId))
                    {
                        var srcGo = EditorUtility.InstanceIDToObject(srcGoId) as GameObject;
                        if (srcGo != null)
                        {
                            newGo.transform.SetPositionAndRotation(srcGo.transform.position, srcGo.transform.rotation);
                            newGo.transform.localScale = srcGo.transform.localScale;
                        }
                    }
                }

                var result = new DecimateMeshResult
                {
                    originalVertexCount = origVerts,
                    resultVertexCount = resultVerts,
                    originalTriangleCount = origTris,
                    resultTriangleCount = resultTris,
                    actualRatio = actualRatio,
                    outputAssetPath = savedPath,
                    outputInstanceId = outputInstanceId,
                    message = $"Decimated '{sourceMesh.name}': {origVerts} → {resultVerts} verts ({actualRatio:P0}), {origTris} → {resultTris} tris"
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private static void EnsureDirectory(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            dir = dir.Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(dir))
            {
                string parent = Path.GetDirectoryName(dir)?.Replace('\\', '/');
                string name = Path.GetFileName(dir);
                if (!string.IsNullOrEmpty(parent))
                    EnsureDirectory(parent);
                if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(name))
                    AssetDatabase.CreateFolder(parent, name);
            }
        }
    }
}
