using System;
using System.Threading.Tasks;
using UnityEditorInternal;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Manages the editor's profiler connection target: list available
    /// profilers, connect to a player build via identifier or direct IP/URL,
    /// disconnect back to the editor, or query current status.
    /// Thin wrapper over <c>ProfilerDriver.GetAvailableProfilers</c>,
    /// <c>DirectIPConnect</c>, <c>DirectURLConnect</c>, and the
    /// <c>connectedProfiler</c> property.
    /// </summary>
    public class ProfilerConnectionHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_connection";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ProfilerConnectionParams>(request.parameters);
                var res = new ProfilerConnectionResult { action = p.action ?? "status" };

                res.connectedProfiler = ProfilerDriver.connectedProfiler;
                try { res.connectedIdentifier = ProfilerDriver.GetConnectionIdentifier(ProfilerDriver.connectedProfiler); }
                catch { res.connectedIdentifier = string.Empty; }

                switch (res.action)
                {
                    case "list":
                    case "status":
                    {
                        var guids = ProfilerDriver.GetAvailableProfilers();
                        if (guids != null)
                        {
                            foreach (var g in guids)
                            {
                                string id = string.Empty;
                                try { id = ProfilerDriver.GetConnectionIdentifier(g); } catch { }
                                res.available.Add(new ProfilerConnectionTarget { guid = g, identifier = id });
                            }
                        }
                        res.message = $"{res.available.Count} profiler target(s) available.";
                        break;
                    }
                    case "connect":
                    {
                        if (!string.IsNullOrEmpty(p.ip))
                        {
                            int port = p.port > 0 ? p.port : 54998;
                            ProfilerDriver.DirectIPConnect(p.ip);
                            res.message = $"Direct IP connect to {p.ip}:{port}.";
                        }
                        else if (!string.IsNullOrEmpty(p.identifier))
                        {
                            // identifier can be a URL or a guid string
                            if (int.TryParse(p.identifier, out int guid))
                            {
                                ProfilerDriver.connectedProfiler = guid;
                                res.message = $"Set connectedProfiler={guid}.";
                            }
                            else
                            {
                                ProfilerDriver.DirectURLConnect(p.identifier);
                                res.message = $"Direct URL connect to {p.identifier}.";
                            }
                        }
                        else
                        {
                            return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                                "connect requires ip or identifier."));
                        }
                        res.connectedProfiler = ProfilerDriver.connectedProfiler;
                        break;
                    }
                    case "disconnect":
                    {
                        ProfilerDriver.connectedProfiler = ProfilerDriver.connectedProfiler; // noop
                        try
                        {
                            // Re-point at editor (0 = editor index by convention)
                            ProfilerDriver.connectedProfiler = 0;
                        }
                        catch { }
                        res.message = "Disconnected (reverted to editor).";
                        break;
                    }
                    default:
                        return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                            $"Unknown action '{res.action}'. Use list|connect|disconnect|status."));
                }

                return Task.FromResult(SuccessResponse(request.id, res));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
