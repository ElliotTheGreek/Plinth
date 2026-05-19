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
    /// Handler for per-object-type memory and stats breakdown
    /// </summary>
    public class ProfilerObjectStatsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_profiler_object_stats";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<ProfilerObjectStatsParams>(request.parameters);
                int topN = Mathf.Max(1, parameters.topN);
                string sortBy = parameters.sortBy ?? "memory";

                var result = new ProfilerObjectStatsResult
                {
                    timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")
                };

                string objType = (parameters.objectType ?? "all").ToLower();

                if (objType == "all" || objType == "texture")
                    result.types.Add(CollectTextureStats(topN, sortBy));

                if (objType == "all" || objType == "mesh")
                    result.types.Add(CollectMeshStats(topN, sortBy));

                if (objType == "all" || objType == "material")
                    result.types.Add(CollectMaterialStats(topN, sortBy));

                if (objType == "all" || objType == "shader")
                    result.types.Add(CollectShaderStats(topN, sortBy));

                if (objType == "all" || objType == "animationclip")
                    result.types.Add(CollectAnimationClipStats(topN, sortBy));

                if (objType == "all" || objType == "audioclip")
                    result.types.Add(CollectAudioClipStats(topN, sortBy));

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private ObjectTypeStats CollectTextureStats(int topN, string sortBy)
        {
            var textures = Resources.FindObjectsOfTypeAll<Texture>();
            var stats = new ObjectTypeStats { typeName = "Texture" };
            var items = new List<ObjectMemoryInfo>();
            long totalMem = 0;

            foreach (var tex in textures)
            {
                long size = Profiler.GetRuntimeMemorySizeLong(tex);
                totalMem += size;

                string format = (tex is Texture2D t2d) ? t2d.format.ToString() :
                                (tex is RenderTexture rt) ? rt.format.ToString() : tex.GetType().Name;

                items.Add(new ObjectMemoryInfo
                {
                    name = tex.name,
                    memoryMB = size / (1024f * 1024f),
                    details = $"{tex.width}x{tex.height} {format}",
                    assetPath = AssetDatabase.GetAssetPath(tex)
                });
            }

            stats.count = textures.Length;
            stats.totalMemoryMB = totalMem / (1024f * 1024f);
            stats.items = SortAndTake(items, sortBy, topN);
            return stats;
        }

        private ObjectTypeStats CollectMeshStats(int topN, string sortBy)
        {
            var meshes = Resources.FindObjectsOfTypeAll<Mesh>();
            var stats = new ObjectTypeStats { typeName = "Mesh" };
            var items = new List<ObjectMemoryInfo>();
            long totalMem = 0;

            foreach (var mesh in meshes)
            {
                long size = Profiler.GetRuntimeMemorySizeLong(mesh);
                totalMem += size;
                items.Add(new ObjectMemoryInfo
                {
                    name = mesh.name,
                    memoryMB = size / (1024f * 1024f),
                    details = $"{mesh.vertexCount} verts, {mesh.subMeshCount} submeshes, {ProfilerMemoryHandler.GetTotalTriangleCount(mesh)} tris",
                    assetPath = AssetDatabase.GetAssetPath(mesh)
                });
            }

            stats.count = meshes.Length;
            stats.totalMemoryMB = totalMem / (1024f * 1024f);
            stats.items = SortAndTake(items, sortBy, topN);
            return stats;
        }

        private ObjectTypeStats CollectMaterialStats(int topN, string sortBy)
        {
            var materials = Resources.FindObjectsOfTypeAll<Material>();
            var stats = new ObjectTypeStats { typeName = "Material" };
            var items = new List<ObjectMemoryInfo>();
            long totalMem = 0;

            foreach (var mat in materials)
            {
                long size = Profiler.GetRuntimeMemorySizeLong(mat);
                totalMem += size;
                items.Add(new ObjectMemoryInfo
                {
                    name = mat.name,
                    memoryMB = size / (1024f * 1024f),
                    details = $"Shader: {mat.shader?.name ?? "null"}, RenderQueue: {mat.renderQueue}",
                    assetPath = AssetDatabase.GetAssetPath(mat)
                });
            }

            stats.count = materials.Length;
            stats.totalMemoryMB = totalMem / (1024f * 1024f);
            stats.items = SortAndTake(items, sortBy, topN);
            return stats;
        }

        private ObjectTypeStats CollectShaderStats(int topN, string sortBy)
        {
            var shaders = Resources.FindObjectsOfTypeAll<Shader>();
            var stats = new ObjectTypeStats { typeName = "Shader" };
            var items = new List<ObjectMemoryInfo>();
            long totalMem = 0;

            foreach (var shader in shaders)
            {
                long size = Profiler.GetRuntimeMemorySizeLong(shader);
                totalMem += size;
                items.Add(new ObjectMemoryInfo
                {
                    name = shader.name,
                    memoryMB = size / (1024f * 1024f),
                    details = $"PassCount: {shader.passCount}, Supported: {shader.isSupported}",
                    assetPath = AssetDatabase.GetAssetPath(shader)
                });
            }

            stats.count = shaders.Length;
            stats.totalMemoryMB = totalMem / (1024f * 1024f);
            stats.items = SortAndTake(items, sortBy, topN);
            return stats;
        }

        private ObjectTypeStats CollectAnimationClipStats(int topN, string sortBy)
        {
            var clips = Resources.FindObjectsOfTypeAll<AnimationClip>();
            var stats = new ObjectTypeStats { typeName = "AnimationClip" };
            var items = new List<ObjectMemoryInfo>();
            long totalMem = 0;

            foreach (var clip in clips)
            {
                long size = Profiler.GetRuntimeMemorySizeLong(clip);
                totalMem += size;
                items.Add(new ObjectMemoryInfo
                {
                    name = clip.name,
                    memoryMB = size / (1024f * 1024f),
                    details = $"{clip.length:F2}s, {clip.frameRate}fps, Legacy: {clip.legacy}, Loop: {clip.isLooping}",
                    assetPath = AssetDatabase.GetAssetPath(clip)
                });
            }

            stats.count = clips.Length;
            stats.totalMemoryMB = totalMem / (1024f * 1024f);
            stats.items = SortAndTake(items, sortBy, topN);
            return stats;
        }

        private ObjectTypeStats CollectAudioClipStats(int topN, string sortBy)
        {
            var clips = Resources.FindObjectsOfTypeAll<AudioClip>();
            var stats = new ObjectTypeStats { typeName = "AudioClip" };
            var items = new List<ObjectMemoryInfo>();
            long totalMem = 0;

            foreach (var clip in clips)
            {
                long size = Profiler.GetRuntimeMemorySizeLong(clip);
                totalMem += size;
                items.Add(new ObjectMemoryInfo
                {
                    name = clip.name,
                    memoryMB = size / (1024f * 1024f),
                    details = $"{clip.length:F2}s, {clip.channels}ch, {clip.frequency}Hz, LoadType: {clip.loadType}",
                    assetPath = AssetDatabase.GetAssetPath(clip)
                });
            }

            stats.count = clips.Length;
            stats.totalMemoryMB = totalMem / (1024f * 1024f);
            stats.items = SortAndTake(items, sortBy, topN);
            return stats;
        }

        private List<ObjectMemoryInfo> SortAndTake(List<ObjectMemoryInfo> items, string sortBy, int topN)
        {
            switch (sortBy.ToLower())
            {
                case "name":
                    return items.OrderBy(i => i.name).Take(topN).ToList();
                case "memory":
                default:
                    return items.OrderByDescending(i => i.memoryMB).Take(topN).ToList();
            }
        }
    }
}
