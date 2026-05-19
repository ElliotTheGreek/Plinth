using System;
using System.IO;
using System.Threading.Tasks;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP.Profiling;

namespace InventaPlay.Editor.MCP.Handlers.Profiling
{
    /// <summary>Stop a watch session, flush summary.json, optionally save capture.data.</summary>
    public class ProfilerWatchStopHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_watch_stop";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ProfilerWatchStopParams>(request.parameters);
                var s = ProfilerWatcher.StopSession(p.sessionId, p.saveCapture);
                if (s == null)
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        $"No watch session '{p.sessionId}'."));
                }
                var result = new ProfilerWatchStopResult
                {
                    sessionId = s.id,
                    framesCaptured = s.frames.Count,
                    eventsCaptured = s.events.Count,
                    durationSec = (float)((s.endedAt ?? DateTime.Now) - s.startedAt).TotalSeconds,
                    summaryPath = Path.Combine(s.sessionFolderPath ?? "", "summary.json"),
                    capturePath = p.saveCapture ? Path.Combine(s.sessionFolderPath ?? "", "capture.data") : "",
                    message = "Watch session stopped.",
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
