using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEditor;
using WebSocketSharp.Server;
using InventaPlay.MCP;
using InventaPlay.Editor.MCP.Handlers;
using InventaPlay.Editor.MCP.Handlers.Profiling;

namespace InventaPlay.Editor.MCP
{
    /// <summary>
    /// Hosts a WebSocket server inside the Unity editor. Each MCP server process
    /// connects as a client; multiple concurrent sessions are supported (one per
    /// Claude Code window, Cursor instance, etc.).
    ///
    /// All Unity editor work runs on the main thread via a single FIFO queue that
    /// serializes requests across every session — this preserves Unity's single-
    /// threaded editor semantics regardless of how many clients are attached.
    /// </summary>
    [InitializeOnLoad]
    public class MCPSessionManager
    {
        private static MCPSessionManager _instance;
        public static MCPSessionManager Instance
        {
            get
            {
                if (_instance == null) _instance = new MCPSessionManager();
                return _instance;
            }
        }

        // Events (main-thread)
        public static event Action<MCPSession> OnSessionConnected;
        public static event Action<MCPSession> OnSessionDisconnected;
        public static event Action<string> OnMessageReceived;
        public static event Action<string> OnErrorLogged;

        private WebSocketServer _server;
        private bool _serverRunning;

        // Cached on main thread at startup — Application.productName / unityVersion
        // are main-thread only; auth replies run on worker threads so we must not
        // touch them there.
        internal static string EditorVersionCached = "";
        internal static string ProjectNameCached = "";

        private readonly Dictionary<string, IMCPCommandHandler> _handlers = new Dictionary<string, IMCPCommandHandler>();
        private readonly ConcurrentDictionary<string, MCPSession> _sessions = new ConcurrentDictionary<string, MCPSession>();
        private readonly ConcurrentQueue<QueuedRequest> _requestQueue = new ConcurrentQueue<QueuedRequest>();
        private readonly ConcurrentQueue<Action> _mainThreadActions = new ConcurrentQueue<Action>();

        public bool IsServerRunning => _serverRunning;
        public int SessionCount => _sessions.Count;
        public IReadOnlyCollection<MCPSession> Sessions
        {
            get
            {
                var list = new List<MCPSession>(_sessions.Count);
                foreach (var kv in _sessions) list.Add(kv.Value);
                return list;
            }
        }
        public string BindUrl => _server != null
            ? $"ws://{MCPSettings.Instance.ServerHost}:{MCPSettings.Instance.ServerPort}"
            : $"ws://{MCPSettings.Instance.ServerHost}:{MCPSettings.Instance.ServerPort} (stopped)";

        private struct QueuedRequest
        {
            public MCPSession Session;
            public MCPRequest Request;
        }

        static MCPSessionManager()
        {
            EditorApplication.update += UpdatePump;
            EditorApplication.quitting += () => Instance.StopServer();

            EditorApplication.delayCall += () =>
            {
                // Cache main-thread-only Unity APIs for worker-thread auth replies.
                EditorVersionCached = Application.unityVersion;
                ProjectNameCached = Application.productName;

                if (MCPSettings.Instance.AutoConnect)
                {
                    Instance.StartServer();
                }
            };
        }

        private MCPSessionManager()
        {
            RegisterDefaultHandlers();
        }

        // ---- Public control ----

        public void StartServer()
        {
            if (_serverRunning) return;

            var settings = MCPSettings.Instance;
            try
            {
                _server = new WebSocketServer(System.Net.IPAddress.Parse(settings.ServerHost), settings.ServerPort);
                _server.AddWebSocketService<MCPSessionBehavior>("/");
                _server.Start();
                _serverRunning = true;
                Debug.Log($"[MCP] Listening on ws://{settings.ServerHost}:{settings.ServerPort}");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[MCP] Failed to start server: {ex.Message}");
                _server = null;
                _serverRunning = false;
            }
        }

        public void StopServer()
        {
            if (_server != null)
            {
                try { _server.Stop(); } catch { /* ignore */ }
                _server = null;
            }
            _serverRunning = false;

            // Force-close any surviving session records.
            foreach (var kv in _sessions)
            {
                try { kv.Value.Close(1001, "server stopping"); } catch { /* ignore */ }
            }
            _sessions.Clear();
        }

        public void RestartServer()
        {
            StopServer();
            StartServer();
        }

        public void DisconnectSession(string sessionId)
        {
            if (_sessions.TryGetValue(sessionId, out var session))
            {
                session.Close(1000, "disconnected by editor");
            }
        }

        public void RegisterHandler(IMCPCommandHandler handler)
        {
            _handlers[handler.CommandName] = handler;
        }

        // ---- Called by MCPSessionBehavior (worker threads) ----

        internal static void RegisterSession(MCPSession session)
        {
            Instance._sessions[session.SessionId] = session;
        }

        internal static void UnregisterSession(MCPSession session)
        {
            Instance._sessions.TryRemove(session.SessionId, out _);
            Instance._mainThreadActions.Enqueue(() => OnSessionDisconnected?.Invoke(session));
        }

        internal static void EnqueueRequest(MCPSession session, MCPRequest request)
        {
            Instance._requestQueue.Enqueue(new QueuedRequest { Session = session, Request = request });
            if (MCPSettings.Instance.LogMessagesToConsole)
            {
                string preview = request.command;
                Instance._mainThreadActions.Enqueue(() => OnMessageReceived?.Invoke($"[{session.DisplayName}] {preview}"));
            }
        }

        internal static (bool ok, string reason) ValidateAuth(MCPSession session, MCPAuthMessage auth)
        {
            var settings = MCPSettings.Instance;
            if (settings.RequireAuthToken)
            {
                if (auth == null || auth.token != settings.AuthToken)
                {
                    return (false, "invalid token");
                }
            }

            int cap = settings.MaxConcurrentSessions;
            if (cap > 0 && Instance._sessions.Count > cap)
            {
                return (false, $"server at capacity ({cap})");
            }

            return (true, null);
        }

        internal static void NotifyAuthenticated(MCPSession session)
        {
            Instance._mainThreadActions.Enqueue(() => OnSessionConnected?.Invoke(session));
        }

        internal static void ReportBackgroundError(string message)
        {
            Instance._mainThreadActions.Enqueue(() =>
            {
                Debug.LogWarning($"[MCP] {message}");
                OnErrorLogged?.Invoke(message);
            });
        }

        // ---- Main-thread pump ----

        private static void UpdatePump()
        {
            var inst = Instance;

            // 1. Drain cross-thread action queue (events, logs).
            while (inst._mainThreadActions.TryDequeue(out var act))
            {
                try { act(); } catch (Exception ex) { Debug.LogError($"[MCP] main-thread action failed: {ex.Message}"); }
            }

            // 2. Drain request queue, dispatching one at a time. Compilation gates
            //    everything — same behavior as before.
            if (EditorApplication.isCompiling) return;

            while (inst._requestQueue.TryDequeue(out var queued))
            {
                inst.DispatchRequest(queued.Session, queued.Request);
            }
        }

        private async void DispatchRequest(MCPSession session, MCPRequest request)
        {
            try
            {
                if (_handlers.TryGetValue(request.command, out var handler))
                {
                    MCPResponse response = await handler.HandleAsync(request);
                    response.id = request.id;
                    session.Send(JsonUtility.ToJson(response));
                }
                else
                {
                    var err = new MCPResponse
                    {
                        id = request.id,
                        success = false,
                        error = JsonUtility.ToJson(new MCPError
                        {
                            code = MCPErrorCodes.UnknownCommand,
                            message = $"Unknown command: {request.command}"
                        })
                    };
                    session.Send(JsonUtility.ToJson(err));
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[MCP] Error handling {request.command}: {ex.Message}");
                try
                {
                    var err = new MCPResponse
                    {
                        id = request.id,
                        success = false,
                        error = JsonUtility.ToJson(new MCPError
                        {
                            code = MCPErrorCodes.InternalError,
                            message = ex.Message
                        })
                    };
                    session.Send(JsonUtility.ToJson(err));
                }
                catch { /* session may be dead */ }
            }
        }

        // ---- Handler registration (unchanged list from legacy MCPConnectionManager) ----

        private void RegisterDefaultHandlers()
        {
            // Console/Debugging
            RegisterHandler(new ConsoleLogHandler());
            RegisterHandler(new ClearConsoleHandler());

            // Hierarchy
            RegisterHandler(new HierarchyHandler());
            RegisterHandler(new FindObjectsHandler());

            // GameObject
            RegisterHandler(new GameObjectHandler());
            RegisterHandler(new GetComponentHandler());
            RegisterHandler(new CreateGameObjectHandler());
            RegisterHandler(new ModifyGameObjectHandler());
            RegisterHandler(new DeleteGameObjectHandler());
            RegisterHandler(new SetComponentValueHandler());
            RegisterHandler(new SetObjectReferenceHandler());
            RegisterHandler(new AddComponentHandler());
            RegisterHandler(new RemoveComponentHandler());

            // Array / List field ops on components
            RegisterHandler(new AddArrayElementHandler());
            RegisterHandler(new SetArrayElementHandler());
            RegisterHandler(new RemoveArrayElementHandler());
            RegisterHandler(new ClearArrayHandler());

            // ScriptableObject
            RegisterHandler(new CreateScriptableObjectHandler());
            RegisterHandler(new GetScriptableObjectHandler());
            RegisterHandler(new SetScriptableObjectValueHandler());
            RegisterHandler(new FindScriptableObjectsHandler());

            // Animator
            RegisterHandler(new GetAnimatorControllerHandler());
            RegisterHandler(new GetAnimatorClipsHandler());
            RegisterHandler(new AnalyzeAnimatorControllerHandler());
            RegisterHandler(new GetAnimatorRuntimeStateHandler());
            RegisterHandler(new SetAnimatorParameterHandler());
            RegisterHandler(new ModifyAnimatorLayerHandler());
            RegisterHandler(new OrganizeAnimatorStatesHandler());
            RegisterHandler(new CreateAnimatorStateHandler());
            RegisterHandler(new DeleteAnimatorStateHandler());
            RegisterHandler(new ModifyAnimatorStateHandler());
            RegisterHandler(new CreateAnimatorTransitionHandler());
            RegisterHandler(new DeleteAnimatorTransitionHandler());
            RegisterHandler(new ModifyAnimatorTransitionHandler());
            RegisterHandler(new ModifyTransitionConditionsHandler());
            RegisterHandler(new CreateBlendTreeHandler());
            RegisterHandler(new ModifyBlendTreeHandler());
            RegisterHandler(new GetBlendTreeHandler());
            RegisterHandler(new ClearAnimatorLayerHandler());
            RegisterHandler(new ClearStateTransitionsHandler());
            RegisterHandler(new CreateSubStateMachineHandler());
            RegisterHandler(new DeleteSubStateMachineHandler());
            RegisterHandler(new SetDefaultStateHandler());
            RegisterHandler(new CreateEntryTransitionHandler());
            RegisterHandler(new GetAnimationImportSettingsHandler());
            RegisterHandler(new SetAnimationImportSettingsHandler());

            // Scene
            RegisterHandler(new SceneHandler());
            RegisterHandler(new LoadSceneHandler());
            RegisterHandler(new SaveSceneHandler());

            // Screenshot
            RegisterHandler(new ScreenshotHandler());

            // Editor focus (select + ping in Hierarchy/Inspector/Project)
            RegisterHandler(new FocusHandler());

            // Editor mode
            RegisterHandler(new EditorModeHandler());
            RegisterHandler(new EnterPlayModeHandler());
            RegisterHandler(new ExitPlayModeHandler());
            RegisterHandler(new PausePlayModeHandler());

            // Build
            RegisterHandler(new BuildHandler());
            RegisterHandler(new GetBuildStatusHandler());

            // Testing
            RegisterHandler(new TestRunnerHandler());
            RegisterHandler(new GetTestResultsHandler());
            RegisterHandler(new StopTestsHandler());
            RegisterHandler(new ListTestRunsHandler());

            // Profiler
            RegisterHandler(new ProfilerHandler());
            RegisterHandler(new ToggleProfilerHandler());
            RegisterHandler(new ProfilerMemoryHandler());
            RegisterHandler(new ProfilerRenderingHandler());
            RegisterHandler(new ProfilerRecordingHandler());
            RegisterHandler(new ProfilerCPUFrameHandler());
            RegisterHandler(new ProfilerAnalyzeHandler());
            RegisterHandler(new ProfilerCountersHandler());
            RegisterHandler(new ProfilerObjectStatsHandler());

            // Profiler — Phase 1 (raw surface)
            RegisterHandler(new ProfilerThreadsHandler());
            RegisterHandler(new ProfilerRawFrameHandler());
            RegisterHandler(new ProfilerHierarchyAllThreadsHandler());
            RegisterHandler(new ProfilerListCountersHandler());
            RegisterHandler(new ProfilerFrameTimingHandler());
            RegisterHandler(new ProfilerCaptureFileHandler());
            RegisterHandler(new ProfilerDeepProfileHandler());
            RegisterHandler(new ProfilerConnectionHandler());
            RegisterHandler(new ProfilerAreaHandler());
            RegisterHandler(new ProfilerMarkerHandler());

            // Profiler — Phase 2 (GPU/Rendering)
            RegisterHandler(new FrameDebuggerHandler());
            RegisterHandler(new ProfilerGpuHandler());
            RegisterHandler(new ShaderCompileStallHandler());

            // Profiler — Phase 3 (Memory snapshots)
            RegisterHandler(new MemorySnapshotHandler());
            RegisterHandler(new MemorySnapshotAnalyzeHandler());
            RegisterHandler(new MemoryDiffHandler());

            // Profiler — Phase 4 (live watch)
            RegisterHandler(new ProfilerWatchStartHandler());
            RegisterHandler(new ProfilerWatchTailHandler());
            RegisterHandler(new ProfilerWatchStopHandler());
            RegisterHandler(new ProfilerWatchListHandler());
            RegisterHandler(new ProfilerWatchSubscribeHandler());

            // Profiler — Phase 5 (report)
            RegisterHandler(new ProfilerReportHandler());

            // Asset Pipeline
            RegisterHandler(new GetRenderPipelineHandler());
            RegisterHandler(new GetURPAssetHandler());
            RegisterHandler(new SetURPAssetHandler());
            RegisterHandler(new GetURPRendererFeaturesHandler());
            RegisterHandler(new GetMaterialHandler());
            RegisterHandler(new CreateMaterialHandler());
            RegisterHandler(new SetMaterialPropertyHandler());
            RegisterHandler(new AssignMaterialHandler());
            RegisterHandler(new ListMaterialsHandler());
            RegisterHandler(new GetShaderHandler());
            RegisterHandler(new ListShadersHandler());
            RegisterHandler(new FindShaderHandler());
            RegisterHandler(new GetTextureHandler());
            RegisterHandler(new SetTextureImportSettingsHandler());
            RegisterHandler(new AssignTextureHandler());
            RegisterHandler(new GetLineRendererHandler());
            RegisterHandler(new SetLineRendererHandler());
            RegisterHandler(new AddLineRendererPointsHandler());
            RegisterHandler(new SearchAssetsHandler());
            RegisterHandler(new CreateFolderHandler());
            RegisterHandler(new RefreshDatabaseHandler());
            RegisterHandler(new SetAssetLabelsHandler());
            RegisterHandler(new SetStaticFlagsHandler());
            RegisterHandler(new SetModelImportSettingsHandler());
            RegisterHandler(new DeleteAssetHandler());
            RegisterHandler(new CombineMeshesHandler());
            RegisterHandler(new GetVolumeProfileHandler());
            RegisterHandler(new SetVolumeOverrideHandler());

            // LOD
            RegisterHandler(new CreateLodGroupHandler());
            RegisterHandler(new LodAuditHandler());
            RegisterHandler(new AutoLodHandler());

            // Scene Audit
            RegisterHandler(new SceneStatsHandler());
            RegisterHandler(new BatchingAuditHandler());
            RegisterHandler(new FindMissingComponentsHandler());
            RegisterHandler(new HierarchyDepthReportHandler());

            // Asset Audit
            RegisterHandler(new TextureAuditHandler());
            RegisterHandler(new MeshStatsHandler());
            RegisterHandler(new FindDuplicateAssetsHandler());

            // Physics / Lighting
            RegisterHandler(new PhysicsAuditHandler());
            RegisterHandler(new LightingAuditHandler());

            // Material
            RegisterHandler(new ConsolidateMaterialsHandler());

            // Mesh Decimate
            RegisterHandler(new DecimateMeshHandler());

            // Particle System
            RegisterHandler(new GetParticleSystemHandler());
            RegisterHandler(new FindParticleSystemsHandler());
            RegisterHandler(new AddParticleSystemHandler());
            RegisterHandler(new AnalyzeParticleSystemHandler());
            RegisterHandler(new GetParticleSystemRuntimeHandler());
            RegisterHandler(new SetParticleMainModuleHandler());
            RegisterHandler(new SetParticleEmissionModuleHandler());
            RegisterHandler(new SetParticleShapeModuleHandler());
            RegisterHandler(new SetParticleVelocityModuleHandler());
            RegisterHandler(new SetParticleColorModuleHandler());
            RegisterHandler(new SetParticleSizeModuleHandler());
            RegisterHandler(new SetParticleRotationModuleHandler());
            RegisterHandler(new SetParticleNoiseModuleHandler());
            RegisterHandler(new SetParticleCollisionModuleHandler());
            RegisterHandler(new SetParticleRendererModuleHandler());
            RegisterHandler(new SetParticleTrailsModuleHandler());
            RegisterHandler(new ControlParticleSystemHandler());
            RegisterHandler(new EmitParticlesHandler());

            // Extended GameObject
            RegisterHandler(new InvokeMethodHandler());
            RegisterHandler(new InstantiatePrefabHandler());
            RegisterHandler(new DuplicateGameObjectHandler());
            RegisterHandler(new GetPhysicsSettingsHandler());
            RegisterHandler(new SetPhysicsSettingsHandler());
            RegisterHandler(new GetTimeHandler());
            RegisterHandler(new SetTimeHandler());

            // Transform
            RegisterHandler(new GetTransformHandler());
            RegisterHandler(new ResetTransformHandler());

            // UI
            RegisterHandler(new GetRectTransformHandler());
            RegisterHandler(new SetRectTransformHandler());
            RegisterHandler(new SetCanvasHandler());
            RegisterHandler(new SetUITextHandler());
            RegisterHandler(new SetUIImageHandler());
            RegisterHandler(new ConfigureButtonHandler());

            // Prefab
            RegisterHandler(new EditPrefabHandler());
            RegisterHandler(new ApplyPrefabChangesHandler());
            RegisterHandler(new CreatePrefabVariantHandler());
            RegisterHandler(new SaveGameObjectAsPrefabHandler());
            RegisterHandler(new UnpackPrefabCompletelyHandler());
            RegisterHandler(new UnpackPrefabOutermostRootHandler());
            RegisterHandler(new RevertPrefabInstanceHandler());
            RegisterHandler(new ReplacePrefabAssetHandler());
            RegisterHandler(new GetPrefabInfoHandler());

            // Batch / schema
            RegisterHandler(new BatchOperationsHandler());
            RegisterHandler(new GetComponentSchemaHandler());

            // Project Settings — Graphics / Quality
            RegisterHandler(new GetGraphicsSettingsHandler());
            RegisterHandler(new SetGraphicsSettingsHandler());
            RegisterHandler(new GetQualitySettingsHandler());
            RegisterHandler(new SetQualitySettingsHandler());
            RegisterHandler(new GetQualityLevelHandler());
            RegisterHandler(new SetQualityLevelHandler());

            // Project Settings — Environment / Lighting / Lightmaps
            RegisterHandler(new GetEnvironmentSettingsHandler());
            RegisterHandler(new SetEnvironmentSettingsHandler());
            RegisterHandler(new GetLightmapSettingsHandler());
            RegisterHandler(new SetLightmapSettingsHandler());
            RegisterHandler(new BakeLightmapsHandler());
            RegisterHandler(new ClearBakedDataHandler());
            RegisterHandler(new GetBakeStatusHandler());

            // Project Settings — URP Renderer Data (extends RenderPipelineHandler)
            RegisterHandler(new GetURPRendererDataHandler());
            RegisterHandler(new SetURPRendererDataHandler());
            RegisterHandler(new SetURPRendererFeatureHandler());
            RegisterHandler(new AddURPRendererFeatureHandler());
            RegisterHandler(new RemoveURPRendererFeatureHandler());

            // Project Settings — Build / Scenes / Define Symbols
            RegisterHandler(new GetBuildSettingsHandler());
            RegisterHandler(new SetBuildScenesHandler());
            RegisterHandler(new SwitchBuildTargetHandler());
            RegisterHandler(new GetDefineSymbolsHandler());
            RegisterHandler(new SetDefineSymbolsHandler());

            // Project Settings — Player / WebGL
            RegisterHandler(new GetPlayerSettingsHandler());
            RegisterHandler(new SetPlayerSettingsHandler());
            RegisterHandler(new GetWebGLSettingsHandler());
            RegisterHandler(new SetWebGLSettingsHandler());

            // Project Settings — XR / OpenXR (no-op on projects without XR Management installed)
            RegisterHandler(new ListXRLoadersHandler());
            RegisterHandler(new GetXRSettingsHandler());
            RegisterHandler(new SetXRSettingsHandler());
        }
    }
}
