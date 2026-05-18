using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace FlowDot.VR.OAuth
{
    /// <summary>
    /// Quest backgrounds Unity while the system browser is foregrounded.
    /// Outbound HTTPS will fail mid-flight if attempted from a backgrounded
    /// process (Android cancels the connection within ~10ms — see mobile
    /// OAUTH_GUIDE §3). Wait for focus before doing the token exchange.
    /// </summary>
    public static class AppFocusWaiter
    {
        public static async Task WaitForFocusAsync(CancellationToken ct = default, int pollMs = 100)
        {
            if (Application.isFocused) return;

            while (!Application.isFocused)
            {
                ct.ThrowIfCancellationRequested();
                await Task.Delay(pollMs, ct);
            }
        }
    }
}
