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
    /// Handler for clearing all states and transitions from an animator layer
    /// </summary>
    public class ClearAnimatorLayerHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "clear_animator_layer";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<ClearAnimatorLayerParams>(request.parameters);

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

            // Record undo
            Undo.RecordObject(controller, "Clear Animator Layer");

            var layer = controller.layers[parameters.layerIndex];
            var stateMachine = layer.stateMachine;

            int statesRemoved = 0;
            int transitionsRemoved = 0;
            int subStateMachinesRemoved = 0;

            // Count and remove sub-state machines first
            var subStateMachines = stateMachine.stateMachines.ToArray();
            subStateMachinesRemoved = subStateMachines.Length;
            foreach (var ssm in subStateMachines)
            {
                stateMachine.RemoveStateMachine(ssm.stateMachine);
            }

            // Count Any State transitions
            transitionsRemoved += stateMachine.anyStateTransitions.Length;

            // Clear Any State transitions
            stateMachine.anyStateTransitions = new AnimatorStateTransition[0];

            // Count Entry transitions
            transitionsRemoved += stateMachine.entryTransitions.Length;

            // Clear Entry transitions
            stateMachine.entryTransitions = new AnimatorTransition[0];

            // Count and remove states (and their transitions)
            var states = stateMachine.states.ToArray();
            statesRemoved = states.Length;
            foreach (var childState in states)
            {
                transitionsRemoved += childState.state.transitions.Length;
                stateMachine.RemoveState(childState.state);
            }

            // Optionally clear parameters
            if (!parameters.keepParameters)
            {
                var parameterCount = controller.parameters.Length;
                for (int i = parameterCount - 1; i >= 0; i--)
                {
                    controller.RemoveParameter(i);
                }
            }

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var result = new ClearAnimatorLayerResult
            {
                statesRemoved = statesRemoved,
                transitionsRemoved = transitionsRemoved,
                subStateMachinesRemoved = subStateMachinesRemoved,
                message = $"Cleared layer {parameters.layerIndex}: {statesRemoved} states, {transitionsRemoved} transitions, {subStateMachinesRemoved} sub-state machines removed"
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }
    }

    /// <summary>
    /// Handler for clearing transitions from a specific state
    /// </summary>
    public class ClearStateTransitionsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "clear_state_transitions";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<ClearStateTransitionsParams>(request.parameters);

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

            // Find the target state
            AnimatorState targetState = FindStateRecursive(stateMachine, parameters.stateName);
            if (targetState == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.StateNotFound, $"State '{parameters.stateName}' not found"));
            }

            // Record undo
            Undo.RecordObject(controller, "Clear State Transitions");

            int transitionsRemoved = 0;
            string direction = parameters.direction ?? "both";

            // Clear outgoing transitions (from this state)
            if (direction == "outgoing" || direction == "both")
            {
                int outgoingCount = targetState.transitions.Length;
                targetState.transitions = new AnimatorStateTransition[0];
                transitionsRemoved += outgoingCount;
            }

            // Clear incoming transitions (from other states to this state)
            if (direction == "incoming" || direction == "both")
            {
                transitionsRemoved += ClearIncomingTransitions(stateMachine, targetState);
            }

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var result = new ClearStateTransitionsResult
            {
                transitionsRemoved = transitionsRemoved,
                message = $"Cleared {transitionsRemoved} {direction} transitions from state '{parameters.stateName}'"
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private AnimatorState FindStateRecursive(AnimatorStateMachine stateMachine, string stateName)
        {
            // Search in current state machine
            foreach (var childState in stateMachine.states)
            {
                if (childState.state.name == stateName)
                    return childState.state;
            }

            // Search in sub-state machines
            foreach (var subSM in stateMachine.stateMachines)
            {
                var found = FindStateRecursive(subSM.stateMachine, stateName);
                if (found != null)
                    return found;
            }

            return null;
        }

        private int ClearIncomingTransitions(AnimatorStateMachine stateMachine, AnimatorState targetState)
        {
            int removed = 0;

            // Check Any State transitions
            var anyStateTransitions = stateMachine.anyStateTransitions.ToList();
            int beforeCount = anyStateTransitions.Count;
            anyStateTransitions.RemoveAll(t => t.destinationState == targetState);
            removed += beforeCount - anyStateTransitions.Count;
            stateMachine.anyStateTransitions = anyStateTransitions.ToArray();

            // Check Entry transitions
            var entryTransitions = stateMachine.entryTransitions.ToList();
            beforeCount = entryTransitions.Count;
            entryTransitions.RemoveAll(t => t.destinationState == targetState);
            removed += beforeCount - entryTransitions.Count;
            stateMachine.entryTransitions = entryTransitions.ToArray();

            // Check transitions from all states
            foreach (var childState in stateMachine.states)
            {
                var transitions = childState.state.transitions.ToList();
                beforeCount = transitions.Count;
                transitions.RemoveAll(t => t.destinationState == targetState);
                removed += beforeCount - transitions.Count;
                childState.state.transitions = transitions.ToArray();
            }

            // Recursively check sub-state machines
            foreach (var subSM in stateMachine.stateMachines)
            {
                removed += ClearIncomingTransitions(subSM.stateMachine, targetState);
            }

            return removed;
        }
    }
}
