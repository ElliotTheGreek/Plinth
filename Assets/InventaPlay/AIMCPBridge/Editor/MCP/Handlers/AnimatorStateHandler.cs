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
    /// Handler for creating new animator states
    /// </summary>
    public class CreateAnimatorStateHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "create_animator_state";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<CreateAnimatorStateParams>(request.parameters);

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
            AnimatorStateMachine stateMachine = layer.stateMachine;

            // Find target sub-state machine if specified (Phase 2 enhancement)
            if (!string.IsNullOrEmpty(parameters.subStateMachine))
            {
                stateMachine = FindSubStateMachineRecursive(layer.stateMachine, parameters.subStateMachine);
                if (stateMachine == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.StateNotFound, $"Sub-state machine '{parameters.subStateMachine}' not found"));
                }
            }

            // Check if state already exists
            foreach (var existingState in stateMachine.states)
            {
                if (existingState.state.name == parameters.stateName)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.StateExists, $"State '{parameters.stateName}' already exists"));
                }
            }

            // Record undo
            Undo.RecordObject(controller, "Create Animator State");

            // Calculate position if not provided
            Vector3 position = parameters.position != null ? parameters.position.ToVector3() : CalculateDefaultPosition(stateMachine);

            // Create the state
            var newState = stateMachine.AddState(parameters.stateName, position);

            // Optionally assign motion
            if (!string.IsNullOrEmpty(parameters.motionAssetPath))
            {
                Motion motion = null;
                if (!string.IsNullOrEmpty(parameters.motionClipName))
                {
                    motion = AssetDatabase.LoadAllAssetsAtPath(parameters.motionAssetPath)
                        .OfType<AnimationClip>()
                        .FirstOrDefault(c => c.name == parameters.motionClipName);
                }
                else
                {
                    motion = AssetDatabase.LoadAssetAtPath<Motion>(parameters.motionAssetPath);
                }
                if (motion != null)
                {
                    newState.motion = motion;
                }
                else
                {
                    Debug.LogWarning($"Failed to load motion at path: {parameters.motionAssetPath}" +
                        (string.IsNullOrEmpty(parameters.motionClipName) ? "" : $" (clip: {parameters.motionClipName})"));
                }
            }

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var result = new AnimatorStateResult
            {
                stateName = newState.name,
                stateHash = newState.nameHash,
                message = $"State '{newState.name}' created successfully"
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private Vector3 CalculateDefaultPosition(AnimatorStateMachine stateMachine)
        {
            // Find the bottom-most state and place new state below it
            float maxY = 0;
            foreach (var state in stateMachine.states)
            {
                if (state.position.y > maxY)
                    maxY = state.position.y;
            }

            return new Vector3(50, maxY + 100, 0);
        }

        private AnimatorStateMachine FindSubStateMachineRecursive(AnimatorStateMachine stateMachine, string name)
        {
            foreach (var ssm in stateMachine.stateMachines)
            {
                if (ssm.stateMachine.name == name)
                    return ssm.stateMachine;

                var found = FindSubStateMachineRecursive(ssm.stateMachine, name);
                if (found != null)
                    return found;
            }
            return null;
        }
    }

    /// <summary>
    /// Handler for deleting animator states
    /// </summary>
    public class DeleteAnimatorStateHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "delete_animator_state";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<DeleteAnimatorStateParams>(request.parameters);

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

            // Find the state
            AnimatorState stateToDelete = null;
            foreach (var childState in stateMachine.states)
            {
                if (childState.state.name == parameters.stateName)
                {
                    stateToDelete = childState.state;
                    break;
                }
            }

            if (stateToDelete == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.StateNotFound, $"State '{parameters.stateName}' not found"));
            }

            // Prevent deletion of default state
            if (stateToDelete == stateMachine.defaultState)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "Cannot delete default state. Set a different default state first."));
            }

            // Record undo
            Undo.RecordObject(controller, "Delete Animator State");

            // Delete the state (Unity automatically removes connected transitions)
            stateMachine.RemoveState(stateToDelete);

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var result = new SuccessResult
            {
                message = $"State '{parameters.stateName}' deleted successfully"
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }
    }

    /// <summary>
    /// Handler for modifying animator states
    /// </summary>
    public class ModifyAnimatorStateHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "modify_animator_state";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<ModifyAnimatorStateParams>(request.parameters);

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

            // Find the state
            AnimatorState stateToModify = null;
            ChildAnimatorState childStateToModify = default;
            int stateIndex = -1;
            var states = stateMachine.states;

            for (int i = 0; i < states.Length; i++)
            {
                if (states[i].state.name == parameters.stateName)
                {
                    stateToModify = states[i].state;
                    childStateToModify = states[i];
                    stateIndex = i;
                    break;
                }
            }

            if (stateToModify == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.StateNotFound, $"State '{parameters.stateName}' not found"));
            }

            // Record undo
            Undo.RecordObject(controller, "Modify Animator State");

            // Modify motion if provided
            if (!string.IsNullOrEmpty(parameters.motionAssetPath))
            {
                Motion motion = null;
                if (!string.IsNullOrEmpty(parameters.motionClipName))
                {
                    motion = AssetDatabase.LoadAllAssetsAtPath(parameters.motionAssetPath)
                        .OfType<AnimationClip>()
                        .FirstOrDefault(c => c.name == parameters.motionClipName);
                }
                else
                {
                    motion = AssetDatabase.LoadAssetAtPath<Motion>(parameters.motionAssetPath);
                }
                if (motion != null)
                {
                    stateToModify.motion = motion;
                }
                else
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidMotion,
                        $"Failed to load motion at path: {parameters.motionAssetPath}" +
                        (string.IsNullOrEmpty(parameters.motionClipName) ? "" : $" (clip: {parameters.motionClipName})")));
                }
            }

            // Modify speed if provided
            if (parameters.speed.HasValue)
                stateToModify.speed = parameters.speed.Value;

            // Modify speed parameter if provided
            if (!string.IsNullOrEmpty(parameters.speedParameter))
                stateToModify.speedParameter = parameters.speedParameter;

            // Modify time parameter if provided
            if (!string.IsNullOrEmpty(parameters.timeParameter))
                stateToModify.timeParameter = parameters.timeParameter;

            // Modify writeDefaultValues if provided
            if (parameters.writeDefaultValues.HasValue)
                stateToModify.writeDefaultValues = parameters.writeDefaultValues.Value;

            // Modify iKOnFeet if provided
            if (parameters.iKOnFeet.HasValue)
                stateToModify.iKOnFeet = parameters.iKOnFeet.Value;

            // Modify mirror if provided
            if (parameters.mirror.HasValue)
                stateToModify.mirror = parameters.mirror.Value;

            // Modify tag if provided
            if (!string.IsNullOrEmpty(parameters.tag))
                stateToModify.tag = parameters.tag;

            // Modify cycleOffset if provided
            if (parameters.cycleOffset.HasValue)
                stateToModify.cycleOffset = parameters.cycleOffset.Value;

            // Modify position if provided (need to use struct pattern)
            if (parameters.position != null)
            {
                childStateToModify.position = parameters.position.ToVector3();
                states[stateIndex] = childStateToModify;
                stateMachine.states = states;
            }

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var result = new AnimatorStateResult
            {
                stateName = stateToModify.name,
                stateHash = stateToModify.nameHash,
                message = $"State '{stateToModify.name}' modified successfully"
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }
    }
}
