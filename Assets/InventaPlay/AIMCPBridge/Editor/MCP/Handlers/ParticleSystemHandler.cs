using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for getting particle system information
    /// </summary>
    public class GetParticleSystemHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_particle_system";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<GetParticleSystemParams>(request.parameters);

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

                var ps = obj.GetComponent<ParticleSystem>();
                if (ps == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPParticleErrorCodes.ParticleSystemNotFound,
                        "GameObject does not have a ParticleSystem component"));
                }

                var result = BuildParticleSystemInfo(ps, parameters.includeModules);
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private ParticleSystemInfo BuildParticleSystemInfo(ParticleSystem ps, List<string> includeModules)
        {
            bool includeAll = includeModules == null || includeModules.Count == 0;

            var info = new ParticleSystemInfo
            {
                instanceId = ps.gameObject.GetInstanceID().ToString(),
                gameObjectName = ps.gameObject.name,
                isPlaying = ps.isPlaying,
                isPaused = ps.isPaused,
                isStopped = ps.isStopped,
                isEmitting = ps.isEmitting,
                particleCount = ps.particleCount,
                time = ps.time
            };

            // Always include main module
            info.mainModule = BuildMainModuleInfo(ps.main);

            // Conditionally include other modules
            if (includeAll || ContainsIgnoreCase(includeModules, "emission"))
                info.emissionModule = BuildEmissionModuleInfo(ps.emission);

            if (includeAll || ContainsIgnoreCase(includeModules, "shape"))
                info.shapeModule = BuildShapeModuleInfo(ps.shape);

            if (includeAll || ContainsIgnoreCase(includeModules, "velocity"))
                info.velocityModule = BuildVelocityModuleInfo(ps.velocityOverLifetime);

            if (includeAll || ContainsIgnoreCase(includeModules, "color"))
                info.colorModule = BuildColorModuleInfo(ps.colorOverLifetime);

            if (includeAll || ContainsIgnoreCase(includeModules, "size"))
                info.sizeModule = BuildSizeModuleInfo(ps.sizeOverLifetime);

            if (includeAll || ContainsIgnoreCase(includeModules, "rotation"))
                info.rotationModule = BuildRotationModuleInfo(ps.rotationOverLifetime);

            if (includeAll || ContainsIgnoreCase(includeModules, "noise"))
                info.noiseModule = BuildNoiseModuleInfo(ps.noise);

            if (includeAll || ContainsIgnoreCase(includeModules, "collision"))
                info.collisionModule = BuildCollisionModuleInfo(ps.collision);

            if (includeAll || ContainsIgnoreCase(includeModules, "renderer"))
                info.rendererModule = BuildRendererModuleInfo(ps);

            if (includeAll || ContainsIgnoreCase(includeModules, "trails"))
                info.trailsModule = BuildTrailsModuleInfo(ps.trails);

            return info;
        }

        private bool ContainsIgnoreCase(List<string> list, string value)
        {
            if (list == null) return false;
            foreach (var item in list)
            {
                if (string.Equals(item, value, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private MainModuleInfo BuildMainModuleInfo(ParticleSystem.MainModule main)
        {
            return new MainModuleInfo
            {
                duration = main.duration,
                loop = main.loop,
                prewarm = main.prewarm,
                startDelay = new MinMaxCurveData(main.startDelay),
                startLifetime = new MinMaxCurveData(main.startLifetime),
                startSpeed = new MinMaxCurveData(main.startSpeed),
                startSize3D = main.startSize3D,
                startSize = new MinMaxCurveData(main.startSize),
                startSizeX = new MinMaxCurveData(main.startSizeX),
                startSizeY = new MinMaxCurveData(main.startSizeY),
                startSizeZ = new MinMaxCurveData(main.startSizeZ),
                startRotation3D = main.startRotation3D,
                startRotation = new MinMaxCurveData(main.startRotation),
                startRotationX = new MinMaxCurveData(main.startRotationX),
                startRotationY = new MinMaxCurveData(main.startRotationY),
                startRotationZ = new MinMaxCurveData(main.startRotationZ),
                flipRotation = main.flipRotation,
                startColor = new MinMaxGradientData(main.startColor),
                gravityModifier = new MinMaxCurveData(main.gravityModifier),
                simulationSpace = main.simulationSpace.ToString(),
                scalingMode = main.scalingMode.ToString(),
                playOnAwake = main.playOnAwake,
                maxParticles = main.maxParticles,
                emitterVelocityMode = main.emitterVelocityMode.ToString(),
                stopAction = main.stopAction.ToString(),
                cullingMode = main.cullingMode.ToString(),
                ringBufferMode = main.ringBufferMode.ToString()
            };
        }

        private EmissionModuleInfo BuildEmissionModuleInfo(ParticleSystem.EmissionModule emission)
        {
            var info = new EmissionModuleInfo
            {
                enabled = emission.enabled,
                rateOverTime = new MinMaxCurveData(emission.rateOverTime),
                rateOverDistance = new MinMaxCurveData(emission.rateOverDistance)
            };

            for (int i = 0; i < emission.burstCount; i++)
            {
                info.bursts.Add(new BurstData(emission.GetBurst(i)));
            }

            return info;
        }

        private ShapeModuleInfo BuildShapeModuleInfo(ParticleSystem.ShapeModule shape)
        {
            return new ShapeModuleInfo
            {
                enabled = shape.enabled,
                shapeType = shape.shapeType.ToString(),
                radius = shape.radius,
                radiusThickness = shape.radiusThickness,
                arc = shape.arc,
                arcMode = shape.arcMode.ToString(),
                arcSpread = shape.arcSpread,
                arcSpeed = new MinMaxCurveData(shape.arcSpeed),
                angle = shape.angle,
                length = shape.length,
                position = new Vector3Data(shape.position),
                rotation = new Vector3Data(shape.rotation),
                scale = new Vector3Data(shape.scale),
                alignToDirection = shape.alignToDirection,
                randomDirectionAmount = shape.randomDirectionAmount,
                sphericalDirectionAmount = shape.sphericalDirectionAmount,
                randomPositionAmount = shape.randomPositionAmount,
                meshShapeType = shape.meshShapeType.ToString(),
                texture = shape.texture != null ? AssetDatabase.GetAssetPath(shape.texture) : null,
                useMeshMaterialIndex = shape.useMeshMaterialIndex,
                meshMaterialIndex = shape.meshMaterialIndex,
                useMeshColors = shape.useMeshColors,
                normalOffset = shape.normalOffset,
                meshSpawnMode = shape.meshSpawnMode.ToString(),
                meshSpawnSpread = shape.meshSpawnSpread,
                meshSpawnSpeed = new MinMaxCurveData(shape.meshSpawnSpeed)
            };
        }

        private VelocityOverLifetimeModuleInfo BuildVelocityModuleInfo(ParticleSystem.VelocityOverLifetimeModule velocity)
        {
            return new VelocityOverLifetimeModuleInfo
            {
                enabled = velocity.enabled,
                x = new MinMaxCurveData(velocity.x),
                y = new MinMaxCurveData(velocity.y),
                z = new MinMaxCurveData(velocity.z),
                orbitalX = new MinMaxCurveData(velocity.orbitalX),
                orbitalY = new MinMaxCurveData(velocity.orbitalY),
                orbitalZ = new MinMaxCurveData(velocity.orbitalZ),
                orbitalOffsetX = new MinMaxCurveData(velocity.orbitalOffsetX),
                orbitalOffsetY = new MinMaxCurveData(velocity.orbitalOffsetY),
                orbitalOffsetZ = new MinMaxCurveData(velocity.orbitalOffsetZ),
                radial = new MinMaxCurveData(velocity.radial),
                speedModifier = new MinMaxCurveData(velocity.speedModifier),
                space = velocity.space.ToString()
            };
        }

        private ColorOverLifetimeModuleInfo BuildColorModuleInfo(ParticleSystem.ColorOverLifetimeModule color)
        {
            return new ColorOverLifetimeModuleInfo
            {
                enabled = color.enabled,
                color = new MinMaxGradientData(color.color)
            };
        }

        private SizeOverLifetimeModuleInfo BuildSizeModuleInfo(ParticleSystem.SizeOverLifetimeModule size)
        {
            return new SizeOverLifetimeModuleInfo
            {
                enabled = size.enabled,
                separateAxes = size.separateAxes,
                size = new MinMaxCurveData(size.size),
                x = new MinMaxCurveData(size.x),
                y = new MinMaxCurveData(size.y),
                z = new MinMaxCurveData(size.z)
            };
        }

        private RotationOverLifetimeModuleInfo BuildRotationModuleInfo(ParticleSystem.RotationOverLifetimeModule rotation)
        {
            return new RotationOverLifetimeModuleInfo
            {
                enabled = rotation.enabled,
                separateAxes = rotation.separateAxes,
                angularVelocity = new MinMaxCurveData(rotation.z), // z is the main rotation for 2D
                x = new MinMaxCurveData(rotation.x),
                y = new MinMaxCurveData(rotation.y),
                z = new MinMaxCurveData(rotation.z)
            };
        }

        private NoiseModuleInfo BuildNoiseModuleInfo(ParticleSystem.NoiseModule noise)
        {
            return new NoiseModuleInfo
            {
                enabled = noise.enabled,
                separateAxes = noise.separateAxes,
                strength = new MinMaxCurveData(noise.strength),
                strengthX = new MinMaxCurveData(noise.strengthX),
                strengthY = new MinMaxCurveData(noise.strengthY),
                strengthZ = new MinMaxCurveData(noise.strengthZ),
                frequency = noise.frequency,
                scrollSpeed = new MinMaxCurveData(noise.scrollSpeed),
                damping = noise.damping,
                octaveCount = noise.octaveCount,
                octaveMultiplier = noise.octaveMultiplier,
                octaveScale = noise.octaveScale,
                quality = noise.quality.ToString(),
                remapX = new MinMaxCurveData(noise.remapX),
                remapY = new MinMaxCurveData(noise.remapY),
                remapZ = new MinMaxCurveData(noise.remapZ),
                remapEnabled = noise.remapEnabled,
                positionAmount = new MinMaxCurveData(noise.positionAmount),
                rotationAmount = new MinMaxCurveData(noise.rotationAmount),
                sizeAmount = new MinMaxCurveData(noise.sizeAmount)
            };
        }

        private CollisionModuleInfo BuildCollisionModuleInfo(ParticleSystem.CollisionModule collision)
        {
            return new CollisionModuleInfo
            {
                enabled = collision.enabled,
                type = collision.type.ToString(),
                mode = collision.mode.ToString(),
                dampen = collision.dampen.constant,
                bounce = collision.bounce.constant,
                lifetimeLoss = collision.lifetimeLoss.constant,
                minKillSpeed = collision.minKillSpeed,
                maxKillSpeed = collision.maxKillSpeed,
                radiusScale = collision.radiusScale,
                quality = collision.quality.ToString(),
                sendCollisionMessages = collision.sendCollisionMessages,
                maxCollisionShapes = collision.maxCollisionShapes,
                enableDynamicColliders = collision.enableDynamicColliders,
                collidesWith = collision.collidesWith.value.ToString(),
                multiplyColliderForceByCollisionAngle = collision.multiplyColliderForceByCollisionAngle,
                multiplyColliderForceByParticleSpeed = collision.multiplyColliderForceByParticleSpeed,
                multiplyColliderForceByParticleSize = collision.multiplyColliderForceByParticleSize
            };
        }

        private RendererModuleInfo BuildRendererModuleInfo(ParticleSystem ps)
        {
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            if (renderer == null) return null;

            return new RendererModuleInfo
            {
                enabled = renderer.enabled,
                renderMode = renderer.renderMode.ToString(),
                sortMode = renderer.sortMode.ToString(),
                sortingFudge = renderer.sortingFudge,
                minParticleSize = renderer.minParticleSize,
                maxParticleSize = renderer.maxParticleSize,
                alignment = renderer.alignment.ToString(),
                flip = renderer.flip != Vector3.zero,
                pivot = new Vector3Data(renderer.pivot),
                allowRoll = renderer.allowRoll,
                maskInteraction = renderer.maskInteraction.ToString(),
                materialPath = renderer.sharedMaterial != null ? AssetDatabase.GetAssetPath(renderer.sharedMaterial) : null,
                materialName = renderer.sharedMaterial != null ? renderer.sharedMaterial.name : null,
                trailMaterialPath = renderer.trailMaterial != null ? AssetDatabase.GetAssetPath(renderer.trailMaterial) : null,
                trailMaterialName = renderer.trailMaterial != null ? renderer.trailMaterial.name : null,
                normalDirection = renderer.normalDirection,
                shadowBias = renderer.shadowBias,
                sortingLayerID = renderer.sortingLayerID,
                sortingOrder = renderer.sortingOrder,
                lengthScale = renderer.lengthScale,
                velocityScale = renderer.velocityScale,
                cameraVelocityScale = renderer.cameraVelocityScale
            };
        }

        private TrailsModuleInfo BuildTrailsModuleInfo(ParticleSystem.TrailModule trails)
        {
            return new TrailsModuleInfo
            {
                enabled = trails.enabled,
                mode = trails.mode.ToString(),
                ratio = trails.ratio,
                lifetime = new MinMaxCurveData(trails.lifetime),
                minVertexDistance = trails.minVertexDistance,
                textureMode = trails.textureMode.ToString(),
                worldSpace = trails.worldSpace,
                dieWithParticles = trails.dieWithParticles,
                sizeAffectsWidth = trails.sizeAffectsWidth,
                sizeAffectsLifetime = trails.sizeAffectsLifetime,
                inheritParticleColor = trails.inheritParticleColor,
                colorOverLifetime = new MinMaxGradientData(trails.colorOverLifetime),
                widthOverTrail = new MinMaxCurveData(trails.widthOverTrail),
                colorOverTrail = new MinMaxGradientData(trails.colorOverTrail),
                generateLightingData = trails.generateLightingData,
                shadowBias = (int)trails.shadowBias,
                splitSubEmitterRibbons = trails.splitSubEmitterRibbons,
                ribbonCount = trails.ribbonCount,
                attachRibbonsToTransform = trails.attachRibbonsToTransform
            };
        }
    }

    /// <summary>
    /// Handler for finding particle systems in scene
    /// </summary>
    public class FindParticleSystemsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "find_particle_systems";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<FindParticleSystemsParams>(request.parameters);

                var allParticleSystems = Resources.FindObjectsOfTypeAll<ParticleSystem>();
                var result = new FindParticleSystemsResult();
                int count = 0;

                foreach (var ps in allParticleSystems)
                {
                    // Skip prefabs and assets
                    if (!ps.gameObject.scene.IsValid()) continue;

                    // Skip inactive if not requested
                    if (!parameters.includeInactive && !ps.gameObject.activeInHierarchy) continue;

                    // Filter by name
                    if (!string.IsNullOrEmpty(parameters.name))
                    {
                        if (!MatchesWildcard(ps.gameObject.name, parameters.name))
                            continue;
                    }

                    // Filter by tag
                    if (!string.IsNullOrEmpty(parameters.tag))
                    {
                        if (!ps.gameObject.CompareTag(parameters.tag))
                            continue;
                    }

                    // Check limit
                    if (count >= parameters.limit) break;

                    var main = ps.main;
                    result.particleSystems.Add(new ParticleSystemSummary
                    {
                        instanceId = ps.gameObject.GetInstanceID().ToString(),
                        gameObjectName = ps.gameObject.name,
                        isPlaying = ps.isPlaying,
                        particleCount = ps.particleCount,
                        maxParticles = main.maxParticles,
                        loop = main.loop,
                        duration = main.duration
                    });
                    count++;
                }

                result.totalFound = count;
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private bool MatchesWildcard(string text, string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) return true;
            if (pattern == "*") return true;

            // Convert wildcard pattern to regex
            string regexPattern = "^" + Regex.Escape(pattern)
                .Replace("\\*", ".*")
                .Replace("\\?", ".") + "$";

            return Regex.IsMatch(text, regexPattern, RegexOptions.IgnoreCase);
        }
    }

    /// <summary>
    /// Handler for adding particle system component to a GameObject
    /// </summary>
    public class AddParticleSystemHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "add_particle_system";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<AddParticleSystemParams>(request.parameters);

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

                // Check if already has ParticleSystem
                if (obj.GetComponent<ParticleSystem>() != null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "GameObject already has a ParticleSystem component"));
                }

                Undo.RecordObject(obj, "MCP Add Particle System");

                var ps = obj.AddComponent<ParticleSystem>();

                EditorUtility.SetDirty(obj);

                return Task.FromResult(SuccessResponse(request.id, new ParticleSystemResult
                {
                    success = true,
                    message = $"ParticleSystem added to {obj.name}",
                    instanceId = obj.GetInstanceID().ToString()
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>
    /// Handler for analyzing particle system performance and best practices
    /// </summary>
    public class AnalyzeParticleSystemHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "analyze_particle_system";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<AnalyzeParticleSystemParams>(request.parameters);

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

                var ps = obj.GetComponent<ParticleSystem>();
                if (ps == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPParticleErrorCodes.ParticleSystemNotFound,
                        "GameObject does not have a ParticleSystem component"));
                }

                var result = AnalyzeParticleSystem(ps, parameters.analysisTypes);
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private ParticleSystemAnalysisResult AnalyzeParticleSystem(ParticleSystem ps, List<string> analysisTypes)
        {
            bool analyzeAll = analysisTypes == null || analysisTypes.Count == 0;
            var result = new ParticleSystemAnalysisResult();

            var main = ps.main;
            var renderer = ps.GetComponent<ParticleSystemRenderer>();

            // Build metrics
            result.metrics = new ParticleSystemMetrics
            {
                maxParticles = main.maxParticles,
                hasCollision = ps.collision.enabled,
                hasTrails = ps.trails.enabled,
                hasNoise = ps.noise.enabled,
                subEmitterCount = ps.subEmitters.subEmittersCount,
                renderMode = renderer != null ? renderer.renderMode.ToString() : "Unknown"
            };

            // Estimate vertex/triangle count
            if (renderer != null)
            {
                int particlesPerVertex = renderer.renderMode == ParticleSystemRenderMode.Mesh ? 100 : 4;
                result.metrics.estimatedVertices = main.maxParticles * particlesPerVertex;
                result.metrics.estimatedTriangles = main.maxParticles * (particlesPerVertex / 2);
            }

            // Performance rating
            int performanceScore = 0;
            if (main.maxParticles > 10000) performanceScore += 3;
            else if (main.maxParticles > 1000) performanceScore += 1;

            if (ps.collision.enabled) performanceScore += 2;
            if (ps.trails.enabled) performanceScore += 1;
            if (ps.noise.enabled) performanceScore += 1;
            if (renderer != null && renderer.renderMode == ParticleSystemRenderMode.Mesh) performanceScore += 1;

            result.metrics.performanceRating = performanceScore <= 2 ? "Low" : performanceScore <= 4 ? "Medium" : "High";

            // Analyze issues
            if (analyzeAll || ContainsIgnoreCase(analysisTypes, "performance"))
            {
                AnalyzePerformance(ps, result);
            }

            if (analyzeAll || ContainsIgnoreCase(analysisTypes, "bestPractices"))
            {
                AnalyzeBestPractices(ps, result);
            }

            // Build summary
            result.summary = $"Particle System '{ps.gameObject.name}': " +
                $"{result.issues.Count} issues, {result.suggestions.Count} suggestions. " +
                $"Performance impact: {result.metrics.performanceRating}";

            return result;
        }

        private void AnalyzePerformance(ParticleSystem ps, ParticleSystemAnalysisResult result)
        {
            var main = ps.main;

            if (main.maxParticles > 10000)
            {
                result.issues.Add(new ParticleSystemIssue
                {
                    severity = "Warning",
                    category = "Performance",
                    message = $"High max particle count ({main.maxParticles})",
                    suggestion = "Consider reducing max particles or using LOD system"
                });
            }

            if (ps.collision.enabled && ps.collision.quality == ParticleSystemCollisionQuality.High)
            {
                result.issues.Add(new ParticleSystemIssue
                {
                    severity = "Warning",
                    category = "Performance",
                    message = "High quality collision enabled",
                    suggestion = "Consider using Medium or Low quality collision"
                });
            }

            if (ps.trails.enabled && main.maxParticles > 500)
            {
                result.issues.Add(new ParticleSystemIssue
                {
                    severity = "Info",
                    category = "Performance",
                    message = "Trails enabled with many particles",
                    suggestion = "Trails can be expensive with many particles"
                });
            }
        }

        private void AnalyzeBestPractices(ParticleSystem ps, ParticleSystemAnalysisResult result)
        {
            var main = ps.main;

            if (!main.loop && main.duration < 0.1f)
            {
                result.issues.Add(new ParticleSystemIssue
                {
                    severity = "Info",
                    category = "BestPractices",
                    message = "Very short non-looping duration",
                    suggestion = "Consider if this is intentional for burst effects"
                });
            }

            if (main.simulationSpace == ParticleSystemSimulationSpace.World && ps.transform.parent != null)
            {
                result.suggestions.Add(new ParticleSystemSuggestion
                {
                    type = "BestPractice",
                    title = "Consider Local Space",
                    description = "Particle system uses World space but has a parent transform",
                    impact = "May cause unexpected behavior when parent moves"
                });
            }

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            if (renderer != null && renderer.sharedMaterial == null)
            {
                result.issues.Add(new ParticleSystemIssue
                {
                    severity = "Error",
                    category = "BestPractices",
                    message = "No material assigned to particle renderer",
                    suggestion = "Assign a material for particles to render correctly"
                });
            }
        }

        private bool ContainsIgnoreCase(List<string> list, string value)
        {
            if (list == null) return false;
            foreach (var item in list)
            {
                if (string.Equals(item, value, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Handler for getting particle system runtime state (Play Mode only)
    /// </summary>
    public class GetParticleSystemRuntimeHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_particle_system_runtime";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                if (!Application.isPlaying)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPParticleErrorCodes.PlayModeRequired,
                        "This command requires Play Mode to be active"));
                }

                var parameters = ParseParameters<GetParticleSystemRuntimeParams>(request.parameters);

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

                var ps = obj.GetComponent<ParticleSystem>();
                if (ps == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPParticleErrorCodes.ParticleSystemNotFound,
                        "GameObject does not have a ParticleSystem component"));
                }

                var result = new ParticleSystemRuntimeState
                {
                    instanceId = parameters.instanceId,
                    isPlaying = ps.isPlaying,
                    isPaused = ps.isPaused,
                    isStopped = ps.isStopped,
                    isEmitting = ps.isEmitting,
                    particleCount = ps.particleCount,
                    aliveParticleCount = ps.particleCount,
                    time = ps.time,
                    playbackSpeed = ps.main.simulationSpeed
                };

                // Optionally include particle data
                if (parameters.includeParticleData && ps.particleCount > 0)
                {
                    result.particles = new List<ParticleData>();
                    var particles = new ParticleSystem.Particle[ps.particleCount];
                    int count = ps.GetParticles(particles);

                    // Limit to first 100 particles to avoid huge payloads
                    int limit = Mathf.Min(count, 100);
                    for (int i = 0; i < limit; i++)
                    {
                        result.particles.Add(new ParticleData
                        {
                            position = new Vector3Data(particles[i].position),
                            velocity = new Vector3Data(particles[i].velocity),
                            remainingLifetime = particles[i].remainingLifetime,
                            startLifetime = particles[i].startLifetime,
                            currentSize = particles[i].GetCurrentSize(ps),
                            color = new ColorData(particles[i].GetCurrentColor(ps))
                        });
                    }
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
