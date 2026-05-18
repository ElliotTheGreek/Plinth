using System;
using System.Threading;
using System.Threading.Tasks;
using FlowDot.VR.OAuth;
using FlowDot.VR.Services;

namespace FlowDot.VR.Agent
{
    /// <summary>
    /// Selects a route per turn: OAuth Codex if attached, Hub otherwise.
    /// Holds the conversation, exposes ProviderChain for the chip strip.
    /// </summary>
    public class AgentRuntime
    {
        public event Action StateChanged;

        readonly OAuthService _oauth;
        readonly HubAgentRoute _hubRoute;
        readonly OAuthCodexRoute _codexRoute;

        public ConversationModel Conversation { get; } = new ConversationModel();
        public LlmTier Tier { get; private set; } = LlmTier.Capable;

        public AgentRuntime(HubApiClient hub, OAuthService oauth)
        {
            _oauth = oauth;
            _hubRoute = new HubAgentRoute(hub);
            _codexRoute = new OAuthCodexRoute(oauth);
            _oauth.AttachedChanged += _ => StateChanged?.Invoke();
        }

        public IAgentRoute CurrentRoute => _oauth.IsAttached ? (IAgentRoute)_codexRoute : _hubRoute;
        public string ProviderChain => CurrentRoute.ProviderChain;

        public void SetTier(LlmTier tier)
        {
            if (Tier == tier) return;
            Tier = tier;
            StateChanged?.Invoke();
        }

        public async Task<string> SendAsync(string userMessage, CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(userMessage)) return null;
            Conversation.AddUser(userMessage);
            string reply;
            try
            {
                reply = await CurrentRoute.SendAsync(Conversation, userMessage, Tier, ct);
            }
            catch (Exception ex)
            {
                TelemetryLogger.Error("Agent", ex);
                reply = $"(error: {ex.Message})";
            }
            Conversation.AddAssistant(reply);
            StateChanged?.Invoke();
            return reply;
        }
    }
}
