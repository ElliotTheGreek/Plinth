using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for getting animation import settings
    /// </summary>
    public class GetAnimationImportSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_animation_import_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<GetAnimationImportParams>(request.parameters);

            // Validation
            if (string.IsNullOrEmpty(parameters.assetPath))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "assetPath is required"));
            }

            // Get the importer
            var importer = AssetImporter.GetAtPath(parameters.assetPath) as ModelImporter;
            if (importer == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, $"Asset at '{parameters.assetPath}' is not a model/animation asset or does not exist"));
            }

            var result = new AnimationImportSettingsResult
            {
                assetPath = parameters.assetPath,
                modelName = System.IO.Path.GetFileNameWithoutExtension(parameters.assetPath),
                clips = new List<AnimationClipImportSettings>()
            };

            // Get clip animations
            var clipAnimations = importer.clipAnimations;

            // If no custom clips defined, get default clips
            if (clipAnimations == null || clipAnimations.Length == 0)
            {
                clipAnimations = importer.defaultClipAnimations;
            }

            // Get frame rate from the model (default to 30 if not available)
            float frameRate = 30f;
            var clips = AssetDatabase.LoadAllAssetsAtPath(parameters.assetPath);
            foreach (var asset in clips)
            {
                if (asset is AnimationClip animClip)
                {
                    frameRate = animClip.frameRate;
                    break;
                }
            }

            foreach (var clip in clipAnimations)
            {
                // Filter by clip name if specified
                if (!string.IsNullOrEmpty(parameters.clipName) && clip.name != parameters.clipName)
                    continue;

                var clipSettings = new AnimationClipImportSettings
                {
                    clipName = clip.name,
                    takeName = clip.takeName,
                    startTime = clip.firstFrame / frameRate,
                    stopTime = clip.lastFrame / frameRate,

                    // Root motion settings
                    lockRootRotation = clip.lockRootRotation,
                    lockRootHeightY = clip.lockRootHeightY,
                    lockRootPositionXZ = clip.lockRootPositionXZ,
                    keepOriginalOrientation = clip.keepOriginalOrientation,
                    keepOriginalPositionY = clip.keepOriginalPositionY,
                    keepOriginalPositionXZ = clip.keepOriginalPositionXZ,

                    // Loop settings
                    loopTime = clip.loopTime,
                    loopPose = clip.loopPose,
                    cycleOffset = clip.cycleOffset,

                    // Other settings
                    mirror = clip.mirror,
                    additiveReferencePoseClip = "", // Not directly accessible from ModelImporterClipAnimation
                    additiveReferencePoseTime = 0f, // Not directly accessible from ModelImporterClipAnimation

                    // Mask settings
                    hasBodyMask = clip.maskType == ClipAnimationMaskType.CopyFromOther ||
                                  clip.maskType == ClipAnimationMaskType.CreateFromThisModel,
                    hasTransformMask = clip.maskSource != null
                };

                result.clips.Add(clipSettings);
            }

            result.message = $"Found {result.clips.Count} animation clip(s) in '{result.modelName}'";

            return Task.FromResult(SuccessResponse(request.id, result));
        }
    }

    /// <summary>
    /// Handler for setting animation import settings
    /// </summary>
    public class SetAnimationImportSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_animation_import_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            var parameters = ParseParameters<SetAnimationImportParams>(request.parameters);

            // Validation
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled"));
            }

            if (string.IsNullOrEmpty(parameters.assetPath))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "assetPath is required"));
            }

            // Get the importer
            var importer = AssetImporter.GetAtPath(parameters.assetPath) as ModelImporter;
            if (importer == null)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, $"Asset at '{parameters.assetPath}' is not a model/animation asset or does not exist"));
            }

            // Get clip animations (or create from defaults)
            var clipAnimations = importer.clipAnimations;
            if (clipAnimations == null || clipAnimations.Length == 0)
            {
                clipAnimations = importer.defaultClipAnimations;
            }

            // Make a copy we can modify
            var modifiedClips = new List<ModelImporterClipAnimation>(clipAnimations);
            int clipsModified = 0;

            for (int i = 0; i < modifiedClips.Count; i++)
            {
                var clip = modifiedClips[i];

                // Filter by clip name if specified
                if (!string.IsNullOrEmpty(parameters.clipName) && clip.name != parameters.clipName)
                    continue;

                // Apply root motion settings
                if (parameters.lockRootRotation.HasValue)
                    clip.lockRootRotation = parameters.lockRootRotation.Value;

                if (parameters.lockRootHeightY.HasValue)
                    clip.lockRootHeightY = parameters.lockRootHeightY.Value;

                if (parameters.lockRootPositionXZ.HasValue)
                    clip.lockRootPositionXZ = parameters.lockRootPositionXZ.Value;

                if (parameters.keepOriginalOrientation.HasValue)
                    clip.keepOriginalOrientation = parameters.keepOriginalOrientation.Value;

                if (parameters.keepOriginalPositionY.HasValue)
                    clip.keepOriginalPositionY = parameters.keepOriginalPositionY.Value;

                if (parameters.keepOriginalPositionXZ.HasValue)
                    clip.keepOriginalPositionXZ = parameters.keepOriginalPositionXZ.Value;

                // Apply loop settings
                if (parameters.loopTime.HasValue)
                    clip.loopTime = parameters.loopTime.Value;

                if (parameters.loopPose.HasValue)
                    clip.loopPose = parameters.loopPose.Value;

                if (parameters.cycleOffset.HasValue)
                    clip.cycleOffset = parameters.cycleOffset.Value;

                // Apply other settings
                if (parameters.mirror.HasValue)
                    clip.mirror = parameters.mirror.Value;

                // Note: additiveReferencePoseClip and additiveReferencePoseTime are not directly
                // accessible on ModelImporterClipAnimation in all Unity versions

                modifiedClips[i] = clip;
                clipsModified++;
            }

            if (clipsModified == 0)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.StateNotFound,
                    string.IsNullOrEmpty(parameters.clipName)
                        ? "No animation clips found in asset"
                        : $"Clip '{parameters.clipName}' not found"));
            }

            // Apply the modified clips
            importer.clipAnimations = modifiedClips.ToArray();

            // Save and reimport
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();

            var result = new AnimationImportSettingsResult
            {
                assetPath = parameters.assetPath,
                modelName = System.IO.Path.GetFileNameWithoutExtension(parameters.assetPath),
                message = $"Successfully modified {clipsModified} animation clip(s)"
            };

            // Include the updated settings in the result
            foreach (var clip in modifiedClips)
            {
                if (!string.IsNullOrEmpty(parameters.clipName) && clip.name != parameters.clipName)
                    continue;

                result.clips.Add(new AnimationClipImportSettings
                {
                    clipName = clip.name,
                    takeName = clip.takeName,
                    lockRootRotation = clip.lockRootRotation,
                    lockRootHeightY = clip.lockRootHeightY,
                    lockRootPositionXZ = clip.lockRootPositionXZ,
                    keepOriginalOrientation = clip.keepOriginalOrientation,
                    keepOriginalPositionY = clip.keepOriginalPositionY,
                    keepOriginalPositionXZ = clip.keepOriginalPositionXZ,
                    loopTime = clip.loopTime,
                    loopPose = clip.loopPose,
                    cycleOffset = clip.cycleOffset,
                    mirror = clip.mirror
                });
            }

            return Task.FromResult(SuccessResponse(request.id, result));
        }
    }

    /// <summary>
    /// Handler for setting mesh compression and other ModelImporter settings on an FBX asset
    /// </summary>
    public class SetModelImportSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_model_import_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled"));

            try
            {
                var parameters = ParseParameters<SetModelImportSettingsParams>(request.parameters);

                if (string.IsNullOrEmpty(parameters.assetPath))
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "assetPath is required"));

                var importer = AssetImporter.GetAtPath(parameters.assetPath) as ModelImporter;
                if (importer == null)
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters,
                        $"Asset at '{parameters.assetPath}' is not a model asset or does not exist"));

                if (!string.IsNullOrEmpty(parameters.meshCompression))
                {
                    if (!Enum.TryParse(parameters.meshCompression, true,
                        out ModelImporterMeshCompression compression))
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InvalidParameters,
                            $"Unknown meshCompression value: '{parameters.meshCompression}'. Use Off/Low/Medium/High"));
                    importer.meshCompression = compression;
                }

                if (JsonHasKey(request.parameters, "importAnimation"))
                    importer.importAnimation = parameters.importAnimation;

                if (JsonHasKey(request.parameters, "isReadable"))
                    importer.isReadable = parameters.isReadable;

                importer.SaveAndReimport();

                return Task.FromResult(SuccessResponse(request.id, new SetModelImportSettingsResult
                {
                    assetPath       = parameters.assetPath,
                    meshCompression = importer.meshCompression.ToString(),
                    importAnimation = importer.importAnimation,
                    isReadable      = importer.isReadable,
                    message         = $"Model import settings updated for '{System.IO.Path.GetFileName(parameters.assetPath)}'"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }
}
