using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for detailed memory profiling breakdown
    /// </summary>
    public class ProfilerMemoryHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_profiler_memory";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<ProfilerMemoryParams>(request.parameters);
                int topN = Mathf.Max(1, parameters.topN);

                var result = new ProfilerMemoryResult
                {
                    totalAllocatedMB = Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f),
                    totalReservedMB = Profiler.GetTotalReservedMemoryLong() / (1024f * 1024f),
                    monoUsedMB = Profiler.GetMonoUsedSizeLong() / (1024f * 1024f),
                    monoHeapMB = Profiler.GetMonoHeapSizeLong() / (1024f * 1024f),
                    tempAllocatorMB = GetTempAllocatorSize(),
                    graphicsDriverMB = GetGraphicsDriverMemory(),
                    timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")
                };

                // Texture stats
                var allTextures = Resources.FindObjectsOfTypeAll<Texture>();
                result.textureCount = allTextures.Length;
                long totalTexMem = 0;
                var texInfos = new List<TextureMemoryInfo>();

                foreach (var tex in allTextures)
                {
                    long size = Profiler.GetRuntimeMemorySizeLong(tex);
                    totalTexMem += size;

                    if (parameters.includeTextureDetails)
                    {
                        texInfos.Add(new TextureMemoryInfo
                        {
                            name = tex.name,
                            sizeMB = size / (1024f * 1024f),
                            resolution = $"{tex.width}x{tex.height}",
                            format = (tex is Texture2D t2d) ? t2d.format.ToString() : tex.GetType().Name,
                            assetPath = AssetDatabase.GetAssetPath(tex)
                        });
                    }
                }

                result.textureMemoryMB = totalTexMem / (1024f * 1024f);

                if (parameters.includeTextureDetails)
                {
                    result.textureDetails = texInfos
                        .OrderByDescending(t => t.sizeMB)
                        .Take(topN)
                        .ToList();
                }

                // Mesh stats
                var allMeshes = Resources.FindObjectsOfTypeAll<Mesh>();
                result.meshCount = allMeshes.Length;
                long totalMeshMem = 0;
                var meshInfos = new List<MeshMemoryInfo>();

                foreach (var mesh in allMeshes)
                {
                    long size = Profiler.GetRuntimeMemorySizeLong(mesh);
                    totalMeshMem += size;

                    if (parameters.includeMeshDetails)
                    {
                        meshInfos.Add(new MeshMemoryInfo
                        {
                            name = mesh.name,
                            sizeMB = size / (1024f * 1024f),
                            vertexCount = mesh.vertexCount,
                            subMeshCount = mesh.subMeshCount,
                            triangleCount = GetTotalTriangleCount(mesh)
                        });
                    }
                }

                result.meshMemoryMB = totalMeshMem / (1024f * 1024f);

                if (parameters.includeMeshDetails)
                {
                    result.meshDetails = meshInfos
                        .OrderByDescending(m => m.sizeMB)
                        .Take(topN)
                        .ToList();
                }

                // Render texture stats from UnityStats
                result.renderTextureCount = ProfilerHandler.GetUnityStatInt("renderTextureCount");
                long rtBytes = ProfilerHandler.GetUnityStatLong("renderTextureBytes");
                result.renderTextureMB = rtBytes > 0 ? rtBytes / (1024f * 1024f) : -1f;

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private float GetGraphicsDriverMemory()
        {
            try
            {
                return Profiler.GetAllocatedMemoryForGraphicsDriver() / (1024f * 1024f);
            }
            catch
            {
                return -1f;
            }
        }

        private float GetTempAllocatorSize()
        {
            try
            {
                return Profiler.GetTempAllocatorSize() / (1024f * 1024f);
            }
            catch
            {
                return -1f;
            }
        }

        /// <summary>
        /// Get total triangle count without copying the index buffer (mesh.triangles copies the entire array)
        /// </summary>
        internal static int GetTotalTriangleCount(Mesh mesh)
        {
            int total = 0;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                var desc = mesh.GetSubMesh(i);
                total += desc.indexCount / 3;
            }
            return total;
        }
    }
}
