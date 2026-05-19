using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using UnityEditor.Build.Reporting;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    /// <summary>
    /// Handler for build and test commands
    /// </summary>
    public class BuildHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "trigger_build";

        private static MCPBuildResult _lastBuildResult;
        private static bool _buildInProgress;

        [Serializable]
        private class BuildParams
        {
            public string target = "StandaloneWindows64";
            public string path;
            public List<string> scenes = new List<string>();
        }

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableBuildTrigger)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Build trigger is disabled in MCP settings"));
            }

            if (_buildInProgress)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "A build is already in progress"));
            }

            var parameters = ParseParameters<BuildParams>(request.parameters);

            if (string.IsNullOrEmpty(parameters.path))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, "Build path is required"));
            }

            // Parse build target
            if (!Enum.TryParse<BuildTarget>(parameters.target, true, out BuildTarget buildTarget))
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.InvalidParameters, $"Invalid build target: {parameters.target}. Valid targets: StandaloneWindows64, WebGL, Android, iOS, etc."));
            }

            try
            {
                // Get scenes - use provided or fall back to build settings
                string[] scenes;
                if (parameters.scenes != null && parameters.scenes.Count > 0)
                {
                    scenes = parameters.scenes.ToArray();
                }
                else
                {
                    var buildScenes = EditorBuildSettings.scenes;
                    var sceneList = new List<string>();
                    foreach (var scene in buildScenes)
                    {
                        if (scene.enabled)
                        {
                            sceneList.Add(scene.path);
                        }
                    }
                    scenes = sceneList.ToArray();
                }

                if (scenes.Length == 0)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "No scenes to build"));
                }

                // Start build
                _buildInProgress = true;
                var buildId = Guid.NewGuid().ToString();

                var buildOptions = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = parameters.path,
                    target = buildTarget,
                    options = BuildOptions.None
                };

                // Execute build (this is blocking)
                var report = BuildPipeline.BuildPlayer(buildOptions);
                _buildInProgress = false;

                _lastBuildResult = new MCPBuildResult
                {
                    buildId = buildId,
                    status = report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? "succeeded" : "failed",
                    message = report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded
                        ? $"Build completed in {report.summary.totalTime.TotalSeconds:F1}s"
                        : GetBuildErrors(report),
                    outputPath = parameters.path
                };

                return Task.FromResult(SuccessResponse(request.id, _lastBuildResult));
            }
            catch (Exception ex)
            {
                _buildInProgress = false;
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.BuildFailed, ex.Message));
            }
        }

        private string GetBuildErrors(BuildReport report)
        {
            var errors = new List<string>();
            foreach (var step in report.steps)
            {
                foreach (var message in step.messages)
                {
                    if (message.type == LogType.Error || message.type == LogType.Exception)
                    {
                        errors.Add(message.content);
                    }
                }
            }
            return errors.Count > 0 ? string.Join("\n", errors) : "Build failed with unknown error";
        }
    }

    /// <summary>
    /// Handler for get_build_status command
    /// </summary>
    public class GetBuildStatusHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_build_status";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            // Return last build result or current status
            var result = new MCPBuildResult
            {
                buildId = "",
                status = "idle",
                message = "No build in progress"
            };

            return Task.FromResult(SuccessResponse(request.id, result));
        }
    }

    // =====================================================================
    // GetBuildSettingsHandler — get_build_settings
    // Inspects the EditorBuildSettings scene list + active target/group +
    // active scripting define symbols.
    // =====================================================================
    public class GetBuildSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_build_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var result = new BuildSettingsResult
                {
                    activeBuildTarget = EditorUserBuildSettings.activeBuildTarget.ToString(),
                    activeBuildTargetGroup = EditorUserBuildSettings.selectedBuildTargetGroup.ToString(),
                    developmentBuild = EditorUserBuildSettings.development ? "true" : "false",
                    autoConnectProfiler = EditorUserBuildSettings.connectProfiler,
                    scriptDebugging = EditorUserBuildSettings.allowDebugging,
                };

                foreach (var s in EditorBuildSettings.scenes)
                {
                    result.scenes.Add(new BuildSceneEntry
                    {
                        path = s.path,
                        guid = s.guid.ToString(),
                        enabled = s.enabled,
                    });
                }

                var group = EditorUserBuildSettings.selectedBuildTargetGroup;
                var namedGroup = UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(group);
                result.activeDefineSymbols = PlayerSettings.GetScriptingDefineSymbols(namedGroup);

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // SetBuildScenesHandler — set_build_scenes
    // Replace or append scenes in EditorBuildSettings.scenes. Verifies each
    // scene exists on disk before touching the list.
    // =====================================================================
    public class SetBuildScenesHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_build_scenes";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var p = ParseParameters<SetBuildScenesParams>(request.parameters);
                if (p.scenes == null) p.scenes = new List<BuildSceneEntry>();
                var mode = string.IsNullOrEmpty(p.mode) ? "replace" : p.mode.ToLowerInvariant();

                // Validate each scene path exists
                var invalid = new List<string>();
                foreach (var s in p.scenes)
                {
                    if (string.IsNullOrEmpty(s?.path)) { invalid.Add("<null>"); continue; }
                    if (AssetDatabase.LoadAssetAtPath<SceneAsset>(s.path) == null) invalid.Add(s.path);
                }
                if (invalid.Count > 0)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.SceneNotFound,
                        "Scene(s) not found: " + string.Join(", ", invalid)));
                }

                List<EditorBuildSettingsScene> next;
                if (mode == "append")
                {
                    next = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
                    var existingPaths = new HashSet<string>(next.Select(s => s.path));
                    foreach (var s in p.scenes)
                    {
                        if (existingPaths.Contains(s.path)) continue;
                        next.Add(new EditorBuildSettingsScene(s.path, s.enabled));
                    }
                }
                else // replace
                {
                    next = new List<EditorBuildSettingsScene>();
                    foreach (var s in p.scenes)
                    {
                        next.Add(new EditorBuildSettingsScene(s.path, s.enabled));
                    }
                }

                EditorBuildSettings.scenes = next.ToArray();

                var result = new BuildSettingsResult
                {
                    activeBuildTarget = EditorUserBuildSettings.activeBuildTarget.ToString(),
                    activeBuildTargetGroup = EditorUserBuildSettings.selectedBuildTargetGroup.ToString(),
                };
                foreach (var s in EditorBuildSettings.scenes)
                {
                    result.scenes.Add(new BuildSceneEntry
                    {
                        path = s.path,
                        guid = s.guid.ToString(),
                        enabled = s.enabled,
                    });
                }
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // SwitchBuildTargetHandler — switch_build_target
    // Calls SwitchActiveBuildTarget; blocks until Unity has transitioned.
    // =====================================================================
    public class SwitchBuildTargetHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "switch_build_target";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var p = ParseParameters<SwitchBuildTargetParams>(request.parameters);
                if (string.IsNullOrEmpty(p.target))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPErrorCodes.InvalidParameters, "target is required"));
                }

                if (!Enum.TryParse<BuildTarget>(p.target, true, out var target))
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPProjectSettingsErrorCodes.InvalidBuildTarget,
                        $"Invalid build target: {p.target}"));
                }

                BuildTargetGroup group;
                if (!string.IsNullOrEmpty(p.group) && Enum.TryParse<BuildTargetGroup>(p.group, true, out var parsedGroup))
                {
                    group = parsedGroup;
                }
                else
                {
                    group = BuildPipeline.GetBuildTargetGroup(target);
                }

                bool switched = EditorUserBuildSettings.SwitchActiveBuildTarget(group, target);
                return Task.FromResult(SuccessResponse(request.id, new BuildTargetResult
                {
                    activeBuildTarget = EditorUserBuildSettings.activeBuildTarget.ToString(),
                    activeBuildTargetGroup = EditorUserBuildSettings.selectedBuildTargetGroup.ToString(),
                    message = switched ? $"Switched to {target} ({group})"
                                       : $"SwitchActiveBuildTarget returned false — target modules for {target} may not be installed"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // GetDefineSymbolsHandler — get_define_symbols
    // =====================================================================
    public class GetDefineSymbolsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_define_symbols";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<GetDefineSymbolsParams>(request.parameters);
                BuildTargetGroup group;
                if (!string.IsNullOrEmpty(p.group) && Enum.TryParse<BuildTargetGroup>(p.group, true, out var parsedGroup))
                {
                    group = parsedGroup;
                }
                else
                {
                    group = EditorUserBuildSettings.selectedBuildTargetGroup;
                }

                var namedGroup = UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(group);
                var symbolsStr = PlayerSettings.GetScriptingDefineSymbols(namedGroup);
                var symbols = string.IsNullOrEmpty(symbolsStr)
                    ? new List<string>()
                    : symbolsStr.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();

                return Task.FromResult(SuccessResponse(request.id, new DefineSymbolsResult
                {
                    group = group.ToString(),
                    symbols = symbols,
                    message = $"{group}: {symbols.Count} symbol(s)"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // SetDefineSymbolsHandler — set_define_symbols
    // mode: "replace" | "add" | "remove"
    // =====================================================================
    public class SetDefineSymbolsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_define_symbols";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var p = ParseParameters<SetDefineSymbolsParams>(request.parameters);
                if (p.symbols == null) p.symbols = new List<string>();
                var mode = string.IsNullOrEmpty(p.mode) ? "replace" : p.mode.ToLowerInvariant();

                BuildTargetGroup group;
                if (!string.IsNullOrEmpty(p.group) && Enum.TryParse<BuildTargetGroup>(p.group, true, out var parsedGroup))
                {
                    group = parsedGroup;
                }
                else
                {
                    group = EditorUserBuildSettings.selectedBuildTargetGroup;
                }

                var namedGroup = UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(group);
                var currentStr = PlayerSettings.GetScriptingDefineSymbols(namedGroup);
                var current = string.IsNullOrEmpty(currentStr)
                    ? new List<string>()
                    : currentStr.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();

                List<string> next;
                switch (mode)
                {
                    case "add":
                        next = new List<string>(current);
                        foreach (var s in p.symbols) if (!next.Contains(s)) next.Add(s);
                        break;
                    case "remove":
                        next = current.Where(s => !p.symbols.Contains(s)).ToList();
                        break;
                    case "replace":
                    default:
                        next = p.symbols.Where(s => !string.IsNullOrEmpty(s)).Distinct().ToList();
                        break;
                }

                PlayerSettings.SetScriptingDefineSymbols(namedGroup, string.Join(";", next));

                return Task.FromResult(SuccessResponse(request.id, new DefineSymbolsResult
                {
                    group = group.ToString(),
                    symbols = next,
                    message = $"{mode} → {next.Count} symbol(s): {string.Join(";", next)}"
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

}
