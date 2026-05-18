using System;
using System.Collections;

namespace FlowDot.VR.LiveKit
{
    /// <summary>
    /// Coroutine helper that guarantees an <see cref="IDisposable"/> is
    /// released after a wrapped enumerator finishes — whether it completes
    /// normally or throws.
    ///
    /// Why this exists: LiveKit's <c>TextStreamReader</c> and similar
    /// FFI-handle wrappers must be Disposed by the handler that owns them.
    /// Coroutines can't use a plain <c>using</c> because <c>yield return</c>
    /// inside <c>using</c> only disposes when the iterator itself is
    /// disposed (not when MoveNext finishes the body). The pattern below —
    /// <c>try { while MoveNext yield } finally { Dispose }</c> — is the
    /// correct C# idiom for "dispose after the inner enumerator completes."
    ///
    /// Without this pattern in <c>LiveKitRoomBinding.ConsumeTranscriptStream</c>,
    /// every agent transcript stream leaks one Rust-side TextStreamReader
    /// handle plus its accumulated chunk buffer. The LiveKit Agents
    /// framework opens many text streams per agent message; the cumulative
    /// native leak crosses Android's lowmemorykiller threshold (~6 GB) on
    /// the second agent response and the process is SIGKILLed.
    /// </summary>
    public static class CoroutineDisposal
    {
        /// <summary>
        /// Drives <paramref name="body"/> to completion, then calls
        /// <c>Dispose</c> on <paramref name="resource"/> in a finally
        /// block. Dispose exceptions are swallowed so a misbehaving
        /// resource cannot bring down the calling coroutine driver.
        /// </summary>
        public static IEnumerator UsingDispose(IDisposable resource, IEnumerator body)
        {
            if (body == null)
            {
                SafeDispose(resource);
                yield break;
            }
            try
            {
                while (body.MoveNext())
                {
                    yield return body.Current;
                }
            }
            finally
            {
                SafeDispose(resource);
            }
        }

        static void SafeDispose(IDisposable resource)
        {
            if (resource == null) return;
            try { resource.Dispose(); }
            catch { /* best-effort: a Dispose throw must not crash the coroutine driver */ }
        }
    }
}
