using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for getting complete animator controller information
    /// </summary>
    public class GetAnimatorControllerHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_animator_controller";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<GetAnimatorControllerParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            // Find GameObject
            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, $"GameObject with instance ID '{parameters.instanceId}' not found"));
            }

            // Get Animator component
            var animator = go.GetComponent<Animator>();
            if (animator == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.AnimatorNotFound, "Animator component not found on GameObject"));
            }

            // Get AnimatorController asset
            var controller = animator.runtimeAnimatorController as AnimatorController;
            if (controller == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ControllerNotFound, "AnimatorController not found. RuntimeAnimatorController is not an AnimatorController asset."));
            }

            // Build controller info
            var info = BuildAnimatorControllerInfo(controller, parameters);
            return Task.FromResult(SuccessResponse(request.id, info));
        }

        private AnimatorControllerInfo BuildAnimatorControllerInfo(
            AnimatorController controller, GetAnimatorControllerParams parameters)
        {
            var info = new AnimatorControllerInfo
            {
                assetPath = AssetDatabase.GetAssetPath(controller),
                layerCount = controller.layers.Length
            };

            // Build parameters list
            foreach (var param in controller.parameters)
            {
                info.parameters.Add(new AnimatorParameterInfo
                {
                    name = param.name,
                    type = param.type.ToString(),
                    defaultValue = GetParameterDefaultValue(param),
                    isControlledByCurve = false // Note: This is not directly accessible, would need curve analysis
                });
            }

            // Build layers list
            for (int i = 0; i < controller.layers.Length; i++)
            {
                var layer = controller.layers[i];
                var layerInfo = new AnimatorLayerInfo
                {
                    name = layer.name,
                    index = i,
                    weight = layer.defaultWeight,
                    blendingMode = layer.blendingMode.ToString(),
                    defaultState = layer.stateMachine.defaultState != null ? layer.stateMachine.defaultState.name : ""
                };

                // Build state machine info
                if (parameters.includeStateMachineDetails)
                {
                    layerInfo.stateMachine = BuildStateMachineInfo(
                        layer.stateMachine,
                        parameters.includeTransitionDetails,
                        0, // depth
                        5  // max depth to prevent infinite recursion
                    );
                }

                info.layers.Add(layerInfo);
            }

            return info;
        }

        private StateMachineInfo BuildStateMachineInfo(
            AnimatorStateMachine stateMachine,
            bool includeTransitions,
            int currentDepth,
            int maxDepth)
        {
            var info = new StateMachineInfo
            {
                name = stateMachine.name
            };

            // Prevent infinite recursion
            if (currentDepth >= maxDepth)
            {
                return info;
            }

            // Build states
            foreach (var childState in stateMachine.states)
            {
                var state = childState.state;
                var stateInfo = new StateInfo
                {
                    name = state.name,
                    hash = state.nameHash,
                    speed = state.speed,
                    speedParameter = state.speedParameter,
                    timeParameter = state.timeParameter,
                    position = new Vector3Data(childState.position),

                    // Additional state properties
                    writeDefaultValues = state.writeDefaultValues,
                    iKOnFeet = state.iKOnFeet,
                    mirror = state.mirror,
                    tag = state.tag,
                    cycleOffset = state.cycleOffset
                };

                // Build motion info
                if (state.motion != null)
                {
                    stateInfo.motion = BuildMotionInfo(state.motion);
                }

                // Build state behaviours
                foreach (var behaviour in state.behaviours)
                {
                    if (behaviour != null)
                    {
                        stateInfo.behaviourTypes.Add(behaviour.GetType().Name);
                    }
                }

                // Build transitions from this state
                if (includeTransitions)
                {
                    int transitionIndex = 0;
                    foreach (var transition in state.transitions)
                    {
                        stateInfo.transitions.Add(BuildTransitionInfo(transition, state.name, transitionIndex));
                        transitionIndex++;
                    }
                }

                info.states.Add(stateInfo);
            }

            // Build sub-state machines (recursive)
            foreach (var childStateMachine in stateMachine.stateMachines)
            {
                var subStateMachine = BuildStateMachineInfo(
                    childStateMachine.stateMachine,
                    includeTransitions,
                    currentDepth + 1,
                    maxDepth
                );
                info.stateMachines.Add(subStateMachine);
            }

            // Build Any State transitions
            if (includeTransitions)
            {
                int anyStateIndex = 0;
                foreach (var transition in stateMachine.anyStateTransitions)
                {
                    info.anyStateTransitions.Add(BuildTransitionInfo(transition, "Any State", anyStateIndex));
                    anyStateIndex++;
                }

                // Build entry transitions
                int entryIndex = 0;
                foreach (var transition in stateMachine.entryTransitions)
                {
                    info.entryTransitions.Add(BuildEntryTransitionInfo(transition, entryIndex));
                    entryIndex++;
                }
            }

            return info;
        }

        private TransitionInfo BuildTransitionInfo(AnimatorStateTransition transition, string sourceStateName, int transitionIndex)
        {
            string destState = transition.destinationState != null ? transition.destinationState.name : transition.isExit ? "Exit" : "Unknown";
            string transitionId = $"{sourceStateName}_{destState}_{transitionIndex}";

            var info = new TransitionInfo
            {
                transitionId = transitionId,
                sourceState = sourceStateName,
                destinationState = destState,
                hasExitTime = transition.hasExitTime,
                exitTime = transition.exitTime,
                hasFixedDuration = transition.hasFixedDuration,
                duration = transition.duration,
                offset = transition.offset,
                canTransitionToSelf = transition.canTransitionToSelf,

                // Additional transition properties
                isExit = transition.isExit,
                solo = transition.solo,
                mute = transition.mute,
                interruptionSource = transition.interruptionSource.ToString(),
                orderedInterruption = transition.orderedInterruption
            };

            // Build conditions
            foreach (var condition in transition.conditions)
            {
                info.conditions.Add(new ConditionInfo
                {
                    parameter = condition.parameter,
                    mode = condition.mode.ToString(),
                    threshold = condition.threshold // Now a float, not string
                });
            }

            return info;
        }

        private TransitionInfo BuildEntryTransitionInfo(AnimatorTransition transition, int transitionIndex)
        {
            string destState = transition.destinationState != null ? transition.destinationState.name : "Unknown";
            string transitionId = $"Entry_{destState}_{transitionIndex}";

            var info = new TransitionInfo
            {
                transitionId = transitionId,
                sourceState = "Entry",
                destinationState = destState,
                hasExitTime = false,
                exitTime = 0,
                hasFixedDuration = false,
                duration = 0,
                offset = 0,
                canTransitionToSelf = false,
                isExit = false,
                solo = false,
                mute = false,
                interruptionSource = "None",
                orderedInterruption = false
            };

            // Build conditions
            foreach (var condition in transition.conditions)
            {
                info.conditions.Add(new ConditionInfo
                {
                    parameter = condition.parameter,
                    mode = condition.mode.ToString(),
                    threshold = condition.threshold // Now a float, not string
                });
            }

            return info;
        }

        private MotionInfo BuildMotionInfo(Motion motion)
        {
            var info = new MotionInfo
            {
                name = motion.name,
                assetPath = AssetDatabase.GetAssetPath(motion)
            };

            if (motion is AnimationClip clip)
            {
                info.type = "AnimationClip";
                info.length = clip.length;
                info.frameRate = clip.frameRate;
                info.isLooping = clip.isLooping;
            }
            else if (motion is BlendTree blendTree)
            {
                info.type = "BlendTree";
                info.length = 0;
                info.frameRate = 0;
                info.isLooping = false;

                // Populate blend tree specific properties
                info.blendType = blendTree.blendType.ToString();
                info.blendParameter = blendTree.blendParameter;
                info.blendParameterY = blendTree.blendParameterY;

                // Build blend tree children
                foreach (var child in blendTree.children)
                {
                    var childInfo = new BlendTreeChildInfo
                    {
                        threshold = child.threshold,
                        position = new Vector2Data(child.position),
                        timeScale = child.timeScale,
                        motionName = child.motion != null ? child.motion.name : ""
                    };

                    // If child is a clip, store asset path
                    if (child.motion is AnimationClip childClip)
                    {
                        childInfo.motionAssetPath = AssetDatabase.GetAssetPath(childClip);
                    }
                    // If child is a nested blend tree, recursively build it
                    else if (child.motion is BlendTree childBlendTree)
                    {
                        childInfo.nestedBlendTree = BuildMotionInfo(childBlendTree);
                    }

                    info.children.Add(childInfo);
                }
            }
            else
            {
                info.type = motion.GetType().Name;
                info.length = 0;
                info.frameRate = 0;
                info.isLooping = false;
            }

            return info;
        }

        private string GetParameterDefaultValue(AnimatorControllerParameter param)
        {
            switch (param.type)
            {
                case AnimatorControllerParameterType.Float:
                    return param.defaultFloat.ToString("F4");
                case AnimatorControllerParameterType.Int:
                    return param.defaultInt.ToString();
                case AnimatorControllerParameterType.Bool:
                    return param.defaultBool.ToString();
                case AnimatorControllerParameterType.Trigger:
                    return "false";
                default:
                    return "";
            }
        }
    }

    /// <summary>
    /// Handler for getting animator clips
    /// </summary>
    public class GetAnimatorClipsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_animator_clips";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<GetAnimatorClipsParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            // Find GameObject
            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, $"GameObject with instance ID '{parameters.instanceId}' not found"));
            }

            // Get Animator component
            var animator = go.GetComponent<Animator>();
            if (animator == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.AnimatorNotFound, "Animator component not found on GameObject"));
            }

            // Get AnimatorController asset
            var controller = animator.runtimeAnimatorController as AnimatorController;
            if (controller == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ControllerNotFound, "AnimatorController not found"));
            }

            // Collect all clips
            var result = new AnimatorClipsResult();
            var clipDict = new Dictionary<string, AnimationClipInfo>();

            foreach (var layer in controller.layers)
            {
                CollectClipsFromStateMachine(layer.stateMachine, clipDict, layer.name, parameters.includeBlendTrees);
            }

            result.clips = clipDict.Values.ToList();
            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private void CollectClipsFromStateMachine(
            AnimatorStateMachine stateMachine,
            Dictionary<string, AnimationClipInfo> clipDict,
            string layerName,
            bool includeBlendTrees)
        {
            // Collect clips from states
            foreach (var childState in stateMachine.states)
            {
                var state = childState.state;
                if (state.motion != null)
                {
                    if (state.motion is AnimationClip clip)
                    {
                        AddClip(clip, clipDict, $"{layerName}.{state.name}");
                    }
                    else if (includeBlendTrees && state.motion is BlendTree blendTree)
                    {
                        CollectClipsFromBlendTree(blendTree, clipDict, $"{layerName}.{state.name}");
                    }
                }
            }

            // Recursively collect from sub-state machines
            foreach (var childStateMachine in stateMachine.stateMachines)
            {
                CollectClipsFromStateMachine(childStateMachine.stateMachine, clipDict, layerName, includeBlendTrees);
            }
        }

        private void CollectClipsFromBlendTree(BlendTree blendTree, Dictionary<string, AnimationClipInfo> clipDict, string statePath)
        {
            foreach (var child in blendTree.children)
            {
                if (child.motion is AnimationClip clip)
                {
                    AddClip(clip, clipDict, statePath, blendTree.name);
                }
                else if (child.motion is BlendTree childBlendTree)
                {
                    CollectClipsFromBlendTree(childBlendTree, clipDict, statePath);
                }
            }
        }

        private void AddClip(AnimationClip clip, Dictionary<string, AnimationClipInfo> clipDict, string statePath, string blendTreeName = null)
        {
            var assetPath = AssetDatabase.GetAssetPath(clip);

            if (!clipDict.ContainsKey(assetPath))
            {
                clipDict[assetPath] = new AnimationClipInfo
                {
                    name = clip.name,
                    assetPath = assetPath,
                    length = clip.length,
                    frameRate = clip.frameRate,
                    isLooping = clip.isLooping,
                    isLegacy = clip.legacy
                };
            }

            if (blendTreeName != null)
            {
                if (!clipDict[assetPath].usedInBlendTrees.Contains(blendTreeName))
                {
                    clipDict[assetPath].usedInBlendTrees.Add(blendTreeName);
                }
            }
            else
            {
                if (!clipDict[assetPath].usedInStates.Contains(statePath))
                {
                    clipDict[assetPath].usedInStates.Add(statePath);
                }
            }
        }
    }

    /// <summary>
    /// Handler for analyzing animator controller
    /// </summary>
    public class AnalyzeAnimatorControllerHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "analyze_animator_controller";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<AnalyzeAnimatorParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            // Find GameObject
            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, $"GameObject not found"));
            }

            // Get Animator component
            var animator = go.GetComponent<Animator>();
            if (animator == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.AnimatorNotFound, "Animator component not found"));
            }

            // Get AnimatorController asset
            var controller = animator.runtimeAnimatorController as AnimatorController;
            if (controller == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ControllerNotFound, "AnimatorController not found"));
            }

            // Perform analysis
            var result = AnalyzeController(controller, parameters.analysisTypes);
            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private AnimatorAnalysisResult AnalyzeController(AnimatorController controller, List<string> analysisTypes)
        {
            var result = new AnimatorAnalysisResult
            {
                complexityMetrics = CalculateComplexityMetrics(controller)
            };

            // Run requested analysis types (if empty, run all)
            bool runAll = analysisTypes == null || analysisTypes.Count == 0;

            if (runAll || analysisTypes.Contains("unused"))
            {
                FindUnusedParameters(controller, result);
            }

            if (runAll || analysisTypes.Contains("complexity"))
            {
                AnalyzeComplexity(controller, result);
            }

            if (runAll || analysisTypes.Contains("optimization"))
            {
                FindOptimizationOpportunities(controller, result);
            }

            if (runAll || analysisTypes.Contains("best-practices"))
            {
                CheckBestPractices(controller, result);
            }

            // Generate summary
            result.summary = GenerateSummary(result);

            return result;
        }

        private ComplexityMetrics CalculateComplexityMetrics(AnimatorController controller)
        {
            var metrics = new ComplexityMetrics
            {
                layerCount = controller.layers.Length,
                totalParameters = controller.parameters.Length
            };

            int totalTransitions = 0;
            int maxTransitionsPerState = 0;
            int maxConditionsPerTransition = 0;
            int totalConditions = 0;
            int transitionCount = 0;

            foreach (var layer in controller.layers)
            {
                AnalyzeStateMachineMetrics(layer.stateMachine, ref metrics.totalStates, ref totalTransitions,
                    ref maxTransitionsPerState, ref maxConditionsPerTransition, ref totalConditions, ref transitionCount, 0, ref metrics.subStateMachineDepth);
            }

            metrics.totalTransitions = totalTransitions;
            metrics.maxTransitionsPerState = maxTransitionsPerState;
            metrics.maxConditionsPerTransition = maxConditionsPerTransition;
            metrics.averageConditionsPerTransition = transitionCount > 0 ? (float)totalConditions / transitionCount : 0;

            return metrics;
        }

        private void AnalyzeStateMachineMetrics(AnimatorStateMachine sm, ref int stateCount, ref int transitionCount,
            ref int maxTransPerState, ref int maxCondPerTrans, ref int totalCond, ref int transCount, int depth, ref int maxDepth)
        {
            if (depth > maxDepth) maxDepth = depth;

            stateCount += sm.states.Length;

            foreach (var childState in sm.states)
            {
                var state = childState.state;
                int stateTransitions = state.transitions.Length;
                if (stateTransitions > maxTransPerState)
                    maxTransPerState = stateTransitions;

                transitionCount += stateTransitions;

                foreach (var trans in state.transitions)
                {
                    int condCount = trans.conditions.Length;
                    totalCond += condCount;
                    transCount++;
                    if (condCount > maxCondPerTrans)
                        maxCondPerTrans = condCount;
                }
            }

            // Any state transitions
            transitionCount += sm.anyStateTransitions.Length;
            foreach (var trans in sm.anyStateTransitions)
            {
                int condCount = trans.conditions.Length;
                totalCond += condCount;
                transCount++;
                if (condCount > maxCondPerTrans)
                    maxCondPerTrans = condCount;
            }

            // Recursive for sub-state machines
            foreach (var childSm in sm.stateMachines)
            {
                AnalyzeStateMachineMetrics(childSm.stateMachine, ref stateCount, ref transitionCount,
                    ref maxTransPerState, ref maxCondPerTrans, ref totalCond, ref transCount, depth + 1, ref maxDepth);
            }
        }

        private void FindUnusedParameters(AnimatorController controller, AnimatorAnalysisResult result)
        {
            var usedParams = new HashSet<string>();

            foreach (var layer in controller.layers)
            {
                CollectUsedParameters(layer.stateMachine, usedParams);
            }

            foreach (var param in controller.parameters)
            {
                if (!usedParams.Contains(param.name))
                {
                    result.issues.Add(new AnimatorIssue
                    {
                        severity = "Warning",
                        category = "UnusedParameter",
                        message = $"Parameter '{param.name}' is defined but never used in any transition",
                        location = "Parameters",
                        suggestion = "Consider removing this parameter if it's truly unused, or check if it should be used in transitions"
                    });
                }
            }
        }

        private void CollectUsedParameters(AnimatorStateMachine sm, HashSet<string> usedParams)
        {
            foreach (var childState in sm.states)
            {
                foreach (var trans in childState.state.transitions)
                {
                    foreach (var cond in trans.conditions)
                    {
                        usedParams.Add(cond.parameter);
                    }
                }
            }

            foreach (var trans in sm.anyStateTransitions)
            {
                foreach (var cond in trans.conditions)
                {
                    usedParams.Add(cond.parameter);
                }
            }

            foreach (var trans in sm.entryTransitions)
            {
                foreach (var cond in trans.conditions)
                {
                    usedParams.Add(cond.parameter);
                }
            }

            foreach (var childSm in sm.stateMachines)
            {
                CollectUsedParameters(childSm.stateMachine, usedParams);
            }
        }

        private void AnalyzeComplexity(AnimatorController controller, AnimatorAnalysisResult result)
        {
            var metrics = result.complexityMetrics;

            if (metrics.totalStates > 50)
            {
                result.suggestions.Add(new AnimatorSuggestion
                {
                    type = "Maintainability",
                    title = "High state count",
                    description = $"Controller has {metrics.totalStates} states. Consider splitting into multiple controllers or using sub-state machines for better organization.",
                    impact = "Medium"
                });
            }

            if (metrics.maxTransitionsPerState > 10)
            {
                result.suggestions.Add(new AnimatorSuggestion
                {
                    type = "Complexity",
                    title = "Complex state transitions",
                    description = $"Some states have {metrics.maxTransitionsPerState} outgoing transitions. Consider simplifying state logic.",
                    impact = "High"
                });
            }

            if (metrics.averageConditionsPerTransition > 3)
            {
                result.suggestions.Add(new AnimatorSuggestion
                {
                    type = "Complexity",
                    title = "Complex transition conditions",
                    description = $"Average {metrics.averageConditionsPerTransition:F1} conditions per transition. Consider using fewer, more meaningful parameters.",
                    impact = "Medium"
                });
            }
        }

        private void FindOptimizationOpportunities(AnimatorController controller, AnimatorAnalysisResult result)
        {
            // Check for excessive Any State transitions
            int anyStateTransCount = 0;
            foreach (var layer in controller.layers)
            {
                anyStateTransCount += CountAnyStateTransitions(layer.stateMachine);
            }

            if (anyStateTransCount > 5)
            {
                result.suggestions.Add(new AnimatorSuggestion
                {
                    type = "Performance",
                    title = "Excessive Any State transitions",
                    description = $"Found {anyStateTransCount} Any State transitions. These are evaluated every frame and can impact performance.",
                    impact = "High"
                });
            }
        }

        private int CountAnyStateTransitions(AnimatorStateMachine sm)
        {
            int count = sm.anyStateTransitions.Length;
            foreach (var childSm in sm.stateMachines)
            {
                count += CountAnyStateTransitions(childSm.stateMachine);
            }
            return count;
        }

        private void CheckBestPractices(AnimatorController controller, AnimatorAnalysisResult result)
        {
            // Check for proper layer organization
            if (controller.layers.Length > 1)
            {
                bool hasWeightedLayers = false;
                for (int i = 1; i < controller.layers.Length; i++)
                {
                    if (controller.layers[i].defaultWeight < 1.0f)
                    {
                        hasWeightedLayers = true;
                        break;
                    }
                }

                if (!hasWeightedLayers)
                {
                    result.suggestions.Add(new AnimatorSuggestion
                    {
                        type = "Best Practice",
                        title = "Layer weights",
                        description = "Multiple layers detected but all have full weight. Consider using layer weights for blending.",
                        impact = "Low"
                    });
                }
            }
        }

        private string GenerateSummary(AnimatorAnalysisResult result)
        {
            var metrics = result.complexityMetrics;
            return $"Animator Controller Analysis: {metrics.totalStates} states, {metrics.totalTransitions} transitions, " +
                   $"{metrics.totalParameters} parameters across {metrics.layerCount} layer(s). " +
                   $"Found {result.issues.Count} issue(s) and {result.suggestions.Count} suggestion(s).";
        }
    }

    /// <summary>
    /// Handler for getting animator runtime state
    /// </summary>
    public class GetAnimatorRuntimeStateHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_animator_runtime_state";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<GetAnimatorRuntimeStateParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            // Check if in Play Mode
            if (!EditorApplication.isPlaying)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.PlayModeRequired, "This command requires Play Mode to be active"));
            }

            // Find GameObject
            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "GameObject not found"));
            }

            // Get Animator component
            var animator = go.GetComponent<Animator>();
            if (animator == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.AnimatorNotFound, "Animator component not found"));
            }

            var result = new AnimatorRuntimeState
            {
                isInitialized = animator.isInitialized
            };

            if (!animator.isInitialized)
            {
                return Task.FromResult(SuccessResponse(request.id, result));
            }

            // Get controller for layer names
            var controller = animator.runtimeAnimatorController as AnimatorController;
            if (controller == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ControllerNotFound, "AnimatorController not found"));
            }

            // Get runtime state for each layer (or specific layer)
            int startLayer = parameters.layerIndex >= 0 ? parameters.layerIndex : 0;
            int endLayer = parameters.layerIndex >= 0 ? parameters.layerIndex + 1 : animator.layerCount;

            for (int i = startLayer; i < endLayer && i < animator.layerCount; i++)
            {
                var layerState = new LayerRuntimeState
                {
                    layerIndex = i,
                    layerName = i < controller.layers.Length ? controller.layers[i].name : $"Layer {i}",
                    isInTransition = animator.IsInTransition(i),
                    weight = animator.GetLayerWeight(i)
                };

                var currentStateInfo = animator.GetCurrentAnimatorStateInfo(i);
                layerState.currentState = new StateRuntimeInfo
                {
                    name = GetStateName(controller, i, currentStateInfo.fullPathHash),
                    nameHash = currentStateInfo.fullPathHash,
                    normalizedTime = currentStateInfo.normalizedTime,
                    speed = currentStateInfo.speed,
                    length = currentStateInfo.length
                };

                if (layerState.isInTransition)
                {
                    var nextStateInfo = animator.GetNextAnimatorStateInfo(i);
                    layerState.nextState = new StateRuntimeInfo
                    {
                        name = GetStateName(controller, i, nextStateInfo.fullPathHash),
                        nameHash = nextStateInfo.fullPathHash,
                        normalizedTime = nextStateInfo.normalizedTime,
                        speed = nextStateInfo.speed,
                        length = nextStateInfo.length
                    };
                }

                result.layers.Add(layerState);
            }

            // Get parameter values
            foreach (var param in controller.parameters)
            {
                var paramValue = new ParameterRuntimeValue
                {
                    name = param.name,
                    type = param.type.ToString()
                };

                switch (param.type)
                {
                    case AnimatorControllerParameterType.Float:
                        paramValue.value = animator.GetFloat(param.name).ToString("F4");
                        break;
                    case AnimatorControllerParameterType.Int:
                        paramValue.value = animator.GetInteger(param.name).ToString();
                        break;
                    case AnimatorControllerParameterType.Bool:
                        paramValue.value = animator.GetBool(param.name).ToString();
                        break;
                    case AnimatorControllerParameterType.Trigger:
                        paramValue.value = animator.GetBool(param.name).ToString();
                        break;
                }

                result.parameters.Add(paramValue);
            }

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private string GetStateName(AnimatorController controller, int layerIndex, int stateHash)
        {
            if (layerIndex >= controller.layers.Length)
                return $"State_{stateHash}";

            var layer = controller.layers[layerIndex];
            var state = FindStateByHash(layer.stateMachine, stateHash);
            return state != null ? state.name : $"State_{stateHash}";
        }

        private AnimatorState FindStateByHash(AnimatorStateMachine sm, int hash)
        {
            foreach (var childState in sm.states)
            {
                if (childState.state.nameHash == hash)
                    return childState.state;
            }

            foreach (var childSm in sm.stateMachines)
            {
                var found = FindStateByHash(childSm.stateMachine, hash);
                if (found != null)
                    return found;
            }

            return null;
        }
    }

    /// <summary>
    /// Handler for setting animator parameters
    /// </summary>
    public class SetAnimatorParameterHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_animator_parameter";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<SetAnimatorParameterParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            // Find GameObject
            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "GameObject not found"));
            }

            // Get Animator component
            var animator = go.GetComponent<Animator>();
            if (animator == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.AnimatorNotFound, "Animator component not found"));
            }

            // Get AnimatorController asset
            var controller = animator.runtimeAnimatorController as AnimatorController;
            if (controller == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ControllerNotFound, "AnimatorController not found"));
            }

            switch (parameters.operation)
            {
                case "add":
                    return AddParameter(request.id, controller, parameters.parameter);
                case "update":
                    return UpdateParameter(request.id, controller, parameters.parameter);
                case "remove":
                    return RemoveParameter(request.id, controller, parameters.parameter);
                case "setValue":
                    return SetParameterValue(request.id, animator, parameters.parameter);
                default:
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, $"Unknown operation: {parameters.operation}"));
            }
        }

        private Task<MCPResponse> AddParameter(string requestId, AnimatorController controller, AnimatorParameterData param)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(requestId,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled"));
            }

            // Check if parameter already exists
            foreach (var existingParam in controller.parameters)
            {
                if (existingParam.name == param.name)
                {
                    return Task.FromResult(ErrorResponse(requestId,
                        MCPErrorCodes.ParameterExists, $"Parameter '{param.name}' already exists"));
                }
            }

            Undo.RecordObject(controller, "Add Animator Parameter");

            var paramType = ParseParameterType(param.type);
            controller.AddParameter(param.name, paramType);

            // Set default value if provided
            if (!string.IsNullOrEmpty(param.defaultValue))
            {
                var newParam = System.Array.Find(controller.parameters, p => p.name == param.name);
                if (newParam != null)
                {
                    SetDefaultValue(newParam, param.defaultValue);
                }
            }

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            return Task.FromResult(SuccessResponse(requestId, new SuccessResult
            {
                message = $"Parameter '{param.name}' added successfully"
            }));
        }

        private Task<MCPResponse> UpdateParameter(string requestId, AnimatorController controller, AnimatorParameterData param)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(requestId,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled"));
            }

            var existingParam = System.Array.Find(controller.parameters, p => p.name == param.name);
            if (existingParam == null)
            {
                return Task.FromResult(ErrorResponse(requestId,
                    MCPErrorCodes.ParameterNotFound, $"Parameter '{param.name}' not found"));
            }

            Undo.RecordObject(controller, "Update Animator Parameter");

            if (!string.IsNullOrEmpty(param.defaultValue))
            {
                SetDefaultValue(existingParam, param.defaultValue);
            }

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            return Task.FromResult(SuccessResponse(requestId, new SuccessResult
            {
                message = $"Parameter '{param.name}' updated successfully"
            }));
        }

        private Task<MCPResponse> RemoveParameter(string requestId, AnimatorController controller, AnimatorParameterData param)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(requestId,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled"));
            }

            int paramIndex = -1;
            for (int i = 0; i < controller.parameters.Length; i++)
            {
                if (controller.parameters[i].name == param.name)
                {
                    paramIndex = i;
                    break;
                }
            }

            if (paramIndex == -1)
            {
                return Task.FromResult(ErrorResponse(requestId,
                    MCPErrorCodes.ParameterNotFound, $"Parameter '{param.name}' not found"));
            }

            Undo.RecordObject(controller, "Remove Animator Parameter");
            controller.RemoveParameter(paramIndex);

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            return Task.FromResult(SuccessResponse(requestId, new SuccessResult
            {
                message = $"Parameter '{param.name}' removed successfully"
            }));
        }

        private Task<MCPResponse> SetParameterValue(string requestId, Animator animator, AnimatorParameterData param)
        {
            if (!EditorApplication.isPlaying)
            {
                return Task.FromResult(ErrorResponse(requestId,
                    MCPErrorCodes.PlayModeRequired, "setValue operation requires Play Mode"));
            }

            var controller = animator.runtimeAnimatorController as AnimatorController;
            var existingParam = System.Array.Find(controller.parameters, p => p.name == param.name);
            if (existingParam == null)
            {
                return Task.FromResult(ErrorResponse(requestId,
                    MCPErrorCodes.ParameterNotFound, $"Parameter '{param.name}' not found"));
            }

            try
            {
                switch (existingParam.type)
                {
                    case AnimatorControllerParameterType.Float:
                        animator.SetFloat(param.name, float.Parse(param.value));
                        break;
                    case AnimatorControllerParameterType.Int:
                        animator.SetInteger(param.name, int.Parse(param.value));
                        break;
                    case AnimatorControllerParameterType.Bool:
                        animator.SetBool(param.name, bool.Parse(param.value));
                        break;
                    case AnimatorControllerParameterType.Trigger:
                        if (bool.Parse(param.value))
                            animator.SetTrigger(param.name);
                        else
                            animator.ResetTrigger(param.name);
                        break;
                }

                return Task.FromResult(SuccessResponse(requestId, new SuccessResult
                {
                    message = $"Parameter '{param.name}' set to '{param.value}'"
                }));
            }
            catch (System.Exception ex)
            {
                return Task.FromResult(ErrorResponse(requestId,
                    MCPErrorCodes.InternalError, $"Failed to set parameter value: {ex.Message}"));
            }
        }

        private AnimatorControllerParameterType ParseParameterType(string typeStr)
        {
            switch (typeStr)
            {
                case "Float": return AnimatorControllerParameterType.Float;
                case "Int": return AnimatorControllerParameterType.Int;
                case "Bool": return AnimatorControllerParameterType.Bool;
                case "Trigger": return AnimatorControllerParameterType.Trigger;
                default: return AnimatorControllerParameterType.Float;
            }
        }

        private void SetDefaultValue(AnimatorControllerParameter param, string valueStr)
        {
            switch (param.type)
            {
                case AnimatorControllerParameterType.Float:
                    param.defaultFloat = float.Parse(valueStr);
                    break;
                case AnimatorControllerParameterType.Int:
                    param.defaultInt = int.Parse(valueStr);
                    break;
                case AnimatorControllerParameterType.Bool:
                case AnimatorControllerParameterType.Trigger:
                    param.defaultBool = bool.Parse(valueStr);
                    break;
            }
        }
    }

    /// <summary>
    /// Handler for modifying animator layers
    /// </summary>
    public class ModifyAnimatorLayerHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "modify_animator_layer";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<ModifyAnimatorLayerParams>(request.parameters);

            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled"));
            }

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            // Find GameObject
            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "GameObject not found"));
            }

            // Get Animator component
            var animator = go.GetComponent<Animator>();
            if (animator == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.AnimatorNotFound, "Animator component not found"));
            }

            // Get AnimatorController asset
            var controller = animator.runtimeAnimatorController as AnimatorController;
            if (controller == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ControllerNotFound, "AnimatorController not found"));
            }

            switch (parameters.operation)
            {
                case "add":
                    return AddLayer(request.id, controller, parameters.layer);
                case "update":
                    return UpdateLayer(request.id, controller, parameters.layer);
                case "remove":
                    return RemoveLayer(request.id, controller, parameters.layer);
                default:
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, $"Unknown operation: {parameters.operation}"));
            }
        }

        private Task<MCPResponse> AddLayer(string requestId, AnimatorController controller, AnimatorLayerData layerData)
        {
            Undo.RecordObject(controller, "Add Animator Layer");

            var newLayer = new AnimatorControllerLayer
            {
                name = layerData.name,
                stateMachine = new AnimatorStateMachine(),
                defaultWeight = layerData.weight > 0 ? layerData.weight : 1.0f
            };

            if (!string.IsNullOrEmpty(layerData.blendingMode))
            {
                newLayer.blendingMode = layerData.blendingMode == "Additive" ?
                    AnimatorLayerBlendingMode.Additive : AnimatorLayerBlendingMode.Override;
            }

            controller.AddLayer(newLayer);

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            return Task.FromResult(SuccessResponse(requestId, new SuccessResult
            {
                message = $"Layer '{layerData.name}' added successfully"
            }));
        }

        private Task<MCPResponse> UpdateLayer(string requestId, AnimatorController controller, AnimatorLayerData layerData)
        {
            if (layerData.index < 0 || layerData.index >= controller.layers.Length)
            {
                return Task.FromResult(ErrorResponse(requestId,
                    MCPErrorCodes.LayerNotFound, $"Layer index {layerData.index} not found"));
            }

            Undo.RecordObject(controller, "Update Animator Layer");

            var layers = controller.layers;
            var layer = layers[layerData.index];

            if (!string.IsNullOrEmpty(layerData.name))
                layer.name = layerData.name;

            if (layerData.weight >= 0)
                layer.defaultWeight = layerData.weight;

            if (!string.IsNullOrEmpty(layerData.blendingMode))
            {
                layer.blendingMode = layerData.blendingMode == "Additive" ?
                    AnimatorLayerBlendingMode.Additive : AnimatorLayerBlendingMode.Override;
            }

            controller.layers = layers;

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            return Task.FromResult(SuccessResponse(requestId, new SuccessResult
            {
                message = $"Layer at index {layerData.index} updated successfully"
            }));
        }

        private Task<MCPResponse> RemoveLayer(string requestId, AnimatorController controller, AnimatorLayerData layerData)
        {
            if (layerData.index < 0 || layerData.index >= controller.layers.Length)
            {
                return Task.FromResult(ErrorResponse(requestId,
                    MCPErrorCodes.LayerNotFound, $"Layer index {layerData.index} not found"));
            }

            if (layerData.index == 0)
            {
                return Task.FromResult(ErrorResponse(requestId,
                    MCPErrorCodes.InvalidParameters, "Cannot remove base layer (index 0)"));
            }

            Undo.RecordObject(controller, "Remove Animator Layer");
            controller.RemoveLayer(layerData.index);

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            return Task.FromResult(SuccessResponse(requestId, new SuccessResult
            {
                message = $"Layer at index {layerData.index} removed successfully"
            }));
        }
    }
}
