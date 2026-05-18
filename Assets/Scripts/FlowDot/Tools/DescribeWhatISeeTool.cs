using System.Threading;
using System.Threading.Tasks;
using FlowDot.VR.Services;

namespace FlowDot.VR.Tools
{
    /// <summary>
    /// MVP §10 wedge — real implementation requires the Meta XR Core SDK
    /// (com.meta.xr.sdk.core) to access the Quest 3 passthrough camera.
    /// Adding that package is a project-level dependency change pending
    /// operator approval (per CLAUDE.md rules + MVP §10.2 — operator owns
    /// production-affecting changes).
    ///
    /// For Phase 1 we ship the slot — interface, registration, UI button —
    /// so the user can verify the wiring. The button shows "Coming Soon"
    /// until the SDK is added in a follow-up.
    /// </summary>
    public class DescribeWhatISeeTool : IFlowDotVrTool
    {
        public string Id => "describe_what_i_see";
        public string DisplayName => "What am I looking at?";
        public bool IsAvailable => false; // flips true once Meta passthrough camera SDK is wired

        public Task<string> ExecuteAsync(string payload, CancellationToken ct)
        {
            TelemetryLogger.Warn("Tool", "DescribeWhatISeeTool invoked but not yet wired (Meta XR Core SDK pending)");
            return Task.FromResult(
                "Passthrough-camera capture isn't wired yet — Meta XR Core SDK addition is pending operator approval. " +
                "See MVP.md §10 for the path to enable this.");
        }
    }
}
