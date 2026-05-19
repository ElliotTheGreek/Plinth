using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for setting main module properties
    /// </summary>
    public class SetParticleMainModuleHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_particle_main_module";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var fixedJson = ParticleSystemModuleHelpers.FixBoolAsInt(request.parameters, "loop");
                fixedJson     = ParticleSystemModuleHelpers.FixBoolAsInt(fixedJson, "prewarm");
                fixedJson     = ParticleSystemModuleHelpers.FixBoolAsInt(fixedJson, "playOnAwake");
                var parameters = ParseParameters<SetParticleMainModuleParams>(fixedJson);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                var ps = FindParticleSystem(parameters.instanceId, request.id, out var errorResponse);
                if (ps == null) return Task.FromResult(errorResponse);

                Undo.RecordObject(ps, "MCP Set Particle Main Module");

                var main = ps.main;

                // Apply simple value shortcuts first
                if (parameters.duration >= 0) main.duration = parameters.duration;
                if (parameters.loop >= 0) main.loop = parameters.loop == 1;
                if (parameters.prewarm >= 0) main.prewarm = parameters.prewarm == 1;
                if (parameters.playOnAwake >= 0) main.playOnAwake = parameters.playOnAwake == 1;
                if (parameters.maxParticles >= 0) main.maxParticles = parameters.maxParticles;
                if (parameters.flipRotation > float.MinValue) main.flipRotation = parameters.flipRotation;

                // Simple constant shortcuts
                if (parameters.startLifetimeConstant >= 0)
                    main.startLifetime = new ParticleSystem.MinMaxCurve(parameters.startLifetimeConstant);
                if (parameters.startSpeedConstant >= 0)
                    main.startSpeed = new ParticleSystem.MinMaxCurve(parameters.startSpeedConstant);
                if (parameters.startSizeConstant >= 0)
                    main.startSize = new ParticleSystem.MinMaxCurve(parameters.startSizeConstant);
                if (parameters.gravityModifierConstant > float.MinValue)
                    main.gravityModifier = new ParticleSystem.MinMaxCurve(parameters.gravityModifierConstant);

                // Full MinMaxCurve support (overrides constants if both provided)
                if (parameters.startDelay != null)
                    main.startDelay = parameters.startDelay.ToMinMaxCurve();
                if (parameters.startLifetime != null)
                    main.startLifetime = parameters.startLifetime.ToMinMaxCurve();
                if (parameters.startSpeed != null)
                    main.startSpeed = parameters.startSpeed.ToMinMaxCurve();
                if (parameters.startSize3D >= 0)
                    main.startSize3D = parameters.startSize3D == 1;
                if (parameters.startSize != null)
                    main.startSize = parameters.startSize.ToMinMaxCurve();
                if (parameters.startSizeX != null)
                    main.startSizeX = parameters.startSizeX.ToMinMaxCurve();
                if (parameters.startSizeY != null)
                    main.startSizeY = parameters.startSizeY.ToMinMaxCurve();
                if (parameters.startSizeZ != null)
                    main.startSizeZ = parameters.startSizeZ.ToMinMaxCurve();
                if (parameters.startRotation3D >= 0)
                    main.startRotation3D = parameters.startRotation3D == 1;
                if (parameters.startRotation != null)
                    main.startRotation = parameters.startRotation.ToMinMaxCurve();
                if (parameters.startRotationX != null)
                    main.startRotationX = parameters.startRotationX.ToMinMaxCurve();
                if (parameters.startRotationY != null)
                    main.startRotationY = parameters.startRotationY.ToMinMaxCurve();
                if (parameters.startRotationZ != null)
                    main.startRotationZ = parameters.startRotationZ.ToMinMaxCurve();
                if (parameters.startColor != null)
                    main.startColor = parameters.startColor.ToMinMaxGradient();
                if (parameters.gravityModifier != null)
                    main.gravityModifier = parameters.gravityModifier.ToMinMaxCurve();

                // Enum values
                if (!string.IsNullOrEmpty(parameters.simulationSpace))
                {
                    if (Enum.TryParse<ParticleSystemSimulationSpace>(parameters.simulationSpace, true, out var space))
                        main.simulationSpace = space;
                }
                if (!string.IsNullOrEmpty(parameters.scalingMode))
                {
                    if (Enum.TryParse<ParticleSystemScalingMode>(parameters.scalingMode, true, out var mode))
                        main.scalingMode = mode;
                }
                if (!string.IsNullOrEmpty(parameters.emitterVelocityMode))
                {
                    if (Enum.TryParse<ParticleSystemEmitterVelocityMode>(parameters.emitterVelocityMode, true, out var mode))
                        main.emitterVelocityMode = mode;
                }
                if (!string.IsNullOrEmpty(parameters.stopAction))
                {
                    if (Enum.TryParse<ParticleSystemStopAction>(parameters.stopAction, true, out var action))
                        main.stopAction = action;
                }
                if (!string.IsNullOrEmpty(parameters.cullingMode))
                {
                    if (Enum.TryParse<ParticleSystemCullingMode>(parameters.cullingMode, true, out var mode))
                        main.cullingMode = mode;
                }
                if (!string.IsNullOrEmpty(parameters.ringBufferMode))
                {
                    if (Enum.TryParse<ParticleSystemRingBufferMode>(parameters.ringBufferMode, true, out var mode))
                        main.ringBufferMode = mode;
                }

                EditorUtility.SetDirty(ps);

                // Also write via SerializedObject — the scene-view simulation restores
                // MinMaxCurve values from the serialized state each tick, overwriting
                // direct ps.main.xxx writes. SO writes update the serialized state itself.
                var so = new SerializedObject(ps);
                so.Update();
                if (parameters.startLifetimeConstant >= 0)
                    ParticleSystemModuleHelpers.ApplySOConstant(so, "InitialModule.startLifetime", parameters.startLifetimeConstant);
                if (parameters.startSpeedConstant >= 0)
                    ParticleSystemModuleHelpers.ApplySOConstant(so, "InitialModule.startSpeed", parameters.startSpeedConstant);
                if (parameters.startSizeConstant >= 0)
                    ParticleSystemModuleHelpers.ApplySOConstant(so, "InitialModule.startSize", parameters.startSizeConstant);
                if (parameters.gravityModifierConstant > float.MinValue)
                    ParticleSystemModuleHelpers.ApplySOConstant(so, "InitialModule.gravityModifier", parameters.gravityModifierConstant);
                if (parameters.loop >= 0)
                { var p = so.FindProperty("InitialModule.looping"); if (p != null) p.boolValue = parameters.loop == 1; }
                if (parameters.maxParticles >= 0)
                { var p = so.FindProperty("InitialModule.maxNumParticles"); if (p != null) p.intValue = parameters.maxParticles; }
                so.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(ps.gameObject.scene);
                ParticleSystemModuleHelpers.RestartAndRepaint(ps);

                return Task.FromResult(SuccessResponse(request.id, new ParticleSystemResult
                {
                    success = true,
                    message = "Main module updated successfully",
                    instanceId = parameters.instanceId
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private ParticleSystem FindParticleSystem(string instanceIdStr, string requestId, out MCPResponse errorResponse)
        {
            errorResponse = null;

            if (!int.TryParse(instanceIdStr, out int instanceId))
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.InvalidParameters, "Invalid instanceId format");
                return null;
            }

            var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
            if (obj == null)
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.GameObjectNotFound,
                    $"GameObject not found with instanceId: {instanceId}");
                return null;
            }

            var ps = obj.GetComponent<ParticleSystem>();
            if (ps == null)
            {
                errorResponse = ErrorResponse(requestId, MCPParticleErrorCodes.ParticleSystemNotFound,
                    "GameObject does not have a ParticleSystem component");
                return null;
            }

            return ps;
        }
    }

    /// <summary>
    /// Handler for setting emission module properties
    /// </summary>
    public class SetParticleEmissionModuleHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_particle_emission_module";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var fixedJson = ParticleSystemModuleHelpers.FixBoolAsInt(request.parameters, "enabled");
                var parameters = ParseParameters<SetParticleEmissionModuleParams>(fixedJson);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                var ps = FindParticleSystem(parameters.instanceId, request.id, out var errorResponse);
                if (ps == null) return Task.FromResult(errorResponse);

                Undo.RecordObject(ps, "MCP Set Particle Emission Module");

                var emission = ps.emission;

                if (parameters.enabled >= 0) emission.enabled = parameters.enabled == 1;

                // Simple constant shortcuts
                if (parameters.rateOverTimeConstant > float.MinValue)
                    emission.rateOverTime = new ParticleSystem.MinMaxCurve(parameters.rateOverTimeConstant);
                if (parameters.rateOverDistanceConstant > float.MinValue)
                    emission.rateOverDistance = new ParticleSystem.MinMaxCurve(parameters.rateOverDistanceConstant);

                // Full MinMaxCurve support
                if (parameters.rateOverTime != null)
                    emission.rateOverTime = parameters.rateOverTime.ToMinMaxCurve();
                if (parameters.rateOverDistance != null)
                    emission.rateOverDistance = parameters.rateOverDistance.ToMinMaxCurve();

                // Replace bursts if provided
                if (parameters.bursts != null)
                {
                    // Clear existing bursts
                    emission.burstCount = 0;

                    // Add new bursts
                    for (int i = 0; i < parameters.bursts.Count; i++)
                    {
                        emission.SetBurst(i, parameters.bursts[i].ToBurst());
                    }
                }

                EditorUtility.SetDirty(ps);

                var so = new SerializedObject(ps);
                so.Update();
                if (parameters.enabled >= 0)
                { var p = so.FindProperty("EmissionModule.enabled"); if (p != null) p.boolValue = parameters.enabled == 1; }
                if (parameters.rateOverTimeConstant > float.MinValue)
                    ParticleSystemModuleHelpers.ApplySOConstant(so, "EmissionModule.rateOverTime", parameters.rateOverTimeConstant);
                so.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(ps.gameObject.scene);
                ParticleSystemModuleHelpers.RestartAndRepaint(ps);

                return Task.FromResult(SuccessResponse(request.id, new ParticleSystemResult
                {
                    success = true,
                    message = "Emission module updated successfully",
                    instanceId = parameters.instanceId
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private ParticleSystem FindParticleSystem(string instanceIdStr, string requestId, out MCPResponse errorResponse)
        {
            errorResponse = null;

            if (!int.TryParse(instanceIdStr, out int instanceId))
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.InvalidParameters, "Invalid instanceId format");
                return null;
            }

            var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
            if (obj == null)
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.GameObjectNotFound,
                    $"GameObject not found with instanceId: {instanceId}");
                return null;
            }

            var ps = obj.GetComponent<ParticleSystem>();
            if (ps == null)
            {
                errorResponse = ErrorResponse(requestId, MCPParticleErrorCodes.ParticleSystemNotFound,
                    "GameObject does not have a ParticleSystem component");
                return null;
            }

            return ps;
        }
    }

    /// <summary>
    /// Handler for setting shape module properties
    /// </summary>
    public class SetParticleShapeModuleHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_particle_shape_module";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var fixedJson = ParticleSystemModuleHelpers.FixBoolAsInt(request.parameters, "enabled");
                fixedJson     = ParticleSystemModuleHelpers.FixBoolAsInt(fixedJson, "alignToDirection");
                var parameters = ParseParameters<SetParticleShapeModuleParams>(fixedJson);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                var ps = FindParticleSystem(parameters.instanceId, request.id, out var errorResponse);
                if (ps == null) return Task.FromResult(errorResponse);

                Undo.RecordObject(ps, "MCP Set Particle Shape Module");

                var shape = ps.shape;

                if (parameters.enabled >= 0) shape.enabled = parameters.enabled == 1;

                // Shape type
                if (!string.IsNullOrEmpty(parameters.shapeType))
                {
                    if (Enum.TryParse<ParticleSystemShapeType>(parameters.shapeType, true, out var shapeType))
                        shape.shapeType = shapeType;
                }

                // Float values
                if (parameters.radius > float.MinValue) shape.radius = parameters.radius;
                if (parameters.radiusThickness > float.MinValue) shape.radiusThickness = parameters.radiusThickness;
                if (parameters.arc > float.MinValue) shape.arc = parameters.arc;
                if (parameters.arcSpread > float.MinValue) shape.arcSpread = parameters.arcSpread;
                if (parameters.angle > float.MinValue) shape.angle = parameters.angle;
                if (parameters.length > float.MinValue) shape.length = parameters.length;
                if (parameters.randomDirectionAmount > float.MinValue) shape.randomDirectionAmount = parameters.randomDirectionAmount;
                if (parameters.sphericalDirectionAmount > float.MinValue) shape.sphericalDirectionAmount = parameters.sphericalDirectionAmount;
                if (parameters.randomPositionAmount > float.MinValue) shape.randomPositionAmount = parameters.randomPositionAmount;

                // Arc mode
                if (!string.IsNullOrEmpty(parameters.arcMode))
                {
                    if (Enum.TryParse<ParticleSystemShapeMultiModeValue>(parameters.arcMode, true, out var arcMode))
                        shape.arcMode = arcMode;
                }

                // Arc speed
                if (parameters.arcSpeed != null)
                    shape.arcSpeed = parameters.arcSpeed.ToMinMaxCurve();

                // Transform values
                if (parameters.position != null)
                    shape.position = parameters.position.ToVector3();
                if (parameters.rotation != null)
                    shape.rotation = parameters.rotation.ToVector3();
                if (parameters.scale != null)
                    shape.scale = parameters.scale.ToVector3();

                // Boolean values
                if (parameters.alignToDirection >= 0) shape.alignToDirection = parameters.alignToDirection == 1;

                EditorUtility.SetDirty(ps);

                var so = new SerializedObject(ps);
                so.Update();
                if (parameters.enabled >= 0)
                { var p = so.FindProperty("ShapeModule.enabled"); if (p != null) p.boolValue = parameters.enabled == 1; }
                so.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(ps.gameObject.scene);
                ParticleSystemModuleHelpers.RestartAndRepaint(ps);

                return Task.FromResult(SuccessResponse(request.id, new ParticleSystemResult
                {
                    success = true,
                    message = "Shape module updated successfully",
                    instanceId = parameters.instanceId
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private ParticleSystem FindParticleSystem(string instanceIdStr, string requestId, out MCPResponse errorResponse)
        {
            errorResponse = null;

            if (!int.TryParse(instanceIdStr, out int instanceId))
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.InvalidParameters, "Invalid instanceId format");
                return null;
            }

            var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
            if (obj == null)
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.GameObjectNotFound,
                    $"GameObject not found with instanceId: {instanceId}");
                return null;
            }

            var ps = obj.GetComponent<ParticleSystem>();
            if (ps == null)
            {
                errorResponse = ErrorResponse(requestId, MCPParticleErrorCodes.ParticleSystemNotFound,
                    "GameObject does not have a ParticleSystem component");
                return null;
            }

            return ps;
        }
    }

    /// <summary>
    /// Handler for setting velocity over lifetime module properties
    /// </summary>
    public class SetParticleVelocityModuleHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_particle_velocity_module";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<SetParticleVelocityModuleParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                var ps = FindParticleSystem(parameters.instanceId, request.id, out var errorResponse);
                if (ps == null) return Task.FromResult(errorResponse);

                Undo.RecordObject(ps, "MCP Set Particle Velocity Module");

                var velocity = ps.velocityOverLifetime;

                if (parameters.enabled >= 0) velocity.enabled = parameters.enabled == 1;

                // Linear velocity
                if (parameters.x != null) velocity.x = parameters.x.ToMinMaxCurve();
                if (parameters.y != null) velocity.y = parameters.y.ToMinMaxCurve();
                if (parameters.z != null) velocity.z = parameters.z.ToMinMaxCurve();

                // Orbital velocity
                if (parameters.orbitalX != null) velocity.orbitalX = parameters.orbitalX.ToMinMaxCurve();
                if (parameters.orbitalY != null) velocity.orbitalY = parameters.orbitalY.ToMinMaxCurve();
                if (parameters.orbitalZ != null) velocity.orbitalZ = parameters.orbitalZ.ToMinMaxCurve();

                // Radial and speed modifier
                if (parameters.radial != null) velocity.radial = parameters.radial.ToMinMaxCurve();
                if (parameters.speedModifier != null) velocity.speedModifier = parameters.speedModifier.ToMinMaxCurve();

                // Space
                if (!string.IsNullOrEmpty(parameters.space))
                {
                    if (Enum.TryParse<ParticleSystemSimulationSpace>(parameters.space, true, out var space))
                        velocity.space = space;
                }

                EditorUtility.SetDirty(ps);

                return Task.FromResult(SuccessResponse(request.id, new ParticleSystemResult
                {
                    success = true,
                    message = "Velocity over lifetime module updated successfully",
                    instanceId = parameters.instanceId
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private ParticleSystem FindParticleSystem(string instanceIdStr, string requestId, out MCPResponse errorResponse)
        {
            errorResponse = null;

            if (!int.TryParse(instanceIdStr, out int instanceId))
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.InvalidParameters, "Invalid instanceId format");
                return null;
            }

            var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
            if (obj == null)
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.GameObjectNotFound,
                    $"GameObject not found with instanceId: {instanceId}");
                return null;
            }

            var ps = obj.GetComponent<ParticleSystem>();
            if (ps == null)
            {
                errorResponse = ErrorResponse(requestId, MCPParticleErrorCodes.ParticleSystemNotFound,
                    "GameObject does not have a ParticleSystem component");
                return null;
            }

            return ps;
        }
    }

    /// <summary>
    /// Handler for setting color over lifetime module properties
    /// </summary>
    public class SetParticleColorModuleHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_particle_color_module";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<SetParticleColorModuleParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                var ps = FindParticleSystem(parameters.instanceId, request.id, out var errorResponse);
                if (ps == null) return Task.FromResult(errorResponse);

                Undo.RecordObject(ps, "MCP Set Particle Color Module");

                var color = ps.colorOverLifetime;

                if (parameters.enabled >= 0) color.enabled = parameters.enabled == 1;
                if (parameters.color != null) color.color = parameters.color.ToMinMaxGradient();

                EditorUtility.SetDirty(ps);

                return Task.FromResult(SuccessResponse(request.id, new ParticleSystemResult
                {
                    success = true,
                    message = "Color over lifetime module updated successfully",
                    instanceId = parameters.instanceId
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private ParticleSystem FindParticleSystem(string instanceIdStr, string requestId, out MCPResponse errorResponse)
        {
            errorResponse = null;

            if (!int.TryParse(instanceIdStr, out int instanceId))
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.InvalidParameters, "Invalid instanceId format");
                return null;
            }

            var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
            if (obj == null)
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.GameObjectNotFound,
                    $"GameObject not found with instanceId: {instanceId}");
                return null;
            }

            var ps = obj.GetComponent<ParticleSystem>();
            if (ps == null)
            {
                errorResponse = ErrorResponse(requestId, MCPParticleErrorCodes.ParticleSystemNotFound,
                    "GameObject does not have a ParticleSystem component");
                return null;
            }

            return ps;
        }
    }

    /// <summary>
    /// Handler for setting size over lifetime module properties
    /// </summary>
    public class SetParticleSizeModuleHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_particle_size_module";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<SetParticleSizeModuleParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                var ps = FindParticleSystem(parameters.instanceId, request.id, out var errorResponse);
                if (ps == null) return Task.FromResult(errorResponse);

                Undo.RecordObject(ps, "MCP Set Particle Size Module");

                var size = ps.sizeOverLifetime;

                if (parameters.enabled >= 0) size.enabled = parameters.enabled == 1;
                if (parameters.separateAxes >= 0) size.separateAxes = parameters.separateAxes == 1;
                if (parameters.size != null) size.size = parameters.size.ToMinMaxCurve();
                if (parameters.x != null) size.x = parameters.x.ToMinMaxCurve();
                if (parameters.y != null) size.y = parameters.y.ToMinMaxCurve();
                if (parameters.z != null) size.z = parameters.z.ToMinMaxCurve();

                EditorUtility.SetDirty(ps);

                return Task.FromResult(SuccessResponse(request.id, new ParticleSystemResult
                {
                    success = true,
                    message = "Size over lifetime module updated successfully",
                    instanceId = parameters.instanceId
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private ParticleSystem FindParticleSystem(string instanceIdStr, string requestId, out MCPResponse errorResponse)
        {
            errorResponse = null;

            if (!int.TryParse(instanceIdStr, out int instanceId))
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.InvalidParameters, "Invalid instanceId format");
                return null;
            }

            var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
            if (obj == null)
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.GameObjectNotFound,
                    $"GameObject not found with instanceId: {instanceId}");
                return null;
            }

            var ps = obj.GetComponent<ParticleSystem>();
            if (ps == null)
            {
                errorResponse = ErrorResponse(requestId, MCPParticleErrorCodes.ParticleSystemNotFound,
                    "GameObject does not have a ParticleSystem component");
                return null;
            }

            return ps;
        }
    }

    /// <summary>
    /// Handler for setting rotation over lifetime module properties
    /// </summary>
    public class SetParticleRotationModuleHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_particle_rotation_module";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<SetParticleRotationModuleParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                var ps = FindParticleSystem(parameters.instanceId, request.id, out var errorResponse);
                if (ps == null) return Task.FromResult(errorResponse);

                Undo.RecordObject(ps, "MCP Set Particle Rotation Module");

                var rotation = ps.rotationOverLifetime;

                if (parameters.enabled >= 0) rotation.enabled = parameters.enabled == 1;
                if (parameters.separateAxes >= 0) rotation.separateAxes = parameters.separateAxes == 1;
                if (parameters.angularVelocity != null) rotation.z = parameters.angularVelocity.ToMinMaxCurve();
                if (parameters.x != null) rotation.x = parameters.x.ToMinMaxCurve();
                if (parameters.y != null) rotation.y = parameters.y.ToMinMaxCurve();
                if (parameters.z != null) rotation.z = parameters.z.ToMinMaxCurve();

                EditorUtility.SetDirty(ps);

                return Task.FromResult(SuccessResponse(request.id, new ParticleSystemResult
                {
                    success = true,
                    message = "Rotation over lifetime module updated successfully",
                    instanceId = parameters.instanceId
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private ParticleSystem FindParticleSystem(string instanceIdStr, string requestId, out MCPResponse errorResponse)
        {
            errorResponse = null;

            if (!int.TryParse(instanceIdStr, out int instanceId))
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.InvalidParameters, "Invalid instanceId format");
                return null;
            }

            var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
            if (obj == null)
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.GameObjectNotFound,
                    $"GameObject not found with instanceId: {instanceId}");
                return null;
            }

            var ps = obj.GetComponent<ParticleSystem>();
            if (ps == null)
            {
                errorResponse = ErrorResponse(requestId, MCPParticleErrorCodes.ParticleSystemNotFound,
                    "GameObject does not have a ParticleSystem component");
                return null;
            }

            return ps;
        }
    }

    /// <summary>
    /// Handler for setting noise module properties
    /// </summary>
    public class SetParticleNoiseModuleHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_particle_noise_module";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<SetParticleNoiseModuleParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                var ps = FindParticleSystem(parameters.instanceId, request.id, out var errorResponse);
                if (ps == null) return Task.FromResult(errorResponse);

                Undo.RecordObject(ps, "MCP Set Particle Noise Module");

                var noise = ps.noise;

                if (parameters.enabled >= 0) noise.enabled = parameters.enabled == 1;
                if (parameters.separateAxes >= 0) noise.separateAxes = parameters.separateAxes == 1;
                if (parameters.damping >= 0) noise.damping = parameters.damping == 1;

                if (parameters.strength != null) noise.strength = parameters.strength.ToMinMaxCurve();
                if (parameters.strengthX != null) noise.strengthX = parameters.strengthX.ToMinMaxCurve();
                if (parameters.strengthY != null) noise.strengthY = parameters.strengthY.ToMinMaxCurve();
                if (parameters.strengthZ != null) noise.strengthZ = parameters.strengthZ.ToMinMaxCurve();

                if (parameters.frequency > float.MinValue) noise.frequency = parameters.frequency;
                if (parameters.scrollSpeed != null) noise.scrollSpeed = parameters.scrollSpeed.ToMinMaxCurve();

                if (parameters.octaveCount >= 0) noise.octaveCount = parameters.octaveCount;
                if (parameters.octaveMultiplier > float.MinValue) noise.octaveMultiplier = parameters.octaveMultiplier;
                if (parameters.octaveScale > float.MinValue) noise.octaveScale = parameters.octaveScale;

                if (!string.IsNullOrEmpty(parameters.quality))
                {
                    if (Enum.TryParse<ParticleSystemNoiseQuality>(parameters.quality, true, out var quality))
                        noise.quality = quality;
                }

                EditorUtility.SetDirty(ps);

                return Task.FromResult(SuccessResponse(request.id, new ParticleSystemResult
                {
                    success = true,
                    message = "Noise module updated successfully",
                    instanceId = parameters.instanceId
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private ParticleSystem FindParticleSystem(string instanceIdStr, string requestId, out MCPResponse errorResponse)
        {
            errorResponse = null;

            if (!int.TryParse(instanceIdStr, out int instanceId))
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.InvalidParameters, "Invalid instanceId format");
                return null;
            }

            var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
            if (obj == null)
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.GameObjectNotFound,
                    $"GameObject not found with instanceId: {instanceId}");
                return null;
            }

            var ps = obj.GetComponent<ParticleSystem>();
            if (ps == null)
            {
                errorResponse = ErrorResponse(requestId, MCPParticleErrorCodes.ParticleSystemNotFound,
                    "GameObject does not have a ParticleSystem component");
                return null;
            }

            return ps;
        }
    }

    /// <summary>
    /// Handler for setting collision module properties
    /// </summary>
    public class SetParticleCollisionModuleHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_particle_collision_module";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<SetParticleCollisionModuleParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                var ps = FindParticleSystem(parameters.instanceId, request.id, out var errorResponse);
                if (ps == null) return Task.FromResult(errorResponse);

                Undo.RecordObject(ps, "MCP Set Particle Collision Module");

                var collision = ps.collision;

                if (parameters.enabled >= 0) collision.enabled = parameters.enabled == 1;

                if (!string.IsNullOrEmpty(parameters.type))
                {
                    if (Enum.TryParse<ParticleSystemCollisionType>(parameters.type, true, out var type))
                        collision.type = type;
                }

                if (!string.IsNullOrEmpty(parameters.mode))
                {
                    if (Enum.TryParse<ParticleSystemCollisionMode>(parameters.mode, true, out var mode))
                        collision.mode = mode;
                }

                if (parameters.dampen > float.MinValue) collision.dampen = parameters.dampen;
                if (parameters.bounce > float.MinValue) collision.bounce = parameters.bounce;
                if (parameters.lifetimeLoss > float.MinValue) collision.lifetimeLoss = parameters.lifetimeLoss;
                if (parameters.minKillSpeed > float.MinValue) collision.minKillSpeed = parameters.minKillSpeed;
                if (parameters.maxKillSpeed > float.MinValue) collision.maxKillSpeed = parameters.maxKillSpeed;
                if (parameters.radiusScale > float.MinValue) collision.radiusScale = parameters.radiusScale;

                if (!string.IsNullOrEmpty(parameters.quality))
                {
                    if (Enum.TryParse<ParticleSystemCollisionQuality>(parameters.quality, true, out var quality))
                        collision.quality = quality;
                }

                if (parameters.sendCollisionMessages >= 0)
                    collision.sendCollisionMessages = parameters.sendCollisionMessages == 1;

                EditorUtility.SetDirty(ps);

                return Task.FromResult(SuccessResponse(request.id, new ParticleSystemResult
                {
                    success = true,
                    message = "Collision module updated successfully",
                    instanceId = parameters.instanceId
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private ParticleSystem FindParticleSystem(string instanceIdStr, string requestId, out MCPResponse errorResponse)
        {
            errorResponse = null;

            if (!int.TryParse(instanceIdStr, out int instanceId))
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.InvalidParameters, "Invalid instanceId format");
                return null;
            }

            var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
            if (obj == null)
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.GameObjectNotFound,
                    $"GameObject not found with instanceId: {instanceId}");
                return null;
            }

            var ps = obj.GetComponent<ParticleSystem>();
            if (ps == null)
            {
                errorResponse = ErrorResponse(requestId, MCPParticleErrorCodes.ParticleSystemNotFound,
                    "GameObject does not have a ParticleSystem component");
                return null;
            }

            return ps;
        }
    }

    /// <summary>
    /// Handler for setting renderer module properties
    /// </summary>
    public class SetParticleRendererModuleHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_particle_renderer_module";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<SetParticleRendererModuleParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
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

                var renderer = obj.GetComponent<ParticleSystemRenderer>();
                if (renderer == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPParticleErrorCodes.ParticleSystemNotFound,
                        "GameObject does not have a ParticleSystemRenderer component"));
                }

                Undo.RecordObject(renderer, "MCP Set Particle Renderer Module");

                if (!string.IsNullOrEmpty(parameters.renderMode))
                {
                    if (Enum.TryParse<ParticleSystemRenderMode>(parameters.renderMode, true, out var renderMode))
                        renderer.renderMode = renderMode;
                }

                if (!string.IsNullOrEmpty(parameters.sortMode))
                {
                    if (Enum.TryParse<ParticleSystemSortMode>(parameters.sortMode, true, out var sortMode))
                        renderer.sortMode = sortMode;
                }

                if (parameters.sortingFudge > float.MinValue) renderer.sortingFudge = parameters.sortingFudge;
                if (parameters.minParticleSize > float.MinValue) renderer.minParticleSize = parameters.minParticleSize;
                if (parameters.maxParticleSize > float.MinValue) renderer.maxParticleSize = parameters.maxParticleSize;

                if (!string.IsNullOrEmpty(parameters.alignment))
                {
                    if (Enum.TryParse<ParticleSystemRenderSpace>(parameters.alignment, true, out var alignment))
                        renderer.alignment = alignment;
                }

                if (parameters.pivot != null)
                    renderer.pivot = parameters.pivot.ToVector3();

                if (!string.IsNullOrEmpty(parameters.maskInteraction))
                {
                    if (Enum.TryParse<SpriteMaskInteraction>(parameters.maskInteraction, true, out var maskInteraction))
                        renderer.maskInteraction = maskInteraction;
                }

                // Material
                if (!string.IsNullOrEmpty(parameters.materialPath))
                {
                    var material = AssetDatabase.LoadAssetAtPath<Material>(parameters.materialPath);
                    if (material != null)
                        renderer.sharedMaterial = material;
                    else
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPParticleErrorCodes.MaterialNotFound,
                            $"Material not found at: {parameters.materialPath}"));
                }

                // Trail material
                if (!string.IsNullOrEmpty(parameters.trailMaterialPath))
                {
                    var trailMaterial = AssetDatabase.LoadAssetAtPath<Material>(parameters.trailMaterialPath);
                    if (trailMaterial != null)
                        renderer.trailMaterial = trailMaterial;
                    else
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPParticleErrorCodes.MaterialNotFound,
                            $"Trail material not found at: {parameters.trailMaterialPath}"));
                }

                if (parameters.normalDirection > float.MinValue) renderer.normalDirection = parameters.normalDirection;
                if (parameters.sortingLayerID > int.MinValue) renderer.sortingLayerID = parameters.sortingLayerID;
                if (parameters.sortingOrder > int.MinValue) renderer.sortingOrder = parameters.sortingOrder;
                if (parameters.lengthScale > float.MinValue) renderer.lengthScale = parameters.lengthScale;
                if (parameters.velocityScale > float.MinValue) renderer.velocityScale = parameters.velocityScale;

                EditorUtility.SetDirty(renderer);

                return Task.FromResult(SuccessResponse(request.id, new ParticleSystemResult
                {
                    success = true,
                    message = "Renderer module updated successfully",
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
    /// Handler for setting trails module properties
    /// </summary>
    public class SetParticleTrailsModuleHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_particle_trails_module";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<SetParticleTrailsModuleParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                var ps = FindParticleSystem(parameters.instanceId, request.id, out var errorResponse);
                if (ps == null) return Task.FromResult(errorResponse);

                Undo.RecordObject(ps, "MCP Set Particle Trails Module");

                var trails = ps.trails;

                if (parameters.enabled >= 0) trails.enabled = parameters.enabled == 1;

                if (!string.IsNullOrEmpty(parameters.mode))
                {
                    if (Enum.TryParse<ParticleSystemTrailMode>(parameters.mode, true, out var mode))
                        trails.mode = mode;
                }

                if (parameters.ratio > float.MinValue) trails.ratio = parameters.ratio;
                if (parameters.lifetime != null) trails.lifetime = parameters.lifetime.ToMinMaxCurve();
                if (parameters.minVertexDistance > float.MinValue) trails.minVertexDistance = parameters.minVertexDistance;

                if (!string.IsNullOrEmpty(parameters.textureMode))
                {
                    if (Enum.TryParse<ParticleSystemTrailTextureMode>(parameters.textureMode, true, out var textureMode))
                        trails.textureMode = textureMode;
                }

                if (parameters.worldSpace >= 0) trails.worldSpace = parameters.worldSpace == 1;
                if (parameters.dieWithParticles >= 0) trails.dieWithParticles = parameters.dieWithParticles == 1;
                if (parameters.sizeAffectsWidth >= 0) trails.sizeAffectsWidth = parameters.sizeAffectsWidth == 1;
                if (parameters.sizeAffectsLifetime >= 0) trails.sizeAffectsLifetime = parameters.sizeAffectsLifetime == 1;
                if (parameters.inheritParticleColor >= 0) trails.inheritParticleColor = parameters.inheritParticleColor == 1;

                if (parameters.colorOverLifetime != null)
                    trails.colorOverLifetime = parameters.colorOverLifetime.ToMinMaxGradient();
                if (parameters.widthOverTrail != null)
                    trails.widthOverTrail = parameters.widthOverTrail.ToMinMaxCurve();
                if (parameters.colorOverTrail != null)
                    trails.colorOverTrail = parameters.colorOverTrail.ToMinMaxGradient();

                EditorUtility.SetDirty(ps);

                return Task.FromResult(SuccessResponse(request.id, new ParticleSystemResult
                {
                    success = true,
                    message = "Trails module updated successfully",
                    instanceId = parameters.instanceId
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private ParticleSystem FindParticleSystem(string instanceIdStr, string requestId, out MCPResponse errorResponse)
        {
            errorResponse = null;

            if (!int.TryParse(instanceIdStr, out int instanceId))
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.InvalidParameters, "Invalid instanceId format");
                return null;
            }

            var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
            if (obj == null)
            {
                errorResponse = ErrorResponse(requestId, MCPErrorCodes.GameObjectNotFound,
                    $"GameObject not found with instanceId: {instanceId}");
                return null;
            }

            var ps = obj.GetComponent<ParticleSystem>();
            if (ps == null)
            {
                errorResponse = ErrorResponse(requestId, MCPParticleErrorCodes.ParticleSystemNotFound,
                    "GameObject does not have a ParticleSystem component");
                return null;
            }

            return ps;
        }
    }

    // ── Shared helpers for all particle module handlers ───────────────────────

    internal static class ParticleSystemModuleHelpers
    {
        /// <summary>
        /// JsonUtility cannot deserialize JSON booleans into C# int fields —
        /// it silently leaves the field at its sentinel value (-1), which makes
        /// every "if (parameters.enabled >= 0)" guard fail. Pre-processing the
        /// raw JSON string to substitute true/false → 1/0 fixes this before
        /// JsonUtility ever sees the payload.
        /// </summary>
        internal static string FixBoolAsInt(string json, string fieldName)
        {
            if (string.IsNullOrEmpty(json)) return json;
            json = json.Replace($"\"{fieldName}\": true",  $"\"{fieldName}\":1");
            json = json.Replace($"\"{fieldName}\":true",   $"\"{fieldName}\":1");
            json = json.Replace($"\"{fieldName}\": false", $"\"{fieldName}\":0");
            json = json.Replace($"\"{fieldName}\":false",  $"\"{fieldName}\":0");
            return json;
        }

        /// <summary>
        /// Writes a MinMaxCurve constant value through SerializedObject so that
        /// the scene-view particle simulation — which reads from the serialized
        /// state each tick — picks up the change immediately. Direct property
        /// writes (ps.main.startLifetime = …) update the runtime component but
        /// are silently overwritten by the preview simulation's per-tick restore.
        /// </summary>
        internal static void ApplySOConstant(SerializedObject so, string path, float value)
        {
            var modeP = so.FindProperty(path + ".minMaxState");
            if (modeP != null) modeP.intValue = 0; // Constant mode
            var scalarP = so.FindProperty(path + ".scalar");
            if (scalarP != null) scalarP.floatValue = value;
        }

        /// <summary>
        /// Stops and replays the particle system (edit-mode only) so that the
        /// simulation restarts with the newly serialized configuration, then
        /// repaints all scene views to show the result immediately.
        /// </summary>
        internal static void RestartAndRepaint(ParticleSystem ps)
        {
            if (!Application.isPlaying)
            {
                ps.Stop(true);
                ps.Clear(true);
                ps.Play(true);
            }
            SceneView.RepaintAll();
        }
    }
}
