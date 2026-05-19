using System;
using System.Threading.Tasks;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP.Profiling;

namespace InventaPlay.Editor.MCP.Handlers.Profiling
{
    /// <summary>Begin a live profiler watch session.</summary>
    public class ProfilerWatchStartHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_watch_start";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ProfilerWatchStartParams>(request.parameters);
                string id = ProfilerWatcher.StartSession(p);
                var s = ProfilerWatcher.GetSession(id);
                var result = new ProfilerWatchStartResult
                {
                    sessionId = id,
                    sessionName = s?.name ?? "",
                    sessionFolderPath = s?.sessionFolderPath ?? "",
                    startedAt = s?.startedAt.ToString("o") ?? "",
                    framesBuffered = s?.frames.Count ?? 0,
                    message = "Watch session started.",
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
