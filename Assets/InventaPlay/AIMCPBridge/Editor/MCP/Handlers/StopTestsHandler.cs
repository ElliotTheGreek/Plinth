using System.Threading.Tasks;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP.Testing;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handles the <c>stop_tests</c> command. Cancels the given runId (or the active run
    /// if runId omitted). Terminal "cancelled" status is set by RunFinished callback;
    /// this handler only kicks off cancellation and marks status "cancelling".
    /// </summary>
    public class StopTestsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "stop_tests";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<StopTestsParams>(request.parameters);
            var runId = parameters.runId;

            if (string.IsNullOrEmpty(runId))
            {
                if (!TestRunRegistry.HasActiveRun(out runId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.TestRunNotFound, "No active test run to stop"));
                }
            }

            var run = TestRunRegistry.Get(runId);
            if (run == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.TestRunNotFound, $"No test run with id '{runId}'"));
            }

            if (TestRunRegistry.IsTerminal(run.status))
            {
                return Task.FromResult(SuccessResponse(request.id, run));
            }

            TestRunRegistry.UpdateStatus(runId, "cancelling");
            TestRunnerBootstrap.TryCancel(runId);

            return Task.FromResult(SuccessResponse(request.id, TestRunRegistry.Get(runId)));
        }
    }
}
