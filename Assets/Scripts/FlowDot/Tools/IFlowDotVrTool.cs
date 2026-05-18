using System.Threading;
using System.Threading.Tasks;

namespace FlowDot.VR.Tools
{
    /// <summary>
    /// Interface every VR-only tool implements. Phase 1 ships one stub
    /// (DescribeWhatISeeTool); Phase 4 wires real Meta-XR tools (room
    /// search, gallery, anchors).
    /// </summary>
    public interface IFlowDotVrTool
    {
        string Id { get; }
        string DisplayName { get; }
        bool IsAvailable { get; }
        Task<string> ExecuteAsync(string payload, CancellationToken ct);
    }
}
