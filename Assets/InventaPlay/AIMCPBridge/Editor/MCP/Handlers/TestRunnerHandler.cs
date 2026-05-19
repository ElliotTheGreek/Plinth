using System;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP.Testing;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handles the <c>run_tests</c> command. Returns {runId, status:"starting"} immediately;
    /// results populate asynchronously via TestRunCallbacks and are retrieved by the
    /// <c>get_test_results</c> handler. Play Mode runs cross a domain reload — state is
    /// persisted by TestRunRegistry (SessionState) and callbacks are re-registered by
    /// TestRunnerBootstrap after reload.
    /// </summary>
    public class TestRunnerHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "run_tests";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableTestRunner)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Test runner is disabled in MCP settings"));
            }

            if (EditorApplication.isCompiling)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy,
                    "Editor is compiling; retry after compilation finishes"));
            }

            if (TestRunRegistry.HasActiveRun(out var activeId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.TestsAlreadyRunning,
                    $"A test run is already in progress (runId: {activeId}). Poll get_test_results or call stop_tests."));
            }

            var parameters = ParseParameters<RunTestsParams>(request.parameters);

            var filter = TestFilterBuilder.Build(parameters, out var filterError);
            if (filter == null)
            {
                var code = filterError != null && filterError.Contains("Build target")
                    ? MCPErrorCodes.BuildTargetNotSupported
                    : MCPErrorCodes.InvalidParameters;
                return Task.FromResult(ErrorResponse(request.id, code, filterError ?? "Invalid test parameters"));
            }

            var runId = Guid.NewGuid().ToString();
            var buildTargetName = TestFilterBuilder.ResolvedBuildTargetName(parameters);

            TestRunRegistry.StartRun(runId, (parameters.mode ?? "edit").ToLowerInvariant(), buildTargetName, parameters.timeoutSeconds);
            TestRunnerBootstrap.SetActiveRun(runId, parameters.timeoutSeconds);

            try
            {
                TestRunnerBootstrap.Api.Execute(new ExecutionSettings(filter));
            }
            catch (Exception ex)
            {
                TestRunRegistry.SetError(runId, ex.Message);
                TestRunRegistry.UpdateStatus(runId, "failed");
                TestRunnerBootstrap.ClearActiveRun();
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.TestFailed, $"Failed to launch test run: {ex.Message}"));
            }

            return Task.FromResult(SuccessResponse(request.id, TestRunRegistry.Get(runId)));
        }
    }
}
