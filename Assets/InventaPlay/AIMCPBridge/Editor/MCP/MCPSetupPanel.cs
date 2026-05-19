using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace InventaPlay.Editor.MCP
{
    /// <summary>
    /// First-run setup panel. Locates the bundled MCP server binary and offers
    /// one-button registration into each supported AI client's MCP config
    /// (Claude Desktop, Claude Code, Cursor). Designed so that a buyer who just
    /// imported the Asset Store package can be running in under a minute.
    /// </summary>
    public class MCPSetupPanel
    {
        private const string ServerKey = "unity";

        private string _binaryPath;
        private string _binaryPathError;
        private Vector2 _jsonScroll;
        private readonly Dictionary<string, ClientStatus> _clientStatusCache = new Dictionary<string, ClientStatus>();
        private double _lastStatusRefresh;
        private const double StatusRefreshInterval = 2.0;

        private enum ClientStatusCode { ConfiguredMatching, ConfiguredOtherBinary, NotConfigured, FileMissing, FileUnreadable }

        private struct ClientStatus
        {
            public ClientStatusCode Code;
            public string Detail;
        }

        private struct ClientDef
        {
            public string Label;
            public string ConfigPath;
            public string TipLine;
        }

        public void Draw()
        {
            RefreshBinaryPath();

            DrawBinarySection();
            EditorGUILayout.Space(10);
            DrawClientConfigSection();
            EditorGUILayout.Space(10);
            DrawManualConfigSection();
        }

        // ─── Binary location ────────────────────────────────────────────────

        private void RefreshBinaryPath()
        {
            if (!string.IsNullOrEmpty(_binaryPath) && File.Exists(_binaryPath)) return;
            _binaryPath = null;
            _binaryPathError = null;

            string osName = GetOsBinaryName();
            if (osName == null)
            {
                _binaryPathError = $"Unsupported editor platform: {Application.platform}";
                return;
            }

            // UPM-style install — Packages/com.inventaplay.aimcpbridge/Editor/Server~/<bin>
            var pkg = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(MCPSetupPanel).Assembly);
            if (pkg != null && !string.IsNullOrEmpty(pkg.resolvedPath))
            {
                string upm = Path.Combine(pkg.resolvedPath, "Editor", "Server~", osName);
                if (File.Exists(upm)) { _binaryPath = upm; return; }
            }

            // .unitypackage / Assets-tree install — find this script's location, walk to Editor/Server~/
            string scriptAsset = AssetDatabase.FindAssets($"t:MonoScript {nameof(MCPSetupPanel)}")
                .Select(AssetDatabase.GUIDToAssetPath)
                .FirstOrDefault(p => p.EndsWith($"{nameof(MCPSetupPanel)}.cs"));
            if (!string.IsNullOrEmpty(scriptAsset))
            {
                string scriptFull = Path.GetFullPath(scriptAsset);
                string scriptDir = Path.GetDirectoryName(scriptFull);              // ...Editor/MCP/
                string editorDir = Path.GetDirectoryName(scriptDir);               // ...Editor/
                if (!string.IsNullOrEmpty(editorDir))
                {
                    string candidate = Path.Combine(editorDir, "Server~", osName);
                    if (File.Exists(candidate)) { _binaryPath = candidate; return; }
                }
            }

            _binaryPathError = $"Bundled '{osName}' not found. Reinstall the package, or download a build from the project's GitHub Releases page.";
        }

        private static string GetOsBinaryName()
        {
            switch (Application.platform)
            {
                case RuntimePlatform.WindowsEditor: return "unity-mcp-server.exe";
                case RuntimePlatform.OSXEditor:     return "unity-mcp-server-macos";
                case RuntimePlatform.LinuxEditor:   return "unity-mcp-server-linux";
                default: return null;
            }
        }

        // ─── UI: Binary status ──────────────────────────────────────────────

        private void DrawBinarySection()
        {
            EditorGUILayout.LabelField("Server binary", EditorStyles.boldLabel);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            if (!string.IsNullOrEmpty(_binaryPath))
            {
                var info = new FileInfo(_binaryPath);
                EditorGUILayout.BeginHorizontal();
                var prev = GUI.color; GUI.color = new Color(0.5f, 0.9f, 0.5f);
                EditorGUILayout.LabelField("Found", GUILayout.Width(60));
                GUI.color = prev;
                EditorGUILayout.SelectableLabel(_binaryPath, GUILayout.Height(18));
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.LabelField($"Size: {(info.Length / (1024.0 * 1024.0)):F1} MB · Built: {info.LastWriteTime:yyyy-MM-dd HH:mm}", EditorStyles.miniLabel);

                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Reveal in file browser", GUILayout.Width(180)))
                {
                    EditorUtility.RevealInFinder(_binaryPath);
                }
                EditorGUILayout.EndHorizontal();
            }
            else
            {
                EditorGUILayout.HelpBox(_binaryPathError ?? "Binary not located.", MessageType.Warning);
                if (GUILayout.Button("Open GitHub Releases", GUILayout.Width(180)))
                {
                    Application.OpenURL("https://github.com/inventaplay/unity-mcp-bridge/releases");
                }
            }

            EditorGUILayout.EndVertical();
        }

        // ─── UI: Client config buttons ──────────────────────────────────────

        private void DrawClientConfigSection()
        {
            EditorGUILayout.LabelField("AI client configuration", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "One-click adds this MCP server to your AI client's config. We merge into existing config — other MCP servers you've set up are preserved. A timestamped .bak file is written before any change.",
                MessageType.Info);

            if (EditorApplication.timeSinceStartup - _lastStatusRefresh > StatusRefreshInterval)
            {
                _lastStatusRefresh = EditorApplication.timeSinceStartup;
                _clientStatusCache.Clear();
            }

            foreach (var def in GetClientDefs())
            {
                DrawClientRow(def);
            }
        }

        private void DrawClientRow(ClientDef def)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(def.Label, EditorStyles.boldLabel, GUILayout.Width(180));

            var status = GetClientStatus(def);
            DrawStatusBadge(status);
            GUILayout.FlexibleSpace();

            GUI.enabled = !string.IsNullOrEmpty(_binaryPath);
            if (GUILayout.Button("Configure", GUILayout.Width(110)))
            {
                ApplyClientConfig(def, status);
            }
            GUI.enabled = true;

            if (File.Exists(def.ConfigPath) && GUILayout.Button("Open", GUILayout.Width(60)))
            {
                EditorUtility.RevealInFinder(def.ConfigPath);
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.LabelField(def.ConfigPath, EditorStyles.miniLabel);
            if (!string.IsNullOrEmpty(status.Detail))
                EditorGUILayout.LabelField(status.Detail, EditorStyles.miniLabel);
            if (!string.IsNullOrEmpty(def.TipLine))
                EditorGUILayout.LabelField(def.TipLine, EditorStyles.miniLabel);

            EditorGUILayout.EndVertical();
        }

        private void DrawStatusBadge(ClientStatus status)
        {
            Color c; string text;
            switch (status.Code)
            {
                case ClientStatusCode.ConfiguredMatching:    c = new Color(0.5f, 0.9f, 0.5f); text = "Configured"; break;
                case ClientStatusCode.ConfiguredOtherBinary: c = new Color(0.95f, 0.75f, 0.3f); text = "Configured (different binary)"; break;
                case ClientStatusCode.NotConfigured:         c = new Color(0.8f, 0.8f, 0.8f); text = "Not configured"; break;
                case ClientStatusCode.FileMissing:           c = new Color(0.7f, 0.7f, 0.7f); text = "Config file not yet present"; break;
                case ClientStatusCode.FileUnreadable:        c = new Color(0.95f, 0.45f, 0.45f); text = "Config unreadable"; break;
                default:                                     c = Color.gray; text = "—"; break;
            }
            var prev = GUI.color; GUI.color = c;
            EditorGUILayout.LabelField(text, GUILayout.Width(220));
            GUI.color = prev;
        }

        // ─── UI: Manual JSON ────────────────────────────────────────────────

        private void DrawManualConfigSection()
        {
            EditorGUILayout.LabelField("Manual config (any MCP client)", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Copy this snippet into your client's MCP config. Replace the existing 'unity' entry if you have one.", MessageType.None);

            string json = BuildSnippetJson();
            _jsonScroll = EditorGUILayout.BeginScrollView(_jsonScroll, GUILayout.Height(110));
            EditorGUILayout.TextArea(json, EditorStyles.textArea, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Copy to clipboard", GUILayout.Width(150)))
            {
                GUIUtility.systemCopyBuffer = json;
                EditorUtility.DisplayDialog("AI MCP Bridge", "Config snippet copied to clipboard.", "OK");
            }
            EditorGUILayout.EndHorizontal();
        }

        private string BuildSnippetJson()
        {
            var path = string.IsNullOrEmpty(_binaryPath) ? "/absolute/path/to/unity-mcp-server" : _binaryPath;
            var root = new JObject
            {
                ["mcpServers"] = new JObject
                {
                    [ServerKey] = BuildServerEntry(path)
                }
            };
            return root.ToString(Formatting.Indented);
        }

        // Build the canonical 'unity' entry. Always emits an env block with the
        // current MCPSettings port (and auth token, when required) so a
        // port-conflict workaround on the Unity side propagates into every
        // client config without manual JSON editing.
        private JObject BuildServerEntry(string command)
        {
            var entry = new JObject { ["command"] = command };
            var env = new JObject();
            var settings = MCPSettings.Instance;
            if (settings != null)
            {
                env["UNITY_WS_PORT"] = settings.ServerPort.ToString();
                if (settings.RequireAuthToken && !string.IsNullOrEmpty(settings.AuthToken))
                    env["AUTH_TOKEN"] = settings.AuthToken;
            }
            entry["env"] = env;
            return entry;
        }

        // ─── Client definitions ─────────────────────────────────────────────

        private static IEnumerable<ClientDef> GetClientDefs()
        {
            yield return new ClientDef
            {
                Label = "Claude Desktop",
                ConfigPath = ClaudeDesktopConfigPath(),
                TipLine = "Restart Claude Desktop after configuring."
            };
            yield return new ClientDef
            {
                Label = "Claude Code (user)",
                ConfigPath = Path.Combine(HomeDir(), ".claude.json"),
                TipLine = "User-level config. For per-project config, edit .mcp.json in your project root instead."
            };
            yield return new ClientDef
            {
                Label = "Cursor",
                ConfigPath = Path.Combine(HomeDir(), ".cursor", "mcp.json"),
                TipLine = "Restart Cursor after configuring."
            };
        }

        private static string ClaudeDesktopConfigPath()
        {
            switch (Application.platform)
            {
                case RuntimePlatform.WindowsEditor:
                    return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude", "claude_desktop_config.json");
                case RuntimePlatform.OSXEditor:
                    return Path.Combine(HomeDir(), "Library", "Application Support", "Claude", "claude_desktop_config.json");
                default:
                    return Path.Combine(HomeDir(), ".config", "Claude", "claude_desktop_config.json");
            }
        }

        private static string HomeDir()
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        // ─── Status detection ───────────────────────────────────────────────

        private ClientStatus GetClientStatus(ClientDef def)
        {
            if (_clientStatusCache.TryGetValue(def.Label, out var cached)) return cached;
            var status = DetectClientStatus(def);
            _clientStatusCache[def.Label] = status;
            return status;
        }

        private ClientStatus DetectClientStatus(ClientDef def)
        {
            if (!File.Exists(def.ConfigPath))
                return new ClientStatus { Code = ClientStatusCode.FileMissing, Detail = "" };

            JObject root;
            try
            {
                root = JObject.Parse(File.ReadAllText(def.ConfigPath));
            }
            catch (Exception ex)
            {
                return new ClientStatus { Code = ClientStatusCode.FileUnreadable, Detail = ex.Message };
            }

            var servers = root["mcpServers"] as JObject;
            var entry = servers?[ServerKey] as JObject;
            if (entry == null)
                return new ClientStatus { Code = ClientStatusCode.NotConfigured, Detail = "" };

            string cmd = (entry["command"] as JValue)?.Value?.ToString();
            string envPort = (entry["env"] as JObject)?["UNITY_WS_PORT"]?.ToString();
            string expectedPort = MCPSettings.Instance?.ServerPort.ToString();

            bool cmdMatches = !string.IsNullOrEmpty(cmd) && !string.IsNullOrEmpty(_binaryPath) && string.Equals(cmd, _binaryPath, StringComparison.OrdinalIgnoreCase);
            bool portMatches = string.IsNullOrEmpty(envPort) ? expectedPort == "9876" : envPort == expectedPort;

            if (cmdMatches && portMatches)
                return new ClientStatus { Code = ClientStatusCode.ConfiguredMatching, Detail = $"Points at this binary on port {expectedPort}." };

            string detail = $"Current command: {cmd ?? "(none)"}";
            if (!portMatches) detail += $"  ·  port {envPort ?? "9876 (default)"} ≠ {expectedPort}";
            return new ClientStatus { Code = ClientStatusCode.ConfiguredOtherBinary, Detail = detail };
        }

        // ─── Apply config (merge + backup + write) ──────────────────────────

        private void ApplyClientConfig(ClientDef def, ClientStatus existing)
        {
            if (string.IsNullOrEmpty(_binaryPath))
            {
                EditorUtility.DisplayDialog("AI MCP Bridge", "Binary not located. Cannot configure.", "OK");
                return;
            }

            if (existing.Code == ClientStatusCode.ConfiguredOtherBinary)
            {
                if (!EditorUtility.DisplayDialog(
                        "AI MCP Bridge",
                        $"This client already has a 'unity' MCP server configured pointing at:\n\n{existing.Detail}\n\nReplace it with the bundled binary?",
                        "Replace", "Cancel"))
                    return;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(def.ConfigPath));

                JObject root;
                if (File.Exists(def.ConfigPath))
                {
                    // Backup
                    string bak = $"{def.ConfigPath}.{DateTime.Now:yyyyMMdd-HHmmss}.bak";
                    File.Copy(def.ConfigPath, bak, overwrite: false);

                    try { root = JObject.Parse(File.ReadAllText(def.ConfigPath)); }
                    catch
                    {
                        if (!EditorUtility.DisplayDialog(
                                "AI MCP Bridge",
                                $"The existing config at {def.ConfigPath} is not valid JSON. Overwrite with a fresh config?\n\n(A backup was saved at {bak}.)",
                                "Overwrite", "Cancel"))
                            return;
                        root = new JObject();
                    }
                }
                else
                {
                    root = new JObject();
                }

                var servers = root["mcpServers"] as JObject;
                if (servers == null) { servers = new JObject(); root["mcpServers"] = servers; }

                // Preserve any extra keys the user added to their unity entry
                // (e.g. custom env vars beyond UNITY_WS_PORT). We only overwrite
                // the keys this panel manages: command, env.UNITY_WS_PORT,
                // env.AUTH_TOKEN (when required).
                var entry = servers[ServerKey] as JObject ?? new JObject();
                entry["command"] = _binaryPath;

                var env = entry["env"] as JObject ?? new JObject();
                var settings = MCPSettings.Instance;
                if (settings != null)
                {
                    env["UNITY_WS_PORT"] = settings.ServerPort.ToString();
                    if (settings.RequireAuthToken && !string.IsNullOrEmpty(settings.AuthToken))
                        env["AUTH_TOKEN"] = settings.AuthToken;
                    else
                        env.Remove("AUTH_TOKEN");
                }
                entry["env"] = env;
                servers[ServerKey] = entry;

                File.WriteAllText(def.ConfigPath, root.ToString(Formatting.Indented));
                _clientStatusCache.Clear();

                EditorUtility.DisplayDialog(
                    "AI MCP Bridge",
                    $"Configured {def.Label}.\n\nFile: {def.ConfigPath}\n\nRestart {def.Label} for the change to take effect.",
                    "OK");
            }
            catch (Exception ex)
            {
                EditorUtility.DisplayDialog("AI MCP Bridge", $"Failed to write config:\n{ex.Message}", "OK");
                Debug.LogException(ex);
            }
        }
    }
}
