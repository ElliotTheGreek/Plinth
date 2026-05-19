using System;
using System.Collections.Generic;
using UnityEngine;

namespace InventaPlay.MCP
{
    // ==============================
    // Particle System Data Types
    // ==============================

    #region Core Value Types

    /// <summary>
    /// Serializable representation of Unity's MinMaxCurve
    /// Supports Constant, TwoConstants, Curve, and TwoCurves modes
    /// </summary>
    [Serializable]
    public class MinMaxCurveData
    {
        public string mode; // Constant, TwoConstants, Curve, TwoCurves
        public float constant;
        public float constantMin;
        public float constantMax;
        public AnimationCurveData curve;
        public AnimationCurveData curveMin;
        public AnimationCurveData curveMax;
        public float curveMultiplier = 1f;

        public MinMaxCurveData() { }

        public MinMaxCurveData(ParticleSystem.MinMaxCurve source)
        {
            mode = source.mode.ToString();
            constant = source.constant;
            constantMin = source.constantMin;
            constantMax = source.constantMax;
            curveMultiplier = source.curveMultiplier;

            if (source.mode == ParticleSystemCurveMode.Curve ||
                source.mode == ParticleSystemCurveMode.TwoCurves)
            {
                curve = new AnimationCurveData(source.curve);
            }

            if (source.mode == ParticleSystemCurveMode.TwoCurves)
            {
                curveMin = new AnimationCurveData(source.curveMin);
                curveMax = new AnimationCurveData(source.curveMax);
            }
        }

        public ParticleSystem.MinMaxCurve ToMinMaxCurve()
        {
            if (string.IsNullOrEmpty(mode) || mode.Equals("Constant", StringComparison.OrdinalIgnoreCase))
            {
                return new ParticleSystem.MinMaxCurve(constant);
            }

            if (mode.Equals("TwoConstants", StringComparison.OrdinalIgnoreCase))
            {
                return new ParticleSystem.MinMaxCurve(constantMin, constantMax);
            }

            if (mode.Equals("Curve", StringComparison.OrdinalIgnoreCase))
            {
                var animCurve = curve?.ToAnimationCurve() ?? AnimationCurve.Linear(0, 0, 1, 1);
                return new ParticleSystem.MinMaxCurve(curveMultiplier, animCurve);
            }

            if (mode.Equals("TwoCurves", StringComparison.OrdinalIgnoreCase))
            {
                var minCurve = curveMin?.ToAnimationCurve() ?? AnimationCurve.Linear(0, 0, 1, 0);
                var maxCurve = curveMax?.ToAnimationCurve() ?? AnimationCurve.Linear(0, 0, 1, 1);
                return new ParticleSystem.MinMaxCurve(curveMultiplier, minCurve, maxCurve);
            }

            return new ParticleSystem.MinMaxCurve(constant);
        }
    }

    /// <summary>
    /// Serializable representation of Unity's AnimationCurve
    /// </summary>
    [Serializable]
    public class AnimationCurveData
    {
        public List<CurveKeyframeData> keys = new List<CurveKeyframeData>();
        public string preWrapMode = "ClampForever";
        public string postWrapMode = "ClampForever";

        public AnimationCurveData() { }

        public AnimationCurveData(AnimationCurve source)
        {
            if (source == null) return;

            preWrapMode = source.preWrapMode.ToString();
            postWrapMode = source.postWrapMode.ToString();

            foreach (var key in source.keys)
            {
                keys.Add(new CurveKeyframeData(key));
            }
        }

        public AnimationCurve ToAnimationCurve()
        {
            var keyframes = new Keyframe[keys.Count];
            for (int i = 0; i < keys.Count; i++)
            {
                keyframes[i] = keys[i].ToKeyframe();
            }

            var curve = new AnimationCurve(keyframes);

            if (Enum.TryParse<WrapMode>(preWrapMode, out var pre))
                curve.preWrapMode = pre;
            if (Enum.TryParse<WrapMode>(postWrapMode, out var post))
                curve.postWrapMode = post;

            return curve;
        }
    }

    /// <summary>
    /// Serializable representation of Unity's Keyframe
    /// </summary>
    [Serializable]
    public class CurveKeyframeData
    {
        public float time;
        public float value;
        public float inTangent;
        public float outTangent;
        public float inWeight;
        public float outWeight;
        public string weightedMode = "None";

        public CurveKeyframeData() { }

        public CurveKeyframeData(Keyframe source)
        {
            time = source.time;
            value = source.value;
            inTangent = source.inTangent;
            outTangent = source.outTangent;
            inWeight = source.inWeight;
            outWeight = source.outWeight;
            weightedMode = source.weightedMode.ToString();
        }

        public Keyframe ToKeyframe()
        {
            var keyframe = new Keyframe(time, value, inTangent, outTangent, inWeight, outWeight);
            if (Enum.TryParse<WeightedMode>(weightedMode, out var mode))
                keyframe.weightedMode = mode;
            return keyframe;
        }
    }

    /// <summary>
    /// Serializable representation of Unity's MinMaxGradient
    /// Supports Color, TwoColors, Gradient, TwoGradients, and RandomColor modes
    /// </summary>
    [Serializable]
    public class MinMaxGradientData
    {
        public string mode; // Color, TwoColors, Gradient, TwoGradients, RandomColor
        public ColorData color;
        public ColorData colorMin;
        public ColorData colorMax;
        public GradientData gradient;
        public GradientData gradientMin;
        public GradientData gradientMax;

        public MinMaxGradientData() { }

        public MinMaxGradientData(ParticleSystem.MinMaxGradient source)
        {
            mode = source.mode.ToString();
            color = new ColorData(source.color);
            colorMin = new ColorData(source.colorMin);
            colorMax = new ColorData(source.colorMax);

            if (source.mode == ParticleSystemGradientMode.Gradient ||
                source.mode == ParticleSystemGradientMode.TwoGradients ||
                source.mode == ParticleSystemGradientMode.RandomColor)
            {
                gradient = new GradientData(source.gradient);
            }

            if (source.mode == ParticleSystemGradientMode.TwoGradients)
            {
                gradientMin = new GradientData(source.gradientMin);
                gradientMax = new GradientData(source.gradientMax);
            }
        }

        public ParticleSystem.MinMaxGradient ToMinMaxGradient()
        {
            if (string.IsNullOrEmpty(mode) || mode.Equals("Color", StringComparison.OrdinalIgnoreCase))
            {
                return new ParticleSystem.MinMaxGradient(color?.ToColor() ?? Color.white);
            }

            if (mode.Equals("TwoColors", StringComparison.OrdinalIgnoreCase))
            {
                return new ParticleSystem.MinMaxGradient(
                    colorMin?.ToColor() ?? Color.black,
                    colorMax?.ToColor() ?? Color.white);
            }

            if (mode.Equals("Gradient", StringComparison.OrdinalIgnoreCase))
            {
                return new ParticleSystem.MinMaxGradient(gradient?.ToGradient() ?? new Gradient());
            }

            if (mode.Equals("TwoGradients", StringComparison.OrdinalIgnoreCase))
            {
                return new ParticleSystem.MinMaxGradient(
                    gradientMin?.ToGradient() ?? new Gradient(),
                    gradientMax?.ToGradient() ?? new Gradient());
            }

            if (mode.Equals("RandomColor", StringComparison.OrdinalIgnoreCase))
            {
                return new ParticleSystem.MinMaxGradient(gradient?.ToGradient() ?? new Gradient());
            }

            return new ParticleSystem.MinMaxGradient(color?.ToColor() ?? Color.white);
        }
    }

    /// <summary>
    /// Serializable representation of Unity's Gradient
    /// </summary>
    [Serializable]
    public class GradientData
    {
        public List<GradientColorKeyData> colorKeys = new List<GradientColorKeyData>();
        public List<GradientAlphaKeyData> alphaKeys = new List<GradientAlphaKeyData>();
        public string mode = "Blend"; // Blend, Fixed

        public GradientData() { }

        public GradientData(Gradient source)
        {
            if (source == null) return;

            mode = source.mode.ToString();

            foreach (var key in source.colorKeys)
            {
                colorKeys.Add(new GradientColorKeyData
                {
                    time = key.time,
                    color = new ColorData(key.color)
                });
            }

            foreach (var key in source.alphaKeys)
            {
                alphaKeys.Add(new GradientAlphaKeyData
                {
                    time = key.time,
                    alpha = key.alpha
                });
            }
        }

        public Gradient ToGradient()
        {
            var gradient = new Gradient();

            var gColorKeys = new UnityEngine.GradientColorKey[colorKeys.Count];
            for (int i = 0; i < colorKeys.Count; i++)
            {
                gColorKeys[i] = new UnityEngine.GradientColorKey
                {
                    color = colorKeys[i].color?.ToColor() ?? Color.white,
                    time = colorKeys[i].time
                };
            }

            var gAlphaKeys = new UnityEngine.GradientAlphaKey[alphaKeys.Count];
            for (int i = 0; i < alphaKeys.Count; i++)
            {
                gAlphaKeys[i] = new UnityEngine.GradientAlphaKey
                {
                    alpha = alphaKeys[i].alpha,
                    time = alphaKeys[i].time
                };
            }

            gradient.SetKeys(gColorKeys, gAlphaKeys);

            if (Enum.TryParse<GradientMode>(mode, out var gradientMode))
                gradient.mode = gradientMode;

            return gradient;
        }
    }

    [Serializable]
    public class GradientColorKeyData
    {
        public float time;
        public ColorData color;
    }

    [Serializable]
    public class GradientAlphaKeyData
    {
        public float time;
        public float alpha;
    }

    #endregion

    #region Particle System Info Types

    /// <summary>
    /// Complete particle system information
    /// </summary>
    [Serializable]
    public class ParticleSystemInfo
    {
        public string instanceId;
        public string gameObjectName;
        public bool isPlaying;
        public bool isPaused;
        public bool isStopped;
        public bool isEmitting;
        public int particleCount;
        public float time;

        // Module information
        public MainModuleInfo mainModule;
        public EmissionModuleInfo emissionModule;
        public ShapeModuleInfo shapeModule;
        public VelocityOverLifetimeModuleInfo velocityModule;
        public ColorOverLifetimeModuleInfo colorModule;
        public SizeOverLifetimeModuleInfo sizeModule;
        public RotationOverLifetimeModuleInfo rotationModule;
        public NoiseModuleInfo noiseModule;
        public CollisionModuleInfo collisionModule;
        public RendererModuleInfo rendererModule;
        public TrailsModuleInfo trailsModule;
    }

    /// <summary>
    /// Main module information
    /// </summary>
    [Serializable]
    public class MainModuleInfo
    {
        public float duration;
        public bool loop;
        public bool prewarm;
        public MinMaxCurveData startDelay;
        public MinMaxCurveData startLifetime;
        public MinMaxCurveData startSpeed;
        public bool startSize3D;
        public MinMaxCurveData startSize;
        public MinMaxCurveData startSizeX;
        public MinMaxCurveData startSizeY;
        public MinMaxCurveData startSizeZ;
        public bool startRotation3D;
        public MinMaxCurveData startRotation;
        public MinMaxCurveData startRotationX;
        public MinMaxCurveData startRotationY;
        public MinMaxCurveData startRotationZ;
        public float flipRotation;
        public MinMaxGradientData startColor;
        public MinMaxCurveData gravityModifier;
        public string simulationSpace; // Local, World, Custom
        public string scalingMode; // Hierarchy, Local, Shape
        public bool playOnAwake;
        public int maxParticles;
        public string emitterVelocityMode; // Transform, Rigidbody
        public string stopAction; // None, Disable, Destroy, Callback
        public string cullingMode; // Automatic, PauseAndCatchup, Pause, AlwaysSimulate
        public string ringBufferMode; // Disabled, PauseUntilReplaced, LoopUntilReplaced
    }

    /// <summary>
    /// Emission module information
    /// </summary>
    [Serializable]
    public class EmissionModuleInfo
    {
        public bool enabled;
        public MinMaxCurveData rateOverTime;
        public MinMaxCurveData rateOverDistance;
        public List<BurstData> bursts = new List<BurstData>();
    }

    [Serializable]
    public class BurstData
    {
        public float time;
        public MinMaxCurveData count;
        public int cycleCount;
        public float repeatInterval;
        public float probability;

        public BurstData() { }

        public BurstData(ParticleSystem.Burst source)
        {
            time = source.time;
            count = new MinMaxCurveData(source.count);
            cycleCount = source.cycleCount;
            repeatInterval = source.repeatInterval;
            probability = source.probability;
        }

        public ParticleSystem.Burst ToBurst()
        {
            // Create burst with basic constructor, then set properties
            var burst = new ParticleSystem.Burst(time, (short)10);
            burst.count = count?.ToMinMaxCurve() ?? new ParticleSystem.MinMaxCurve(10);
            burst.cycleCount = cycleCount;
            burst.repeatInterval = repeatInterval;
            burst.probability = probability;
            return burst;
        }
    }

    /// <summary>
    /// Shape module information
    /// </summary>
    [Serializable]
    public class ShapeModuleInfo
    {
        public bool enabled;
        public string shapeType; // Sphere, Hemisphere, Cone, Box, Mesh, etc.
        public float radius;
        public float radiusThickness;
        public float arc;
        public string arcMode; // Random, Loop, PingPong, BurstSpread
        public float arcSpread;
        public MinMaxCurveData arcSpeed;
        public float angle;
        public float length;
        public Vector3Data position;
        public Vector3Data rotation;
        public Vector3Data scale;
        public bool alignToDirection;
        public float randomDirectionAmount;
        public float sphericalDirectionAmount;
        public float randomPositionAmount;
        public string meshShapeType; // Vertex, Edge, Triangle
        public string texture;
        public bool useMeshMaterialIndex;
        public int meshMaterialIndex;
        public bool useMeshColors;
        public float normalOffset;
        public string meshSpawnMode; // Random, Loop, PingPong, BurstSpread
        public float meshSpawnSpread;
        public MinMaxCurveData meshSpawnSpeed;
    }

    /// <summary>
    /// Velocity over lifetime module information
    /// </summary>
    [Serializable]
    public class VelocityOverLifetimeModuleInfo
    {
        public bool enabled;
        public MinMaxCurveData x;
        public MinMaxCurveData y;
        public MinMaxCurveData z;
        public MinMaxCurveData orbitalX;
        public MinMaxCurveData orbitalY;
        public MinMaxCurveData orbitalZ;
        public MinMaxCurveData orbitalOffsetX;
        public MinMaxCurveData orbitalOffsetY;
        public MinMaxCurveData orbitalOffsetZ;
        public MinMaxCurveData radial;
        public MinMaxCurveData speedModifier;
        public string space; // Local, World
    }

    /// <summary>
    /// Color over lifetime module information
    /// </summary>
    [Serializable]
    public class ColorOverLifetimeModuleInfo
    {
        public bool enabled;
        public MinMaxGradientData color;
    }

    /// <summary>
    /// Size over lifetime module information
    /// </summary>
    [Serializable]
    public class SizeOverLifetimeModuleInfo
    {
        public bool enabled;
        public bool separateAxes;
        public MinMaxCurveData size;
        public MinMaxCurveData x;
        public MinMaxCurveData y;
        public MinMaxCurveData z;
    }

    /// <summary>
    /// Rotation over lifetime module information
    /// </summary>
    [Serializable]
    public class RotationOverLifetimeModuleInfo
    {
        public bool enabled;
        public bool separateAxes;
        public MinMaxCurveData angularVelocity;
        public MinMaxCurveData x;
        public MinMaxCurveData y;
        public MinMaxCurveData z;
    }

    /// <summary>
    /// Noise module information
    /// </summary>
    [Serializable]
    public class NoiseModuleInfo
    {
        public bool enabled;
        public bool separateAxes;
        public MinMaxCurveData strength;
        public MinMaxCurveData strengthX;
        public MinMaxCurveData strengthY;
        public MinMaxCurveData strengthZ;
        public float frequency;
        public MinMaxCurveData scrollSpeed;
        public bool damping;
        public int octaveCount;
        public float octaveMultiplier;
        public float octaveScale;
        public string quality; // Low, Medium, High
        public MinMaxCurveData remapX;
        public MinMaxCurveData remapY;
        public MinMaxCurveData remapZ;
        public bool remapEnabled;
        public MinMaxCurveData positionAmount;
        public MinMaxCurveData rotationAmount;
        public MinMaxCurveData sizeAmount;
    }

    /// <summary>
    /// Collision module information
    /// </summary>
    [Serializable]
    public class CollisionModuleInfo
    {
        public bool enabled;
        public string type; // Planes, World
        public string mode; // 2D, 3D
        public float dampen;
        public float bounce;
        public float lifetimeLoss;
        public float minKillSpeed;
        public float maxKillSpeed;
        public float radiusScale;
        public string quality; // High, Medium, Low
        public bool sendCollisionMessages;
        public float maxCollisionShapes;
        public bool enableDynamicColliders;
        public string collidesWith; // Layer mask as string
        public bool multiplyColliderForceByCollisionAngle;
        public bool multiplyColliderForceByParticleSpeed;
        public bool multiplyColliderForceByParticleSize;
    }

    /// <summary>
    /// Renderer module information
    /// </summary>
    [Serializable]
    public class RendererModuleInfo
    {
        public bool enabled;
        public string renderMode; // Billboard, Stretch, HorizontalBillboard, etc.
        public string sortMode; // None, Distance, OldestInFront, YoungestInFront
        public float sortingFudge;
        public float minParticleSize;
        public float maxParticleSize;
        public string alignment; // View, World, Local, Facing, Velocity
        public bool flip;
        public Vector3Data pivot;
        public bool allowRoll;
        public string maskInteraction; // None, VisibleInsideMask, VisibleOutsideMask
        public string materialPath;
        public string materialName;
        public string trailMaterialPath;
        public string trailMaterialName;
        public float normalDirection;
        public float shadowBias;
        public int sortingLayerID;
        public int sortingOrder;
        public float lengthScale;
        public float velocityScale;
        public float cameraVelocityScale;
    }

    /// <summary>
    /// Trails module information
    /// </summary>
    [Serializable]
    public class TrailsModuleInfo
    {
        public bool enabled;
        public string mode; // PerParticle, Ribbon
        public float ratio;
        public MinMaxCurveData lifetime;
        public float minVertexDistance;
        public string textureMode; // Stretch, Tile, DistributePerSegment, RepeatPerSegment
        public bool worldSpace;
        public bool dieWithParticles;
        public bool sizeAffectsWidth;
        public bool sizeAffectsLifetime;
        public bool inheritParticleColor;
        public MinMaxGradientData colorOverLifetime;
        public MinMaxCurveData widthOverTrail;
        public MinMaxGradientData colorOverTrail;
        public bool generateLightingData;
        public int shadowBias;
        public bool splitSubEmitterRibbons;
        public int ribbonCount;
        public bool attachRibbonsToTransform;
    }

    #endregion

    #region Parameter Types

    /// <summary>
    /// Parameters for getting particle system information
    /// </summary>
    [Serializable]
    public class GetParticleSystemParams
    {
        public string instanceId;
        public List<string> includeModules = new List<string>(); // Empty = all modules
    }

    /// <summary>
    /// Parameters for finding particle systems in scene
    /// </summary>
    [Serializable]
    public class FindParticleSystemsParams
    {
        public string name; // Wildcard support
        public string tag;
        public bool includeInactive;
        public int limit = 100;
    }

    /// <summary>
    /// Parameters for adding particle system component
    /// </summary>
    [Serializable]
    public class AddParticleSystemParams
    {
        public string instanceId;
        public string preset; // Optional preset name
    }

    /// <summary>
    /// Parameters for getting particle system runtime state
    /// </summary>
    [Serializable]
    public class GetParticleSystemRuntimeParams
    {
        public string instanceId;
        public bool includeParticleData;
    }

    /// <summary>
    /// Parameters for analyzing particle system
    /// </summary>
    [Serializable]
    public class AnalyzeParticleSystemParams
    {
        public string instanceId;
        public List<string> analysisTypes = new List<string>(); // complexity, performance, bestPractices
    }

    /// <summary>
    /// Parameters for setting main module properties
    /// </summary>
    [Serializable]
    public class SetParticleMainModuleParams
    {
        public string instanceId;

        // Simple value shortcuts
        public float duration = -1;
        public int loop = -1; // -1 = no change, 0 = false, 1 = true
        public int prewarm = -1;
        public float startLifetimeConstant = -1;
        public float startSpeedConstant = -1;
        public float startSizeConstant = -1;
        public float gravityModifierConstant = float.MinValue;
        public int playOnAwake = -1;
        public int maxParticles = -1;

        // Full MinMaxCurve support
        public MinMaxCurveData startDelay;
        public MinMaxCurveData startLifetime;
        public MinMaxCurveData startSpeed;
        public int startSize3D = -1;
        public MinMaxCurveData startSize;
        public MinMaxCurveData startSizeX;
        public MinMaxCurveData startSizeY;
        public MinMaxCurveData startSizeZ;
        public int startRotation3D = -1;
        public MinMaxCurveData startRotation;
        public MinMaxCurveData startRotationX;
        public MinMaxCurveData startRotationY;
        public MinMaxCurveData startRotationZ;
        public float flipRotation = float.MinValue;
        public MinMaxGradientData startColor;
        public MinMaxCurveData gravityModifier;

        // Enum values
        public string simulationSpace;
        public string scalingMode;
        public string emitterVelocityMode;
        public string stopAction;
        public string cullingMode;
        public string ringBufferMode;
    }

    /// <summary>
    /// Parameters for setting emission module properties
    /// </summary>
    [Serializable]
    public class SetParticleEmissionModuleParams
    {
        public string instanceId;
        public int enabled = -1;
        public float rateOverTimeConstant = float.MinValue;
        public float rateOverDistanceConstant = float.MinValue;
        public MinMaxCurveData rateOverTime;
        public MinMaxCurveData rateOverDistance;
        public List<BurstData> bursts;
    }

    /// <summary>
    /// Parameters for setting shape module properties
    /// </summary>
    [Serializable]
    public class SetParticleShapeModuleParams
    {
        public string instanceId;
        public int enabled = -1;
        public string shapeType;
        public float radius = float.MinValue;
        public float radiusThickness = float.MinValue;
        public float arc = float.MinValue;
        public string arcMode;
        public float arcSpread = float.MinValue;
        public MinMaxCurveData arcSpeed;
        public float angle = float.MinValue;
        public float length = float.MinValue;
        public Vector3Data position;
        public Vector3Data rotation;
        public Vector3Data scale;
        public int alignToDirection = -1;
        public float randomDirectionAmount = float.MinValue;
        public float sphericalDirectionAmount = float.MinValue;
        public float randomPositionAmount = float.MinValue;
    }

    /// <summary>
    /// Parameters for setting velocity over lifetime module properties
    /// </summary>
    [Serializable]
    public class SetParticleVelocityModuleParams
    {
        public string instanceId;
        public int enabled = -1;
        public MinMaxCurveData x;
        public MinMaxCurveData y;
        public MinMaxCurveData z;
        public MinMaxCurveData orbitalX;
        public MinMaxCurveData orbitalY;
        public MinMaxCurveData orbitalZ;
        public MinMaxCurveData radial;
        public MinMaxCurveData speedModifier;
        public string space;
    }

    /// <summary>
    /// Parameters for setting color over lifetime module properties
    /// </summary>
    [Serializable]
    public class SetParticleColorModuleParams
    {
        public string instanceId;
        public int enabled = -1;
        public MinMaxGradientData color;
    }

    /// <summary>
    /// Parameters for setting size over lifetime module properties
    /// </summary>
    [Serializable]
    public class SetParticleSizeModuleParams
    {
        public string instanceId;
        public int enabled = -1;
        public int separateAxes = -1;
        public MinMaxCurveData size;
        public MinMaxCurveData x;
        public MinMaxCurveData y;
        public MinMaxCurveData z;
    }

    /// <summary>
    /// Parameters for setting rotation over lifetime module properties
    /// </summary>
    [Serializable]
    public class SetParticleRotationModuleParams
    {
        public string instanceId;
        public int enabled = -1;
        public int separateAxes = -1;
        public MinMaxCurveData angularVelocity;
        public MinMaxCurveData x;
        public MinMaxCurveData y;
        public MinMaxCurveData z;
    }

    /// <summary>
    /// Parameters for setting noise module properties
    /// </summary>
    [Serializable]
    public class SetParticleNoiseModuleParams
    {
        public string instanceId;
        public int enabled = -1;
        public int separateAxes = -1;
        public MinMaxCurveData strength;
        public MinMaxCurveData strengthX;
        public MinMaxCurveData strengthY;
        public MinMaxCurveData strengthZ;
        public float frequency = float.MinValue;
        public MinMaxCurveData scrollSpeed;
        public int damping = -1;
        public int octaveCount = -1;
        public float octaveMultiplier = float.MinValue;
        public float octaveScale = float.MinValue;
        public string quality;
    }

    /// <summary>
    /// Parameters for setting collision module properties
    /// </summary>
    [Serializable]
    public class SetParticleCollisionModuleParams
    {
        public string instanceId;
        public int enabled = -1;
        public string type;
        public string mode;
        public float dampen = float.MinValue;
        public float bounce = float.MinValue;
        public float lifetimeLoss = float.MinValue;
        public float minKillSpeed = float.MinValue;
        public float maxKillSpeed = float.MinValue;
        public float radiusScale = float.MinValue;
        public string quality;
        public int sendCollisionMessages = -1;
    }

    /// <summary>
    /// Parameters for setting renderer module properties
    /// </summary>
    [Serializable]
    public class SetParticleRendererModuleParams
    {
        public string instanceId;
        public string renderMode;
        public string sortMode;
        public float sortingFudge = float.MinValue;
        public float minParticleSize = float.MinValue;
        public float maxParticleSize = float.MinValue;
        public string alignment;
        public Vector3Data pivot;
        public string maskInteraction;
        public string materialPath;
        public string trailMaterialPath;
        public float normalDirection = float.MinValue;
        public int sortingLayerID = int.MinValue;
        public int sortingOrder = int.MinValue;
        public float lengthScale = float.MinValue;
        public float velocityScale = float.MinValue;
    }

    /// <summary>
    /// Parameters for setting trails module properties
    /// </summary>
    [Serializable]
    public class SetParticleTrailsModuleParams
    {
        public string instanceId;
        public int enabled = -1;
        public string mode;
        public float ratio = float.MinValue;
        public MinMaxCurveData lifetime;
        public float minVertexDistance = float.MinValue;
        public string textureMode;
        public int worldSpace = -1;
        public int dieWithParticles = -1;
        public int sizeAffectsWidth = -1;
        public int sizeAffectsLifetime = -1;
        public int inheritParticleColor = -1;
        public MinMaxGradientData colorOverLifetime;
        public MinMaxCurveData widthOverTrail;
        public MinMaxGradientData colorOverTrail;
    }

    /// <summary>
    /// Parameters for controlling particle system playback
    /// </summary>
    [Serializable]
    public class ControlParticleSystemParams
    {
        public string instanceId;
        public string action; // play, stop, pause, clear, restart
        public int withChildren = -1; // -1 = default (true), 0 = false, 1 = true
    }

    /// <summary>
    /// Parameters for emitting particles
    /// </summary>
    [Serializable]
    public class EmitParticlesParams
    {
        public string instanceId;
        public int count;
        public Vector3Data position;
        public Vector3Data velocity;
        public float startLifetime;
        public float startSize;
        public ColorData startColor;
    }

    #endregion

    #region Result Types

    /// <summary>
    /// Result when finding particle systems
    /// </summary>
    [Serializable]
    public class FindParticleSystemsResult
    {
        public List<ParticleSystemSummary> particleSystems = new List<ParticleSystemSummary>();
        public int totalFound;
    }

    /// <summary>
    /// Summary information for a particle system
    /// </summary>
    [Serializable]
    public class ParticleSystemSummary
    {
        public string instanceId;
        public string gameObjectName;
        public bool isPlaying;
        public int particleCount;
        public int maxParticles;
        public bool loop;
        public float duration;
    }

    /// <summary>
    /// Runtime state of particle system
    /// </summary>
    [Serializable]
    public class ParticleSystemRuntimeState
    {
        public string instanceId;
        public bool isPlaying;
        public bool isPaused;
        public bool isStopped;
        public bool isEmitting;
        public int particleCount;
        public int aliveParticleCount;
        public float time;
        public float playbackSpeed;
        public List<ParticleData> particles; // Optional, only if includeParticleData = true
    }

    /// <summary>
    /// Individual particle data
    /// </summary>
    [Serializable]
    public class ParticleData
    {
        public Vector3Data position;
        public Vector3Data velocity;
        public float remainingLifetime;
        public float startLifetime;
        public float currentSize;
        public ColorData color;
    }

    /// <summary>
    /// Analysis result for particle system
    /// </summary>
    [Serializable]
    public class ParticleSystemAnalysisResult
    {
        public string summary;
        public ParticleSystemMetrics metrics;
        public List<ParticleSystemIssue> issues = new List<ParticleSystemIssue>();
        public List<ParticleSystemSuggestion> suggestions = new List<ParticleSystemSuggestion>();
    }

    /// <summary>
    /// Performance metrics for particle system
    /// </summary>
    [Serializable]
    public class ParticleSystemMetrics
    {
        public int maxParticles;
        public int estimatedVertices;
        public int estimatedTriangles;
        public bool hasCollision;
        public bool hasTrails;
        public bool hasNoise;
        public int subEmitterCount;
        public string renderMode;
        public int textureCount;
        public string performanceRating; // Low, Medium, High
    }

    /// <summary>
    /// Issue found in particle system
    /// </summary>
    [Serializable]
    public class ParticleSystemIssue
    {
        public string severity; // Info, Warning, Error
        public string category;
        public string message;
        public string suggestion;
    }

    /// <summary>
    /// Suggestion for improving particle system
    /// </summary>
    [Serializable]
    public class ParticleSystemSuggestion
    {
        public string type;
        public string title;
        public string description;
        public string impact;
    }

    /// <summary>
    /// Generic success result for particle operations
    /// </summary>
    [Serializable]
    public class ParticleSystemResult
    {
        public bool success = true;
        public string message;
        public string instanceId;
    }

    #endregion

    #region Error Codes

    /// <summary>
    /// Error codes for particle system operations
    /// </summary>
    public static class MCPParticleErrorCodes
    {
        public const string ParticleSystemNotFound = "PARTICLE_SYSTEM_NOT_FOUND";
        public const string ModuleNotEnabled = "MODULE_NOT_ENABLED";
        public const string InvalidCurveMode = "INVALID_CURVE_MODE";
        public const string InvalidGradientMode = "INVALID_GRADIENT_MODE";
        public const string InvalidShapeType = "INVALID_SHAPE_TYPE";
        public const string InvalidSimulationSpace = "INVALID_SIMULATION_SPACE";
        public const string InvalidRenderMode = "INVALID_RENDER_MODE";
        public const string BurstIndexOutOfRange = "BURST_INDEX_OUT_OF_RANGE";
        public const string MaterialNotFound = "MATERIAL_NOT_FOUND";
        public const string PlayModeRequired = "PLAY_MODE_REQUIRED";
        public const string InvalidEmitCount = "INVALID_EMIT_COUNT";
    }

    #endregion
}
