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
    /// Handler for creating animator transitions
    /// </summary>
    public class CreateAnimatorTransitionHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "create_animator_transition";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<CreateAnimatorTransitionParams>(request.parameters);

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

            var layer = controller.layers[parameters.layerIndex];
            var stateMachine = layer.stateMachine;

            // Record undo
            Undo.RecordObject(controller, "Create Animator Transition");

            AnimatorTransitionBase createdTransition = null;
            string transitionId = "";

            // Handle different transition types
            if (parameters.sourceState == "Entry")
            {
                // Entry transition
                var destState = FindState(stateMachine, parameters.destinationState);
                if (destState == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.StateNotFound, $"Destination state '{parameters.destinationState}' not found"));
                }

                var transition = stateMachine.AddEntryTransition(destState);
                // Note: Entry transitions (AnimatorTransition) don't have all the same properties as state transitions
                createdTransition = transition;

                int index = stateMachine.entryTransitions.Length - 1;
                transitionId = $"Entry_{parameters.destinationState}_{index}";
            }
            else if (parameters.sourceState == "Any State")
            {
                // Any State transition
                var destState = FindState(stateMachine, parameters.destinationState);
                if (destState == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.StateNotFound, $"Destination state '{parameters.destinationState}' not found"));
                }

                var transition = stateMachine.AddAnyStateTransition(destState);
                transition.duration = parameters.duration;
                transition.exitTime = parameters.exitTime;
                transition.hasExitTime = parameters.hasExitTime;
                createdTransition = transition;

                int index = stateMachine.anyStateTransitions.Length - 1;
                transitionId = $"Any State_{parameters.destinationState}_{index}";
            }
            else if (parameters.destinationState == "Exit")
            {
                // Exit transition
                var sourceState = FindState(stateMachine, parameters.sourceState);
                if (sourceState == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.StateNotFound, $"Source state '{parameters.sourceState}' not found"));
                }

                var transition = sourceState.AddExitTransition();
                transition.duration = parameters.duration;
                transition.exitTime = parameters.exitTime;
                transition.hasExitTime = parameters.hasExitTime;
                createdTransition = transition;

                int index = sourceState.transitions.Length - 1;
                transitionId = $"{parameters.sourceState}_Exit_{index}";
            }
            else
            {
                // State-to-state transition
                var sourceState = FindState(stateMachine, parameters.sourceState);
                if (sourceState == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.StateNotFound, $"Source state '{parameters.sourceState}' not found"));
                }

                var destState = FindState(stateMachine, parameters.destinationState);
                if (destState == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.StateNotFound, $"Destination state '{parameters.destinationState}' not found"));
                }

                var transition = sourceState.AddTransition(destState);
                transition.duration = parameters.duration;
                transition.exitTime = parameters.exitTime;
                transition.hasExitTime = parameters.hasExitTime;
                createdTransition = transition;

                int index = sourceState.transitions.Length - 1;
                transitionId = $"{parameters.sourceState}_{parameters.destinationState}_{index}";
            }

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var result = new AnimatorTransitionResult
            {
                transitionId = transitionId,
                message = $"Transition created successfully: {transitionId}"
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
    }

    /// <summary>
    /// Handler for deleting animator transitions
    /// </summary>
    public class DeleteAnimatorTransitionHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "delete_animator_transition";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<DeleteAnimatorTransitionParams>(request.parameters);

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

            if (string.IsNullOrEmpty(parameters.transitionId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "transitionId is required"));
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

            // Parse transition ID (pass stateMachine to handle state names with underscores)
            var (source, dest, index) = ParseTransitionId(parameters.transitionId, stateMachine);
            if (source == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, $"Invalid transitionId format: {parameters.transitionId}"));
            }

            // Record undo
            Undo.RecordObject(controller, "Delete Animator Transition");

            bool deleted = false;

            // Handle different transition types
            if (source == "Entry")
            {
                // Entry transition
                if (index >= 0 && index < stateMachine.entryTransitions.Length)
                {
                    stateMachine.RemoveEntryTransition(stateMachine.entryTransitions[index]);
                    deleted = true;
                }
            }
            else if (source == "Any State")
            {
                // Any State transition
                if (index >= 0 && index < stateMachine.anyStateTransitions.Length)
                {
                    stateMachine.RemoveAnyStateTransition(stateMachine.anyStateTransitions[index]);
                    deleted = true;
                }
            }
            else
            {
                // State-to-state or exit transition
                var sourceState = FindState(stateMachine, source);
                if (sourceState != null)
                {
                    if (index >= 0 && index < sourceState.transitions.Length)
                    {
                        sourceState.RemoveTransition(sourceState.transitions[index]);
                        deleted = true;
                    }
                }
            }

            if (!deleted)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.TransitionNotFound, $"Transition '{parameters.transitionId}' not found"));
            }

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var result = new SuccessResult
            {
                message = $"Transition '{parameters.transitionId}' deleted successfully"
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

        private (string source, string dest, int index) ParseTransitionId(string transitionId, AnimatorStateMachine stateMachine = null)
        {
            // Format: "{source}_{dest}_{index}"
            var parts = transitionId.Split('_');
            if (parts.Length < 3)
                return (null, null, -1);

            // Parse index from the last part
            if (!int.TryParse(parts[parts.Length - 1], out int idx))
                return (null, null, -1);

            // Handle "Any State" special case
            if (parts[0] == "Any State")
            {
                string dest = string.Join("_", parts.Skip(1).Take(parts.Length - 2));
                return ("Any State", dest, idx);
            }

            // Handle "Entry" special case
            if (parts[0] == "Entry")
            {
                string dest = string.Join("_", parts.Skip(1).Take(parts.Length - 2));
                return ("Entry", dest, idx);
            }

            // For state-to-state transitions, we need to find the correct split point
            // since both source and dest state names can contain underscores
            if (stateMachine != null)
            {
                var stateNames = stateMachine.states.Select(s => s.state.name).ToList();
                stateNames.Add("Exit");

                for (int i = 1; i < parts.Length - 1; i++)
                {
                    string potentialSource = string.Join("_", parts.Take(i));
                    string potentialDest = string.Join("_", parts.Skip(i).Take(parts.Length - 1 - i));

                    if (stateNames.Contains(potentialSource) && stateNames.Contains(potentialDest))
                    {
                        return (potentialSource, potentialDest, idx);
                    }
                }
            }

            // Fallback: assume simple case
            string dest_final = parts[parts.Length - 2];
            string source = string.Join("_", parts.Take(parts.Length - 2));
            return (source, dest_final, idx);
        }
    }

    /// <summary>
    /// Handler for modifying animator transitions
    /// </summary>
    public class ModifyAnimatorTransitionHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "modify_animator_transition";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<ModifyAnimatorTransitionParams>(request.parameters);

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

            if (string.IsNullOrEmpty(parameters.transitionId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "transitionId is required"));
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

            // Parse transition ID (pass stateMachine to handle state names with underscores)
            var (source, dest, index) = ParseTransitionId(parameters.transitionId, stateMachine);
            if (source == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, $"Invalid transitionId format: {parameters.transitionId}"));
            }

            // Record undo
            Undo.RecordObject(controller, "Modify Animator Transition");

            AnimatorStateTransition stateTransition = null;
            AnimatorTransition entryTransition = null;

            // Find the transition
            if (source == "Entry")
            {
                if (index >= 0 && index < stateMachine.entryTransitions.Length)
                {
                    entryTransition = stateMachine.entryTransitions[index];
                }
            }
            else if (source == "Any State")
            {
                if (index >= 0 && index < stateMachine.anyStateTransitions.Length)
                {
                    stateTransition = stateMachine.anyStateTransitions[index];
                }
            }
            else
            {
                var sourceState = FindState(stateMachine, source);
                if (sourceState != null && index >= 0 && index < sourceState.transitions.Length)
                {
                    stateTransition = sourceState.transitions[index];
                }
            }

            if (stateTransition == null && entryTransition == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.TransitionNotFound, $"Transition '{parameters.transitionId}' not found"));
            }

            // Apply modifications (Entry transitions don't support all properties)
            if (stateTransition != null)
            {
                if (parameters.duration.HasValue)
                    stateTransition.duration = parameters.duration.Value;

                if (parameters.exitTime.HasValue)
                    stateTransition.exitTime = parameters.exitTime.Value;

                if (parameters.hasExitTime.HasValue)
                    stateTransition.hasExitTime = parameters.hasExitTime.Value;

                if (parameters.hasFixedDuration.HasValue)
                    stateTransition.hasFixedDuration = parameters.hasFixedDuration.Value;

                if (parameters.offset.HasValue)
                    stateTransition.offset = parameters.offset.Value;

                if (parameters.canTransitionToSelf.HasValue)
                    stateTransition.canTransitionToSelf = parameters.canTransitionToSelf.Value;

                if (parameters.solo.HasValue)
                    stateTransition.solo = parameters.solo.Value;

                if (parameters.mute.HasValue)
                    stateTransition.mute = parameters.mute.Value;

                if (!string.IsNullOrEmpty(parameters.interruptionSource))
                {
                    stateTransition.interruptionSource = ParseInterruptionSource(parameters.interruptionSource);
                }

                if (parameters.orderedInterruption.HasValue)
                    stateTransition.orderedInterruption = parameters.orderedInterruption.Value;
            }
            // Entry transitions have limited properties
            // Note: Entry transitions don't support most of these properties

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var result = new AnimatorTransitionResult
            {
                transitionId = parameters.transitionId,
                message = $"Transition '{parameters.transitionId}' modified successfully"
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

        private (string source, string dest, int index) ParseTransitionId(string transitionId, AnimatorStateMachine stateMachine = null)
        {
            var parts = transitionId.Split('_');
            if (parts.Length < 3)
                return (null, null, -1);

            // Parse index from the last part
            if (!int.TryParse(parts[parts.Length - 1], out int idx))
                return (null, null, -1);

            // Handle "Any State" special case
            if (parts[0] == "Any State")
            {
                string dest = string.Join("_", parts.Skip(1).Take(parts.Length - 2));
                return ("Any State", dest, idx);
            }

            // Handle "Entry" special case
            if (parts[0] == "Entry")
            {
                string dest = string.Join("_", parts.Skip(1).Take(parts.Length - 2));
                return ("Entry", dest, idx);
            }

            // For state-to-state transitions, we need to find the correct split point
            // since both source and dest state names can contain underscores
            if (stateMachine != null)
            {
                var stateNames = stateMachine.states.Select(s => s.state.name).ToList();
                stateNames.Add("Exit");

                for (int i = 1; i < parts.Length - 1; i++)
                {
                    string potentialSource = string.Join("_", parts.Take(i));
                    string potentialDest = string.Join("_", parts.Skip(i).Take(parts.Length - 1 - i));

                    if (stateNames.Contains(potentialSource) && stateNames.Contains(potentialDest))
                    {
                        return (potentialSource, potentialDest, idx);
                    }
                }
            }

            // Fallback: assume simple case
            string dest_final = parts[parts.Length - 2];
            string source = string.Join("_", parts.Take(parts.Length - 2));
            return (source, dest_final, idx);
        }

        private TransitionInterruptionSource ParseInterruptionSource(string str)
        {
            switch (str)
            {
                case "Source": return TransitionInterruptionSource.Source;
                case "Destination": return TransitionInterruptionSource.Destination;
                case "SourceThenDestination": return TransitionInterruptionSource.SourceThenDestination;
                case "DestinationThenSource": return TransitionInterruptionSource.DestinationThenSource;
                default: return TransitionInterruptionSource.None;
            }
        }
    }

    /// <summary>
    /// Handler for modifying transition conditions
    /// </summary>
    public class ModifyTransitionConditionsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "modify_transition_conditions";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<ModifyTransitionConditionsParams>(request.parameters);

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

            if (string.IsNullOrEmpty(parameters.transitionId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "transitionId is required"));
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

            // Parse transition ID (pass stateMachine to handle state names with underscores)
            var (source, dest, index) = ParseTransitionId(parameters.transitionId, stateMachine);
            if (source == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, $"Invalid transitionId format: {parameters.transitionId}"));
            }

            // Record undo
            Undo.RecordObject(controller, "Modify Transition Conditions");

            AnimatorTransitionBase transition = null;

            // Find the transition
            if (source == "Entry")
            {
                if (index >= 0 && index < stateMachine.entryTransitions.Length)
                {
                    transition = stateMachine.entryTransitions[index];
                }
            }
            else if (source == "Any State")
            {
                if (index >= 0 && index < stateMachine.anyStateTransitions.Length)
                {
                    transition = stateMachine.anyStateTransitions[index];
                }
            }
            else
            {
                var sourceState = FindState(stateMachine, source);
                if (sourceState != null && index >= 0 && index < sourceState.transitions.Length)
                {
                    transition = sourceState.transitions[index];
                }
            }

            if (transition == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.TransitionNotFound, $"Transition '{parameters.transitionId}' not found"));
            }

            // Process operations
            foreach (var operation in parameters.operations)
            {
                if (operation.operation == "add")
                {
                    var mode = ParseConditionMode(operation.mode);
                    transition.AddCondition(mode, operation.threshold, operation.parameter);
                }
                else if (operation.operation == "remove")
                {
                    // Find and remove matching condition
                    var conditions = transition.conditions;
                    for (int i = conditions.Length - 1; i >= 0; i--)
                    {
                        var cond = conditions[i];
                        if (cond.parameter == operation.parameter &&
                            cond.mode.ToString() == operation.mode &&
                            Mathf.Approximately(cond.threshold, operation.threshold))
                        {
                            transition.RemoveCondition(cond);
                            break;
                        }
                    }
                }
            }

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            var result = new AnimatorTransitionResult
            {
                transitionId = parameters.transitionId,
                message = $"Transition conditions modified successfully"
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

        private (string source, string dest, int index) ParseTransitionId(string transitionId, AnimatorStateMachine stateMachine = null)
        {
            var parts = transitionId.Split('_');
            if (parts.Length < 3)
                return (null, null, -1);

            // Parse index from the last part
            if (!int.TryParse(parts[parts.Length - 1], out int idx))
                return (null, null, -1);

            // Handle "Any State" special case
            if (parts[0] == "Any State")
            {
                string dest = string.Join("_", parts.Skip(1).Take(parts.Length - 2));
                return ("Any State", dest, idx);
            }

            // Handle "Entry" special case
            if (parts[0] == "Entry")
            {
                string dest = string.Join("_", parts.Skip(1).Take(parts.Length - 2));
                return ("Entry", dest, idx);
            }

            // For state-to-state transitions, we need to find the correct split point
            // since both source and dest state names can contain underscores
            // Build the middle part (without the index at the end)
            string middlePart = string.Join("_", parts.Take(parts.Length - 1));

            // If we have a state machine, use it to find valid state names
            if (stateMachine != null)
            {
                var stateNames = stateMachine.states.Select(s => s.state.name).ToList();
                stateNames.Add("Exit"); // Add Exit as a valid destination

                // Try all possible split points to find valid source and dest
                for (int i = 1; i < parts.Length - 1; i++)
                {
                    string potentialSource = string.Join("_", parts.Take(i));
                    string potentialDest = string.Join("_", parts.Skip(i).Take(parts.Length - 1 - i));

                    bool sourceValid = stateNames.Contains(potentialSource);
                    bool destValid = stateNames.Contains(potentialDest);

                    if (sourceValid && destValid)
                    {
                        return (potentialSource, potentialDest, idx);
                    }
                }
            }

            // Fallback: assume simple case where dest is second-to-last part
            // This handles cases like "Walking_Running_0" correctly
            string dest_final = parts[parts.Length - 2];
            string source = string.Join("_", parts.Take(parts.Length - 2));
            return (source, dest_final, idx);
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
