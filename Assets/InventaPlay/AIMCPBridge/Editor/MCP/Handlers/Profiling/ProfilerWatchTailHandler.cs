using System;
using System.Threading.Tasks;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP.Profiling;

namespace InventaPlay.Editor.MCP.Handlers.Profiling
{
    /// <summary>Pull buffered events since a cursor. Caps at 200 per response.</summary>
    public class ProfilerWatchTailHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_watch_tail";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ProfilerWatchTailParams>(request.parameters);
                var s = ProfilerWatcher.GetSession(p.sessionId);
                if (s == null)
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        $"No watch session '{p.sessionId}'."));
                }

                int maxEvents = p.maxEvents <= 0 ? 200 : Math.Min(p.maxEvents, 200);
                var result = new ProfilerWatchTailResult
                {
                    sessionId = s.id,
                    status = s.active ? "active" : "stopped",
                    isActive = s.active,
                    framesBuffered = s.frames.Count,
                    lastEventId = p.sinceEventId,
                };

                // Events are appended in order with monotonically-increasing eventId.
                int emitted = 0;
                for (int i = 0; i < s.events.Count && emitted < maxEvents; i++)
                {
                    var e = s.events[i];
                    if (e.eventId > p.sinceEventId)
                    {
                        result.events.Add(e);
                        result.lastEventId = e.eventId;
                        emitted++;
                    }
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
