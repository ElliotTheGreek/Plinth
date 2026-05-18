using System;
using System.Threading;
using System.Threading.Tasks;
using FlowDot.VR.Services;

namespace FlowDot.VR.Agent
{
    /// <summary>
    /// Routes the chat turn through the Hub's Node-proxied agent endpoint.
    /// The Hub picks a provider+model behind the chosen tier (Simple /
    /// Capable / Complex). MVP uses non-streamed JSON — SSE streaming is
    /// post-MVP (Phase 2).
    ///
    /// Endpoint: POST /api/node-core-api/agent/chat
    /// Body: { message, tier, history? }
    /// Response: { reply, provider, model }
    /// </summary>
    public class HubAgentRoute : IAgentRoute
    {
        readonly HubApiClient _hub;
        string _provider = "flowdot";
        string _model = "(server-resolved)";

        public string ProviderChain => ProviderChainFormatter.Format(_provider, _model);

        public HubAgentRoute(HubApiClient hub) { _hub = hub; }

        [Serializable]
        class HubChatHistoryItem
        {
            public string role;
            public string content;
        }

        [Serializable]
        class HubChatRequest
        {
            public string message;
            public string tier;
            public HubChatHistoryItem[] history;
        }

        [Serializable]
        class HubChatResponse
        {
            public string reply;
            public string provider;
            public string model;
        }

        public async Task<string> SendAsync(
            ConversationModel history,
            string userMessage,
            LlmTier tier,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            string priorMode = _hub.FlowDotMode;
            _hub.FlowDotMode = "agent";

            try
            {
                var req = new HubChatRequest
                {
                    message = userMessage,
                    tier = tier.ToString().ToLowerInvariant(),
                    history = BuildHistory(history)
                };
                HubChatResponse resp = await _hub.PostJson<HubChatRequest, HubChatResponse>(
                    "/node-core-api/agent/chat", req);
                if (resp == null) return "(empty response from Hub)";

                if (!string.IsNullOrEmpty(resp.provider)) _provider = resp.provider;
                if (!string.IsNullOrEmpty(resp.model)) _model = resp.model;

                return string.IsNullOrEmpty(resp.reply) ? "(empty reply)" : resp.reply;
            }
            finally
            {
                _hub.FlowDotMode = priorMode;
            }
        }

        static HubChatHistoryItem[] BuildHistory(ConversationModel model)
        {
            if (model == null || model.Messages.Count == 0) return new HubChatHistoryItem[0];
            var arr = new HubChatHistoryItem[model.Messages.Count];
            for (int i = 0; i < model.Messages.Count; i++)
            {
                arr[i] = new HubChatHistoryItem
                {
                    role = model.Messages[i].role.ToString().ToLowerInvariant(),
                    content = model.Messages[i].content
                };
            }
            return arr;
        }
    }
}
