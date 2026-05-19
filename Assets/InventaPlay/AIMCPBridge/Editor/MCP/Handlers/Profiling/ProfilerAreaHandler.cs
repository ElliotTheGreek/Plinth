using System.Threading.Tasks;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// ProfilerArea / SetAreaEnabled / IsAreaEnabled were removed in Unity 6.
    /// This handler returns a not-supported stub so the rest of the bridge compiles.
    /// </summary>
    public class ProfilerAreaHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_area";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var res = new ProfilerAreaResult
            {
                action = "list",
                message = "ProfilerArea API was removed in Unity 6; area toggling is not supported."
            };
            return Task.FromResult(SuccessResponse(request.id, res));
        }
    }
}
