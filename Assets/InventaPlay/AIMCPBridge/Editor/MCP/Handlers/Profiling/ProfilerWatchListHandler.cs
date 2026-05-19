using System;
using System.Linq;
using System.Threading.Tasks;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP.Profiling;

namespace InventaPlay.Editor.MCP.Handlers.Profiling
{
    /// <summary>List all known watch sessions (active + recently stopped).</summary>
    public class ProfilerWatchListHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_watch_list";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var result = new ProfilerSessionListResult();
                foreach (var s in ProfilerWatcher.AllSessions)
                {
                    result.sessions.Add(new ProfilerSessionInfo
                    {
                        sessionId = s.id,
                        name = s.name,
                        isActive = s.active,
                        startedAt = s.startedAt.ToString("o"),
                        framesBuffered = s.frames.Count,
                        eventsBuffered = s.events.Count,
                        sessionFolderPath = s.sessionFolderPath,
                    });
                }
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
