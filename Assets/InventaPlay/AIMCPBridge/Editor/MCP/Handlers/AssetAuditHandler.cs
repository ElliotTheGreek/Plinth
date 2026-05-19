using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    // -----------------------------------------------------------------------
    // TextureAuditHandler  —  texture_audit
    // -----------------------------------------------------------------------
    public class TextureAuditHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "texture_audit";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<TextureAuditParams>(request.parameters);
                int limit = p.limit > 0 ? p.limit : 200;
                int oversizedThreshold = p.oversizedThreshold > 0 ? p.oversizedThreshold : 2048;

                // Collect textures from renderers in scope
                var seenTextures = new HashSet<int>();
                var textures = new List<Texture2D>();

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

                foreach (var r in renderers)
                {
                    foreach (var mat in r.sharedMaterials)
                    {
                        if (mat == null) continue;
                        CollectMaterialTextures(mat, seenTextures, textures);
                    }
                }

                if (p.includeUnreferenced)
                {
                    var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" });
                    foreach (var guid in guids)
                    {
                        var path = AssetDatabase.GUIDToAssetPath(guid);
                        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                        if (tex != null && seenTextures.Add(tex.GetInstanceID()))
                            textures.Add(tex);
                    }
                }

                var entries = new List<TextureAuditEntry>();
                foreach (var tex in textures)
                {
                    var assetPath = AssetDatabase.GetAssetPath(tex);
                    var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;

                    var issues = new List<string>();
                    // Compression check
                    if (importer != null)
                    {
                        var platformSettings = importer.GetDefaultPlatformTextureSettings();
                        if (platformSettings.format == TextureImporterFormat.Automatic &&
                            importer.textureCompression == TextureImporterCompression.Uncompressed)
                            issues.Add("UNCOMPRESSED");
                    }

                    if (tex.mipmapCount <= 1 && tex.dimension == UnityEngine.Rendering.TextureDimension.Tex2D)
                        issues.Add("NO_MIPMAPS");

                    if (tex.isReadable)
                        issues.Add("READ_WRITE_ENABLED");

                    if (tex.width > oversizedThreshold || tex.height > oversizedThreshold)
                        issues.Add("OVERSIZED");

                    // POT check
                    bool widthPOT = (tex.width & (tex.width - 1)) == 0;
                    bool heightPOT = (tex.height & (tex.height - 1)) == 0;
                    if (!widthPOT || !heightPOT)
                        issues.Add("POT_NOT_SQUARE");

                    long vramBytes = EstimateTextureVram(tex);

                    entries.Add(new TextureAuditEntry
                    {
                        name = tex.name,
                        assetPath = assetPath,
                        width = tex.width,
                        height = tex.height,
                        format = tex.format.ToString(),
                        mipmapsEnabled = tex.mipmapCount > 1,
                        isReadable = tex.isReadable,
                        sRGB = importer?.sRGBTexture ?? false,
                        estimatedVramBytes = vramBytes,
                        issues = issues
                    });
                }

                entries.Sort((a, b) => b.estimatedVramBytes.CompareTo(a.estimatedVramBytes));
                var limited = entries.Take(limit).ToList();
                long totalVram = entries.Sum(e => e.estimatedVramBytes);
                int withIssues = entries.Count(e => e.issues.Count > 0);

                var result = new TextureAuditResult
                {
                    totalTexturesScanned = textures.Count,
                    withIssues = withIssues,
                    totalEstimatedVramBytes = totalVram,
                    entries = limited,
                    message = $"Scanned {textures.Count} textures; {withIssues} have issues; total VRAM ~{totalVram / 1048576:N1} MB"
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private static void CollectMaterialTextures(Material mat, HashSet<int> seen, List<Texture2D> list)
        {
            int propCount = ShaderUtil.GetPropertyCount(mat.shader);
            for (int i = 0; i < propCount; i++)
            {
                if (ShaderUtil.GetPropertyType(mat.shader, i) == ShaderUtil.ShaderPropertyType.TexEnv)
                {
                    string pname = ShaderUtil.GetPropertyName(mat.shader, i);
                    var tex = mat.GetTexture(pname) as Texture2D;
                    if (tex != null && seen.Add(tex.GetInstanceID()))
                        list.Add(tex);
                }
            }
        }

        internal static long EstimateTextureVram(Texture2D tex)
        {
            long pixels = (long)tex.width * tex.height;
            float bpp;
            switch (tex.format)
            {
                case TextureFormat.DXT1:          bpp = 0.5f; break;
                case TextureFormat.DXT5:          bpp = 1.0f; break;
                case TextureFormat.BC7:           bpp = 1.0f; break;
                case TextureFormat.RGBA32:        bpp = 4.0f; break;
                case TextureFormat.RGB24:         bpp = 3.0f; break;
                case TextureFormat.RHalf:         bpp = 2.0f; break;
                case TextureFormat.RGHalf:        bpp = 4.0f; break;
                case TextureFormat.RGBAHalf:      bpp = 8.0f; break;
                case TextureFormat.RGBAFloat:     bpp = 16.0f; break;
                case TextureFormat.ARGB32:        bpp = 4.0f; break;
                case TextureFormat.RGB565:        bpp = 2.0f; break;
                case TextureFormat.Alpha8:        bpp = 1.0f; break;
                default:                          bpp = 4.0f; break;
            }
            long baseBytes = (long)(pixels * bpp);
            return tex.mipmapCount > 1 ? (long)(baseBytes * 1.33f) : baseBytes;
        }
    }

    // -----------------------------------------------------------------------
    // MeshStatsHandler  —  mesh_stats
    // -----------------------------------------------------------------------
    public class MeshStatsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "mesh_stats";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<MeshStatsParams>(request.parameters);
                int limit = p.limit > 0 ? p.limit : 100;

                var entries = new List<MeshStatEntry>();

                if (!string.IsNullOrEmpty(p.instanceId) && int.TryParse(p.instanceId, out int id))
                {
                    // Single GO
                    var go = EditorUtility.InstanceIDToObject(id) as GameObject;
                    if (go == null)
                        return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.GameObjectNotFound, $"GameObject not found: {p.instanceId}"));

                    var mf = go.GetComponent<MeshFilter>();
                    var smr = go.GetComponent<SkinnedMeshRenderer>();
                    if (mf?.sharedMesh != null)
                        entries.Add(BuildEntry(mf.sharedMesh, AssetDatabase.GetAssetPath(mf.sharedMesh), id, false));
                    else if (smr?.sharedMesh != null)
                        entries.Add(BuildEntry(smr.sharedMesh, AssetDatabase.GetAssetPath(smr.sharedMesh), id, true));
                }
                else if (!string.IsNullOrEmpty(p.assetPath))
                {
                    var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(p.assetPath);
                    if (mesh == null)
                        return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.GameObjectNotFound, $"Mesh asset not found: {p.assetPath}"));
                    entries.Add(BuildEntry(mesh, p.assetPath, 0, false));
                }
                else
                {
                    string searchRoot = string.IsNullOrEmpty(p.searchPath) ? "Assets" : p.searchPath;
                    var guids = AssetDatabase.FindAssets("t:Mesh", new[] { searchRoot });
                    foreach (var guid in guids)
                    {
                        var path = AssetDatabase.GUIDToAssetPath(guid);
                        var meshes = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>();
                        foreach (var mesh in meshes)
                        {
                            if (p.minVertexCount > 0 && mesh.vertexCount < p.minVertexCount) continue;
                            entries.Add(BuildEntry(mesh, path, 0, false));
                        }
                    }
                }

                entries.Sort((a, b) => b.vertexCount.CompareTo(a.vertexCount));
                var limited = entries.Take(limit).ToList();

                int totalVerts = limited.Sum(e => e.vertexCount);
                int totalTris = limited.Sum(e => e.triangleCount);
                long totalVram = limited.Sum(e => e.estimatedVramBytes);

                var result = new MeshStatsResult
                {
                    totalMeshesScanned = entries.Count,
                    totalVertexCount = totalVerts,
                    totalTriangleCount = totalTris,
                    totalEstimatedVramBytes = totalVram,
                    entries = limited,
                    message = $"Scanned {entries.Count} mesh(es); {totalVerts:N0} total vertices"
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private static MeshStatEntry BuildEntry(Mesh mesh, string path, int goId, bool isSkinned)
        {
            int uvChannels = 0;
            for (int c = 0; c < 8; c++)
            {
                var uvList = new List<Vector2>();
                mesh.GetUVs(c, uvList);
                if (uvList.Count > 0) uvChannels++;
            }

            int verts = mesh.vertexCount;
            int tris = mesh.triangles.Length / 3;
            // Estimate: pos(12) + normal(12) + tangent(16) + uv(8) per vert + index buffer
            long vramBytes = (long)verts * 48 + (long)tris * 3 * 4;
            var b = mesh.bounds;

            return new MeshStatEntry
            {
                name = mesh.name,
                assetPath = path,
                instanceId = goId,
                vertexCount = verts,
                triangleCount = tris,
                subMeshCount = mesh.subMeshCount,
                uvChannelCount = uvChannels,
                hasNormals = mesh.normals.Length > 0,
                hasTangents = mesh.tangents.Length > 0,
                hasColors = mesh.colors.Length > 0,
                hasBlendShapes = mesh.blendShapeCount > 0,
                isSkinnedMesh = isSkinned,
                estimatedVramBytes = vramBytes,
                boundsVolume = b.size.x * b.size.y * b.size.z
            };
        }
    }

    // -----------------------------------------------------------------------
    // FindDuplicateAssetsHandler  —  find_duplicate_assets
    // -----------------------------------------------------------------------
    public class FindDuplicateAssetsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "find_duplicate_assets";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<FindDuplicateAssetsParams>(request.parameters);
                string assetType = string.IsNullOrEmpty(p.assetType) ? "Mesh" : p.assetType;
                string searchRoot = string.IsNullOrEmpty(p.searchPath) ? "Assets" : p.searchPath;

                var guids = AssetDatabase.FindAssets($"t:{assetType}", new[] { searchRoot });
                var fingerprints = new Dictionary<string, List<string>>();

                foreach (var guid in guids)
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    string key = null;

                    if (assetType.Equals("Mesh", StringComparison.OrdinalIgnoreCase))
                    {
                        var meshAssets = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().ToArray();
                        foreach (var mesh in meshAssets)
                        {
                            key = $"{mesh.vertexCount}_{mesh.triangles.Length / 3}_{mesh.subMeshCount}_{mesh.bounds.size}";
                            if (!fingerprints.ContainsKey(key)) fingerprints[key] = new List<string>();
                            if (!fingerprints[key].Contains(path)) fingerprints[key].Add(path);
                        }
                        continue;
                    }
                    else if (assetType.Equals("Texture2D", StringComparison.OrdinalIgnoreCase))
                    {
                        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                        if (tex == null) continue;
                        key = $"{tex.width}_{tex.height}_{tex.format}_{tex.graphicsFormat}";
                    }
                    else if (assetType.Equals("Material", StringComparison.OrdinalIgnoreCase))
                    {
                        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (mat == null) continue;
                        key = MaterialFingerprint(mat);
                    }
                    else
                    {
                        var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
                        if (asset == null) continue;
                        key = $"{assetType}_{asset.name}";
                    }

                    if (key != null)
                    {
                        if (!fingerprints.ContainsKey(key)) fingerprints[key] = new List<string>();
                        fingerprints[key].Add(path);
                    }
                }

                var groups = new List<DuplicateAssetGroup>();
                foreach (var kvp in fingerprints)
                {
                    if (kvp.Value.Count < 2) continue;
                    long wastedBytes = 0;
                    // Estimate wasted bytes for N-1 copies
                    for (int i = 1; i < kvp.Value.Count; i++)
                    {
                        var fi = new System.IO.FileInfo(kvp.Value[i]);
                        if (fi.Exists) wastedBytes += fi.Length;
                    }
                    groups.Add(new DuplicateAssetGroup
                    {
                        contentKey = kvp.Key,
                        assetPaths = kvp.Value,
                        wastedBytes = wastedBytes
                    });
                }

                groups.Sort((a, b) => b.assetPaths.Count.CompareTo(a.assetPaths.Count));

                var result = new FindDuplicateAssetsResult
                {
                    totalScanned = guids.Length,
                    duplicateGroupCount = groups.Count,
                    groups = groups,
                    message = $"Scanned {guids.Length} {assetType} asset(s); found {groups.Count} duplicate group(s)"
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
    }
}
