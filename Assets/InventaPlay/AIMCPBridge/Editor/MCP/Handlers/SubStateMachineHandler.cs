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
    /// Handler for creating sub-state machines
    /// </summary>
    public class CreateSubStateMachineHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "create_sub_state_machine";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<CreateSubStateMachineParams>(request.parameters);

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

            if (string.IsNullOrEmpty(parameters.name))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "name is required"));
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
            AnimatorStateMachine parentSM = layer.stateMachine;

            // Find parent sub-state machine if specified
            if (!string.IsNullOrEmpty(parameters.parentStateMachine))
            {
                parentSM = FindSubStateMachineRecursive(layer.stateMachine, parameters.parentStateMachine);
                if (parentSM == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.StateNotFound, $"Parent sub-state machine '{parameters.parentStateMachine}' not found"));
                }
            }

            // Check if sub-state machine already exists
            foreach (var ssm in parentSM.stateMachines)
            {
                if (ssm.stateMachine.name == parameters.name)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.StateExists, $"Sub-state machine '{parameters.name}' already exists"));
                }
            }

            // Record undo
            Undo.RecordObject(controller, "Create Sub-State Machine");

            // Calculate position
            Vector3 position = Vector3.zero;
            if (parameters.position != null)
            {
                position = new Vector3(parameters.position.x, parameters.position.y, 0);
            }
            else
            {
                // Auto-calculate position based on existing sub-state machines
                float maxX = 300;
                foreach (var ssm in parentSM.stateMachines)
                {
                    if (ssm.position.x > maxX)
                        maxX = ssm.position.x;
                }
                position = new Vector3(maxX + 300, 0, 0);
            }

            // Create the sub-state machine
            var newSubSM = parentSM.AddStateMachine(parameters.name, position);

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var result = new SubStateMachineResult
            {
                name = newSubSM.name,
                message = $"Sub-state machine '{newSubSM.name}' created successfully"
            };

            return Task.FromResult(SuccessResponse(request.id, result));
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
    /// Handler for deleting sub-state machines
    /// </summary>
    public class DeleteSubStateMachineHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "delete_sub_state_machine";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<DeleteSubStateMachineParams>(request.parameters);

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

            if (string.IsNullOrEmpty(parameters.name))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "name is required"));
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

            // Find the sub-state machine and its parent
            var (targetSSM, parentSM) = FindSubStateMachineWithParent(layer.stateMachine, parameters.name);
            if (targetSSM == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.StateNotFound, $"Sub-state machine '{parameters.name}' not found"));
            }

            // Record undo
            Undo.RecordObject(controller, "Delete Sub-State Machine");

            // Remove the sub-state machine
            parentSM.RemoveStateMachine(targetSSM);

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var result = new SubStateMachineResult
            {
                name = parameters.name,
                message = $"Sub-state machine '{parameters.name}' deleted successfully"
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private (AnimatorStateMachine target, AnimatorStateMachine parent) FindSubStateMachineWithParent(
            AnimatorStateMachine stateMachine, string name)
        {
            foreach (var ssm in stateMachine.stateMachines)
            {
                if (ssm.stateMachine.name == name)
                    return (ssm.stateMachine, stateMachine);

                var found = FindSubStateMachineWithParent(ssm.stateMachine, name);
                if (found.target != null)
                    return found;
            }
            return (null, null);
        }
    }

    /// <summary>
    /// Handler for setting the default state of a layer or sub-state machine
    /// </summary>
    public class SetDefaultStateHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_default_state";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<SetDefaultStateParams>(request.parameters);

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
            AnimatorStateMachine targetSM = layer.stateMachine;

            // Find target sub-state machine if specified
            if (!string.IsNullOrEmpty(parameters.subStateMachine))
            {
                targetSM = FindSubStateMachineRecursive(layer.stateMachine, parameters.subStateMachine);
                if (targetSM == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.StateNotFound, $"Sub-state machine '{parameters.subStateMachine}' not found"));
                }
            }

            // Find the state within the target state machine
            AnimatorState targetState = null;
            foreach (var childState in targetSM.states)
            {
                if (childState.state.name == parameters.stateName)
                {
                    targetState = childState.state;
                    break;
                }
            }

            if (targetState == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.StateNotFound, $"State '{parameters.stateName}' not found in target state machine"));
            }

            // Record undo
            Undo.RecordObject(controller, "Set Default State");

            // Set the default state
            targetSM.defaultState = targetState;

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var result = new SuccessResult
            {
                message = $"Default state set to '{parameters.stateName}'"
            };

            return Task.FromResult(SuccessResponse(request.id, result));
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
    /// Handler for creating entry transitions with conditions
    /// </summary>
    public class CreateEntryTransitionHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "create_entry_transition";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<CreateEntryTransitionParams>(request.parameters);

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

            if (string.IsNullOrEmpty(parameters.destinationState))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "destinationState is required"));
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
            AnimatorStateMachine targetSM = layer.stateMachine;

            // Find target sub-state machine if specified
            if (!string.IsNullOrEmpty(parameters.subStateMachine))
            {
                targetSM = FindSubStateMachineRecursive(layer.stateMachine, parameters.subStateMachine);
                if (targetSM == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.StateNotFound, $"Sub-state machine '{parameters.subStateMachine}' not found"));
                }
            }

            // Find the destination state
            AnimatorState destState = null;
            foreach (var childState in targetSM.states)
            {
                if (childState.state.name == parameters.destinationState)
                {
                    destState = childState.state;
                    break;
                }
            }

            if (destState == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.StateNotFound, $"Destination state '{parameters.destinationState}' not found"));
            }

            // Record undo
            Undo.RecordObject(controller, "Create Entry Transition");

            // Create the entry transition
            var entryTransition = targetSM.AddEntryTransition(destState);

            // Add conditions if specified
            if (parameters.conditions != null && parameters.conditions.Count > 0)
            {
                foreach (var condition in parameters.conditions)
                {
                    var mode = ParseConditionMode(condition.mode);
                    entryTransition.AddCondition(mode, condition.threshold, condition.parameter);
                }
            }

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var result = new EntryTransitionResult
            {
                transitionId = $"Entry_{parameters.destinationState}_{targetSM.entryTransitions.Length - 1}",
                destinationState = parameters.destinationState,
                conditionCount = parameters.conditions?.Count ?? 0,
                message = $"Entry transition to '{parameters.destinationState}' created successfully"
            };

            return Task.FromResult(SuccessResponse(request.id, result));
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

        private AnimatorConditionMode ParseConditionMode(string mode)
        {
            switch (mode)
            {
                case "If": return AnimatorConditionMode.If;
                case "IfNot": return AnimatorConditionMode.IfNot;
                case "Greater": return AnimatorConditionMode.Greater;
                case "Less": return AnimatorConditionMode.Less;
                case "Equals": return AnimatorConditionMode.Equals;
                case "NotEqual": return AnimatorConditionMode.NotEqual;
                default: return AnimatorConditionMode.If;
            }
        }
    }
}
