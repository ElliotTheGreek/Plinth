using System;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for get_transform command - returns both local and world transform info
    /// </summary>
    public class GetTransformHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_transform";

        [Serializable]
        private class GetTransformParams
        {
            public string instanceId;
        }

        [Serializable]
        private class TransformDetailResult
        {
            public LocalTransformData local;
            public WorldTransformData world;
            public ParentInfo parent;
        }

        [Serializable]
        private class LocalTransformData
        {
            public Vector3Data position;
            public Vector3Data rotation;
            public Vector3Data scale;
        }

        [Serializable]
        private class WorldTransformData
        {
            public Vector3Data position;
            public Vector3Data rotation;
            public Vector3Data lossyScale;
        }

        [Serializable]
        private class ParentInfo
        {
            public string instanceId;
            public string name;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<GetTransformParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "GameObject not found"));
            }

            var t = go.transform;
            var result = new TransformDetailResult
            {
                local = new LocalTransformData
                {
                    position = new Vector3Data(t.localPosition),
                    rotation = new Vector3Data(t.localEulerAngles),
                    scale = new Vector3Data(t.localScale)
                },
                world = new WorldTransformData
                {
                    position = new Vector3Data(t.position),
                    rotation = new Vector3Data(t.eulerAngles),
                    lossyScale = new Vector3Data(t.lossyScale)
                },
                parent = t.parent != null ? new ParentInfo
                {
                    instanceId = t.parent.gameObject.GetInstanceID().ToString(),
                    name = t.parent.name
                } : null
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }
    }

    /// <summary>
    /// Handler for reset_transform command - quick transform reset utility
    /// </summary>
    public class ResetTransformHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "reset_transform";

        [Serializable]
        private class ResetTransformParams
        {
            public string instanceId;
            public bool resetPosition = true;
            public bool resetRotation = true;
            public bool resetScale = true;
            public string space = "local";
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<ResetTransformParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "GameObject not found"));
            }

            Undo.RecordObject(go.transform, "MCP Reset Transform");

            bool useLocal = string.IsNullOrEmpty(parameters.space) ||
                            parameters.space.Equals("local", StringComparison.OrdinalIgnoreCase);

            if (parameters.resetPosition)
            {
                if (useLocal)
                    go.transform.localPosition = Vector3.zero;
                else
                    go.transform.position = Vector3.zero;
            }

            if (parameters.resetRotation)
            {
                if (useLocal)
                    go.transform.localRotation = Quaternion.identity;
                else
                    go.transform.rotation = Quaternion.identity;
            }

            if (parameters.resetScale)
            {
                go.transform.localScale = Vector3.one;
            }

            EditorUtility.SetDirty(go);

            return Task.FromResult(SuccessResponse(request.id, new SuccessResult
            {
                success = true,
                message = "Transform reset successfully"
            }));
        }
    }

    /// <summary>
    /// Handler for get_rect_transform command - returns RectTransform properties
    /// </summary>
    public class GetRectTransformHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_rect_transform";

        [Serializable]
        private class GetRectTransformParams
        {
            public string instanceId;
        }

        [Serializable]
        private class RectTransformInfo
        {
            public Vector3Data localPosition;
            public Vector3Data localRotation;
            public Vector3Data localScale;
            public Vector3Data worldPosition;
            public Vector3Data worldRotation;
            public Vector2Data anchorMin;
            public Vector2Data anchorMax;
            public Vector2Data anchoredPosition;
            public Vector2Data sizeDelta;
            public Vector2Data pivot;
            public RectData rect;
        }

        [Serializable]
        private class RectData
        {
            public float x;
            public float y;
            public float width;
            public float height;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<GetRectTransformParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "GameObject not found"));
            }

            var rt = go.GetComponent<RectTransform>();
            if (rt == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.RectTransformNotFound, "GameObject does not have a RectTransform"));
            }

            var result = new RectTransformInfo
            {
                localPosition = new Vector3Data(rt.localPosition),
                localRotation = new Vector3Data(rt.localEulerAngles),
                localScale = new Vector3Data(rt.localScale),
                worldPosition = new Vector3Data(rt.position),
                worldRotation = new Vector3Data(rt.eulerAngles),
                anchorMin = new Vector2Data(rt.anchorMin),
                anchorMax = new Vector2Data(rt.anchorMax),
                anchoredPosition = new Vector2Data(rt.anchoredPosition),
                sizeDelta = new Vector2Data(rt.sizeDelta),
                pivot = new Vector2Data(rt.pivot),
                rect = new RectData
                {
                    x = rt.rect.x,
                    y = rt.rect.y,
                    width = rt.rect.width,
                    height = rt.rect.height
                }
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }
    }

    /// <summary>
    /// Handler for set_rect_transform command - sets RectTransform properties (local space)
    /// </summary>
    public class SetRectTransformHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_rect_transform";

        [Serializable]
        private class SetRectTransformParams
        {
            public string instanceId;
            public Vector3Data localPosition;
            public Vector3Data localRotation;
            public Vector3Data localScale;
            public Vector2Data anchorMin;
            public Vector2Data anchorMax;
            public Vector2Data anchoredPosition;
            public Vector2Data sizeDelta;
            public Vector2Data pivot;
            public string anchorPreset;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<SetRectTransformParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "GameObject not found"));
            }

            var rt = go.GetComponent<RectTransform>();
            if (rt == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.RectTransformNotFound, "GameObject does not have a RectTransform"));
            }

            Undo.RecordObject(rt, "MCP Set RectTransform");

            // Apply anchor preset first if specified
            if (!string.IsNullOrEmpty(parameters.anchorPreset))
            {
                ApplyAnchorPreset(rt, parameters.anchorPreset);
            }

            // JsonUtility instantiates Vector2Data/Vector3Data fields to
            // defaults even when absent; test raw-JSON presence so missing
            // scale doesn't silently zero the RectTransform.
            string raw = request.parameters;

            // Local Transform - ALWAYS use local space
            if (JsonHasKey(raw, "localPosition") && parameters.localPosition != null)
                rt.localPosition = parameters.localPosition.ToVector3();

            if (JsonHasKey(raw, "localRotation") && parameters.localRotation != null)
                rt.localRotation = Quaternion.Euler(parameters.localRotation.ToVector3());

            if (JsonHasKey(raw, "localScale") && parameters.localScale != null)
                rt.localScale = parameters.localScale.ToVector3();

            // RectTransform properties
            if (JsonHasKey(raw, "anchorMin") && parameters.anchorMin != null)
                rt.anchorMin = parameters.anchorMin.ToVector2();

            if (JsonHasKey(raw, "anchorMax") && parameters.anchorMax != null)
                rt.anchorMax = parameters.anchorMax.ToVector2();

            if (JsonHasKey(raw, "anchoredPosition") && parameters.anchoredPosition != null)
                rt.anchoredPosition = parameters.anchoredPosition.ToVector2();

            if (parameters.sizeDelta != null)
                rt.sizeDelta = parameters.sizeDelta.ToVector2();

            if (parameters.pivot != null)
                rt.pivot = parameters.pivot.ToVector2();

            EditorUtility.SetDirty(go);

            return Task.FromResult(SuccessResponse(request.id, new SuccessResult
            {
                success = true,
                message = "RectTransform updated successfully"
            }));
        }

        private void ApplyAnchorPreset(RectTransform rt, string preset)
        {
            switch (preset.ToLower().Replace("_", "-"))
            {
                case "top-left":
                    rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
                    rt.pivot = new Vector2(0, 1);
                    break;
                case "top-center":
                    rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1);
                    rt.pivot = new Vector2(0.5f, 1);
                    break;
                case "top-right":
                    rt.anchorMin = rt.anchorMax = new Vector2(1, 1);
                    rt.pivot = new Vector2(1, 1);
                    break;
                case "middle-left":
                    rt.anchorMin = rt.anchorMax = new Vector2(0, 0.5f);
                    rt.pivot = new Vector2(0, 0.5f);
                    break;
                case "middle-center":
                    rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    break;
                case "middle-right":
                    rt.anchorMin = rt.anchorMax = new Vector2(1, 0.5f);
                    rt.pivot = new Vector2(1, 0.5f);
                    break;
                case "bottom-left":
                    rt.anchorMin = rt.anchorMax = new Vector2(0, 0);
                    rt.pivot = new Vector2(0, 0);
                    break;
                case "bottom-center":
                    rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0);
                    rt.pivot = new Vector2(0.5f, 0);
                    break;
                case "bottom-right":
                    rt.anchorMin = rt.anchorMax = new Vector2(1, 0);
                    rt.pivot = new Vector2(1, 0);
                    break;
                case "stretch-horizontal":
                    rt.anchorMin = new Vector2(0, 0.5f);
                    rt.anchorMax = new Vector2(1, 0.5f);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    break;
                case "stretch-vertical":
                    rt.anchorMin = new Vector2(0.5f, 0);
                    rt.anchorMax = new Vector2(0.5f, 1);
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    break;
                case "stretch-full":
                    rt.anchorMin = Vector2.zero;
                    rt.anchorMax = Vector2.one;
                    rt.pivot = new Vector2(0.5f, 0.5f);
                    break;
            }
        }
    }

    /// <summary>
    /// Handler for set_canvas command - configures Canvas component
    /// </summary>
    public class SetCanvasHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_canvas";

        [Serializable]
        private class SetCanvasParams
        {
            public string instanceId;
            public string renderMode;
            public string eventCameraId;
            public int? sortingOrder;
            public string sortingLayerName;
            public bool? pixelPerfect;
            public float? planeDistance;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<SetCanvasParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "GameObject not found"));
            }

            var canvas = go.GetComponent<Canvas>();
            if (canvas == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.CanvasNotFound, "GameObject does not have a Canvas component"));
            }

            Undo.RecordObject(canvas, "MCP Set Canvas");

            if (!string.IsNullOrEmpty(parameters.renderMode))
            {
                if (Enum.TryParse<RenderMode>(parameters.renderMode, true, out var mode))
                {
                    canvas.renderMode = mode;
                }
            }

            if (!string.IsNullOrEmpty(parameters.eventCameraId))
            {
                var camGo = GameObjectHandler.FindGameObjectByInstanceId(parameters.eventCameraId);
                if (camGo != null)
                {
                    var cam = camGo.GetComponent<Camera>();
                    if (cam != null)
                    {
                        canvas.worldCamera = cam;
                    }
                }
            }

            if (parameters.sortingOrder.HasValue)
                canvas.sortingOrder = parameters.sortingOrder.Value;

            if (!string.IsNullOrEmpty(parameters.sortingLayerName))
                canvas.sortingLayerName = parameters.sortingLayerName;

            if (parameters.pixelPerfect.HasValue)
                canvas.pixelPerfect = parameters.pixelPerfect.Value;

            if (parameters.planeDistance.HasValue)
                canvas.planeDistance = parameters.planeDistance.Value;

            EditorUtility.SetDirty(canvas);

            return Task.FromResult(SuccessResponse(request.id, new SuccessResult
            {
                success = true,
                message = "Canvas updated successfully"
            }));
        }
    }

    /// <summary>
    /// Handler for set_ui_text command - sets Text or TextMeshProUGUI content
    /// </summary>
    public class SetUITextHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_ui_text";

        [Serializable]
        private class SetUITextParams
        {
            public string instanceId;
            public string text;
            public float? fontSize;
            public ColorData color;
            public string alignment;
            public string fontStyle;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<SetUITextParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "GameObject not found"));
            }

            // Try TextMeshProUGUI first (using reflection to avoid hard dependency)
            var tmpComponent = TryGetTMPComponent(go);
            if (tmpComponent != null)
            {
                return SetTMPTextViaReflection(request.id, tmpComponent, parameters);
            }

            // Try legacy Text
            var legacyText = go.GetComponent<UnityEngine.UI.Text>();
            if (legacyText != null)
            {
                return SetLegacyText(request.id, legacyText, parameters);
            }

            return Task.FromResult(ErrorResponse(request.id,
                MCPErrorCodes.TextNotFound, "GameObject does not have a Text or TextMeshProUGUI component"));
        }

        private Component TryGetTMPComponent(GameObject go)
        {
            // Try to find TextMeshProUGUI component without hard reference
            foreach (var component in go.GetComponents<Component>())
            {
                if (component != null)
                {
                    var typeName = component.GetType().FullName;
                    if (typeName == "TMPro.TextMeshProUGUI" || typeName == "TMPro.TextMeshPro")
                    {
                        return component;
                    }
                }
            }
            return null;
        }

        private Task<MCPResponse> SetTMPTextViaReflection(string requestId, Component tmp, SetUITextParams p)
        {
            Undo.RecordObject(tmp, "MCP Set TMP Text");

            var type = tmp.GetType();

            if (!string.IsNullOrEmpty(p.text))
            {
                var textProp = type.GetProperty("text");
                textProp?.SetValue(tmp, p.text);
            }

            if (p.fontSize.HasValue)
            {
                var fontSizeProp = type.GetProperty("fontSize");
                fontSizeProp?.SetValue(tmp, p.fontSize.Value);
            }

            if (p.color != null)
            {
                var colorProp = type.GetProperty("color");
                colorProp?.SetValue(tmp, p.color.ToColor());
            }

            if (!string.IsNullOrEmpty(p.alignment))
            {
                var alignmentProp = type.GetProperty("alignment");
                if (alignmentProp != null)
                {
                    var alignType = alignmentProp.PropertyType;
                    var alignValue = p.alignment.ToLower() switch
                    {
                        "left" => 257,      // TextAlignmentOptions.Left
                        "center" => 258,    // TextAlignmentOptions.Center
                        "right" => 260,     // TextAlignmentOptions.Right
                        "justified" => 272, // TextAlignmentOptions.Justified
                        _ => -1
                    };
                    if (alignValue >= 0)
                    {
                        alignmentProp.SetValue(tmp, System.Enum.ToObject(alignType, alignValue));
                    }
                }
            }

            if (!string.IsNullOrEmpty(p.fontStyle))
            {
                var fontStyleProp = type.GetProperty("fontStyle");
                if (fontStyleProp != null)
                {
                    var styleType = fontStyleProp.PropertyType;
                    var styleValue = p.fontStyle.ToLower() switch
                    {
                        "normal" => 0,      // FontStyles.Normal
                        "bold" => 1,        // FontStyles.Bold
                        "italic" => 2,      // FontStyles.Italic
                        "bolditalic" => 3,  // FontStyles.Bold | FontStyles.Italic
                        _ => -1
                    };
                    if (styleValue >= 0)
                    {
                        fontStyleProp.SetValue(tmp, System.Enum.ToObject(styleType, styleValue));
                    }
                }
            }

            EditorUtility.SetDirty(tmp);

            return Task.FromResult(SuccessResponse(requestId, new SuccessResult
            {
                success = true,
                message = "TMP Text updated successfully"
            }));
        }

        private Task<MCPResponse> SetLegacyText(string requestId, UnityEngine.UI.Text text, SetUITextParams p)
        {
            Undo.RecordObject(text, "MCP Set UI Text");

            if (!string.IsNullOrEmpty(p.text))
                text.text = p.text;

            if (p.fontSize.HasValue)
                text.fontSize = (int)p.fontSize.Value;

            if (p.color != null)
                text.color = p.color.ToColor();

            if (!string.IsNullOrEmpty(p.alignment))
            {
                text.alignment = p.alignment.ToLower() switch
                {
                    "left" => TextAnchor.MiddleLeft,
                    "center" => TextAnchor.MiddleCenter,
                    "right" => TextAnchor.MiddleRight,
                    _ => text.alignment
                };
            }

            if (!string.IsNullOrEmpty(p.fontStyle))
            {
                text.fontStyle = p.fontStyle.ToLower() switch
                {
                    "normal" => FontStyle.Normal,
                    "bold" => FontStyle.Bold,
                    "italic" => FontStyle.Italic,
                    "bolditalic" => FontStyle.BoldAndItalic,
                    _ => text.fontStyle
                };
            }

            EditorUtility.SetDirty(text);

            return Task.FromResult(SuccessResponse(requestId, new SuccessResult
            {
                success = true,
                message = "UI Text updated successfully"
            }));
        }
    }

    /// <summary>
    /// Handler for set_ui_image command - configures Image component
    /// </summary>
    public class SetUIImageHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_ui_image";

        [Serializable]
        private class SetUIImageParams
        {
            public string instanceId;
            public string spritePath;
            public ColorData color;
            public string imageType;
            public bool? preserveAspect;
            public bool? raycastTarget;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<SetUIImageParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "GameObject not found"));
            }

            var image = go.GetComponent<UnityEngine.UI.Image>();
            if (image == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ImageNotFound, "GameObject does not have an Image component"));
            }

            Undo.RecordObject(image, "MCP Set UI Image");

            if (!string.IsNullOrEmpty(parameters.spritePath))
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(parameters.spritePath);
                if (sprite != null)
                    image.sprite = sprite;
            }

            if (parameters.color != null)
                image.color = parameters.color.ToColor();

            if (!string.IsNullOrEmpty(parameters.imageType))
            {
                image.type = parameters.imageType switch
                {
                    "Simple" => UnityEngine.UI.Image.Type.Simple,
                    "Sliced" => UnityEngine.UI.Image.Type.Sliced,
                    "Tiled" => UnityEngine.UI.Image.Type.Tiled,
                    "Filled" => UnityEngine.UI.Image.Type.Filled,
                    _ => image.type
                };
            }

            if (parameters.preserveAspect.HasValue)
                image.preserveAspect = parameters.preserveAspect.Value;

            if (parameters.raycastTarget.HasValue)
                image.raycastTarget = parameters.raycastTarget.Value;

            EditorUtility.SetDirty(image);

            return Task.FromResult(SuccessResponse(request.id, new SuccessResult
            {
                success = true,
                message = "UI Image updated successfully"
            }));
        }
    }

    /// <summary>
    /// Handler for configure_button command - configures Button component
    /// </summary>
    public class ConfigureButtonHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "configure_button";

        [Serializable]
        private class ConfigureButtonParams
        {
            public string instanceId;
            public bool? interactable;
            public string transition;
            public ColorData normalColor;
            public ColorData highlightedColor;
            public ColorData pressedColor;
            public ColorData disabledColor;
            public string navigation;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<ConfigureButtonParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound, "GameObject not found"));
            }

            var button = go.GetComponent<UnityEngine.UI.Button>();
            if (button == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.ButtonNotFound, "GameObject does not have a Button component"));
            }

            Undo.RecordObject(button, "MCP Configure Button");

            if (parameters.interactable.HasValue)
                button.interactable = parameters.interactable.Value;

            if (!string.IsNullOrEmpty(parameters.transition))
            {
                button.transition = parameters.transition switch
                {
                    "None" => UnityEngine.UI.Selectable.Transition.None,
                    "ColorTint" => UnityEngine.UI.Selectable.Transition.ColorTint,
                    "SpriteSwap" => UnityEngine.UI.Selectable.Transition.SpriteSwap,
                    "Animation" => UnityEngine.UI.Selectable.Transition.Animation,
                    _ => button.transition
                };
            }

            // Update color block
            var colors = button.colors;
            if (parameters.normalColor != null)
                colors.normalColor = parameters.normalColor.ToColor();
            if (parameters.highlightedColor != null)
                colors.highlightedColor = parameters.highlightedColor.ToColor();
            if (parameters.pressedColor != null)
                colors.pressedColor = parameters.pressedColor.ToColor();
            if (parameters.disabledColor != null)
                colors.disabledColor = parameters.disabledColor.ToColor();
            button.colors = colors;

            if (!string.IsNullOrEmpty(parameters.navigation))
            {
                var nav = button.navigation;
                nav.mode = parameters.navigation switch
                {
                    "None" => UnityEngine.UI.Navigation.Mode.None,
                    "Horizontal" => UnityEngine.UI.Navigation.Mode.Horizontal,
                    "Vertical" => UnityEngine.UI.Navigation.Mode.Vertical,
                    "Automatic" => UnityEngine.UI.Navigation.Mode.Automatic,
                    "Explicit" => UnityEngine.UI.Navigation.Mode.Explicit,
                    _ => nav.mode
                };
                button.navigation = nav;
            }

            EditorUtility.SetDirty(button);

            return Task.FromResult(SuccessResponse(request.id, new SuccessResult
            {
                success = true,
                message = "Button configured successfully"
            }));
        }
    }
}
