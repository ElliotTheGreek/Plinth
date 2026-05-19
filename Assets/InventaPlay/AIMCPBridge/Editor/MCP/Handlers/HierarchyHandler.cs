using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for hierarchy inspection commands
    /// </summary>
    public class HierarchyHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_hierarchy";

        [Serializable]
        private class GetHierarchyParams
        {
            public int depth = -1; // -1 means unlimited
            public bool includeInactive = true;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<GetHierarchyParams>(request.parameters);
            var result = new HierarchyResult();

            var activeScene = SceneManager.GetActiveScene();
            result.sceneName = activeScene.name;

            // Get all root GameObjects in all loaded scenes
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;

                foreach (var rootGo in scene.GetRootGameObjects())
                {
                    if (!parameters.includeInactive && !rootGo.activeInHierarchy)
                        continue;

                    result.rootObjects.Add(BuildHierarchyNode(rootGo, parameters.depth, 0, parameters.includeInactive));
                }
            }

            return Task.FromResult(SuccessResponse(request.id, result));
        }

        private HierarchyNode BuildHierarchyNode(GameObject go, int maxDepth, int currentDepth, bool includeInactive)
        {
            var node = new HierarchyNode
            {
                instanceId = go.GetInstanceID().ToString(),
                name = go.name,
                activeSelf = go.activeSelf,
                activeInHierarchy = go.activeInHierarchy,
                tag = go.tag,
                layer = go.layer,
                componentTypes = new List<string>(),
                children = new List<HierarchyNode>()
            };

            // Get component types
            foreach (var component in go.GetComponents<Component>())
            {
                if (component != null)
                {
                    node.componentTypes.Add(component.GetType().Name);
                }
            }

            // Build children if within depth limit
            if (maxDepth < 0 || currentDepth < maxDepth)
            {
                foreach (Transform child in go.transform)
                {
                    if (!includeInactive && !child.gameObject.activeInHierarchy)
                        continue;

                    node.children.Add(BuildHierarchyNode(child.gameObject, maxDepth, currentDepth + 1, includeInactive));
                }
            }

            return node;
        }
    }

    /// <summary>
    /// Handler for find_objects command
    /// </summary>
    public class FindObjectsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "find_objects";

        [Serializable]
        private class FindObjectsParams
        {
            public string name;
            public string tag;
            public string type;
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<FindObjectsParams>(request.parameters);
            var result = new FindObjectsResult();

            var allObjects = UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None);

            foreach (var go in allObjects)
            {
                bool matches = true;

                // Filter by name (supports wildcard with *)
                if (!string.IsNullOrEmpty(parameters.name))
                {
                    if (parameters.name.Contains("*"))
                    {
                        string pattern = parameters.name.Replace("*", "");
                        matches = go.name.Contains(pattern);
                    }
                    else
                    {
                        matches = go.name.Equals(parameters.name, StringComparison.OrdinalIgnoreCase);
                    }
                }

                // Filter by tag
                if (matches && !string.IsNullOrEmpty(parameters.tag))
                {
                    matches = go.CompareTag(parameters.tag);
                }

                // Filter by component type
                if (matches && !string.IsNullOrEmpty(parameters.type))
                {
                    bool hasComponent = false;
                    foreach (var component in go.GetComponents<Component>())
                    {
                        if (component != null && component.GetType().Name.Equals(parameters.type, StringComparison.OrdinalIgnoreCase))
                        {
                            hasComponent = true;
                            break;
                        }
                    }
                    matches = hasComponent;
                }

                if (matches)
                {
                    result.objects.Add(GameObjectHandler.BuildGameObjectInfo(go));
                }
            }

            result.totalFound = result.objects.Count;
            return Task.FromResult(SuccessResponse(request.id, result));
        }
    }
}
