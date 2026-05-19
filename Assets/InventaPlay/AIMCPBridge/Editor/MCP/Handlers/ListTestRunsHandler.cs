using System.Threading.Tasks;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP.Testing;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handles the <c>list_test_runs</c> command. Returns up to <c>limit</c> most recent
    /// runs (newest first), summary-only (no failure detail).
    /// </summary>
    public class ListTestRunsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "list_test_runs";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<ListTestRunsParams>(request.parameters);
            var runs = TestRunRegistry.List(parameters.limit);
            return Task.FromResult(SuccessResponse(request.id, new TestRunList { runs = runs }));
        }
    }
}
