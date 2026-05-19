using System;
using System.Threading.Tasks;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP.Profiling;

namespace InventaPlay.Editor.MCP.Handlers.Profiling
{
    /// <summary>
    /// Register push subscription for a watch session. The calling MCPSession
    /// isn't reachable from HandleAsync(MCPRequest) today — wire-up will thread
    /// a CurrentSession context through MCPSessionManager. Until then we use
    /// ProfilerWatcher.SubscribeAll which adds every connected session; fine
    /// because the bridge is localhost-only.
    /// </summary>
    public class ProfilerWatchSubscribeHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_watch_subscribe";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ProfilerSubscribeParams>(request.parameters);
                var s = ProfilerWatcher.GetSession(p.sessionId);
                if (s == null)
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        $"No watch session '{p.sessionId}'."));
                }
                // TODO: once MCPSessionManager exposes per-request MCPSession context,
                // switch to ProfilerWatcher.Subscribe(sessionId, currentSession).
                ProfilerWatcher.SubscribeAll(p.sessionId);
                return Task.FromResult(SuccessResponse(request.id,
                    new SuccessResult { message = $"Subscribed to {p.sessionId}." }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
