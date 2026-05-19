using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Profiling;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Injects <see cref="ProfilerMarker"/> samples from the bridge so an agent
    /// can label regions of a run with human-readable names that appear in the
    /// Unity profiler timeline and in the event catalog. Markers are cached in
    /// a static dictionary to avoid per-call allocation.
    /// Actions: begin, end (paired), or instant (begin+end immediately).
    /// </summary>
    public class ProfilerMarkerHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_marker";

        private static readonly Dictionary<string, ProfilerMarker> s_markers = new Dictionary<string, ProfilerMarker>();
        private static readonly object s_lock = new object();

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ProfilerMarkerParams>(request.parameters);
                if (string.IsNullOrEmpty(p.name) || string.IsNullOrEmpty(p.action))
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        "name and action ('begin'|'end'|'instant') are required."));
                }

                ProfilerMarker marker;
                lock (s_lock)
                {
                    if (!s_markers.TryGetValue(p.name, out marker))
                    {
                        marker = new ProfilerMarker(p.name);
                        s_markers[p.name] = marker;
                    }
                }

                switch (p.action)
                {
                    case "begin":
                        marker.Begin();
                        break;
                    case "end":
                        marker.End();
                        break;
                    case "instant":
                        marker.Begin();
                        marker.End();
                        break;
                    default:
                        return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                            $"Unknown action '{p.action}'."));
                }

                return Task.FromResult(SuccessResponse(request.id, new ProfilerMarkerResult
                {
                    name = p.name,
                    action = p.action,
                    success = true,
                    message = $"Marker '{p.name}' {p.action}."
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
