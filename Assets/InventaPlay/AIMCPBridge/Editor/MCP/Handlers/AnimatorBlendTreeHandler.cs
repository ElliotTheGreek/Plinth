using System;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for creating blend trees
    /// </summary>
    public class CreateBlendTreeHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "create_blend_tree";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<CreateBlendTreeParams>(request.parameters);

            // Validation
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

            if (string.IsNullOrEmpty(parameters.stateName))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "stateName is required"));
            }

            if (string.IsNullOrEmpty(parameters.blendTreeName))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "blendTreeName is required"));
            }

            // Find GameObject and Animator
            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "GameObject not found"));
            }

            var animator = go.GetComponent<Animator>();
            if (animator == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.AnimatorNotFound, "Animator component not found"));
            }

            var controller = animator.runtimeAnimatorController as AnimatorController;
            if (controller == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ControllerNotFound, "AnimatorController not found"));
            }

            // Validate layer index
            if (parameters.layerIndex < 0 || parameters.layerIndex >= controller.layers.Length)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.LayerNotFound, $"Layer index {parameters.layerIndex} not found"));
            }

            var layer = controller.layers[parameters.layerIndex];
            var stateMachine = layer.stateMachine;

            // Record undo
            Undo.RecordObject(controller, "Create Blend Tree");

            // Find or create state
            AnimatorState state = FindState(stateMachine, parameters.stateName);
            if (state == null)
            {
                // Create new state if it doesn't exist
                state = stateMachine.AddState(parameters.stateName);
            }

            // Create blend tree in controller
            BlendTree blendTree;
            controller.CreateBlendTreeInController(parameters.blendTreeName, out blendTree, parameters.layerIndex);

            // Configure blend tree
            blendTree.blendType = ParseBlendType(parameters.blendType);
            if (!string.IsNullOrEmpty(parameters.blendParameter))
                blendTree.blendParameter = parameters.blendParameter;
            if (!string.IsNullOrEmpty(parameters.blendParameterY))
                blendTree.blendParameterY = parameters.blendParameterY;

            // Assign blend tree to state
            state.motion = blendTree;

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var result = new BlendTreeResult
            {
                stateName = state.name,
                blendTreeName = blendTree.name,
                childCount = blendTree.children.Length,
                message = $"Blend tree '{blendTree.name}' created successfully in state '{state.name}'"
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private AnimatorState FindState(AnimatorStateMachine stateMachine, string stateName)
        {
            foreach (var childState in stateMachine.states)
            {
                if (childState.state.name == stateName)
                    return childState.state;
            }
            return null;
        }

        private BlendTreeType ParseBlendType(string type)
        {
            switch (type)
            {
                case "Simple1D": return BlendTreeType.Simple1D;
                case "SimpleDirectional2D": return BlendTreeType.SimpleDirectional2D;
                case "FreeformDirectional2D": return BlendTreeType.FreeformDirectional2D;
                case "FreeformCartesian2D": return BlendTreeType.FreeformCartesian2D;
                case "Direct": return BlendTreeType.Direct;
                default: return BlendTreeType.Simple1D;
            }
        }
    }

    /// <summary>
    /// Handler for modifying blend trees
    /// </summary>
    public class ModifyBlendTreeHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "modify_blend_tree";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<ModifyBlendTreeParams>(request.parameters);

            // Validation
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

            if (string.IsNullOrEmpty(parameters.stateName))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "stateName is required"));
            }

            if (string.IsNullOrEmpty(parameters.operation))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "operation is required"));
            }

            // Find GameObject and Animator
            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "GameObject not found"));
            }

            var animator = go.GetComponent<Animator>();
            if (animator == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.AnimatorNotFound, "Animator component not found"));
            }

            var controller = animator.runtimeAnimatorController as AnimatorController;
            if (controller == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ControllerNotFound, "AnimatorController not found"));
            }

            // Validate layer index
            if (parameters.layerIndex < 0 || parameters.layerIndex >= controller.layers.Length)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.LayerNotFound, $"Layer index {parameters.layerIndex} not found"));
            }

            var layer = controller.layers[parameters.layerIndex];
            var stateMachine = layer.stateMachine;

            // Find state
            AnimatorState state = FindState(stateMachine, parameters.stateName);
            if (state == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.StateNotFound, $"State '{parameters.stateName}' not found"));
            }

            // Get blend tree from state
            if (!(state.motion is BlendTree blendTree))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.BlendTreeNotFound, $"State '{parameters.stateName}' does not have a blend tree"));
            }

            // Record undo
            Undo.RecordObject(controller, "Modify Blend Tree");

            // Parse enhanced parameters
            var enhancedParams = ParseParameters<ModifyBlendTreeEnhancedParams>(request.parameters);

            // Perform operation
            switch (parameters.operation)
            {
                case "addChild":
                    if (parameters.childData == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InvalidParameters, "childData is required for addChild operation"));
                    }
                    AddChild(blendTree, parameters.childData);
                    break;

                case "removeChild":
                    if (parameters.childIndex < 0 || parameters.childIndex >= blendTree.children.Length)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InvalidParameters, $"Invalid childIndex: {parameters.childIndex}"));
                    }
                    blendTree.RemoveChild(parameters.childIndex);
                    break;

                case "modifyChild":
                    if (parameters.childIndex < 0 || parameters.childIndex >= blendTree.children.Length)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InvalidParameters, $"Invalid childIndex: {parameters.childIndex}"));
                    }
                    if (parameters.childData == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InvalidParameters, "childData is required for modifyChild operation"));
                    }
                    ModifyChild(blendTree, parameters.childIndex, parameters.childData);
                    break;

                case "reorderChild":
                    if (parameters.childIndex < 0 || parameters.childIndex >= blendTree.children.Length)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InvalidParameters, $"Invalid childIndex: {parameters.childIndex}"));
                    }
                    if (enhancedParams.newIndex < 0 || enhancedParams.newIndex >= blendTree.children.Length)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InvalidParameters, $"Invalid newIndex: {enhancedParams.newIndex}"));
                    }
                    ReorderChild(blendTree, parameters.childIndex, enhancedParams.newIndex);
                    break;

                case "setThresholds":
                    if (blendTree.blendType != BlendTreeType.Simple1D)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InvalidParameters, "setThresholds is only valid for 1D blend trees"));
                    }
                    SetThresholds(blendTree, enhancedParams.minThreshold, enhancedParams.maxThreshold);
                    break;

                case "setBlendParameter":
                    if (!string.IsNullOrEmpty(enhancedParams.blendParameter))
                    {
                        blendTree.blendParameter = enhancedParams.blendParameter;
                    }
                    if (!string.IsNullOrEmpty(enhancedParams.blendParameterY) &&
                        (blendTree.blendType == BlendTreeType.SimpleDirectional2D ||
                         blendTree.blendType == BlendTreeType.FreeformDirectional2D ||
                         blendTree.blendType == BlendTreeType.FreeformCartesian2D))
                    {
                        blendTree.blendParameterY = enhancedParams.blendParameterY;
                    }
                    break;

                default:
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, $"Unknown operation: {parameters.operation}"));
            }

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var result = new BlendTreeResult
            {
                stateName = state.name,
                blendTreeName = blendTree.name,
                childCount = blendTree.children.Length,
                message = $"Blend tree '{blendTree.name}' modified successfully"
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private AnimatorState FindState(AnimatorStateMachine stateMachine, string stateName)
        {
            foreach (var childState in stateMachine.states)
            {
                if (childState.state.name == stateName)
                    return childState.state;
            }
            return null;
        }

        private void AddChild(BlendTree blendTree, BlendTreeChildData childData)
        {
            // Load motion
            Motion motion = null;
            if (!string.IsNullOrEmpty(childData.motionAssetPath))
            {
                motion = AssetDatabase.LoadAssetAtPath<Motion>(childData.motionAssetPath);
            }

            if (motion == null)
            {
                Debug.LogWarning($"Failed to load motion at path: {childData.motionAssetPath}");
                return;
            }

            // Add child based on blend tree type
            if (blendTree.blendType == BlendTreeType.Simple1D)
            {
                blendTree.AddChild(motion, childData.threshold);
            }
            else if (blendTree.blendType == BlendTreeType.SimpleDirectional2D ||
                     blendTree.blendType == BlendTreeType.FreeformDirectional2D ||
                     blendTree.blendType == BlendTreeType.FreeformCartesian2D)
            {
                Vector2 position = childData.position != null ? childData.position.ToVector2() : Vector2.zero;
                blendTree.AddChild(motion, position);
            }
            else
            {
                blendTree.AddChild(motion);
            }

            // Set time scale if different from default
            if (childData.timeScale != 1.0f)
            {
                var children = blendTree.children;
                var lastChild = children[children.Length - 1];
                lastChild.timeScale = childData.timeScale;
                children[children.Length - 1] = lastChild;
                blendTree.children = children;
            }
        }

        private void ModifyChild(BlendTree blendTree, int childIndex, BlendTreeChildData childData)
        {
            var children = blendTree.children;
            var child = children[childIndex];

            // Modify motion if provided
            if (!string.IsNullOrEmpty(childData.motionAssetPath))
            {
                var motion = AssetDatabase.LoadAssetAtPath<Motion>(childData.motionAssetPath);
                if (motion != null)
                    child.motion = motion;
            }

            // Modify threshold for 1D blend trees
            if (blendTree.blendType == BlendTreeType.Simple1D)
            {
                child.threshold = childData.threshold;
            }

            // Modify position for 2D blend trees
            if (blendTree.blendType == BlendTreeType.SimpleDirectional2D ||
                blendTree.blendType == BlendTreeType.FreeformDirectional2D ||
                blendTree.blendType == BlendTreeType.FreeformCartesian2D)
            {
                if (childData.position != null)
                    child.position = childData.position.ToVector2();
            }

            // Modify time scale
            child.timeScale = childData.timeScale;

            // Write back
            children[childIndex] = child;
            blendTree.children = children;
        }

        private void ReorderChild(BlendTree blendTree, int fromIndex, int toIndex)
        {
            var children = blendTree.children.ToList();
            var child = children[fromIndex];
            children.RemoveAt(fromIndex);
            children.Insert(toIndex, child);
            blendTree.children = children.ToArray();
        }

        private void SetThresholds(BlendTree blendTree, float? minThreshold, float? maxThreshold)
        {
            if (!minThreshold.HasValue && !maxThreshold.HasValue)
                return;

            var children = blendTree.children;
            if (children.Length == 0)
                return;

            float min = minThreshold ?? children[0].threshold;
            float max = maxThreshold ?? children[children.Length - 1].threshold;

            // Distribute thresholds evenly
            for (int i = 0; i < children.Length; i++)
            {
                float t = children.Length > 1 ? (float)i / (children.Length - 1) : 0;
                children[i].threshold = Mathf.Lerp(min, max, t);
            }

            blendTree.children = children;
        }
    }

    /// <summary>
    /// Handler for getting detailed blend tree information
    /// </summary>
    public class GetBlendTreeHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_blend_tree";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<GetBlendTreeParams>(request.parameters);

            // Validation
            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            if (string.IsNullOrEmpty(parameters.stateName))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "stateName is required"));
            }

            // Find GameObject and Animator
            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "GameObject not found"));
            }

            var animator = go.GetComponent<Animator>();
            if (animator == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.AnimatorNotFound, "Animator component not found"));
            }

            var controller = animator.runtimeAnimatorController as AnimatorController;
            if (controller == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ControllerNotFound, "AnimatorController not found"));
            }

            // Validate layer index
            if (parameters.layerIndex < 0 || parameters.layerIndex >= controller.layers.Length)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.LayerNotFound, $"Layer index {parameters.layerIndex} not found"));
            }

            var layer = controller.layers[parameters.layerIndex];
            var stateMachine = layer.stateMachine;

            // Find state
            AnimatorState state = FindStateRecursive(stateMachine, parameters.stateName);
            if (state == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.StateNotFound, $"State '{parameters.stateName}' not found"));
            }

            // Get blend tree from state
            if (!(state.motion is BlendTree blendTree))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.BlendTreeNotFound, $"State '{parameters.stateName}' does not have a blend tree"));
            }

            // Build result
            var result = BuildBlendTreeResult(state.name, blendTree);
            result.message = $"Retrieved blend tree '{blendTree.name}' from state '{state.name}'";

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private AnimatorState FindStateRecursive(AnimatorStateMachine stateMachine, string stateName)
        {
            foreach (var childState in stateMachine.states)
            {
                if (childState.state.name == stateName)
                    return childState.state;
            }

            foreach (var subSM in stateMachine.stateMachines)
            {
                var found = FindStateRecursive(subSM.stateMachine, stateName);
                if (found != null)
                    return found;
            }

            return null;
        }

        private BlendTreeDetailedResult BuildBlendTreeResult(string stateName, BlendTree blendTree)
        {
            var result = new BlendTreeDetailedResult
            {
                stateName = stateName,
                blendTreeName = blendTree.name,
                blendType = blendTree.blendType.ToString(),
                blendParameter = blendTree.blendParameter,
                blendParameterY = blendTree.blendParameterY,
                minThreshold = blendTree.minThreshold,
                maxThreshold = blendTree.maxThreshold,
                useAutomaticThresholds = blendTree.useAutomaticThresholds,
                children = new System.Collections.Generic.List<BlendTreeChildDetailedInfo>()
            };

            for (int i = 0; i < blendTree.children.Length; i++)
            {
                var child = blendTree.children[i];
                var childInfo = new BlendTreeChildDetailedInfo
                {
                    index = i,
                    threshold = child.threshold,
                    position = new Vector2Data(child.position),
                    timeScale = child.timeScale,
                    cycleOffset = child.cycleOffset,
                    mirror = child.mirror
                };

                if (child.motion != null)
                {
                    childInfo.motionName = child.motion.name;
                    childInfo.motionAssetPath = AssetDatabase.GetAssetPath(child.motion);

                    if (child.motion is BlendTree nestedBlendTree)
                    {
                        childInfo.motionType = "BlendTree";
                        childInfo.nestedBlendTree = BuildBlendTreeResult(stateName, nestedBlendTree);
                    }
                    else
                    {
                        childInfo.motionType = "AnimationClip";
                    }
                }

                result.children.Add(childInfo);
            }

            return result;
        }
    }
}
