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
    public class OrganizeAnimatorStatesHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "organize_animator_states";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<OrganizeAnimatorStatesParams>(request.parameters);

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

            // Record undo
            Undo.RecordObject(controller, "Organize Animator States");

            // Perform organization
            var result = OrganizeStates(controller, parameters);

            // Mark dirty and save
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private OrganizeAnimatorStatesResult OrganizeStates(
            AnimatorController controller,
            OrganizeAnimatorStatesParams parameters)
        {
            var result = new OrganizeAnimatorStatesResult();
            int totalStates = 0;

            // Determine which layers to process
            int startLayer = parameters.layerIndex >= 0 ? parameters.layerIndex : 0;
            int endLayer = parameters.layerIndex >= 0 ? parameters.layerIndex + 1 : controller.layers.Length;

            for (int layerIdx = startLayer; layerIdx < endLayer; layerIdx++)
            {
                if (layerIdx >= controller.layers.Length) break;

                var layer = controller.layers[layerIdx];
                int statesInLayer = OrganizeStateMachine(
                    layer.stateMachine,
                    parameters,
                    result.warnings,
                    Vector3.zero  // Start position for the layer
                );

                totalStates += statesInLayer;
                result.layersProcessed++;
            }

            result.statesOrganized = totalStates;
            result.summary = $"Organized {totalStates} states across {result.layersProcessed} layer(s) using {parameters.layoutAlgorithm} algorithm.";

            return result;
        }

        private int OrganizeStateMachine(
            AnimatorStateMachine stateMachine,
            OrganizeAnimatorStatesParams parameters,
            List<string> warnings,
            Vector3 basePosition)
        {
            var states = stateMachine.states;
            if (states.Length == 0) return 0;

            // Choose layout algorithm
            switch (parameters.layoutAlgorithm)
            {
                case "smart_grid":
                    OrganizeSmartGrid(stateMachine, states, parameters, warnings, basePosition);
                    break;
                case "flow_hierarchical":
                    OrganizeFlowHierarchical(stateMachine, states, parameters, warnings, basePosition);
                    break;
                case "simple_grid":
                default:
                    OrganizeSimpleGrid(stateMachine, states, parameters, basePosition);
                    break;
            }

            return states.Length;
        }

        // ALGORITHM 1: Smart Grid with Logical Grouping
        private void OrganizeSmartGrid(
            AnimatorStateMachine stateMachine,
            ChildAnimatorState[] states,
            OrganizeAnimatorStatesParams parameters,
            List<string> warnings,
            Vector3 basePosition)
        {
            if (!parameters.groupByStateType)
            {
                OrganizeSimpleGrid(stateMachine, states, parameters, basePosition);
                return;
            }

            // Group states by type/purpose - track original indices
            var groups = new Dictionary<string, List<int>>
            {
                ["entry_idle"] = new List<int>(),
                ["locomotion"] = new List<int>(),
                ["actions"] = new List<int>(),
                ["special"] = new List<int>(),
                ["other"] = new List<int>()
            };

            for (int i = 0; i < states.Length; i++)
            {
                string stateName = states[i].state.name.ToLower();

                // Categorize based on common naming patterns
                if (stateName.Contains("idle") || stateName.Contains("stand") || states[i].state == stateMachine.defaultState)
                    groups["entry_idle"].Add(i);
                else if (stateName.Contains("walk") || stateName.Contains("run") || stateName.Contains("sprint") ||
                         stateName.Contains("crouch") || stateName.Contains("move"))
                    groups["locomotion"].Add(i);
                else if (stateName.Contains("attack") || stateName.Contains("shoot") || stateName.Contains("jump") ||
                         stateName.Contains("climb") || stateName.Contains("interact") || stateName.Contains("sit"))
                    groups["actions"].Add(i);
                else if (stateName.Contains("death") || stateName.Contains("hurt") || stateName.Contains("stun"))
                    groups["special"].Add(i);
                else
                    groups["other"].Add(i);
            }

            // Layout groups vertically with spacing
            float currentY = basePosition.y;
            float maxX = basePosition.x;

            foreach (var groupKvp in groups)
            {
                if (groupKvp.Value.Count == 0) continue;

                float groupY = currentY;
                float groupX = basePosition.x;
                int itemsInRow = Math.Min(4, groupKvp.Value.Count); // Max 4 states per row
                int row = 0;

                for (int i = 0; i < groupKvp.Value.Count; i++)
                {
                    if (i > 0 && i % itemsInRow == 0)
                    {
                        row++;
                        groupX = basePosition.x;
                    }

                    int stateIndex = groupKvp.Value[i];
                    var childState = states[stateIndex];
                    childState.position = new Vector3(
                        groupX,
                        groupY + (row * parameters.verticalSpacing),
                        0
                    );
                    states[stateIndex] = childState; // Write back to original array

                    groupX += parameters.horizontalSpacing;
                    maxX = Math.Max(maxX, groupX);
                }

                // Move to next group
                currentY += ((row + 1) * parameters.verticalSpacing) + parameters.verticalSpacing * 0.5f;
            }

            // Apply the modified states array back to the state machine
            stateMachine.states = states;
        }

        // ALGORITHM 2: Flow Hierarchical (follows transition connections)
        private void OrganizeFlowHierarchical(
            AnimatorStateMachine stateMachine,
            ChildAnimatorState[] states,
            OrganizeAnimatorStatesParams parameters,
            List<string> warnings,
            Vector3 basePosition)
        {
            var processedStates = new HashSet<AnimatorState>();
            var layers = new List<List<int>>(); // Track indices instead

            // Start with entry state (default state)
            if (stateMachine.defaultState != null)
            {
                int defaultIndex = Array.FindIndex(states, s => s.state == stateMachine.defaultState);
                if (defaultIndex >= 0)
                {
                    layers.Add(new List<int> { defaultIndex });
                    processedStates.Add(states[defaultIndex].state);

                    // BFS to find connected states
                    int currentLayer = 0;
                    while (currentLayer < layers.Count)
                    {
                        var nextLayer = new List<int>();

                        foreach (var stateIndex in layers[currentLayer])
                        {
                            foreach (var transition in states[stateIndex].state.transitions)
                            {
                                if (transition.destinationState != null && !processedStates.Contains(transition.destinationState))
                                {
                                    int destIndex = Array.FindIndex(states, s => s.state == transition.destinationState);
                                    if (destIndex >= 0)
                                    {
                                        nextLayer.Add(destIndex);
                                        processedStates.Add(states[destIndex].state);
                                    }
                                }
                            }
                        }

                        if (nextLayer.Count > 0)
                            layers.Add(nextLayer);

                        currentLayer++;
                    }
                }
            }

            // Add unprocessed states at the end
            var unprocessedLayer = new List<int>();
            for (int i = 0; i < states.Length; i++)
            {
                if (!processedStates.Contains(states[i].state))
                {
                    unprocessedLayer.Add(i);
                }
            }
            if (unprocessedLayer.Count > 0)
            {
                layers.Add(unprocessedLayer);
                warnings.Add($"Found {unprocessedLayer.Count} unreachable state(s) in layer");
            }

            // Position states by layers
            float currentY = basePosition.y;
            foreach (var layer in layers)
            {
                float layerX = basePosition.x;
                float itemWidth = parameters.horizontalSpacing;
                int itemsInRow = Math.Min(5, layer.Count);
                int row = 0;

                for (int i = 0; i < layer.Count; i++)
                {
                    if (i > 0 && i % itemsInRow == 0)
                    {
                        row++;
                        layerX = basePosition.x;
                    }

                    int stateIndex = layer[i];
                    var childState = states[stateIndex];
                    childState.position = new Vector3(
                        layerX,
                        currentY + (row * parameters.verticalSpacing),
                        0
                    );
                    states[stateIndex] = childState; // Write back to original array

                    layerX += itemWidth;
                }

                currentY += ((row + 1) * parameters.verticalSpacing) + parameters.verticalSpacing;
            }

            // Apply the modified states array back to the state machine
            stateMachine.states = states;
        }

        // ALGORITHM 3: Simple Grid (fallback)
        private void OrganizeSimpleGrid(
            AnimatorStateMachine stateMachine,
            ChildAnimatorState[] states,
            OrganizeAnimatorStatesParams parameters,
            Vector3 basePosition)
        {
            int itemsPerRow = 5;
            float x = basePosition.x;
            float y = basePosition.y;
            int row = 0;

            for (int i = 0; i < states.Length; i++)
            {
                if (i > 0 && i % itemsPerRow == 0)
                {
                    row++;
                    x = basePosition.x;
                }

                var childState = states[i];
                childState.position = new Vector3(x, y + (row * parameters.verticalSpacing), 0);
                states[i] = childState; // Write back the modified struct
                x += parameters.horizontalSpacing;
            }

            // Apply the modified states array back to the state machine
            stateMachine.states = states;
        }
    }
}
