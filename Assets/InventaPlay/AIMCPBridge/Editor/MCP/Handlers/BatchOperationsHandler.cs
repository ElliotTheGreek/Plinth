using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for batch_operations command - executes multiple operations atomically
    /// </summary>
    public class BatchOperationsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "batch_operations";

        public override async Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings");
            }

            var parameters = ParseParameters<BatchOperationsParams>(request.parameters);

            if (parameters.operations == null || parameters.operations.Count == 0)
            {
                return ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "No operations provided");
            }

            var result = new BatchOperationsResult
            {
                totalOperations = parameters.operations.Count,
                successfulOperations = 0,
                failedOperations = 0
            };

            // Create undo group for atomic operations
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("MCP Batch Operations");

            try
            {
                // Execute each operation
                for (int i = 0; i < parameters.operations.Count; i++)
                {
                    var operation = parameters.operations[i];
                    var opResult = new BatchOperationResult
                    {
                        index = i,
                        type = operation.type
                    };

                    try
                    {
                        // Create a request for the individual operation
                        var opRequest = new MCPRequest
                        {
                            id = $"{request.id}_op{i}",
                            command = operation.type,
                            parameters = operation.parameters
                        };

                        // Find and execute the handler
                        var handler = GetHandlerForOperation(operation.type);
                        if (handler != null)
                        {
                            var opResponse = await handler.HandleAsync(opRequest);

                            if (opResponse.success)
                            {
                                opResult.success = true;
                                opResult.message = "Operation completed successfully";
                                result.successfulOperations++;
                            }
                            else
                            {
                                opResult.success = false;
                                opResult.error = opResponse.error;
                                opResult.message = $"Operation failed: {opResponse.error}";
                                result.failedOperations++;
                            }
                        }
                        else
                        {
                            opResult.success = false;
                            opResult.error = MCPErrorCodes.UnknownCommand;
                            opResult.message = $"Unknown operation type: {operation.type}";
                            result.failedOperations++;
                        }
                    }
                    catch (Exception ex)
                    {
                        opResult.success = false;
                        opResult.error = MCPErrorCodes.InternalError;
                        opResult.message = $"Operation exception: {ex.Message}";
                        result.failedOperations++;
                    }

                    result.results.Add(opResult);
                }

                // If any operations failed, revert all changes
                if (result.failedOperations > 0)
                {
                    Undo.RevertAllDownToGroup(undoGroup);
                    return ErrorResponse(request.id,
                        MCPErrorCodes.InternalError,
                        $"Batch failed: {result.failedOperations} of {result.totalOperations} operations failed. All changes reverted.",
                        result);
                }

                // Collapse undo group
                Undo.CollapseUndoOperations(undoGroup);

                return SuccessResponse(request.id, result);
            }
            catch (Exception ex)
            {
                // Revert all changes on exception
                Undo.RevertAllDownToGroup(undoGroup);
                return ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Batch operation failed: {ex.Message}");
            }
        }

        private IMCPCommandHandler GetHandlerForOperation(string operationType)
        {
            // Map operation types to handlers
            switch (operationType)
            {
                case "set_component_value":
                    return new SetComponentValueHandler();
                case "set_object_reference":
                    return new SetObjectReferenceHandler();
                case "modify_gameobject":
                    return new ModifyGameObjectHandler();
                case "delete_gameobject":
                    return new DeleteGameObjectHandler();
                case "add_component":
                    return new AddComponentHandler();
                case "remove_component":
                    return new RemoveComponentHandler();
                default:
                    return null;
            }
        }

        private MCPResponse ErrorResponse(string id, string errorCode, string message, object data = null)
        {
            if (data != null)
            {
                // Include data in error response for partial results
                return new MCPResponse
                {
                    id = id,
                    success = false,
                    error = JsonUtility.ToJson(new MCPError { code = errorCode, message = message }),
                    result = JsonUtility.ToJson(data)
                };
            }

            return MCPResponse.Error(id, errorCode, message);
        }
    }
}
