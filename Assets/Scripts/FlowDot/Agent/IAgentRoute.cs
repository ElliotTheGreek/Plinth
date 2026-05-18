using System.Threading;
using System.Threading.Tasks;

namespace FlowDot.VR.Agent
{
    /// <summary>
    /// One round-trip — message + history → assistant text. Implementations
    /// pick their own transport (Hub aggregator vs OAuth Codex direct).
    /// AgentRuntime selects between them per turn based on OAuth attached state.
    /// </summary>
    public interface IAgentRoute
    {
        /// <summary>The display chain ("flowdot/redpill/..." or "oauth/openai/gpt-5.4").</summary>
        string ProviderChain { get; }

        Task<string> SendAsync(
            ConversationModel history,
            string userMessage,
            LlmTier tier,
            CancellationToken ct);
    }
}
