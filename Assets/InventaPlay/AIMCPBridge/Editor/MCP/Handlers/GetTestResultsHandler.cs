using System.Threading.Tasks;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP.Testing;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handles the <c>get_test_results</c> command. Returns the current TestResult for a
    /// given runId, optionally merging full failure detail from the sidecar file.
    /// </summary>
    public class GetTestResultsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_test_results";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<GetTestResultsParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.runId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "runId is required"));
            }

            var result = parameters.includeFailureDetails
                ? TestRunRegistry.GetWithDetail(parameters.runId)
                : TestRunRegistry.Get(parameters.runId);

            if (result == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.TestRunNotFound,
                    $"No test run with id '{parameters.runId}'. It may have been evicted (50-run cap) or never existed."));
            }

            return Task.FromResult(SuccessResponse(request.id, result));
        }
    }
}
