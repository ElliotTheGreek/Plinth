using UnityEngine;
using UnityEditor;

namespace InventaPlay.Editor.MCP
{
    /// <summary>
    /// ScriptableObject for MCP Bridge settings.
    ///
    /// Since the bridge now hosts a WebSocket server (accepting connections from
    /// one or more MCP server processes), the "connection" settings describe the
    /// bind address/port for the server, and "AutoConnect" means "auto-start the
    /// server when the editor loads".
    /// </summary>
    [CreateAssetMenu(fileName = "MCPSettings", menuName = "InventaPlay/AI MCP Bridge Settings")]
    public class MCPSettings : ScriptableObject
    {
        private const string SettingsPath = "Assets/Resources/MCPSettings.asset";
        private const string ResourcePath = "MCPSettings";

        [Header("Server Settings")]
        [Tooltip("Bind address for the WebSocket server. Keep as 127.0.0.1 for localhost-only.")]
        [SerializeField] private string serverHost = "127.0.0.1";
        [Tooltip("Bind port for the WebSocket server.")]
        [SerializeField] private int serverPort = 9876;
        [Tooltip("Auto-start the server when the editor loads.")]
        [SerializeField] private bool autoConnect = true;
        [Tooltip("Maximum number of concurrent client sessions. 0 = unlimited.")]
        [SerializeField] private int maxConcurrentSessions = 8;

        [Header("Security")]
        [SerializeField] private bool requireAuthToken = false;
        [SerializeField] private string authToken = "";

        [Header("Debug")]
        [SerializeField] private bool verboseLogging = false;
        [SerializeField] private bool logMessagesToConsole = false;

        [Header("Features")]
        [SerializeField] private bool enableScreenshots = true;
        [SerializeField] private bool enableSceneModification = true;
        [SerializeField] private bool enableBuildTrigger = true;
        [SerializeField] private bool enableTestRunner = true;

        public string ServerHost => serverHost;
        public int ServerPort => serverPort;
        public bool AutoConnect => autoConnect;
        public int MaxConcurrentSessions => maxConcurrentSessions;
        public bool RequireAuthToken => requireAuthToken;
        public string AuthToken => authToken;
        public bool VerboseLogging => verboseLogging;
        public bool LogMessagesToConsole => logMessagesToConsole;
        public bool EnableScreenshots => enableScreenshots;
        public bool EnableSceneModification => enableSceneModification;
        public bool EnableBuildTrigger => enableBuildTrigger;
        public bool EnableTestRunner => enableTestRunner;

        public string WebSocketUrl => $"ws://{serverHost}:{serverPort}";

        private static MCPSettings _instance;
        public static MCPSettings Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = Resources.Load<MCPSettings>(ResourcePath);
                    if (_instance == null) _instance = CreateDefaultSettings();
                }
                return _instance;
            }
        }

        private static MCPSettings CreateDefaultSettings()
        {
            var settings = CreateInstance<MCPSettings>();
            string resourcesPath = "Assets/Resources";
            if (!AssetDatabase.IsValidFolder(resourcesPath))
            {
                AssetDatabase.CreateFolder("Assets", "Resources");
            }
            AssetDatabase.CreateAsset(settings, SettingsPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[MCP] Created default MCPSettings at " + SettingsPath);
            return settings;
        }

        public static MCPSettings GetOrCreateSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<MCPSettings>(SettingsPath);
            if (settings == null) settings = CreateDefaultSettings();
            return settings;
        }

        [MenuItem("Window/InventaPlay/AI MCP Bridge/Settings")]
        public static void SelectSettings()
        {
            var settings = GetOrCreateSettings();
            Selection.activeObject = settings;
            EditorGUIUtility.PingObject(settings);
        }
    }

    [CustomEditor(typeof(MCPSettings))]
    public class MCPSettingsEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            EditorGUILayout.HelpBox(
                "MCP Bridge Settings\n\n" +
                "Unity hosts a WebSocket server that one or more MCP clients connect to.\n" +
                "Each Claude Code window (or other MCP client) gets its own session.",
                MessageType.Info
            );

            EditorGUILayout.Space();
            DrawDefaultInspector();
            EditorGUILayout.Space();

            int sessionCount = MCPSessionManager.Instance?.SessionCount ?? 0;
            bool running = MCPSessionManager.Instance?.IsServerRunning ?? false;

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Status:", GUILayout.Width(60));
            var prev = GUI.color;
            GUI.color = running ? Color.green : Color.red;
            EditorGUILayout.LabelField(
                running ? $"Listening — {sessionCount} client(s)" : "Stopped",
                EditorStyles.boldLabel
            );
            GUI.color = prev;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space();

            if (GUILayout.Button("Open MCP Bridge Window"))
            {
                MCPEditorWindow.ShowWindow();
            }

            if (GUI.changed) EditorUtility.SetDirty(target);
        }
    }
}
