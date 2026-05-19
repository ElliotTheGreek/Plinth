using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for the `focus` command — selects + pings a target so it lights up
    /// in the Hierarchy, Inspector, or Project window, and optionally brings the
    /// relevant editor window to the front.
    ///
    /// Lets the agent say "look at this" and have Unity show the user where.
    /// </summary>
    public class FocusHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "focus";

        [Serializable]
        private class FocusParams
        {
            public string instanceId;        // GameObject in a loaded scene
            public string componentType;     // optional: select a specific Component on the GameObject (Inspector scrolls to it)
            public string assetPath;         // Project asset path (e.g. "Assets/Materials/Red.mat")
            public bool frameInSceneView;    // if true and target is a GameObject, also frame in the active SceneView
            public string focusWindow;       // "auto" (default) | "hierarchy" | "inspector" | "project" | "scene" | "none"
        }

        [Serializable]
        private class FocusResult
        {
            public bool success;
            public string focusedKind;   // "gameobject" | "component" | "asset"
            public string focusedName;
            public string instanceId;
            public string assetPath;
            public string componentType;
            public string windowFocused; // which editor window we brought forward, or "none"
            public string note;          // diagnostic info if window-focus partially failed
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var p = ParseParameters<FocusParams>(request.parameters);

            bool hasInstanceId = !string.IsNullOrEmpty(p.instanceId);
            bool hasAssetPath = !string.IsNullOrEmpty(p.assetPath);

            if (!hasInstanceId && !hasAssetPath)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters,
                    "Provide either instanceId (scene object) or assetPath (project asset)"));
            }

            try
            {
                var result = new FocusResult { windowFocused = "none" };
                UnityEngine.Object target;
                GameObject go = null;

                if (hasInstanceId)
                {
                    go = GameObjectHandler.FindGameObjectByInstanceId(p.instanceId);
                    if (go == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.GameObjectNotFound,
                            $"GameObject with instance ID '{p.instanceId}' not found"));
                    }

                    if (!string.IsNullOrEmpty(p.componentType))
                    {
                        var component = FindComponent(go, p.componentType);
                        if (component == null)
                        {
                            return Task.FromResult(ErrorResponse(request.id,
                                MCPErrorCodes.ComponentNotFound,
                                $"Component '{p.componentType}' not found on '{go.name}'"));
                        }
                        target = component;
                        result.focusedKind = "component";
                        result.focusedName = $"{go.name} / {component.GetType().Name}";
                        result.componentType = component.GetType().Name;
                    }
                    else
                    {
                        target = go;
                        result.focusedKind = "gameobject";
                        result.focusedName = go.name;
                    }
                    result.instanceId = go.GetInstanceID().ToString();
                }
                else
                {
                    target = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(p.assetPath);
                    if (target == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.AssetNotFound,
                            $"Asset not found at '{p.assetPath}'"));
                    }
                    result.focusedKind = "asset";
                    result.focusedName = target.name;
                    result.assetPath = p.assetPath;
                }

                // Selection drives Inspector contents; PingObject animates the row
                // in Hierarchy or Project so the user's eye is drawn to it.
                Selection.activeObject = target;
                EditorGUIUtility.PingObject(target);

                string requested = string.IsNullOrEmpty(p.focusWindow) ? "auto" : p.focusWindow.ToLowerInvariant();
                if (requested == "auto")
                {
                    if (result.focusedKind == "asset") requested = "project";
                    else if (result.focusedKind == "component") requested = "inspector";
                    else requested = "hierarchy";
                }

                result.windowFocused = TryFocusWindow(requested, out string note);
                if (!string.IsNullOrEmpty(note)) result.note = note;

                if (p.frameInSceneView && go != null)
                {
                    var sv = SceneView.lastActiveSceneView;
                    if (sv != null)
                    {
                        sv.FrameSelected();
                    }
                }

                result.success = true;
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private static Component FindComponent(GameObject go, string typeName)
        {
            foreach (var c in go.GetComponents<Component>())
            {
                if (c == null) continue;
                if (c.GetType().Name.Equals(typeName, StringComparison.OrdinalIgnoreCase))
                    return c;
            }
            return null;
        }

        private static string TryFocusWindow(string which, out string note)
        {
            note = null;
            switch (which)
            {
                case "none":
                    return "none";

                case "project":
                    try
                    {
                        EditorUtility.FocusProjectWindow();
                        return "project";
                    }
                    catch (Exception ex)
                    {
                        note = $"FocusProjectWindow failed: {ex.Message}";
                        return "none";
                    }

                case "scene":
                {
                    var sv = SceneView.lastActiveSceneView;
                    if (sv != null) { sv.Focus(); return "scene"; }
                    note = "No active SceneView";
                    return "none";
                }

                case "hierarchy":
                    return TryFocusInternalWindow("UnityEditor.SceneHierarchyWindow", "hierarchy", out note);

                case "inspector":
                    return TryFocusInternalWindow("UnityEditor.InspectorWindow", "inspector", out note);

                default:
                    note = $"Unknown focusWindow '{which}'";
                    return "none";
            }
        }

        // SceneHierarchyWindow and InspectorWindow are internal Unity types reached via reflection.
        // Stable across recent Unity versions, but not part of the public API — wrap in try/catch
        // and fall back to selection-only (PingObject still flashes the row even without focus).
        private static string TryFocusInternalWindow(string typeName, string label, out string note)
        {
            note = null;
            try
            {
                var t = Type.GetType(typeName + ",UnityEditor");
                if (t == null) { note = $"{typeName} type not found"; return "none"; }
                var win = EditorWindow.GetWindow(t, false, null, true);
                if (win == null) { note = $"{typeName} window unavailable"; return "none"; }
                win.Focus();
                return label;
            }
            catch (Exception ex)
            {
                note = $"{typeName} focus failed: {ex.Message}";
                return "none";
            }
        }
    }
}
