using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEditorInternal;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for profiler recording session control (start/stop/status)
    /// </summary>
    public class ProfilerRecordingHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "profiler_recording";

        // Static recording session state
        private static bool _isRecording;
        private static int _startFrameIndex;
        private static int _maxFrames;
        private static bool _deepProfilingEnabled;

        /// <summary>
        /// Get the start frame index of the current/last recording session
        /// </summary>
        internal static int StartFrameIndex => _startFrameIndex;

        /// <summary>
        /// Whether a recording session is active
        /// </summary>
        internal static bool IsRecording => _isRecording;

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<ProfilerRecordingParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.action))
                {
                    return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                        "action is required ('start', 'stop', or 'status')"));
                }

                switch (parameters.action.ToLower())
                {
                    case "start":
                        return HandleStart(request, parameters);
                    case "stop":
                        return HandleStop(request);
                    case "status":
                        return HandleStatus(request);
                    default:
                        return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                            $"Unknown action '{parameters.action}'. Use 'start', 'stop', or 'status'."));
                }
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private Task<MCPResponse> HandleStart(MCPRequest request, ProfilerRecordingParams parameters)
        {
            // Enable profiler
            Profiler.enabled = true;
            ProfilerDriver.enabled = true;

            // Handle deep profiling
            _deepProfilingEnabled = parameters.enableDeepProfiling;
            try
            {
                ProfilerDriver.deepProfiling = parameters.enableDeepProfiling;
            }
            catch
            {
                // Deep profiling toggle may require domain reload in some Unity versions
            }

            _startFrameIndex = ProfilerDriver.lastFrameIndex;
            _maxFrames = parameters.maxFrames;
            _isRecording = true;

            var result = new ProfilerRecordingResult
            {
                status = "recording",
                startFrameIndex = _startFrameIndex,
                deepProfiling = _deepProfilingEnabled,
                message = $"Recording started at frame {_startFrameIndex}. Call with action='stop' to finish."
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private Task<MCPResponse> HandleStop(MCPRequest request)
        {
            if (!_isRecording)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InvalidParameters,
                    "No recording session active. Call with action='start' first."));
            }

            int endFrameIndex = ProfilerDriver.lastFrameIndex;
            int totalFrames = endFrameIndex - _startFrameIndex;
            _isRecording = false;

            // Calculate summary stats from the recorded frames
            float totalFrameTime = 0;
            float worstFrameTime = 0;
            int worstFrameIdx = _startFrameIndex;

            for (int i = _startFrameIndex; i <= endFrameIndex; i++)
            {
                float frameTime = GetFrameTime(i);
                if (frameTime > 0)
                {
                    totalFrameTime += frameTime;
                    if (frameTime > worstFrameTime)
                    {
                        worstFrameTime = frameTime;
                        worstFrameIdx = i;
                    }
                }
            }

            float avgFrameTime = totalFrames > 0 ? totalFrameTime / totalFrames : 0;

            var result = new ProfilerRecordingResult
            {
                status = "stopped",
                startFrameIndex = _startFrameIndex,
                endFrameIndex = endFrameIndex,
                totalFrames = totalFrames,
                averageFrameTimeMs = avgFrameTime,
                worstFrameTimeMs = worstFrameTime,
                worstFrameIndex = worstFrameIdx,
                averageFps = avgFrameTime > 0 ? 1000f / avgFrameTime : 0,
                deepProfiling = _deepProfilingEnabled,
                message = $"Recording stopped. {totalFrames} frames captured ({_startFrameIndex}-{endFrameIndex}). Use unity_profiler_cpu_frame or unity_profiler_analyze_frames to analyze."
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private Task<MCPResponse> HandleStatus(MCPRequest request)
        {
            int currentFrame = ProfilerDriver.lastFrameIndex;

            var result = new ProfilerRecordingResult
            {
                status = _isRecording ? "recording" : "idle",
                startFrameIndex = _startFrameIndex,
                endFrameIndex = currentFrame,
                totalFrames = _isRecording ? currentFrame - _startFrameIndex : 0,
                deepProfiling = _deepProfilingEnabled,
                message = _isRecording
                    ? $"Recording in progress. {currentFrame - _startFrameIndex} frames captured so far."
                    : "No active recording session."
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        /// <summary>
        /// Get frame time for a specific frame using ProfilerDriver
        /// </summary>
        internal static float GetFrameTime(int frameIndex)
        {
            try
            {
                using (var frameData = ProfilerDriver.GetRawFrameDataView(frameIndex, 0))
                {
                    if (frameData != null && frameData.valid)
                    {
                        return frameData.frameTimeMs;
                    }
                }
            }
            catch { }

            return 0f;
        }
    }
}
