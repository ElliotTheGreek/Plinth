using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for editor mode commands (Play/Edit mode control)
    /// </summary>
    public class EditorModeHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_editor_mode";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var result = new EditorModeInfo
            {
                isPlaying = EditorApplication.isPlaying,
                isPaused = EditorApplication.isPaused,
                isCompiling = EditorApplication.isCompiling
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }
    }

    /// <summary>
    /// Handler for enter_playmode command
    /// </summary>
    public class EnterPlayModeHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "enter_playmode";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (EditorApplication.isPlaying)
            {
                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = "Already in Play Mode"
                }));
            }

            if (EditorApplication.isCompiling)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Cannot enter Play Mode while compiling"));
            }

            EditorApplication.isPlaying = true;

            return Task.FromResult(SuccessResponse(request.id, new SuccessResult
            {
                success = true,
                message = "Entering Play Mode"
            }));
        }
    }

    /// <summary>
    /// Handler for exit_playmode command
    /// </summary>
    public class ExitPlayModeHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "exit_playmode";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!EditorApplication.isPlaying)
            {
                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = "Already in Edit Mode"
                }));
            }

            EditorApplication.isPlaying = false;

            return Task.FromResult(SuccessResponse(request.id, new SuccessResult
            {
                success = true,
                message = "Exiting Play Mode"
            }));
        }
    }

    /// <summary>
    /// Handler for pause_playmode command
    /// </summary>
    public class PausePlayModeHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "pause_playmode";

        [Serializable]
        private class PauseParams
        {
            public bool pause = true;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<PauseParams>(request.parameters);

            if (!EditorApplication.isPlaying)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Not in Play Mode"));
            }

            EditorApplication.isPaused = parameters.pause;

            return Task.FromResult(SuccessResponse(request.id, new SuccessResult
            {
                success = true,
                message = parameters.pause ? "Play Mode paused" : "Play Mode resumed"
            }));
        }
    }
}
