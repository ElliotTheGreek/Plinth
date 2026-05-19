using System;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Testing
{
    /// <summary>
    /// Pure helpers for converting RunTestsParams into UTF Filter + ExecutionSettings.
    /// Kept separate from handler for testability and because the Filter API has quirks
    /// (groupNames is regex, testNames is exact match, targetPlatform triggers player build).
    /// </summary>
    public static class TestFilterBuilder
    {
        public enum ParseMode { Edit, Play, Player }

        public static bool TryParseMode(string mode, out ParseMode parsed, out string error)
        {
            error = null;
            switch ((mode ?? "edit").Trim().ToLowerInvariant())
            {
                case "edit":
                case "editor":
                    parsed = ParseMode.Edit; return true;
                case "play":
                case "playmode":
                    parsed = ParseMode.Play; return true;
                case "player":
                case "standalone":
                    parsed = ParseMode.Player; return true;
                default:
                    parsed = ParseMode.Edit;
                    error = $"Unknown test mode '{mode}'. Expected: edit | play | player.";
                    return false;
            }
        }

        public static bool TryResolveBuildTarget(string requested, out BuildTarget target, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(requested))
            {
                target = EditorUserBuildSettings.activeBuildTarget;
                return true;
            }
            if (!Enum.TryParse(requested, true, out target))
            {
                error = $"Unknown buildTarget '{requested}'. Use e.g. StandaloneWindows64, StandaloneOSX, StandaloneLinux64, Android, iOS.";
                return false;
            }
            return true;
        }

        /// <summary>
        /// Build the UTF Filter for the requested params. Returns null + error on invalid input.
        /// </summary>
        public static Filter Build(RunTestsParams p, out string error)
        {
            error = null;
            if (!TryParseMode(p.mode, out var mode, out error))
            {
                return null;
            }

            var filter = new Filter
            {
                testMode = mode == ParseMode.Edit ? TestMode.EditMode : TestMode.PlayMode,
            };

            if (!string.IsNullOrEmpty(p.filter))
            {
                filter.groupNames = new[] { p.filter };
            }

            if (p.testNames != null && p.testNames.Count > 0)
            {
                filter.testNames = p.testNames.ToArray();
            }

            if (p.categories != null && p.categories.Count > 0)
            {
                filter.categoryNames = p.categories.ToArray();
            }

            if (p.assemblyNames != null && p.assemblyNames.Count > 0)
            {
                filter.assemblyNames = p.assemblyNames.ToArray();
            }

            if (mode == ParseMode.Player)
            {
                if (!TryResolveBuildTarget(p.buildTarget, out var target, out error))
                {
                    return null;
                }
                var group = BuildPipeline.GetBuildTargetGroup(target);
                if (!BuildPipeline.IsBuildTargetSupported(group, target))
                {
                    error = $"Build target {target} is not supported in this editor install.";
                    return null;
                }
                filter.targetPlatform = target;
            }

            return filter;
        }

        public static string ResolvedBuildTargetName(RunTestsParams p)
        {
            if (!TryParseMode(p.mode, out var mode, out _)) return null;
            if (mode != ParseMode.Player) return null;
            if (TryResolveBuildTarget(p.buildTarget, out var target, out _))
            {
                return target.ToString();
            }
            return null;
        }
    }
}
