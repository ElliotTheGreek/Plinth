using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for scene-related commands
    /// </summary>
    public class SceneHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_scene_info";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var result = new SceneListResult();
            result.activeSceneName = SceneManager.GetActiveScene().name;

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                result.scenes.Add(new SceneInfo
                {
                    name = scene.name,
                    path = scene.path,
                    buildIndex = scene.buildIndex,
                    isLoaded = scene.isLoaded,
                    isDirty = scene.isDirty,
                    rootCount = scene.rootCount
                });
            }

            return Task.FromResult(SuccessResponse(request.id, result));
        }
    }

    /// <summary>
    /// Handler for save_scene command — saves the active scene (or all open scenes).
    /// </summary>
    public class SaveSceneHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "save_scene";

        [Serializable]
        private class SaveSceneParams
        {
            public string scenePath; // optional: save to a specific path (Save As). Empty = in-place save.
            public bool saveAll = false; // save every open scene
        }

        [Serializable]
        private class SaveSceneResult
        {
            public bool success;
            public List<string> savedScenes = new List<string>();
            public string message;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<SaveSceneParams>(request.parameters);
                var result = new SaveSceneResult { success = true };

                if (parameters.saveAll)
                {
                    bool ok = EditorSceneManager.SaveOpenScenes();
                    result.success = ok;
                    for (int i = 0; i < SceneManager.sceneCount; i++)
                    {
                        var s = SceneManager.GetSceneAt(i);
                        if (s.IsValid()) result.savedScenes.Add(s.path);
                    }
                    result.message = ok ? "All open scenes saved" : "SaveOpenScenes returned false";
                    return Task.FromResult(SuccessResponse(request.id, result));
                }

                var active = SceneManager.GetActiveScene();
                if (!active.IsValid())
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.SceneNotFound, "No active scene"));
                }

                bool saved;
                if (!string.IsNullOrEmpty(parameters.scenePath))
                {
                    saved = EditorSceneManager.SaveScene(active, parameters.scenePath, false);
                    result.savedScenes.Add(parameters.scenePath);
                }
                else
                {
                    saved = EditorSceneManager.SaveScene(active);
                    result.savedScenes.Add(active.path);
                }

                result.success = saved;
                result.message = saved ? "Scene saved" : "SaveScene returned false (untitled scene? pass scenePath)";
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>
    /// Handler for load_scene command
    /// </summary>
    public class LoadSceneHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "load_scene";

        [Serializable]
        private class LoadSceneParams
        {
            public string scenePath;
            public bool additive = false;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<LoadSceneParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.scenePath))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "scenePath is required"));
            }

            try
            {
                // Check if scene exists
                var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(parameters.scenePath);
                if (sceneAsset == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.SceneNotFound, $"Scene not found: {parameters.scenePath}"));
                }

                // Check for unsaved changes
                if (!parameters.additive && SceneManager.GetActiveScene().isDirty)
                {
                    if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.EditorBusy, "User cancelled scene change"));
                    }
                }

                var mode = parameters.additive ? OpenSceneMode.Additive : OpenSceneMode.Single;
                EditorSceneManager.OpenScene(parameters.scenePath, mode);

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = $"Scene loaded: {parameters.scenePath}"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
