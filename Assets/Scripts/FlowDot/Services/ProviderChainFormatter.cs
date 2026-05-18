namespace FlowDot.VR.Services
{
    /// <summary>
    /// Per MVP §11 invariant 8 / OAUTH_GUIDE §6 — the only place the
    /// provider-chain string is built. UI components reference this; nothing
    /// else reimplements the format.
    /// </summary>
    public static class ProviderChainFormatter
    {
        /// <summary>
        /// Format a provider/model pair for display.
        ///   "oauth-openai" + "gpt-5.4" → "oauth/openai/gpt-5.4"
        ///   "flowdot" + "redpill/google/gemini-2.5-flash-lite"
        ///       → "flowdot/redpill/google/gemini-2.5-flash-lite"
        /// </summary>
        public static string Format(string provider, string model)
        {
            if (string.IsNullOrEmpty(provider))
            {
                return string.IsNullOrEmpty(model) ? "(none)" : model;
            }

            string normalizedProvider = provider.StartsWith("oauth-")
                ? "oauth/" + provider.Substring("oauth-".Length)
                : provider;

            return string.IsNullOrEmpty(model)
                ? normalizedProvider
                : $"{normalizedProvider}/{model}";
        }
    }
}
