using System;
using System.Threading.Tasks;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP.Profiling;

namespace InventaPlay.Editor.MCP.Handlers.Profiling
{
    /// <summary>Synthesize a `ProfilerReportResult` for a watch session.</summary>
    public class ProfilerReportHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_report";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ProfilerReportParams>(request.parameters);
                var s = ProfilerWatcher.GetSession(p.sessionId);
                if (s == null)
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        $"No watch session '{p.sessionId}'."));
                }
                var result = ReportSynthesizer.Synthesize(s, p);
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
