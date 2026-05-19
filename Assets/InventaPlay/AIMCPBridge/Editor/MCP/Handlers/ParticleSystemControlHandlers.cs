using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for controlling particle system playback (play, stop, pause, clear, restart)
    /// </summary>
    public class ControlParticleSystemHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "control_particle_system";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<ControlParticleSystemParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                if (string.IsNullOrEmpty(parameters.action))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "action is required (play, stop, pause, clear, restart)"));
                }

                if (!int.TryParse(parameters.instanceId, out int instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "Invalid instanceId format"));
                }

                var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
                if (obj == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.GameObjectNotFound, $"GameObject not found with instanceId: {instanceId}"));
                }

                var ps = obj.GetComponent<ParticleSystem>();
                if (ps == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPParticleErrorCodes.ParticleSystemNotFound,
                        "GameObject does not have a ParticleSystem component"));
                }

                bool withChildren = parameters.withChildren != 0; // Default to true if -1 or 1

                string action = parameters.action.ToLower();
                string message;

                switch (action)
                {
                    case "play":
                        ps.Play(withChildren);
                        message = withChildren ? "Particle system playing (with children)" : "Particle system playing";
                        break;

                    case "stop":
                        ps.Stop(withChildren);
                        message = withChildren ? "Particle system stopped (with children)" : "Particle system stopped";
                        break;

                    case "pause":
                        ps.Pause(withChildren);
                        message = withChildren ? "Particle system paused (with children)" : "Particle system paused";
                        break;

                    case "clear":
                        ps.Clear(withChildren);
                        message = withChildren ? "Particle system cleared (with children)" : "Particle system cleared";
                        break;

                    case "restart":
                        ps.Stop(withChildren);
                        ps.Clear(withChildren);
                        ps.Play(withChildren);
                        message = withChildren ? "Particle system restarted (with children)" : "Particle system restarted";
                        break;

                    default:
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InvalidParameters,
                            $"Invalid action '{parameters.action}'. Use: play, stop, pause, clear, restart"));
                }

                return Task.FromResult(SuccessResponse(request.id, new ParticleSystemResult
                {
                    success = true,
                    message = message,
                    instanceId = parameters.instanceId
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>
    /// Handler for emitting particles programmatically
    /// </summary>
    public class EmitParticlesHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "emit_particles";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<EmitParticlesParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                if (parameters.count <= 0)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPParticleErrorCodes.InvalidEmitCount, "count must be greater than 0"));
                }

                if (!int.TryParse(parameters.instanceId, out int instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "Invalid instanceId format"));
                }

                var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
                if (obj == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.GameObjectNotFound, $"GameObject not found with instanceId: {instanceId}"));
                }

                var ps = obj.GetComponent<ParticleSystem>();
                if (ps == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPParticleErrorCodes.ParticleSystemNotFound,
                        "GameObject does not have a ParticleSystem component"));
                }

                // Check if emit params are provided
                bool hasEmitParams = parameters.position != null ||
                                     parameters.velocity != null ||
                                     parameters.startLifetime > 0 ||
                                     parameters.startSize > 0 ||
                                     parameters.startColor != null;

                if (hasEmitParams)
                {
                    var emitParams = new ParticleSystem.EmitParams();

                    if (parameters.position != null)
                        emitParams.position = parameters.position.ToVector3();

                    if (parameters.velocity != null)
                        emitParams.velocity = parameters.velocity.ToVector3();

                    if (parameters.startLifetime > 0)
                        emitParams.startLifetime = parameters.startLifetime;

                    if (parameters.startSize > 0)
                        emitParams.startSize = parameters.startSize;

                    if (parameters.startColor != null)
                        emitParams.startColor = parameters.startColor.ToColor();

                    ps.Emit(emitParams, parameters.count);
                }
                else
                {
                    ps.Emit(parameters.count);
                }

                SceneView.RepaintAll();

                return Task.FromResult(SuccessResponse(request.id, new ParticleSystemResult
                {
                    success = true,
                    message = $"Emitted {parameters.count} particles",
                    instanceId = parameters.instanceId
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
