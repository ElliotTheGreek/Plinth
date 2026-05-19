using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for edit_prefab command - modifies prefab assets directly
    /// </summary>
    public class EditPrefabHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "edit_prefab";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<EditPrefabParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.assetPath))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "assetPath is required"));
            }

            // Load the prefab
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(parameters.assetPath);
            if (prefab == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.AssetNotFound,
                    $"Prefab not found at path: {parameters.assetPath}"));
            }

            try
            {
                // Open prefab for editing
                string prefabPath = AssetDatabase.GetAssetPath(prefab);
                var prefabContents = PrefabUtility.LoadPrefabContents(prefabPath);

                try
                {
                    int modificationsApplied = 0;

                    // Apply each modification
                    foreach (var modification in parameters.modifications)
                    {
                        // Find target object within prefab
                        Transform target = FindInPrefab(prefabContents.transform, modification.targetPath);
                        if (target == null)
                        {
                            Debug.LogWarning($"[MCP] Target not found in prefab: {modification.targetPath}");
                            continue;
                        }

                        GameObject targetGO = target.gameObject;

                        switch (modification.modificationType)
                        {
                            case "add_component":
                                var componentType = MCPHandlerUtilities.FindComponentType(modification.componentType);
                                if (componentType != null)
                                {
                                    targetGO.AddComponent(componentType);
                                    modificationsApplied++;
                                }
                                break;

                            case "remove_component":
                                var component = targetGO.GetComponent(modification.componentType);
                                if (component != null)
                                {
                                    UnityEngine.Object.DestroyImmediate(component);
                                    modificationsApplied++;
                                }
                                break;

                            case "set_property":
                                var comp = targetGO.GetComponent(modification.componentType);
                                if (comp != null)
                                {
                                    var serializedObject = new SerializedObject(comp);
                                    var property = serializedObject.FindProperty(modification.propertyName);
                                    if (property != null && property.editable)
                                    {
                                        MCPHandlerUtilities.SetPropertyValue(property, modification.value);
                                        serializedObject.ApplyModifiedProperties();
                                        modificationsApplied++;
                                    }
                                }
                                break;
                        }
                    }

                    // Save the prefab
                    PrefabUtility.SaveAsPrefabAsset(prefabContents, prefabPath);

                    return Task.FromResult(SuccessResponse(request.id, new PrefabOperationResult
                    {
                        assetPath = parameters.assetPath,
                        modificationsApplied = modificationsApplied,
                        message = $"Prefab modified successfully ({modificationsApplied} modifications applied)"
                    }));
                }
                finally
                {
                    // Unload prefab contents
                    PrefabUtility.UnloadPrefabContents(prefabContents);
                }
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to edit prefab: {ex.Message}"));
            }
        }

        private Transform FindInPrefab(Transform root, string path)
        {
            if (string.IsNullOrEmpty(path) || path == "Root")
                return root;

            string[] parts = path.Split('/');
            Transform current = root;

            foreach (var part in parts)
            {
                if (part == "Root") continue;

                Transform child = current.Find(part);
                if (child == null)
                    return null;

                current = child;
            }

            return current;
        }
    }

    /// <summary>
    /// Handler for apply_prefab_changes command - applies instance modifications to prefab
    /// </summary>
    public class ApplyPrefabChangesHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "apply_prefab_changes";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<ApplyPrefabChangesParams>(request.parameters);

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

            // Check if it's a prefab instance
            if (!PrefabUtility.IsPartOfPrefabInstance(go))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters,
                    "GameObject is not a prefab instance"));
            }

            try
            {
                // Get the prefab asset path
                var prefabAsset = PrefabUtility.GetCorrespondingObjectFromSource(go);
                var assetPath = AssetDatabase.GetAssetPath(prefabAsset);

                // Apply modifications
                if (parameters.applyToVariant && PrefabUtility.IsPartOfVariantPrefab(go))
                {
                    PrefabUtility.ApplyPrefabInstance(go, InteractionMode.UserAction);
                }
                else
                {
                    PrefabUtility.ApplyPrefabInstance(go, InteractionMode.UserAction);
                }

                return Task.FromResult(SuccessResponse(request.id, new PrefabOperationResult
                {
                    assetPath = assetPath,
                    modificationsApplied = 1,
                    message = "Prefab changes applied successfully"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to apply prefab changes: {ex.Message}"));
            }
        }
    }

    /// <summary>
    /// Handler for create_prefab_variant command - creates a prefab variant
    /// </summary>
    public class CreatePrefabVariantHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "create_prefab_variant";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<CreatePrefabVariantParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.sourcePath) || string.IsNullOrEmpty(parameters.variantPath))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "sourcePath and variantPath are required"));
            }

            // Load source prefab
            var sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(parameters.sourcePath);
            if (sourcePrefab == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.AssetNotFound,
                    $"Source prefab not found at path: {parameters.sourcePath}"));
            }

            try
            {
                // Create the variant
                var variant = PrefabUtility.SaveAsPrefabAsset(sourcePrefab, parameters.variantPath);
                if (variant == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InternalError,
                        "Failed to create prefab variant"));
                }

                return Task.FromResult(SuccessResponse(request.id, new PrefabOperationResult
                {
                    assetPath = parameters.variantPath,
                    modificationsApplied = 1,
                    message = "Prefab variant created successfully"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to create prefab variant: {ex.Message}"));
            }
        }
    }

    /// <summary>
    /// Handler for save_gameobject_as_prefab command - saves a scene GameObject as a new prefab asset.
    /// </summary>
    public class SaveGameObjectAsPrefabHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "save_gameobject_as_prefab";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<SaveGameObjectAsPrefabParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }
            if (string.IsNullOrEmpty(parameters.prefabPath))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "prefabPath is required"));
            }
            if (!IsValidPrefabAssetPath(parameters.prefabPath))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters,
                    $"prefabPath must be under 'Assets/' or 'Packages/<package>/' (got '{parameters.prefabPath}')"));
            }
            if (!parameters.prefabPath.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters,
                    $"prefabPath must end with '.prefab' (got '{parameters.prefabPath}')"));
            }

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound,
                    $"GameObject with instance ID '{parameters.instanceId}' not found"));
            }

            // Existing-asset + overwrite gate
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(parameters.prefabPath);
            if (existing != null && !parameters.overwrite)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters,
                    $"Prefab already exists at {parameters.prefabPath}. Set overwrite=true to replace."));
            }

            try
            {
                EnsureFolderExists(Path.GetDirectoryName(parameters.prefabPath)?.Replace('\\', '/'));

                bool success;
                GameObject savedAsset;
                if (parameters.connect)
                {
                    savedAsset = PrefabUtility.SaveAsPrefabAssetAndConnect(
                        go, parameters.prefabPath, InteractionMode.UserAction, out success);
                }
                else
                {
                    savedAsset = PrefabUtility.SaveAsPrefabAsset(
                        go, parameters.prefabPath, out success);
                }

                if (!success || savedAsset == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InternalError,
                        $"Failed to save GameObject as prefab at {parameters.prefabPath}"));
                }

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                return Task.FromResult(SuccessResponse(request.id, new SaveGameObjectAsPrefabResult
                {
                    instanceId = go.GetInstanceID().ToString(),
                    prefabPath = parameters.prefabPath,
                    connected = parameters.connect,
                    message = existing != null
                        ? $"Prefab overwritten at {parameters.prefabPath}"
                        : $"Prefab saved at {parameters.prefabPath}"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to save prefab: {ex.Message}"));
            }
        }

        private static void EnsureFolderExists(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return;
            if (folder == "Assets") return;
            // "Packages" and "Packages/<name>" are managed roots — never attempt to create them.
            if (folder == "Packages") return;
            if (AssetDatabase.IsValidFolder(folder)) return;

            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolderExists(parent);
            }

            string leaf = Path.GetFileName(folder);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        /// <summary>
        /// Accepts paths under Assets/ or Packages/&lt;package-name&gt;/. Unity's AssetDatabase
        /// treats mutable packages (embedded, local file:, or git with write access) as
        /// first-class asset roots, so SaveAsPrefabAsset works for either.
        /// </summary>
        private static bool IsValidPrefabAssetPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)) return true;
            if (path.Equals("Assets", StringComparison.OrdinalIgnoreCase)) return true;
            if (path.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase))
            {
                // Require at least Packages/<pkg>/file.prefab — not bare Packages/ or Packages/pkg
                int firstSlash = path.IndexOf('/');
                int secondSlash = path.IndexOf('/', firstSlash + 1);
                return secondSlash > firstSlash + 1 && secondSlash < path.Length - 1;
            }
            return false;
        }
    }

    /// <summary>
    /// Shared base for unpack commands. Resolves outermost root and applies the requested unpack mode.
    /// </summary>
    public abstract class UnpackPrefabHandlerBase : MCPCommandHandlerBase
    {
        protected abstract PrefabUnpackMode Mode { get; }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<InstanceIdOnlyParams>(request.parameters);
            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound,
                    $"GameObject with instance ID '{parameters.instanceId}' not found"));
            }

            if (!PrefabUtility.IsPartOfPrefabInstance(go))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters,
                    "GameObject is not a prefab instance"));
            }

            var root = PrefabUtility.GetOutermostPrefabInstanceRoot(go);
            if (root == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters,
                    "Could not resolve outermost prefab instance root"));
            }

            try
            {
                PrefabUtility.UnpackPrefabInstance(root, Mode, InteractionMode.UserAction);

                return Task.FromResult(SuccessResponse(request.id, new UnpackPrefabResult
                {
                    rootInstanceId = root.GetInstanceID().ToString(),
                    unpackMode = Mode.ToString(),
                    message = $"Unpacked prefab instance ({Mode})"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to unpack prefab: {ex.Message}"));
            }
        }
    }

    /// <summary>
    /// Handler for unpack_prefab_completely command - unpacks root AND all nested prefab instances.
    /// </summary>
    public class UnpackPrefabCompletelyHandler : UnpackPrefabHandlerBase
    {
        public override string CommandName => "unpack_prefab_completely";
        protected override PrefabUnpackMode Mode => PrefabUnpackMode.Completely;
    }

    /// <summary>
    /// Handler for unpack_prefab_outermost_root command - unpacks only outermost root, leaves nested instances intact.
    /// </summary>
    public class UnpackPrefabOutermostRootHandler : UnpackPrefabHandlerBase
    {
        public override string CommandName => "unpack_prefab_outermost_root";
        protected override PrefabUnpackMode Mode => PrefabUnpackMode.OutermostRoot;
    }

    /// <summary>
    /// Handler for revert_prefab_instance command - discards all instance overrides.
    /// </summary>
    public class RevertPrefabInstanceHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "revert_prefab_instance";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<InstanceIdOnlyParams>(request.parameters);
            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound,
                    $"GameObject with instance ID '{parameters.instanceId}' not found"));
            }

            if (!PrefabUtility.IsPartOfPrefabInstance(go))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters,
                    "GameObject is not a prefab instance"));
            }

            var root = PrefabUtility.GetOutermostPrefabInstanceRoot(go);
            if (root == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters,
                    "Could not resolve outermost prefab instance root"));
            }

            try
            {
                var source = PrefabUtility.GetCorrespondingObjectFromSource(root);
                string assetPath = source != null ? AssetDatabase.GetAssetPath(source) : null;

                PrefabUtility.RevertPrefabInstance(root, InteractionMode.UserAction);

                return Task.FromResult(SuccessResponse(request.id, new RevertPrefabInstanceResult
                {
                    rootInstanceId = root.GetInstanceID().ToString(),
                    assetPath = assetPath,
                    message = "Reverted prefab instance to source asset"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to revert prefab instance: {ex.Message}"));
            }
        }
    }

    /// <summary>
    /// Handler for replace_prefab_asset command - swaps the source prefab asset of an instance. Unity 2022.1+.
    /// </summary>
    public class ReplacePrefabAssetHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "replace_prefab_asset";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            var parameters = ParseParameters<ReplacePrefabAssetParams>(request.parameters);
            if (string.IsNullOrEmpty(parameters.instanceId))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "instanceId is required"));
            }
            if (string.IsNullOrEmpty(parameters.newPrefabPath))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "newPrefabPath is required"));
            }

            var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
            if (go == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.GameObjectNotFound,
                    $"GameObject with instance ID '{parameters.instanceId}' not found"));
            }

            if (!PrefabUtility.IsPartOfPrefabInstance(go))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters,
                    "GameObject is not a prefab instance"));
            }

            var root = PrefabUtility.GetOutermostPrefabInstanceRoot(go);
            if (root == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters,
                    "Could not resolve outermost prefab instance root"));
            }

            var newAsset = AssetDatabase.LoadAssetAtPath<GameObject>(parameters.newPrefabPath);
            if (newAsset == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.AssetNotFound,
                    $"Replacement prefab not found at {parameters.newPrefabPath}"));
            }

            try
            {
                var previousSource = PrefabUtility.GetCorrespondingObjectFromSource(root);
                string previousPath = previousSource != null ? AssetDatabase.GetAssetPath(previousSource) : null;

                var settings = new PrefabReplacingSettings
                {
                    objectMatchMode = parameters.keepOverrides
                        ? ObjectMatchMode.ByName
                        : ObjectMatchMode.ByHierarchy,
                    prefabOverridesOptions = parameters.keepOverrides
                        ? PrefabOverridesOptions.KeepAllPossibleOverrides
                        : PrefabOverridesOptions.ClearAllNonDefaultOverrides,
                    changeRootNameToAssetName = !parameters.keepOverrides,
                    logInfo = false,
                };

                PrefabUtility.ReplacePrefabAssetOfPrefabInstance(
                    root, newAsset, settings, InteractionMode.UserAction);

                return Task.FromResult(SuccessResponse(request.id, new ReplacePrefabAssetResult
                {
                    rootInstanceId = root.GetInstanceID().ToString(),
                    previousAssetPath = previousPath,
                    newAssetPath = parameters.newPrefabPath,
                    message = $"Replaced prefab asset with {parameters.newPrefabPath}"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to replace prefab asset: {ex.Message}"));
            }
        }
    }

    /// <summary>
    /// Handler for get_prefab_info command - inspects prefab status of a scene instance or asset path.
    /// </summary>
    public class GetPrefabInfoHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_prefab_info";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<GetPrefabInfoParams>(request.parameters);

            bool hasInstanceId = !string.IsNullOrEmpty(parameters.instanceId);
            bool hasAssetPath = !string.IsNullOrEmpty(parameters.assetPath);

            if (hasInstanceId == hasAssetPath)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters,
                    "Provide exactly one of: instanceId or assetPath"));
            }

            try
            {
                if (hasAssetPath)
                {
                    var asset = AssetDatabase.LoadMainAssetAtPath(parameters.assetPath) as GameObject;
                    if (asset == null)
                    {
                        return Task.FromResult(SuccessResponse(request.id, new GetPrefabInfoResult
                        {
                            kind = "none",
                            assetPath = parameters.assetPath,
                            prefabAssetType = "NotAPrefab",
                            message = $"No prefab asset at {parameters.assetPath}"
                        }));
                    }

                    var assetType = PrefabUtility.GetPrefabAssetType(asset);
                    return Task.FromResult(SuccessResponse(request.id, new GetPrefabInfoResult
                    {
                        kind = "asset",
                        isVariant = assetType == PrefabAssetType.Variant,
                        isPartOfModelPrefab = assetType == PrefabAssetType.Model,
                        isMissing = assetType == PrefabAssetType.MissingAsset,
                        assetPath = parameters.assetPath,
                        prefabAssetType = assetType.ToString(),
                        outermostRootInstanceId = null,
                        hasAnyOverrides = false,
                        message = $"Prefab asset: {assetType}"
                    }));
                }

                var go = GameObjectHandler.FindGameObjectByInstanceId(parameters.instanceId);
                if (go == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.GameObjectNotFound,
                        $"GameObject with instance ID '{parameters.instanceId}' not found"));
                }

                bool isInstance = PrefabUtility.IsPartOfPrefabInstance(go);
                bool isAsset = PrefabUtility.IsPartOfPrefabAsset(go);

                if (!isInstance && !isAsset)
                {
                    return Task.FromResult(SuccessResponse(request.id, new GetPrefabInfoResult
                    {
                        kind = "none",
                        prefabAssetType = "NotAPrefab",
                        message = "GameObject is not part of a prefab"
                    }));
                }

                var assetTypeGo = PrefabUtility.GetPrefabAssetType(go);
                var source = PrefabUtility.GetCorrespondingObjectFromSource(go);
                string sourcePath = source != null ? AssetDatabase.GetAssetPath(source) : null;

                if (isInstance)
                {
                    var root = PrefabUtility.GetOutermostPrefabInstanceRoot(go);
                    bool hasOverrides = root != null && PrefabUtility.HasPrefabInstanceAnyOverrides(root, false);
                    return Task.FromResult(SuccessResponse(request.id, new GetPrefabInfoResult
                    {
                        kind = "instance",
                        isVariant = assetTypeGo == PrefabAssetType.Variant,
                        isPartOfModelPrefab = assetTypeGo == PrefabAssetType.Model,
                        isMissing = PrefabUtility.IsPrefabAssetMissing(go),
                        assetPath = sourcePath,
                        prefabAssetType = assetTypeGo.ToString(),
                        outermostRootInstanceId = root != null ? root.GetInstanceID().ToString() : null,
                        hasAnyOverrides = hasOverrides,
                        message = $"Prefab instance ({assetTypeGo})"
                    }));
                }

                // Part of an asset (rare in scene context - usually when inspecting an asset-loaded GameObject)
                return Task.FromResult(SuccessResponse(request.id, new GetPrefabInfoResult
                {
                    kind = "asset",
                    isVariant = assetTypeGo == PrefabAssetType.Variant,
                    isPartOfModelPrefab = assetTypeGo == PrefabAssetType.Model,
                    isMissing = assetTypeGo == PrefabAssetType.MissingAsset,
                    assetPath = sourcePath,
                    prefabAssetType = assetTypeGo.ToString(),
                    outermostRootInstanceId = null,
                    hasAnyOverrides = false,
                    message = $"Prefab asset: {assetTypeGo}"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InternalError,
                    $"Failed to get prefab info: {ex.Message}"));
            }
        }
    }
}
