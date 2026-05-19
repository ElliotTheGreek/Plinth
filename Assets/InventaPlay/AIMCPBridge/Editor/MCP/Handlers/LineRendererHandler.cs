using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for getting line renderer information
    /// </summary>
    public class GetLineRendererHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_line_renderer";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<GetLineRendererParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                if (!int.TryParse(parameters.instanceId, out int instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "Invalid instanceId format"));
                }

                var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
                if (obj == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.GameObjectNotFound, $"GameObject not found with instanceId: {instanceId}"));
                }

                var lineRenderer = obj.GetComponent<LineRenderer>();
                if (lineRenderer == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.LineRendererNotFound,
                        "GameObject does not have a LineRenderer component"));
                }

                var result = BuildLineRendererInfo(lineRenderer);
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private LineRendererInfo BuildLineRendererInfo(LineRenderer lr)
        {
            var info = new LineRendererInfo
            {
                positionCount = lr.positionCount,
                startWidth = lr.startWidth,
                endWidth = lr.endWidth,
                startColor = new ColorData(lr.startColor),
                endColor = new ColorData(lr.endColor),
                numCornerVertices = lr.numCornerVertices,
                numCapVertices = lr.numCapVertices,
                alignment = lr.alignment.ToString(),
                textureMode = lr.textureMode.ToString(),
                useWorldSpace = lr.useWorldSpace,
                loop = lr.loop,
                shadowBias = lr.shadowBias,
                generateLightingData = lr.generateLightingData,
                sortingLayerID = lr.sortingLayerID,
                sortingOrder = lr.sortingOrder
            };

            // Get positions
            Vector3[] positions = new Vector3[lr.positionCount];
            lr.GetPositions(positions);
            foreach (var pos in positions)
            {
                info.positions.Add(new Vector3Data { x = pos.x, y = pos.y, z = pos.z });
            }

            // Get width curve
            var widthCurve = lr.widthCurve;
            foreach (var key in widthCurve.keys)
            {
                info.widthCurve.Add(new WidthKeyframe
                {
                    time = key.time,
                    value = key.value,
                    inTangent = key.inTangent,
                    outTangent = key.outTangent
                });
            }

            // Get color gradient
            var colorGradient = lr.colorGradient;
            foreach (var colorKey in colorGradient.colorKeys)
            {
                info.colorGradient.Add(new InventaPlay.MCP.GradientColorKey
                {
                    time = colorKey.time,
                    color = new ColorData(colorKey.color)
                });
            }
            foreach (var alphaKey in colorGradient.alphaKeys)
            {
                info.alphaGradient.Add(new InventaPlay.MCP.GradientAlphaKey
                {
                    time = alphaKey.time,
                    alpha = alphaKey.alpha
                });
            }

            // Get material info
            if (lr.sharedMaterial != null)
            {
                info.materialPath = AssetDatabase.GetAssetPath(lr.sharedMaterial);
                info.materialName = lr.sharedMaterial.name;
            }

            return info;
        }
    }

    /// <summary>
    /// Handler for setting line renderer properties
    /// </summary>
    public class SetLineRendererHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_line_renderer";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<SetLineRendererParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                if (!int.TryParse(parameters.instanceId, out int instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "Invalid instanceId format"));
                }

                var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
                if (obj == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.GameObjectNotFound, $"GameObject not found with instanceId: {instanceId}"));
                }

                var lineRenderer = obj.GetComponent<LineRenderer>();
                if (lineRenderer == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.LineRendererNotFound,
                        "GameObject does not have a LineRenderer component"));
                }

                Undo.RecordObject(lineRenderer, "MCP Set Line Renderer");

                // Apply positions
                if (parameters.positions != null && parameters.positions.Count > 0)
                {
                    Vector3[] newPositions = new Vector3[parameters.positions.Count];
                    for (int i = 0; i < parameters.positions.Count; i++)
                    {
                        var p = parameters.positions[i];
                        newPositions[i] = new Vector3(p.x, p.y, p.z);
                    }
                    lineRenderer.positionCount = newPositions.Length;
                    lineRenderer.SetPositions(newPositions);
                }

                // Apply width settings
                if (parameters.startWidth > 0)
                {
                    lineRenderer.startWidth = parameters.startWidth;
                }

                if (parameters.endWidth > 0)
                {
                    lineRenderer.endWidth = parameters.endWidth;
                }

                // Apply width curve
                if (parameters.widthCurve != null && parameters.widthCurve.Count > 0)
                {
                    Keyframe[] keys = new Keyframe[parameters.widthCurve.Count];
                    for (int i = 0; i < parameters.widthCurve.Count; i++)
                    {
                        var k = parameters.widthCurve[i];
                        keys[i] = new Keyframe(k.time, k.value, k.inTangent, k.outTangent);
                    }
                    lineRenderer.widthCurve = new AnimationCurve(keys);
                }

                // Apply colors
                if (parameters.startColor != null)
                {
                    lineRenderer.startColor = parameters.startColor.ToColor();
                }

                if (parameters.endColor != null)
                {
                    lineRenderer.endColor = parameters.endColor.ToColor();
                }

                // Apply color gradient
                if (parameters.colorGradient != null || parameters.alphaGradient != null)
                {
                    var gradient = new Gradient();

                    UnityEngine.GradientColorKey[] colorKeys;
                    UnityEngine.GradientAlphaKey[] alphaKeys;

                    if (parameters.colorGradient != null && parameters.colorGradient.Count > 0)
                    {
                        colorKeys = new UnityEngine.GradientColorKey[parameters.colorGradient.Count];
                        for (int i = 0; i < parameters.colorGradient.Count; i++)
                        {
                            var ck = parameters.colorGradient[i];
                            colorKeys[i] = new UnityEngine.GradientColorKey(ck.color.ToColor(), ck.time);
                        }
                    }
                    else
                    {
                        colorKeys = lineRenderer.colorGradient.colorKeys;
                    }

                    if (parameters.alphaGradient != null && parameters.alphaGradient.Count > 0)
                    {
                        alphaKeys = new UnityEngine.GradientAlphaKey[parameters.alphaGradient.Count];
                        for (int i = 0; i < parameters.alphaGradient.Count; i++)
                        {
                            var ak = parameters.alphaGradient[i];
                            alphaKeys[i] = new UnityEngine.GradientAlphaKey(ak.alpha, ak.time);
                        }
                    }
                    else
                    {
                        alphaKeys = lineRenderer.colorGradient.alphaKeys;
                    }

                    gradient.SetKeys(colorKeys, alphaKeys);
                    lineRenderer.colorGradient = gradient;
                }

                // Apply material
                if (!string.IsNullOrEmpty(parameters.materialPath))
                {
                    var material = AssetDatabase.LoadAssetAtPath<Material>(parameters.materialPath);
                    if (material != null)
                    {
                        lineRenderer.sharedMaterial = material;
                    }
                }

                // Apply vertex settings
                if (parameters.numCornerVertices >= 0)
                {
                    lineRenderer.numCornerVertices = parameters.numCornerVertices;
                }

                if (parameters.numCapVertices >= 0)
                {
                    lineRenderer.numCapVertices = parameters.numCapVertices;
                }

                // Apply alignment
                if (!string.IsNullOrEmpty(parameters.alignment))
                {
                    if (Enum.TryParse<LineAlignment>(parameters.alignment, out var alignment))
                    {
                        lineRenderer.alignment = alignment;
                    }
                }

                // Apply texture mode
                if (!string.IsNullOrEmpty(parameters.textureMode))
                {
                    if (Enum.TryParse<LineTextureMode>(parameters.textureMode, out var textureMode))
                    {
                        lineRenderer.textureMode = textureMode;
                    }
                }

                // Apply other settings
                if (parameters.useWorldSpace)
                {
                    lineRenderer.useWorldSpace = parameters.useWorldSpace;
                }

                if (parameters.loop)
                {
                    lineRenderer.loop = parameters.loop;
                }

                if (parameters.sortingOrder != 0)
                {
                    lineRenderer.sortingOrder = parameters.sortingOrder;
                }

                EditorUtility.SetDirty(lineRenderer);

                return Task.FromResult(SuccessResponse(request.id, new LineRendererResult
                {
                    positionCount = lineRenderer.positionCount,
                    message = "Line renderer updated successfully"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>
    /// Handler for adding points to line renderer
    /// </summary>
    public class AddLineRendererPointsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "add_line_renderer_points";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<AddLineRendererPointsParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));
                }

                if (parameters.points == null || parameters.points.Count == 0)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "points array is required"));
                }

                if (!int.TryParse(parameters.instanceId, out int instanceId))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "Invalid instanceId format"));
                }

                var obj = EditorUtility.InstanceIDToObject(instanceId) as GameObject;
                if (obj == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.GameObjectNotFound, $"GameObject not found with instanceId: {instanceId}"));
                }

                var lineRenderer = obj.GetComponent<LineRenderer>();
                if (lineRenderer == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.LineRendererNotFound,
                        "GameObject does not have a LineRenderer component"));
                }

                Undo.RecordObject(lineRenderer, "MCP Add Line Renderer Points");

                // Get current positions
                int oldCount = lineRenderer.positionCount;
                Vector3[] currentPositions = new Vector3[oldCount];
                lineRenderer.GetPositions(currentPositions);

                // Convert new points
                List<Vector3> newPoints = new List<Vector3>();
                foreach (var p in parameters.points)
                {
                    newPoints.Add(new Vector3(p.x, p.y, p.z));
                }

                // Determine insert position
                int insertIndex = parameters.insertAtIndex >= 0 && parameters.insertAtIndex <= oldCount
                    ? parameters.insertAtIndex
                    : oldCount;

                // Build new positions array
                List<Vector3> allPositions = new List<Vector3>(currentPositions);
                allPositions.InsertRange(insertIndex, newPoints);

                // Apply new positions
                lineRenderer.positionCount = allPositions.Count;
                lineRenderer.SetPositions(allPositions.ToArray());

                EditorUtility.SetDirty(lineRenderer);

                return Task.FromResult(SuccessResponse(request.id, new LineRendererResult
                {
                    positionCount = lineRenderer.positionCount,
                    message = $"Added {newPoints.Count} points at index {insertIndex}"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
