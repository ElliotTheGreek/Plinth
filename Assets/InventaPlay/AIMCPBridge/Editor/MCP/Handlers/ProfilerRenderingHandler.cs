using System;
using System.Threading.Tasks;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for full rendering stats from UnityEditor.UnityStats
    /// </summary>
    public class ProfilerRenderingHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_profiler_rendering";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var result = new ProfilerRenderingResult
                {
                    drawCalls = ProfilerHandler.GetUnityStatInt("drawCalls"),
                    batches = ProfilerHandler.GetUnityStatInt("batches"),
                    setPassCalls = ProfilerHandler.GetUnityStatInt("setPassCalls"),
                    triangles = ProfilerHandler.GetUnityStatInt("triangles"),
                    vertices = ProfilerHandler.GetUnityStatInt("vertices"),
                    shadowCasters = ProfilerHandler.GetUnityStatInt("shadowCasters"),
                    renderTextureCount = ProfilerHandler.GetUnityStatInt("renderTextureCount"),
                    renderTextureBytes = ProfilerHandler.GetUnityStatLong("renderTextureBytes"),
                    usedTextureMemorySize = ProfilerHandler.GetUnityStatLong("usedTextureMemorySize"),
                    usedTextureCount = ProfilerHandler.GetUnityStatInt("usedTextureCount"),
                    screenRes = ProfilerHandler.GetUnityStatString("screenRes"),
                    screenBytes = ProfilerHandler.GetUnityStatLong("screenBytes"),
                    dynamicBatchedDrawCalls = ProfilerHandler.GetUnityStatInt("dynamicBatchedDrawCalls"),
                    dynamicBatchedTriangles = ProfilerHandler.GetUnityStatInt("dynamicBatchedTriangles"),
                    staticBatchedDrawCalls = ProfilerHandler.GetUnityStatInt("staticBatchedDrawCalls"),
                    staticBatchedTriangles = ProfilerHandler.GetUnityStatInt("staticBatchedTriangles"),
                    instancedBatchedDrawCalls = ProfilerHandler.GetUnityStatInt("instancedBatchedDrawCalls"),
                    instancedBatchedTriangles = ProfilerHandler.GetUnityStatInt("instancedBatchedTriangles"),
                    timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
