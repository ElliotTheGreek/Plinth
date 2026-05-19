using System;
using System.IO;
using System.Threading.Tasks;
using UnityEditorInternal;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Round-trips profiler captures to disk via <c>ProfilerDriver.SaveProfile</c>
    /// and <c>ProfilerDriver.LoadProfile</c>. Enables opening captures in the
    /// Unity Profiler window and replaying them across sessions.
    /// </summary>
    public class ProfilerCaptureFileHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_capture_file";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ProfilerCaptureFileParams>(request.parameters);
                if (string.IsNullOrEmpty(p.action) || string.IsNullOrEmpty(p.path))
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        "action ('save'|'load') and path are required."));
                }

                var result = new ProfilerCaptureFileResult { action = p.action, path = p.path };

                switch (p.action)
                {
                    case "save":
                    {
                        var dir = Path.GetDirectoryName(p.path);
                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                            Directory.CreateDirectory(dir);
                        ProfilerDriver.SaveProfile(p.path);
                        result.firstFrame = ProfilerDriver.firstFrameIndex;
                        result.lastFrame = ProfilerDriver.lastFrameIndex;
                        result.message = $"Saved profile to {p.path}.";
                        break;
                    }
                    case "load":
                    {
                        if (!File.Exists(p.path))
                        {
                            return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                                $"File not found: {p.path}"));
                        }
                        ProfilerDriver.LoadProfile(p.path, p.keepExisting);
                        result.firstFrame = ProfilerDriver.firstFrameIndex;
                        result.lastFrame = ProfilerDriver.lastFrameIndex;
                        result.message = $"Loaded profile from {p.path}.";
                        break;
                    }
                    default:
                        return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                            $"Unknown action '{p.action}'. Use 'save' or 'load'."));
                }

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
