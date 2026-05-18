using System.Collections.Generic;
using UnityEngine;
using FlowDot.VR.Services;
using FlowDot.VR.OAuth;
using FlowDot.VR.Agent;
using FlowDot.VR.Tools;
using FlowDot.VR.Navigation;
using FlowDot.VR.LiveKit;

namespace FlowDot.VR.Bootstrap
{
    /// <summary>
    /// Single-Scene singleton that owns the FlowDot service graph.
    ///   HubApiClient → AuthService → OAuthService → AgentRuntime → Tools
    ///
    /// UI components hold a reference to this Bootstrap (assigned in the
    /// Inspector) and read services off it. Plain references — no
    /// Service Locator antipatterns, no DI framework.
    ///
    /// Lives on a "FlowDot Bootstrap" GameObject in the scene. DontDestroyOnLoad
    /// not used — we expect one bootstrap per scene for Phase 1.
    /// </summary>
    public class FlowDotBootstrap : MonoBehaviour
    {
        public static FlowDotBootstrap Instance { get; private set; }

        // Services — exposed so UI can subscribe to events.
        public HubApiClient Hub { get; private set; }
        public AuthService Auth { get; private set; }
        public OAuthService OAuth { get; private set; }
        public AgentRuntime Agent { get; private set; }
        public NavConfigService NavConfig { get; private set; }
        public AgentCharacterApi CharacterApi { get; private set; }
        public CharacterService Characters { get; private set; }
        public KnowledgeApi KnowledgeApi { get; private set; }
        public KnowledgeService Knowledge { get; private set; }
        // Persistent tool-permission grants — single shared instance so the
        // PermissionsView can revoke entries that the active CallView's
        // CacheKeyMatcher consults via the same reference. Without sharing,
        // a user-issued revoke would only take effect on the *next* call
        // because each CallView would have re-loaded its own copy at Build().
        public PermissionCache Permissions { get; private set; }
        public IReadOnlyList<IFlowDotVrTool> Tools => _tools;

        readonly List<IFlowDotVrTool> _tools = new List<IFlowDotVrTool>();

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                TelemetryLogger.Warn("Bootstrap", "Duplicate FlowDotBootstrap — destroying extra");
                Destroy(gameObject);
                return;
            }
            Instance = this;

            Hub = new HubApiClient();
            Auth = new AuthService(Hub);
            OAuth = new OAuthService();
            Agent = new AgentRuntime(Hub, OAuth);
            NavConfig = new NavConfigService(Hub);
            CharacterApi = new AgentCharacterApi(Hub);
            Characters = new CharacterService(CharacterApi);
            KnowledgeApi = new KnowledgeApi(Hub);
            Knowledge = new KnowledgeService(KnowledgeApi);
            Permissions = new PermissionCache();

            // Tools registry. Add new IFlowDotVrTool implementations here.
            _tools.Add(new DescribeWhatISeeTool());

            TelemetryLogger.Info("Bootstrap",
                $"Initialized. Authenticated={Auth.IsAuthenticated} OAuthAttached={OAuth.IsAttached} Tools={_tools.Count}");
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
