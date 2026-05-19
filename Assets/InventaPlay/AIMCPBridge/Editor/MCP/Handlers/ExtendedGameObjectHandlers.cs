using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    // ═══════════════════════════════════════════════════════════════════════════
    // INVOKE METHOD HANDLER
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Handler for invoke_method command - invokes public methods on components
    /// This is the MOST CRITICAL handler for game-specific functionality!
    /// Games can expose their own API through MonoBehaviour methods.
    /// </summary>
    public class InvokeMethodHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "invoke_method";

        [Serializable]
        private class InvokeMethodParams
        {
            public string instanceId;
            public string componentType;
            public string methodName;
            public List<string> parameters = new List<string>();
        }

        [Serializable]
        private class InvokeMethodResult
        {
            public bool success = true;
            public string methodName;
            public string returnType;
            public string returnValue;
            public string message;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<InvokeMethodParams>(request.parameters);

            // Validate required parameters
            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            if (string.IsNullOrEmpty(parameters.componentType))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "componentType is required"));
            }

            if (string.IsNullOrEmpty(parameters.methodName))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "methodName is required"));
            }

            // Find the GameObject
            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound,
                    $"GameObject with instance ID '{parameters.instanceId}' not found"));
            }

            // Find the component
            Component targetComponent = null;
            foreach (var component in go.GetComponents<Component>())
            {
                if (component != null && MCPHandlerUtilities.ComponentTypeMatches(component.GetType(), parameters.componentType))
                {
                    targetComponent = component;
                    break;
                }
            }

            if (targetComponent == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ComponentNotFound,
                    $"Component '{parameters.componentType}' not found on GameObject"));
            }

            try
            {
                // Find the method
                var type = targetComponent.GetType();
                var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance);

                MethodInfo targetMethod = null;
                foreach (var method in methods)
                {
                    if (method.Name.Equals(parameters.methodName, StringComparison.OrdinalIgnoreCase))
                    {
                        // Check if parameter count matches
                        var methodParams = method.GetParameters();
                        if (methodParams.Length == parameters.parameters.Count)
                        {
                            targetMethod = method;
                            break;
                        }
                        // Also allow methods with no params if no params provided
                        if (methodParams.Length == 0 && parameters.parameters.Count == 0)
                        {
                            targetMethod = method;
                            break;
                        }
                    }
                }

                if (targetMethod == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.PropertyNotFound,
                        $"Method '{parameters.methodName}' with {parameters.parameters.Count} parameters not found on component '{parameters.componentType}'"));
                }

                // Convert parameters to the correct types
                var methodParameters = targetMethod.GetParameters();
                object[] convertedParams = new object[methodParameters.Length];

                for (int i = 0; i < methodParameters.Length; i++)
                {
                    string paramValue = i < parameters.parameters.Count ? parameters.parameters[i] : null;
                    Type paramType = methodParameters[i].ParameterType;

                    try
                    {
                        convertedParams[i] = ConvertParameterValue(paramValue, paramType);
                    }
                    catch (Exception ex)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InvalidParameters,
                            $"Failed to convert parameter {i} ('{methodParameters[i].Name}') to type {paramType.Name}: {ex.Message}"));
                    }
                }

                // Record for undo if this is a modification operation
                Undo.RecordObject(targetComponent, $"MCP Invoke {parameters.methodName}");

                // Invoke the method
                object result = targetMethod.Invoke(targetComponent, convertedParams);

                // Mark as dirty if we might have modified something
                EditorUtility.SetDirty(targetComponent);

                // Build result
                var invokeResult = new InvokeMethodResult
                {
                    success = true,
                    methodName = targetMethod.Name,
                    returnType = targetMethod.ReturnType.Name,
                    returnValue = FormatReturnValue(result),
                    message = $"Method '{parameters.methodName}' invoked successfully"
                };

                return Task.FromResult(SuccessResponse(request.id, invokeResult));
            }
            catch (TargetInvocationException ex)
            {
                // The actual exception is wrapped in TargetInvocationException
                var innerEx = ex.InnerException ?? ex;
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Method execution failed: {innerEx.Message}"));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to invoke method: {ex.Message}"));
            }
        }

        private object ConvertParameterValue(string value, Type targetType)
        {
            if (value == null)
            {
                if (targetType.IsValueType)
                    return Activator.CreateInstance(targetType);
                return null;
            }

            // Handle common Unity types
            if (targetType == typeof(int))
                return int.Parse(value);
            if (targetType == typeof(float))
                return float.Parse(value);
            if (targetType == typeof(double))
                return double.Parse(value);
            if (targetType == typeof(bool))
                return bool.Parse(value);
            if (targetType == typeof(string))
                return value;
            if (targetType == typeof(Vector3))
                return MCPHandlerUtilities.ParseVector3(value);
            if (targetType == typeof(Vector2))
                return MCPHandlerUtilities.ParseVector2(value);
            if (targetType == typeof(Color))
                return MCPHandlerUtilities.ParseColor(value);
            if (targetType.IsEnum)
                return Enum.Parse(targetType, value);

            // Try to resolve as instanceId for Unity objects
            if (typeof(UnityEngine.Object).IsAssignableFrom(targetType))
            {
                if (int.TryParse(value, out int instanceId))
                {
                    var obj = EditorUtility.InstanceIDToObject(instanceId);
                    if (obj != null && targetType.IsAssignableFrom(obj.GetType()))
                        return obj;
                }
                // Try as asset path
                var asset = AssetDatabase.LoadAssetAtPath(value, targetType);
                if (asset != null)
                    return asset;
            }

            // Fallback to Convert.ChangeType
            return Convert.ChangeType(value, targetType);
        }

        private string FormatReturnValue(object result)
        {
            if (result == null)
                return "null";

            if (result is Vector3 v3)
                return $"({v3.x:F3}, {v3.y:F3}, {v3.z:F3})";
            if (result is Vector2 v2)
                return $"({v2.x:F3}, {v2.y:F3})";
            if (result is Color c)
                return $"RGBA({c.r:F3}, {c.g:F3}, {c.b:F3}, {c.a:F3})";
            if (result is UnityEngine.Object unityObj)
                return $"{unityObj.GetType().Name}:{unityObj.GetInstanceID()}";

            return result.ToString();
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // INSTANTIATE PREFAB HANDLER
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Handler for instantiate_prefab command - creates prefab instances in the scene
    /// </summary>
    public class InstantiatePrefabHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "instantiate_prefab";

        [Serializable]
        private class InstantiatePrefabParams
        {
            public string prefabPath;
            public string name;
            public string parentId;
            public Vector3Data position;
            public Vector3Data rotation;
            public Vector3Data scale;
        }

        [Serializable]
        private class InstantiatePrefabResult
        {
            public string instanceId;
            public string name;
            public string prefabPath;
            public string message;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<InstantiatePrefabParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.prefabPath))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "prefabPath is required"));
            }

            // Load the prefab
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(parameters.prefabPath);
            if (prefab == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.AssetNotFound,
                    $"Prefab not found at path: {parameters.prefabPath}"));
            }

            try
            {
                // Instantiate the prefab
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                Undo.RegisterCreatedObjectUndo(instance, "MCP Instantiate Prefab");

                // Set name if provided
                if (!string.IsNullOrEmpty(parameters.name))
                {
                    instance.name = parameters.name;
                }

                // Set parent if specified
                if (!string.IsNullOrEmpty(parameters.parentId))
                {
                    var parent = GameObjectHandler.FindGameObjectByInstanceId(parameters.parentId);
                    if (parent != null)
                    {
                        instance.transform.SetParent(parent.transform, false);
                    }
                }

                // JsonUtility instantiates Vector3Data fields to (0,0,0) even
                // when absent from JSON — test raw-JSON presence so missing
                // scale doesn't silently zero the prefab instance.
                string raw = request.parameters;

                if (JsonHasKey(raw, "position") && parameters.position != null)
                {
                    instance.transform.position = parameters.position.ToVector3();
                }

                if (JsonHasKey(raw, "rotation") && parameters.rotation != null)
                {
                    instance.transform.eulerAngles = parameters.rotation.ToVector3();
                }

                if (JsonHasKey(raw, "scale") && parameters.scale != null)
                {
                    instance.transform.localScale = parameters.scale.ToVector3();
                }

                EditorUtility.SetDirty(instance);

                return Task.FromResult(SuccessResponse(request.id, new InstantiatePrefabResult
                {
                    instanceId = instance.GetInstanceID().ToString(),
                    name = instance.name,
                    prefabPath = parameters.prefabPath,
                    message = "Prefab instantiated successfully"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to instantiate prefab: {ex.Message}"));
            }
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // DUPLICATE GAMEOBJECT HANDLER
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Handler for duplicate_gameobject command - duplicates a GameObject with all children and components
    /// </summary>
    public class DuplicateGameObjectHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "duplicate_gameobject";

        [Serializable]
        private class DuplicateParams
        {
            public string instanceId;
            public string newName;
            public string parentId;
            public Vector3Data positionOffset;
        }

        [Serializable]
        private class DuplicateResult
        {
            public string instanceId;
            public string name;
            public string originalInstanceId;
            public string message;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<DuplicateParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            var original = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (original == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound,
                    $"GameObject with instance ID '{parameters.instanceId}' not found"));
            }

            try
            {
                // Duplicate the object
                var duplicate = UnityEngine.Object.Instantiate(original);
                Undo.RegisterCreatedObjectUndo(duplicate, "MCP Duplicate GameObject");

                // Set name
                if (!string.IsNullOrEmpty(parameters.newName))
                {
                    duplicate.name = parameters.newName;
                }
                else
                {
                    // Remove "(Clone)" suffix and keep original name
                    duplicate.name = original.name;
                }

                // Set parent
                if (!string.IsNullOrEmpty(parameters.parentId))
                {
                    var parent = GameObjectHandler.FindGameObjectByInstanceId(parameters.parentId);
                    if (parent != null)
                    {
                        duplicate.transform.SetParent(parent.transform, true);
                    }
                }
                else
                {
                    // Keep same parent as original
                    duplicate.transform.SetParent(original.transform.parent, true);
                }

                // Apply position offset
                if (parameters.positionOffset != null)
                {
                    duplicate.transform.position = original.transform.position + parameters.positionOffset.ToVector3();
                }

                EditorUtility.SetDirty(duplicate);

                return Task.FromResult(SuccessResponse(request.id, new DuplicateResult
                {
                    instanceId = duplicate.GetInstanceID().ToString(),
                    name = duplicate.name,
                    originalInstanceId = parameters.instanceId,
                    message = "GameObject duplicated successfully"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to duplicate GameObject: {ex.Message}"));
            }
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // PHYSICS SETTINGS HANDLERS
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Handler for get_physics_settings command - gets Unity physics settings
    /// </summary>
    public class GetPhysicsSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_physics_settings";

        [Serializable]
        private class PhysicsSettingsResult
        {
            // 3D Physics
            public Vector3Data gravity;
            public float defaultSolverIterations;
            public float defaultSolverVelocityIterations;
            public float bounceThreshold;
            public float sleepThreshold;
            public float defaultContactOffset;
            public float defaultMaxAngularSpeed;
            public bool autoSimulation;
            public bool autoSyncTransforms;
            public bool reuseCollisionCallbacks;

            // 2D Physics
            public Vector2Data gravity2D;
            public float velocityIterations2D;
            public float positionIterations2D;
            public float velocityThreshold2D;
            public float maxLinearCorrection2D;
            public float maxAngularCorrection2D;
            public float maxTranslationSpeed2D;
            public float maxRotationSpeed2D;
            public float baumgarteScale2D;
            public float baumgarteTOIScale2D;
            public float timeToSleep2D;
            public float linearSleepTolerance2D;
            public float angularSleepTolerance2D;
            public bool autoSimulation2D;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var result = new PhysicsSettingsResult
                {
                    // 3D Physics settings
                    gravity = new Vector3Data(Physics.gravity),
                    defaultSolverIterations = Physics.defaultSolverIterations,
                    defaultSolverVelocityIterations = Physics.defaultSolverVelocityIterations,
                    bounceThreshold = Physics.bounceThreshold,
                    sleepThreshold = Physics.sleepThreshold,
                    defaultContactOffset = Physics.defaultContactOffset,
                    defaultMaxAngularSpeed = Physics.defaultMaxAngularSpeed,
                    autoSimulation = Physics.simulationMode != SimulationMode.Script,
                    autoSyncTransforms = Physics.autoSyncTransforms,
                    reuseCollisionCallbacks = Physics.reuseCollisionCallbacks,

                    // 2D Physics settings
                    gravity2D = new Vector2Data(Physics2D.gravity),
                    velocityIterations2D = Physics2D.velocityIterations,
                    positionIterations2D = Physics2D.positionIterations,
                    velocityThreshold2D = Physics2D.bounceThreshold,
                    maxLinearCorrection2D = Physics2D.maxLinearCorrection,
                    maxAngularCorrection2D = Physics2D.maxAngularCorrection,
                    maxTranslationSpeed2D = Physics2D.maxTranslationSpeed,
                    maxRotationSpeed2D = Physics2D.maxRotationSpeed,
                    baumgarteScale2D = Physics2D.baumgarteScale,
                    baumgarteTOIScale2D = Physics2D.baumgarteTOIScale,
                    timeToSleep2D = Physics2D.timeToSleep,
                    linearSleepTolerance2D = Physics2D.linearSleepTolerance,
                    angularSleepTolerance2D = Physics2D.angularSleepTolerance,
                    autoSimulation2D = Physics2D.simulationMode != SimulationMode2D.Script
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to get physics settings: {ex.Message}"));
            }
        }
    }

    /// <summary>
    /// Handler for set_physics_settings command - modifies Unity physics settings
    /// </summary>
    public class SetPhysicsSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_physics_settings";

        [Serializable]
        private class SetPhysicsParams
        {
            // 3D Physics (all optional)
            public Vector3Data gravity;
            public int defaultSolverIterations = -1;
            public int defaultSolverVelocityIterations = -1;
            public float bounceThreshold = -1;
            public float sleepThreshold = -1;
            public float defaultContactOffset = -1;
            public float defaultMaxAngularSpeed = -1;
            public bool? autoSimulation;
            public bool? autoSyncTransforms;

            // 2D Physics (all optional)
            public Vector2Data gravity2D;
            public int velocityIterations2D = -1;
            public int positionIterations2D = -1;
            public float velocityThreshold2D = -1;
            public bool? autoSimulation2D;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<SetPhysicsParams>(request.parameters);

            try
            {
                var changes = new List<string>();

                // 3D Physics settings
                if (parameters.gravity != null)
                {
                    Physics.gravity = parameters.gravity.ToVector3();
                    changes.Add("gravity");
                }

                if (parameters.defaultSolverIterations >= 0)
                {
                    Physics.defaultSolverIterations = parameters.defaultSolverIterations;
                    changes.Add("defaultSolverIterations");
                }

                if (parameters.defaultSolverVelocityIterations >= 0)
                {
                    Physics.defaultSolverVelocityIterations = parameters.defaultSolverVelocityIterations;
                    changes.Add("defaultSolverVelocityIterations");
                }

                if (parameters.bounceThreshold >= 0)
                {
                    Physics.bounceThreshold = parameters.bounceThreshold;
                    changes.Add("bounceThreshold");
                }

                if (parameters.sleepThreshold >= 0)
                {
                    Physics.sleepThreshold = parameters.sleepThreshold;
                    changes.Add("sleepThreshold");
                }

                if (parameters.defaultContactOffset >= 0)
                {
                    Physics.defaultContactOffset = parameters.defaultContactOffset;
                    changes.Add("defaultContactOffset");
                }

                if (parameters.defaultMaxAngularSpeed >= 0)
                {
                    Physics.defaultMaxAngularSpeed = parameters.defaultMaxAngularSpeed;
                    changes.Add("defaultMaxAngularSpeed");
                }

                if (parameters.autoSimulation.HasValue)
                {
                    Physics.simulationMode = parameters.autoSimulation.Value
                        ? SimulationMode.FixedUpdate
                        : SimulationMode.Script;
                    changes.Add("autoSimulation");
                }

                if (parameters.autoSyncTransforms.HasValue)
                {
                    Physics.autoSyncTransforms = parameters.autoSyncTransforms.Value;
                    changes.Add("autoSyncTransforms");
                }

                // 2D Physics settings
                if (parameters.gravity2D != null)
                {
                    Physics2D.gravity = parameters.gravity2D.ToVector2();
                    changes.Add("gravity2D");
                }

                if (parameters.velocityIterations2D >= 0)
                {
                    Physics2D.velocityIterations = parameters.velocityIterations2D;
                    changes.Add("velocityIterations2D");
                }

                if (parameters.positionIterations2D >= 0)
                {
                    Physics2D.positionIterations = parameters.positionIterations2D;
                    changes.Add("positionIterations2D");
                }

                if (parameters.velocityThreshold2D >= 0)
                {
                    Physics2D.bounceThreshold = parameters.velocityThreshold2D;
                    changes.Add("velocityThreshold2D");
                }

                if (parameters.autoSimulation2D.HasValue)
                {
                    Physics2D.simulationMode = parameters.autoSimulation2D.Value
                        ? SimulationMode2D.FixedUpdate
                        : SimulationMode2D.Script;
                    changes.Add("autoSimulation2D");
                }

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = changes.Count > 0
                        ? $"Physics settings updated: {string.Join(", ", changes)}"
                        : "No physics settings changed"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to set physics settings: {ex.Message}"));
            }
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // TIME SETTINGS HANDLERS
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Handler for get_time command - gets Unity time settings
    /// </summary>
    public class GetTimeHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_time";

        [Serializable]
        private class TimeSettingsResult
        {
            public float time;
            public float deltaTime;
            public float unscaledTime;
            public float unscaledDeltaTime;
            public float fixedTime;
            public float fixedDeltaTime;
            public float fixedUnscaledTime;
            public float fixedUnscaledDeltaTime;
            public float realtimeSinceStartup;
            public float timeSinceLevelLoad;
            public float timeScale;
            public float maximumDeltaTime;
            public float maximumParticleDeltaTime;
            public float smoothDeltaTime;
            public float captureDeltaTime;
            public int captureFramerate;
            public int frameCount;
            public int renderedFrameCount;
            public bool inFixedTimeStep;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var result = new TimeSettingsResult
                {
                    time = Time.time,
                    deltaTime = Time.deltaTime,
                    unscaledTime = Time.unscaledTime,
                    unscaledDeltaTime = Time.unscaledDeltaTime,
                    fixedTime = Time.fixedTime,
                    fixedDeltaTime = Time.fixedDeltaTime,
                    fixedUnscaledTime = Time.fixedUnscaledTime,
                    fixedUnscaledDeltaTime = Time.fixedUnscaledDeltaTime,
                    realtimeSinceStartup = Time.realtimeSinceStartup,
                    timeSinceLevelLoad = Time.timeSinceLevelLoad,
                    timeScale = Time.timeScale,
                    maximumDeltaTime = Time.maximumDeltaTime,
                    maximumParticleDeltaTime = Time.maximumParticleDeltaTime,
                    smoothDeltaTime = Time.smoothDeltaTime,
                    captureDeltaTime = Time.captureDeltaTime,
                    captureFramerate = Time.captureFramerate,
                    frameCount = Time.frameCount,
                    renderedFrameCount = Time.renderedFrameCount,
                    inFixedTimeStep = Time.inFixedTimeStep
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to get time settings: {ex.Message}"));
            }
        }
    }

    /// <summary>
    /// Handler for set_time command - modifies Unity time settings
    /// </summary>
    public class SetTimeHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_time";

        [Serializable]
        private class SetTimeParams
        {
            public float timeScale = -1;
            public float fixedDeltaTime = -1;
            public float maximumDeltaTime = -1;
            public float maximumParticleDeltaTime = -1;
            public float captureDeltaTime = -1;
            public int captureFramerate = -1;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<SetTimeParams>(request.parameters);

            try
            {
                var changes = new List<string>();

                if (parameters.timeScale >= 0)
                {
                    Time.timeScale = parameters.timeScale;
                    changes.Add("timeScale");
                }

                if (parameters.fixedDeltaTime > 0)
                {
                    Time.fixedDeltaTime = parameters.fixedDeltaTime;
                    changes.Add("fixedDeltaTime");
                }

                if (parameters.maximumDeltaTime > 0)
                {
                    Time.maximumDeltaTime = parameters.maximumDeltaTime;
                    changes.Add("maximumDeltaTime");
                }

                if (parameters.maximumParticleDeltaTime > 0)
                {
                    Time.maximumParticleDeltaTime = parameters.maximumParticleDeltaTime;
                    changes.Add("maximumParticleDeltaTime");
                }

                if (parameters.captureDeltaTime >= 0)
                {
                    Time.captureDeltaTime = parameters.captureDeltaTime;
                    changes.Add("captureDeltaTime");
                }

                if (parameters.captureFramerate >= 0)
                {
                    Time.captureFramerate = parameters.captureFramerate;
                    changes.Add("captureFramerate");
                }

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = changes.Count > 0
                        ? $"Time settings updated: {string.Join(", ", changes)}"
                        : "No time settings changed"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to set time settings: {ex.Message}"));
            }
        }
    }

}
