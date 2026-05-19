using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for searching assets in the project
    /// </summary>
    public class SearchAssetsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "search_assets";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<SearchAssetsParams>(request.parameters);

                // Build search filter
                string filter = "";

                // Add type filter
                if (!string.IsNullOrEmpty(parameters.assetType))
                {
                    filter = $"t:{parameters.assetType}";
                }

                // Add name/query filter
                if (!string.IsNullOrEmpty(parameters.searchQuery))
                {
                    if (!string.IsNullOrEmpty(filter))
                        filter += " ";
                    filter += parameters.searchQuery;
                }

                // Add label filters
                if (parameters.labels != null && parameters.labels.Count > 0)
                {
                    foreach (var label in parameters.labels)
                    {
                        if (!string.IsNullOrEmpty(filter))
                            filter += " ";
                        filter += $"l:{label}";
                    }
                }

                // Determine search path
                string[] searchInFolders = null;
                if (!string.IsNullOrEmpty(parameters.searchPath))
                {
                    searchInFolders = new[] { parameters.searchPath };
                }

                // Execute search
                string[] guids;
                if (searchInFolders != null)
                {
                    guids = AssetDatabase.FindAssets(filter, searchInFolders);
                }
                else
                {
                    guids = AssetDatabase.FindAssets(filter);
                }

                var result = new AssetSearchResult
                {
                    searchQuery = filter,
                    totalCount = guids.Length
                };

                int limit = parameters.limit > 0 ? parameters.limit : 100;
                int count = 0;

                foreach (var guid in guids)
                {
                    if (count >= limit) break;

                    string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                    var asset = AssetDatabase.LoadMainAssetAtPath(assetPath);

                    if (asset == null) continue;

                    var assetInfo = new AssetInfo
                    {
                        name = asset.name,
                        assetPath = assetPath,
                        type = asset.GetType().Name,
                        guid = guid,
                        labels = new List<string>(AssetDatabase.GetLabels(asset))
                    };

                    // Get file info
                    string fullPath = Path.Combine(Application.dataPath.Replace("/Assets", ""), assetPath);
                    if (File.Exists(fullPath))
                    {
                        var fileInfo = new FileInfo(fullPath);
                        assetInfo.fileSize = fileInfo.Length;
                        assetInfo.lastModified = fileInfo.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss");
                    }

                    result.assets.Add(assetInfo);
                    count++;
                }

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>
    /// Handler for creating folders in the project
    /// </summary>
    public class CreateFolderHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "create_folder";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<CreateFolderParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.parentPath))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "parentPath is required"));
                }

                if (string.IsNullOrEmpty(parameters.folderName))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "folderName is required"));
                }

                // Validate parent path exists
                if (!AssetDatabase.IsValidFolder(parameters.parentPath))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.AssetNotFound,
                        $"Parent folder does not exist: {parameters.parentPath}"));
                }

                string fullPath = $"{parameters.parentPath}/{parameters.folderName}";

                // Check if folder already exists
                if (AssetDatabase.IsValidFolder(fullPath))
                {
                    return Task.FromResult(SuccessResponse(request.id, new CreateFolderResult
                    {
                        folderPath = fullPath,
                        guid = AssetDatabase.AssetPathToGUID(fullPath),
                        message = "Folder already exists"
                    }));
                }

                // Create the folder
                string guid = AssetDatabase.CreateFolder(parameters.parentPath, parameters.folderName);

                if (string.IsNullOrEmpty(guid))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.FolderCreationFailed,
                        $"Failed to create folder: {fullPath}"));
                }

                return Task.FromResult(SuccessResponse(request.id, new CreateFolderResult
                {
                    folderPath = fullPath,
                    guid = guid,
                    message = "Folder created successfully"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>
    /// Handler for refreshing the asset database
    /// </summary>
    public class RefreshDatabaseHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "refresh_database";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var parameters = ParseParameters<RefreshDatabaseParams>(request.parameters);

                ImportAssetOptions options = ImportAssetOptions.Default;

                if (!string.IsNullOrEmpty(parameters.importOptions))
                {
                    switch (parameters.importOptions.ToLower())
                    {
                        case "forceupdate":
                            options = ImportAssetOptions.ForceUpdate;
                            break;
                        case "forcesynchronousimport":
                            options = ImportAssetOptions.ForceSynchronousImport;
                            break;
                        case "importrecursive":
                            options = ImportAssetOptions.ImportRecursive;
                            break;
                        default:
                            options = ImportAssetOptions.Default;
                            break;
                    }
                }

                AssetDatabase.Refresh(options);

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = $"Asset database refreshed with options: {options}"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>
    /// Handler for setting asset labels
    /// </summary>
    public class SetAssetLabelsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_asset_labels";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var parameters = ParseParameters<SetAssetLabelsParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.assetPath))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "assetPath is required"));
                }

                var asset = AssetDatabase.LoadMainAssetAtPath(parameters.assetPath);
                if (asset == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.AssetNotFound,
                        $"Asset not found at path: {parameters.assetPath}"));
                }

                string mode = parameters.mode?.ToLower() ?? "replace";
                string[] currentLabels = AssetDatabase.GetLabels(asset);
                List<string> newLabels;

                switch (mode)
                {
                    case "add":
                        newLabels = new List<string>(currentLabels);
                        foreach (var label in parameters.labels)
                        {
                            if (!newLabels.Contains(label))
                            {
                                newLabels.Add(label);
                            }
                        }
                        break;

                    case "remove":
                        newLabels = new List<string>(currentLabels);
                        foreach (var label in parameters.labels)
                        {
                            newLabels.Remove(label);
                        }
                        break;

                    case "replace":
                    default:
                        newLabels = new List<string>(parameters.labels);
                        break;
                }

                AssetDatabase.SetLabels(asset, newLabels.ToArray());

                return Task.FromResult(SuccessResponse(request.id, new AssetLabelsResult
                {
                    assetPath = parameters.assetPath,
                    labels = newLabels,
                    message = $"Labels updated ({mode} mode)"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>
    /// Handler for setting StaticEditorFlags on a GameObject and optionally its hierarchy
    /// </summary>
    public class SetStaticFlagsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_static_flags";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));

            try
            {
                var parameters = ParseParameters<SetStaticFlagsParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.instanceId))
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId is required"));

                if (!int.TryParse(parameters.instanceId, out int id))
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "instanceId must be an integer"));

                var go = EditorUtility.InstanceIDToObject(id) as GameObject;
                if (go == null)
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.StateNotFound, $"No GameObject with instanceId {id}"));

                StaticEditorFlags flagValue;
                string f = parameters.flags ?? "All";
                if (f.Equals("All", StringComparison.OrdinalIgnoreCase))
                    flagValue = StaticEditorFlags.ContributeGI
                              | StaticEditorFlags.OccluderStatic
                              | StaticEditorFlags.BatchingStatic
                              | StaticEditorFlags.NavigationStatic
                              | StaticEditorFlags.OccludeeStatic
                              | StaticEditorFlags.OffMeshLinkGeneration
                              | StaticEditorFlags.ReflectionProbeStatic;
                else if (f.Equals("None", StringComparison.OrdinalIgnoreCase))
                    flagValue = (StaticEditorFlags)0;
                else if (!Enum.TryParse(f, true, out flagValue))
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, $"Unknown StaticEditorFlags value: '{f}'"));

                var targets = parameters.includeChildren
                    ? Array.ConvertAll(go.GetComponentsInChildren<Transform>(true), t => t.gameObject)
                    : new[] { go };

                Undo.RecordObjects(Array.ConvertAll(targets, t => (UnityEngine.Object)t), "Set Static Flags");
                var dirtyScenes = new System.Collections.Generic.HashSet<UnityEngine.SceneManagement.Scene>();
                foreach (var target in targets)
                {
                    GameObjectUtility.SetStaticEditorFlags(target, flagValue);
                    target.isStatic = flagValue != 0;
                    EditorUtility.SetDirty(target);
                    dirtyScenes.Add(target.scene);
                }
                foreach (var scene in dirtyScenes)
                    EditorSceneManager.MarkSceneDirty(scene);

                return Task.FromResult(SuccessResponse(request.id, new SetStaticFlagsResult
                {
                    objectsModified = targets.Length,
                    flags = flagValue.ToString(),
                    message = $"Set static flags on {targets.Length} object(s)"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    /// <summary>
    /// Handler for permanently deleting a project asset by path
    /// </summary>
    public class DeleteAssetHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "delete_asset";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));

            try
            {
                var parameters = ParseParameters<DeleteAssetParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.assetPath))
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "assetPath is required"));

                if (AssetDatabase.LoadMainAssetAtPath(parameters.assetPath) == null
                    && !AssetDatabase.IsValidFolder(parameters.assetPath))
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPAssetErrorCodes.AssetNotFound,
                        $"Asset not found: '{parameters.assetPath}'"));

                bool deleted = AssetDatabase.DeleteAsset(parameters.assetPath);
                AssetDatabase.Refresh();

                if (!deleted)
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InternalError,
                        $"AssetDatabase.DeleteAsset returned false for '{parameters.assetPath}'"));

                return Task.FromResult(SuccessResponse(request.id, new DeleteAssetResult
                {
                    assetPath = parameters.assetPath,
                    success   = true,
                    message   = $"Deleted asset: '{parameters.assetPath}'"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
