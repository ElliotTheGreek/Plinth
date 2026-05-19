using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using InventaPlay.MCP;

#if MCPBRIDGE_XR_MGMT
using UnityEngine.XR.Management;
using UnityEditor.XR.Management;
#endif
#if MCPBRIDGE_OPENXR
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
#endif

namespace InventaPlay.Editor.MCP.Handlers
{
    // =====================================================================
    // XR / OpenXR settings handlers.
    // The actual XR API calls are gated by MCPBRIDGE_XR_MGMT / MCPBRIDGE_OPENXR
    // defines (declared in MCPBridge.Editor.asmdef versionDefines).
    // When the packages are not installed, the handlers respond with an
    // XR_NOT_INSTALLED error instead of failing to compile.
    // =====================================================================

    internal static class XRSettingsUtil
    {
        internal static BuildTargetGroup ResolveGroup(string groupName)
        {
            if (!string.IsNullOrEmpty(groupName) && Enum.TryParse<BuildTargetGroup>(groupName, true, out var g))
                return g;
            return EditorUserBuildSettings.selectedBuildTargetGroup;
        }

        internal static bool XRManagementAvailable()
        {
#if MCPBRIDGE_XR_MGMT
            return true;
#else
            return false;
#endif
        }

        internal static bool OpenXRAvailable()
        {
#if MCPBRIDGE_OPENXR
            return true;
#else
            return false;
#endif
        }

#if MCPBRIDGE_XR_MGMT
        // XR Management's preferred editor-side lookup: the per-target settings asset
        // is stored as a BuildSettings config object keyed by XRGeneralSettings.k_SettingsKey.
        internal static XRGeneralSettings GetXRGeneralSettings(BuildTargetGroup group)
        {
            XRGeneralSettingsPerBuildTarget perTarget = null;
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out perTarget) || perTarget == null)
                return null;
            return perTarget.SettingsForBuildTarget(group);
        }
#endif
    }

    // =====================================================================
    // ListXRLoadersHandler — list_xr_loaders
    // Lists all known loader types (XRLoader subclasses) available in the
    // project, and whether they are currently enabled for the target group.
    // =====================================================================
    public class ListXRLoadersHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "list_xr_loaders";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<ListXRLoadersParams>(request.parameters);
                var group = XRSettingsUtil.ResolveGroup(p.group);
                var result = new ListXRLoadersResult
                {
                    group = group.ToString(),
                    xrManagementInstalled = XRSettingsUtil.XRManagementAvailable(),
                };

                if (!result.xrManagementInstalled)
                {
                    result.message = "XR Management package is not installed.";
                    return Task.FromResult(SuccessResponse(request.id, result));
                }

#if MCPBRIDGE_XR_MGMT
                var loaderBase = typeof(XRLoader);
                var enabled = new HashSet<string>();
                XRGeneralSettings settings = XRSettingsUtil.GetXRGeneralSettings(group);
                if (settings != null && settings.Manager != null)
                {
                    foreach (var ld in settings.Manager.activeLoaders)
                    {
                        if (ld != null) enabled.Add(ld.GetType().FullName);
                    }
                }

                foreach (var t in TypeCache.GetTypesDerivedFrom(loaderBase))
                {
                    if (t.IsAbstract) continue;
                    result.loaders.Add(new XRLoaderInfo
                    {
                        typeName = t.Name,
                        fullTypeName = t.FullName,
                        enabled = enabled.Contains(t.FullName),
                    });
                }
                result.message = $"{result.loaders.Count} loader(s) known; {enabled.Count} enabled for {group}";
#endif
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // GetXRSettingsHandler — get_xr_settings
    // =====================================================================
    public class GetXRSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "get_xr_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            try
            {
                var p = ParseParameters<GetXRSettingsParams>(request.parameters);
                var group = XRSettingsUtil.ResolveGroup(p.group);
                var result = new XRSettingsResult
                {
                    group = group.ToString(),
                    xrManagementInstalled = XRSettingsUtil.XRManagementAvailable(),
                    openxrInstalled = XRSettingsUtil.OpenXRAvailable(),
                };

                if (!result.xrManagementInstalled)
                {
                    result.message = "XR Management package is not installed.";
                    return Task.FromResult(SuccessResponse(request.id, result));
                }

#if MCPBRIDGE_XR_MGMT
                XRGeneralSettings settings = XRSettingsUtil.GetXRGeneralSettings(group);
                if (settings == null)
                {
                    result.message = $"No XRGeneralSettings configured for {group} yet.";
                    return Task.FromResult(SuccessResponse(request.id, result));
                }

                result.initializeXROnStartup = settings.InitManagerOnStart;

                var enabledNames = new HashSet<string>();
                if (settings.Manager != null)
                {
                    foreach (var ld in settings.Manager.activeLoaders)
                    {
                        if (ld == null) continue;
                        var t = ld.GetType();
                        result.enabledLoaders.Add(new XRLoaderInfo
                        {
                            typeName = t.Name,
                            fullTypeName = t.FullName,
                            enabled = true,
                        });
                        enabledNames.Add(t.FullName);
                    }
                }

                var loaderBase = typeof(XRLoader);
                foreach (var t in TypeCache.GetTypesDerivedFrom(loaderBase))
                {
                    if (t.IsAbstract) continue;
                    result.availableLoaders.Add(new XRLoaderInfo
                    {
                        typeName = t.Name,
                        fullTypeName = t.FullName,
                        enabled = enabledNames.Contains(t.FullName),
                    });
                }
#endif

#if MCPBRIDGE_OPENXR
                var openxr = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
                if (openxr != null)
                {
                    result.openxrRenderMode = openxr.renderMode.ToString();
                    result.openxrDepthSubmissionMode = openxr.depthSubmissionMode.ToString();

                    foreach (var f in openxr.GetFeatures())
                    {
                        if (f == null) continue;
                        var attr = f.GetType().GetCustomAttributes(true)
                            .FirstOrDefault(a => a.GetType().Name == "OpenXRFeatureAttribute");
                        string featureId = f.GetType().FullName;
                        string displayName = f.name;
                        string company = null;
                        bool required = false;
                        if (attr != null)
                        {
                            var at = attr.GetType();
                            featureId = at.GetField("FeatureId")?.GetValue(attr)?.ToString() ?? featureId;
                            displayName = at.GetField("UiName")?.GetValue(attr)?.ToString() ?? displayName;
                            company = at.GetField("Company")?.GetValue(attr)?.ToString();
                            var reqF = at.GetField("Required");
                            if (reqF != null) { var rv = reqF.GetValue(attr); if (rv is bool rb) required = rb; }
                        }
                        result.openxrFeatures.Add(new XROpenXRFeatureInfo
                        {
                            featureId = featureId,
                            name = displayName,
                            enabled = f.enabled,
                            required = required,
                            company = company,
                        });
                    }
                }
#endif

                result.message = $"XR for {group}: initOnStartup={result.initializeXROnStartup}, loaders={result.enabledLoaders.Count}, openxrFeatures={result.openxrFeatures.Count}";
                return Task.FromResult(SuccessResponse(request.id, result));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ErrorResponse(request.id, MCPErrorCodes.InternalError, ex.Message));
            }
        }
    }

    // =====================================================================
    // SetXRSettingsHandler — set_xr_settings
    // =====================================================================
    public class SetXRSettingsHandler : MCPCommandHandlerBase
    {
        public override string CommandName => "set_xr_settings";

        public override Task<MCPResponse> HandleAsync(MCPRequest request)
        {
            if (!MCPSettings.Instance.EnableSceneModification)
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPErrorCodes.EditorBusy, "Scene modification is disabled in MCP settings"));
            }

            if (!XRSettingsUtil.XRManagementAvailable())
            {
                return Task.FromResult(ErrorResponse(request.id,
                    MCPProjectSettingsErrorCodes.XRNotInstalled,
                    "XR Management package is not installed. Add com.unity.xr.management to the project."));
            }

            try
            {
                var p = ParseParameters<SetXRSettingsParams>(request.parameters);
                var raw = request.parameters ?? string.Empty;
                var group = XRSettingsUtil.ResolveGroup(p.group);
                var changes = new List<string>();

#if MCPBRIDGE_XR_MGMT
                XRGeneralSettings settings = XRSettingsUtil.GetXRGeneralSettings(group);
                if (settings == null)
                {
                    return Task.FromResult(ErrorResponse(request.id,
                        MCPProjectSettingsErrorCodes.XRNotInstalled,
                        $"No XRGeneralSettings for {group}. Open Project Settings → XR Plug-in Management and enable the target first."));
                }

                if (JsonHasKey(raw, "initializeXROnStartup"))
                {
                    settings.InitManagerOnStart = p.initializeXROnStartup;
                    EditorUtility.SetDirty(settings);
                    changes.Add($"initializeXROnStartup={p.initializeXROnStartup}");
                }

                if (p.enabledLoaders != null && (JsonHasKey(raw, "enabledLoaders") || p.enabledLoaders.Count > 0))
                {
                    if (settings.Manager == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InternalError,
                            "XRGeneralSettings.Manager is null; XR Plug-in Management UI must initialize it."));
                    }

                    // Use XRPackageMetadataStore so the change persists in the per-target loader list asset.
                    var metadataType = Type.GetType("UnityEditor.XR.Management.Metadata.XRPackageMetadataStore, Unity.XR.Management.Editor");
                    if (metadataType == null)
                    {
                        return Task.FromResult(ErrorResponse(request.id,
                            MCPErrorCodes.InternalError,
                            "XRPackageMetadataStore not found — the XR Management Editor package is installed but the API changed."));
                    }

                    // Disable current loaders not in the new list
                    var currentLoaders = settings.Manager.activeLoaders.Where(l => l != null).Select(l => l.GetType().FullName).ToList();
                    var targetSet = new HashSet<string>(p.enabledLoaders);
                    var assignMethod = metadataType.GetMethod("AssignLoader", BindingFlags.Public | BindingFlags.Static);
                    var removeMethod = metadataType.GetMethod("RemoveLoader", BindingFlags.Public | BindingFlags.Static);

                    // Remove loaders that are enabled but no longer wanted
                    foreach (var cur in currentLoaders)
                    {
                        if (targetSet.Contains(cur)) continue;
                        var shortName = cur.Substring(cur.LastIndexOf('.') + 1);
                        if (targetSet.Contains(shortName)) continue;
                        removeMethod?.Invoke(null, new object[] { settings.Manager, cur, group });
                        changes.Add($"-loader:{shortName}");
                    }
                    // Add requested loaders
                    foreach (var tgt in p.enabledLoaders)
                    {
                        // Resolve short name to full name if needed
                        string fullName = tgt;
                        if (!tgt.Contains("."))
                        {
                            var match = TypeCache.GetTypesDerivedFrom<XRLoader>()
                                .FirstOrDefault(t => !t.IsAbstract && (t.Name == tgt || t.FullName == tgt));
                            if (match != null) fullName = match.FullName;
                        }
                        bool ok = false;
                        try
                        {
                            var res = assignMethod?.Invoke(null, new object[] { settings.Manager, fullName, group });
                            if (res is bool rb) ok = rb; else ok = true;
                        }
                        catch (Exception lex)
                        {
                            changes.Add($"!loader:{tgt}:{lex.Message}");
                            continue;
                        }
                        changes.Add($"+loader:{tgt}{(ok ? "" : "(failed)")}");
                    }
                    EditorUtility.SetDirty(settings.Manager);
                }
#endif

#if MCPBRIDGE_OPENXR
                var openxr = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
                if (openxr != null)
                {
                    if (JsonHasKey(raw, "openxrRenderMode") && !string.IsNullOrEmpty(p.openxrRenderMode))
                    {
                        if (Enum.TryParse<OpenXRSettings.RenderMode>(p.openxrRenderMode, true, out var rm))
                        {
                            openxr.renderMode = rm;
                            EditorUtility.SetDirty(openxr);
                            changes.Add($"openxrRenderMode={rm}");
                        }
                    }

                    if (p.enabledOpenXRFeatures != null && p.enabledOpenXRFeatures.Count > 0)
                    {
                        var wanted = new HashSet<string>(p.enabledOpenXRFeatures);
                        foreach (var f in openxr.GetFeatures())
                        {
                            if (f == null) continue;
                            var attr = f.GetType().GetCustomAttributes(true)
                                .FirstOrDefault(a => a.GetType().Name == "OpenXRFeatureAttribute");
                            string featureId = f.GetType().FullName;
                            if (attr != null)
                            {
                                var fid = attr.GetType().GetField("FeatureId")?.GetValue(attr)?.ToString();
                                if (!string.IsNullOrEmpty(fid)) featureId = fid;
                            }
                            bool shouldEnable = wanted.Contains(featureId) || wanted.Contains(f.GetType().Name) || wanted.Contains(f.GetType().FullName);
                            if (f.enabled != shouldEnable)
                            {
                                f.enabled = shouldEnable;
                                EditorUtility.SetDirty(f);
                                changes.Add($"{(shouldEnable ? "+" : "-")}openxr:{featureId}");
                            }
                        }
                    }
                }
#endif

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
    }
}
