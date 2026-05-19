using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using UnityEditor.Build;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Handlers
{
    // =====================================================================
    // Player Settings + WebGL-specific handlers.
    // Purpose: unblock WebGL / VR build configuration via MCP.
    // =====================================================================

    internal static class PlayerSettingsUtil
    {
        internal static BuildTargetGroup ResolveGroup(string groupName)
        {
            if (!string.IsNullOrEmpty(groupName) && Enum.TryParse<BuildTargetGroup>(groupName, true, out var g))
                return g;
            return EditorUserBuildSettings.selectedBuildTargetGroup;
        }

        internal static NamedBuildTarget ToNamed(BuildTargetGroup g) => NamedBuildTarget.FromBuildTargetGroup(g);
    }

    // =====================================================================
    // GetPlayerSettingsHandler — get_player_settings
    // =====================================================================
    public class GetPlayerSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_player_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<GetPlayerSettingsParams>(request.parameters);
                var group = PlayerSettingsUtil.ResolveGroup(p.group);
                var named = PlayerSettingsUtil.ToNamed(group);

                var result = new PlayerSettingsResult
                {
                    group = group.ToString(),
                    productName = PlayerSettings.productName,
                    companyName = PlayerSettings.companyName,
                    bundleVersion = PlayerSettings.bundleVersion,
                    colorSpace = PlayerSettings.colorSpace.ToString(),
                    activeInputHandling = GetActiveInputHandling(),
                    scriptingBackend = PlayerSettings.GetScriptingBackend(named).ToString(),
                    apiCompatibilityLevel = PlayerSettings.GetApiCompatibilityLevel(named).ToString(),
                    useIncrementalGC = PlayerSettings.gcIncremental,
                    managedStrippingLevel = PlayerSettings.GetManagedStrippingLevel(named).ToString(),
                    stripEngineCode = PlayerSettings.stripEngineCode,
                    showSplashScreen = PlayerSettings.SplashScreen.show,
                    runInBackground = PlayerSettings.runInBackground,
                    defaultScreenWidth = PlayerSettings.defaultScreenWidth,
                    defaultScreenHeight = PlayerSettings.defaultScreenHeight,
                    fullScreenMode = PlayerSettings.fullScreenMode.ToString(),
                    virtualRealitySupportedLegacy = false,
                };

                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private static string GetActiveInputHandling()
        {
            // Stored on ProjectSettings/ProjectSettings.asset as enableInputSystem / enableNativeInput.
            try
            {
                var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
                if (asset != null && asset.Length > 0)
                {
                    var so = new SerializedObject(asset[0]);
                    var inputSys = so.FindProperty("enableInputSystem");
                    var legacy = so.FindProperty("enableNativeInput");
                    bool hasNew = inputSys != null && inputSys.boolValue;
                    bool hasLegacy = legacy != null && legacy.boolValue;
                    if (hasNew && hasLegacy) return "Both";
                    if (hasNew) return "InputSystem";
                    if (hasLegacy) return "LegacyInputManager";
                    return "None";
                }
            }
            catch { }
            return "Unknown";
        }
    }

    // =====================================================================
    // SetPlayerSettingsHandler — set_player_settings
    // =====================================================================
    public class SetPlayerSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_player_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var p = ParseParameters<SetPlayerSettingsParams>(request.parameters);
                var raw = request.parameters ?? string.Empty;
                var group = PlayerSettingsUtil.ResolveGroup(p.group);
                var named = PlayerSettingsUtil.ToNamed(group);
                var changes = new List<string>();

                if (JsonHasKey(raw, "productName") && p.productName != null) { PlayerSettings.productName = p.productName; changes.Add($"productName={p.productName}"); }
                if (JsonHasKey(raw, "companyName") && p.companyName != null) { PlayerSettings.companyName = p.companyName; changes.Add($"companyName={p.companyName}"); }
                if (JsonHasKey(raw, "bundleVersion") && p.bundleVersion != null) { PlayerSettings.bundleVersion = p.bundleVersion; changes.Add($"bundleVersion={p.bundleVersion}"); }

                if (JsonHasKey(raw, "colorSpace") && !string.IsNullOrEmpty(p.colorSpace)
                    && Enum.TryParse<ColorSpace>(p.colorSpace, true, out var cs))
                {
                    PlayerSettings.colorSpace = cs;
                    changes.Add($"colorSpace={cs}");
                }

                if (JsonHasKey(raw, "scriptingBackend") && !string.IsNullOrEmpty(p.scriptingBackend)
                    && Enum.TryParse<UnityEditor.ScriptingImplementation>(p.scriptingBackend, true, out var sb))
                {
                    PlayerSettings.SetScriptingBackend(named, sb);
                    changes.Add($"scriptingBackend={sb}");
                }

                if (JsonHasKey(raw, "apiCompatibilityLevel") && !string.IsNullOrEmpty(p.apiCompatibilityLevel)
                    && Enum.TryParse<ApiCompatibilityLevel>(p.apiCompatibilityLevel, true, out var api))
                {
                    PlayerSettings.SetApiCompatibilityLevel(named, api);
                    changes.Add($"apiCompatibilityLevel={api}");
                }

                if (JsonHasKey(raw, "useIncrementalGC")) { PlayerSettings.gcIncremental = p.useIncrementalGC; changes.Add($"useIncrementalGC={p.useIncrementalGC}"); }

                if (JsonHasKey(raw, "managedStrippingLevel") && !string.IsNullOrEmpty(p.managedStrippingLevel)
                    && Enum.TryParse<UnityEditor.ManagedStrippingLevel>(p.managedStrippingLevel, true, out var msl))
                {
                    PlayerSettings.SetManagedStrippingLevel(named, msl);
                    changes.Add($"managedStrippingLevel={msl}");
                }

                if (JsonHasKey(raw, "stripEngineCode")) { PlayerSettings.stripEngineCode = p.stripEngineCode; changes.Add($"stripEngineCode={p.stripEngineCode}"); }
                if (JsonHasKey(raw, "runInBackground")) { PlayerSettings.runInBackground = p.runInBackground; changes.Add($"runInBackground={p.runInBackground}"); }

                if (JsonHasKey(raw, "showSplashScreen"))
                {
                    PlayerSettings.SplashScreen.show = p.showSplashScreen;
                    changes.Add($"showSplashScreen={p.showSplashScreen}");
                }

                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = changes.Count == 0 ? "No changes applied" : "Applied: " + string.Join(", ", changes)
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // GetWebGLSettingsHandler — get_webgl_settings
    // =====================================================================
    public class GetWebGLSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_webgl_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var w = typeof(PlayerSettings.WebGL);
                var r = new WebGLSettingsResult
                {
                    memorySize = GetIntProp(w, "memorySize", 0),
                    initialMemorySize = GetIntProp(w, "initialMemorySize", 0),
                    maximumMemorySize = GetIntProp(w, "maximumMemorySize", 0),
                    memoryGrowthMode = GetEnumName(w, "memoryGrowthMode"),
                    linkerTarget = GetEnumName(w, "linkerTarget"),
                    compressionFormat = GetEnumName(w, "compressionFormat"),
                    decompressionFallback = GetBoolProp(w, "decompressionFallback"),
                    exceptionSupport = GetEnumName(w, "exceptionSupport"),
                    dataCaching = GetBoolProp(w, "dataCaching"),
                    template = GetStringProp(w, "template"),
                    threadsSupport = GetBoolProp(w, "threadsSupport"),
                    debugSymbols = GetBoolProp(w, "debugSymbols"),
                    nameFilesAsHashes = GetBoolProp(w, "nameFilesAsHashes"),
                    powerPreference = GetEnumName(w, "powerPreference"),
                    wasm2023 = GetBoolProp(w, "wasm2023"),
                    wasmStreaming = GetBoolProp(w, "wasmStreaming"),
                };

                return Task.FromResult(SuccessResponse(request.id, r));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private static int GetIntProp(Type t, string name, int def)
        {
            try { var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static); if (p != null) { var v = p.GetValue(null); if (v is int i) return i; } } catch { }
            return def;
        }
        private static bool GetBoolProp(Type t, string name) { try { var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static); if (p != null) { var v = p.GetValue(null); if (v is bool b) return b; } } catch { } return false; }
        private static string GetStringProp(Type t, string name) { try { var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static); if (p != null) return p.GetValue(null) as string; } catch { } return null; }
        private static string GetEnumName(Type t, string name) { try { var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static); if (p != null) { var v = p.GetValue(null); return v != null ? v.ToString() : null; } } catch { } return null; }
    }

    // =====================================================================
    // SetWebGLSettingsHandler — set_webgl_settings
    // =====================================================================
    public class SetWebGLSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_webgl_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            try
            {
                var p = ParseParameters<SetWebGLSettingsParams>(request.parameters);
                var raw = request.parameters ?? string.Empty;
                var w = typeof(PlayerSettings.WebGL);
                var changes = new List<string>();

                if (JsonHasKey(raw, "memorySize") && p.memorySize >= 0) { if (TrySetInt(w, "memorySize", p.memorySize)) changes.Add($"memorySize={p.memorySize}"); }
                if (JsonHasKey(raw, "initialMemorySize") && p.initialMemorySize >= 0) { if (TrySetInt(w, "initialMemorySize", p.initialMemorySize)) changes.Add($"initialMemorySize={p.initialMemorySize}"); }
                if (JsonHasKey(raw, "maximumMemorySize") && p.maximumMemorySize >= 0) { if (TrySetInt(w, "maximumMemorySize", p.maximumMemorySize)) changes.Add($"maximumMemorySize={p.maximumMemorySize}"); }
                if (JsonHasKey(raw, "memoryGrowthMode") && !string.IsNullOrEmpty(p.memoryGrowthMode)) { if (TrySetEnum(w, "memoryGrowthMode", p.memoryGrowthMode)) changes.Add($"memoryGrowthMode={p.memoryGrowthMode}"); }
                if (JsonHasKey(raw, "linkerTarget") && !string.IsNullOrEmpty(p.linkerTarget)) { if (TrySetEnum(w, "linkerTarget", p.linkerTarget)) changes.Add($"linkerTarget={p.linkerTarget}"); }
                if (JsonHasKey(raw, "compressionFormat") && !string.IsNullOrEmpty(p.compressionFormat)) { if (TrySetEnum(w, "compressionFormat", p.compressionFormat)) changes.Add($"compressionFormat={p.compressionFormat}"); }
                if (JsonHasKey(raw, "decompressionFallback")) { if (TrySetBool(w, "decompressionFallback", p.decompressionFallback)) changes.Add($"decompressionFallback={p.decompressionFallback}"); }
                if (JsonHasKey(raw, "exceptionSupport") && !string.IsNullOrEmpty(p.exceptionSupport)) { if (TrySetEnum(w, "exceptionSupport", p.exceptionSupport)) changes.Add($"exceptionSupport={p.exceptionSupport}"); }
                if (JsonHasKey(raw, "dataCaching")) { if (TrySetBool(w, "dataCaching", p.dataCaching)) changes.Add($"dataCaching={p.dataCaching}"); }
                if (JsonHasKey(raw, "template") && !string.IsNullOrEmpty(p.template)) { if (TrySetString(w, "template", p.template)) changes.Add($"template={p.template}"); }
                if (JsonHasKey(raw, "threadsSupport")) { if (TrySetBool(w, "threadsSupport", p.threadsSupport)) changes.Add($"threadsSupport={p.threadsSupport}"); }
                if (JsonHasKey(raw, "debugSymbols")) { if (TrySetBool(w, "debugSymbols", p.debugSymbols)) changes.Add($"debugSymbols={p.debugSymbols}"); }
                if (JsonHasKey(raw, "nameFilesAsHashes")) { if (TrySetBool(w, "nameFilesAsHashes", p.nameFilesAsHashes)) changes.Add($"nameFilesAsHashes={p.nameFilesAsHashes}"); }
                if (JsonHasKey(raw, "powerPreference") && !string.IsNullOrEmpty(p.powerPreference)) { if (TrySetEnum(w, "powerPreference", p.powerPreference)) changes.Add($"powerPreference={p.powerPreference}"); }

                AssetDatabase.SaveAssets();
                return Task.FromResult(SuccessResponse(request.id, new SuccessResult
                {
                    success = true,
                    message = changes.Count == 0 ? "No changes applied" : "Applied: " + string.Join(", ", changes)
                }));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }

        private static bool TrySetInt(Type t, string name, int v) { var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static); if (p == null || !p.CanWrite) return false; p.SetValue(null, v); return true; }
        private static bool TrySetBool(Type t, string name, bool v) { var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static); if (p == null || !p.CanWrite) return false; p.SetValue(null, v); return true; }
        private static bool TrySetString(Type t, string name, string v) { var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static); if (p == null || !p.CanWrite) return false; p.SetValue(null, v); return true; }
        private static bool TrySetEnum(Type t, string name, string enumName)
        {
            var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
            if (p == null || !p.CanWrite) return false;
            try { var enumVal = Enum.Parse(p.PropertyType, enumName, true); p.SetValue(null, enumVal); return true; } catch { return false; }
        }
    }
}
