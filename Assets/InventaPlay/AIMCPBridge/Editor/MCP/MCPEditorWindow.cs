using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

namespace InventaPlay.Editor.MCP
{
    /// <summary>
    /// Editor window for MCP Bridge status and control.
    /// Shows the listening server, the list of currently connected client sessions,
    /// and a live message log annotated with each session's display name.
    /// </summary>
    public class MCPEditorWindow : EditorWindow
    {
        private Vector2 _logScrollPosition;
        private Vector2 _sessionScrollPosition;
        private Vector2 _setupScrollPosition;
        private readonly List<string> _messageLog = new List<string>();
        private const int MaxLogMessages = 200;
        private bool _showSettings = false;
        private bool _showLlmPanel = true;
        private double _lastRepaintTime;
        private MCPLlmPanel _llmPanel;
        private MCPSetupPanel _setupPanel;
        private int _selectedSessionIndex;
        private int _activeTab;
        private static readonly string[] TabLabels = { "Status", "Setup" };

        [MenuItem("Window/InventaPlay/AI MCP Bridge")]
        public static void ShowWindow()
        {
            var window = GetWindow<MCPEditorWindow>("AI MCP Bridge");
            window.minSize = new Vector2(480, 420);
        }

        private void OnEnable()
        {
            MCPSessionManager.OnSessionConnected += HandleSessionConnected;
            MCPSessionManager.OnSessionDisconnected += HandleSessionDisconnected;
            MCPSessionManager.OnMessageReceived += HandleMessageReceived;
            MCPSessionManager.OnErrorLogged += HandleError;
            _llmPanel = new MCPLlmPanel();
            _setupPanel = new MCPSetupPanel();
        }

        private void OnDisable()
        {
            MCPSessionManager.OnSessionConnected -= HandleSessionConnected;
            MCPSessionManager.OnSessionDisconnected -= HandleSessionDisconnected;
            MCPSessionManager.OnMessageReceived -= HandleMessageReceived;
            MCPSessionManager.OnErrorLogged -= HandleError;
        }

        private void HandleSessionConnected(MCPSession s)
        {
            AddLogMessage($"Client connected: {s.DisplayName} (pid {s.Pid}, {s.RemoteIp})");
            Repaint();
        }

        private void HandleSessionDisconnected(MCPSession s)
        {
            AddLogMessage($"Client disconnected: {s.DisplayName}");
            Repaint();
        }

        private void HandleMessageReceived(string line)
        {
            AddLogMessage(line);
            Repaint();
        }

        private void HandleError(string error)
        {
            AddLogMessage($"ERROR: {error}");
            Repaint();
        }

        private void AddLogMessage(string message)
        {
            string timestamp = DateTime.Now.ToString("HH:mm:ss");
            _messageLog.Add($"[{timestamp}] {message}");
            while (_messageLog.Count > MaxLogMessages) _messageLog.RemoveAt(0);
        }

        private void CopyLogToClipboard()
        {
            if (_messageLog.Count == 0)
            {
                EditorUtility.DisplayDialog("Message Log", "No messages to copy.", "OK");
                return;
            }
            GUIUtility.systemCopyBuffer = string.Join("\n", _messageLog);
            EditorUtility.DisplayDialog("Message Log", $"Copied {_messageLog.Count} messages.", "OK");
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(10);
            DrawHeader();
            EditorGUILayout.Space(6);
            _activeTab = GUILayout.Toolbar(_activeTab, TabLabels);
            EditorGUILayout.Space(10);

            if (_activeTab == 1)
            {
                _setupScrollPosition = EditorGUILayout.BeginScrollView(_setupScrollPosition);
                _setupPanel?.Draw();
                EditorGUILayout.EndScrollView();
                return;
            }

            DrawServerStatus();
            EditorGUILayout.Space(10);
            DrawSessionList();
            EditorGUILayout.Space(10);
            DrawLlmPanel();
            EditorGUILayout.Space(10);

            _showSettings = EditorGUILayout.Foldout(_showSettings, "Settings", true);
            if (_showSettings) DrawSettings();

            EditorGUILayout.Space(10);
            DrawMessageLog();
        }

        private void DrawHeader()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("MCP Bridge", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("?", GUILayout.Width(25))) ShowHelp();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.HelpBox(
                "Hosts a WebSocket server inside Unity. One or more MCP clients (Claude Code, Cursor, etc.) can connect simultaneously.",
                MessageType.Info
            );
        }

        private void DrawServerStatus()
        {
            EditorGUILayout.LabelField("Server", EditorStyles.boldLabel);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            bool running = MCPSessionManager.Instance?.IsServerRunning ?? false;
            int count = MCPSessionManager.Instance?.SessionCount ?? 0;

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Status:", GUILayout.Width(60));
            var prev = GUI.color;
            GUI.color = running ? Color.green : Color.red;
            EditorGUILayout.LabelField(
                running ? $"Listening — {count} client(s)" : "Stopped",
                EditorStyles.boldLabel
            );
            GUI.color = prev;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Bind:", GUILayout.Width(60));
            EditorGUILayout.SelectableLabel(MCPSettings.Instance.WebSocketUrl, GUILayout.Height(18));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(5);

            EditorGUILayout.BeginHorizontal();
            GUI.enabled = !running;
            if (GUILayout.Button("Start Server")) MCPSessionManager.Instance.StartServer();
            GUI.enabled = running;
            if (GUILayout.Button("Stop Server")) MCPSessionManager.Instance.StopServer();
            GUI.enabled = true;
            if (GUILayout.Button("Restart")) MCPSessionManager.Instance.RestartServer();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndVertical();
        }

        private void DrawSessionList()
        {
            EditorGUILayout.LabelField("Connected Clients", EditorStyles.boldLabel);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            var sessions = MCPSessionManager.Instance?.Sessions;
            if (sessions == null || sessions.Count == 0)
            {
                EditorGUILayout.LabelField("No clients connected.", EditorStyles.centeredGreyMiniLabel);
            }
            else
            {
                // Header row
                EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
                EditorGUILayout.LabelField("Client", EditorStyles.miniBoldLabel, GUILayout.Width(140));
                EditorGUILayout.LabelField("PID", EditorStyles.miniBoldLabel, GUILayout.Width(60));
                EditorGUILayout.LabelField("IP", EditorStyles.miniBoldLabel, GUILayout.Width(110));
                EditorGUILayout.LabelField("Uptime", EditorStyles.miniBoldLabel, GUILayout.Width(70));
                EditorGUILayout.LabelField("Msgs", EditorStyles.miniBoldLabel, GUILayout.Width(50));
                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();

                _sessionScrollPosition = EditorGUILayout.BeginScrollView(
                    _sessionScrollPosition,
                    GUILayout.MaxHeight(140)
                );

                foreach (var s in sessions)
                {
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField(s.DisplayName, GUILayout.Width(140));
                    EditorGUILayout.LabelField(s.Pid > 0 ? s.Pid.ToString() : "—", GUILayout.Width(60));
                    EditorGUILayout.LabelField(s.RemoteIp, GUILayout.Width(110));
                    TimeSpan uptime = DateTime.Now - s.ConnectedAt;
                    EditorGUILayout.LabelField(FormatUptime(uptime), GUILayout.Width(70));
                    EditorGUILayout.LabelField(s.MessagesHandled.ToString(), GUILayout.Width(50));
                    if (GUILayout.Button("Disconnect", GUILayout.Width(90)))
                    {
                        MCPSessionManager.Instance.DisconnectSession(s.SessionId);
                    }
                    EditorGUILayout.EndHorizontal();
                }

                EditorGUILayout.EndScrollView();
            }

            EditorGUILayout.EndVertical();
        }

        private static string FormatUptime(TimeSpan t)
        {
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours}h{t.Minutes:D2}m";
            if (t.TotalMinutes >= 1) return $"{(int)t.TotalMinutes}m{t.Seconds:D2}s";
            return $"{(int)t.TotalSeconds}s";
        }

        private void DrawLlmPanel()
        {
            EditorGUILayout.LabelField("LLM Providers", EditorStyles.boldLabel);

            var sessionsCollection = MCPSessionManager.Instance?.Sessions;
            // Pick only authenticated sessions for the dropdown.
            var sessions = new List<MCPSession>();
            if (sessionsCollection != null)
            {
                foreach (var s in sessionsCollection)
                {
                    if (s.Authenticated) sessions.Add(s);
                }
            }

            if (sessions.Count == 0)
            {
                EditorGUILayout.HelpBox("Connect an MCP client (e.g. Claude Code) to manage LLM providers.", MessageType.Info);
                return;
            }

            // Session selector — dropdown across authenticated sessions.
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Session:", GUILayout.Width(60));
            string[] labels = sessions.ConvertAll(s => $"{s.DisplayName} (pid {s.Pid})").ToArray();
            if (_selectedSessionIndex >= sessions.Count) _selectedSessionIndex = 0;
            _selectedSessionIndex = EditorGUILayout.Popup(_selectedSessionIndex, labels);
            EditorGUILayout.EndHorizontal();

            _showLlmPanel = EditorGUILayout.Foldout(_showLlmPanel, "Provider control panel", true);
            if (!_showLlmPanel) return;

            var session = sessions[_selectedSessionIndex];
            _llmPanel?.Draw(session);
        }

        private void DrawSettings()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            var settings = MCPSettings.Instance;

            DrawKeyValue("Port:", settings.ServerPort.ToString());
            DrawKeyValue("Auto-start:", settings.AutoConnect ? "Yes" : "No");
            DrawKeyValue("Max Clients:", settings.MaxConcurrentSessions == 0 ? "Unlimited" : settings.MaxConcurrentSessions.ToString());
            DrawKeyValue("Verbose Logging:", settings.VerboseLogging ? "Yes" : "No");
            DrawKeyValue("Require Auth:", settings.RequireAuthToken ? "Yes" : "No");

            EditorGUILayout.Space(5);
            EditorGUILayout.LabelField("Features:", EditorStyles.miniBoldLabel);
            DrawFeatureStatus("Screenshots", settings.EnableScreenshots);
            DrawFeatureStatus("Scene Modification", settings.EnableSceneModification);
            DrawFeatureStatus("Build Trigger", settings.EnableBuildTrigger);
            DrawFeatureStatus("Test Runner", settings.EnableTestRunner);

            EditorGUILayout.Space(5);
            if (GUILayout.Button("Open Settings Asset"))
            {
                Selection.activeObject = settings;
                EditorGUIUtility.PingObject(settings);
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawKeyValue(string k, string v)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(k, GUILayout.Width(130));
            EditorGUILayout.LabelField(v);
            EditorGUILayout.EndHorizontal();
        }

        private void DrawFeatureStatus(string name, bool enabled)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"  {name}:", GUILayout.Width(150));
            var prev = GUI.color;
            GUI.color = enabled ? Color.green : Color.gray;
            EditorGUILayout.LabelField(enabled ? "Enabled" : "Disabled", GUILayout.Width(80));
            GUI.color = prev;
            EditorGUILayout.EndHorizontal();
        }

        private void DrawMessageLog()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Message Log", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Copy", GUILayout.Width(50))) CopyLogToClipboard();
            if (GUILayout.Button("Clear", GUILayout.Width(50))) _messageLog.Clear();
            EditorGUILayout.EndHorizontal();

            _logScrollPosition = EditorGUILayout.BeginScrollView(
                _logScrollPosition,
                EditorStyles.helpBox,
                GUILayout.ExpandHeight(true)
            );

            if (_messageLog.Count == 0)
            {
                EditorGUILayout.LabelField("No messages yet...", EditorStyles.centeredGreyMiniLabel);
            }
            else
            {
                for (int i = _messageLog.Count - 1; i >= 0; i--)
                {
                    EditorGUILayout.LabelField(_messageLog[i], EditorStyles.wordWrappedMiniLabel);
                }
            }
            EditorGUILayout.EndScrollView();
        }

        private void ShowHelp()
        {
            EditorUtility.DisplayDialog(
                "MCP Bridge Help",
                "Unity hosts a WebSocket server. One or more MCP clients (e.g. Claude Code) each spawn an MCP server process that connects to this editor.\n\n" +
                "Multiple concurrent sessions are fully supported. All client requests are serialized on Unity's main thread, so there's no risk of threading bugs — but two clients modifying the same asset will still step on each other.\n\n" +
                "To use:\n" +
                "1. Ensure the server is listening (Start Server button)\n" +
                "2. Launch your MCP client (Claude Code, Cursor) with the unity-mcp-server binary\n" +
                "3. The client will appear in the Connected Clients list",
                "OK"
            );
        }

        // Repaint rate: 4 Hz when idle, 20 Hz when clients are connected.
        // Frequent repaints while connected keep the editor's main-thread
        // loop responsive even when Unity is unfocused, so queued MCP
        // requests don't stall.
        private void Update()
        {
            bool hasClients = (MCPSessionManager.Instance?.SessionCount ?? 0) > 0;
            double interval = hasClients ? 0.05 : 0.25;
            if (EditorApplication.timeSinceStartup - _lastRepaintTime > interval)
            {
                _lastRepaintTime = EditorApplication.timeSinceStartup;
                if (MCPSessionManager.Instance?.IsServerRunning ?? false)
                {
                    Repaint();
                }
            }
        }
    }
}
