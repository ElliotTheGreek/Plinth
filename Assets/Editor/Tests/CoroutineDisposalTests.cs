using System;
using System.Collections;
using NUnit.Framework;
using FlowDot.VR.LiveKit;

namespace FlowDot.VR.Tests
{
    /// <summary>
    /// Regression tests for <see cref="CoroutineDisposal.UsingDispose"/>.
    ///
    /// Bug: LiveKitRoomBinding.ConsumeTranscriptStream received a
    /// <c>TextStreamReader</c> from the SDK and never called Dispose() on
    /// it. The SDK's contract (Room.cs case TextStreamOpened) is that the
    /// handler OWNS the reader once dispatched — without our Dispose, the
    /// FFI-side Rust handle plus its accumulated chunk buffers leak per
    /// agent message. Across a long agent response this crosses Android's
    /// lowmemorykiller threshold (4+ GB) and the process is SIGKILLed.
    ///
    /// Fix: wrap the consumer body in <see cref="CoroutineDisposal.UsingDispose"/>
    /// which guarantees Dispose() runs whether the body completes normally
    /// or throws.
    /// </summary>
    public class CoroutineDisposalTests
    {
        sealed class CountingDisposable : IDisposable
        {
            public int DisposeCount { get; private set; }
            public void Dispose() { DisposeCount++; }
        }

        [Test]
        public void UsingDispose_Calls_Dispose_After_Body_Completes_Normally()
        {
            var resource = new CountingDisposable();
            int yields = 0;

            IEnumerator Body()
            {
                yield return null;
                yield return null;
                yields = 2;
            }

            var routine = CoroutineDisposal.UsingDispose(resource, Body());
            // Drive the coroutine to completion.
            while (routine.MoveNext()) { /* drain */ }

            Assert.AreEqual(2, yields, "body should have run to completion");
            Assert.AreEqual(1, resource.DisposeCount,
                "resource MUST be disposed exactly once after body completes");
        }

        [Test]
        public void UsingDispose_Calls_Dispose_When_Body_Throws()
        {
            var resource = new CountingDisposable();

            IEnumerator Body()
            {
                yield return null;
                throw new InvalidOperationException("simulated reader read failure");
            }

            var routine = CoroutineDisposal.UsingDispose(resource, Body());
            Assert.Throws<InvalidOperationException>(() =>
            {
                while (routine.MoveNext()) { /* drain */ }
            }, "exception from body must propagate");

            Assert.AreEqual(1, resource.DisposeCount,
                "resource MUST be disposed even when body throws");
        }

        [Test]
        public void UsingDispose_Tolerates_Null_Resource()
        {
            int yields = 0;
            IEnumerator Body()
            {
                yield return null;
                yields = 1;
            }

            var routine = CoroutineDisposal.UsingDispose(null, Body());
            while (routine.MoveNext()) { /* drain */ }

            Assert.AreEqual(1, yields, "body should still complete with null resource");
        }

        [Test]
        public void UsingDispose_Swallows_Dispose_Exceptions()
        {
            // A reader.Dispose() that throws (e.g. handle already freed by
            // SDK shutdown) must not crash the calling coroutine machinery.
            var thrower = new ThrowingDisposable();
            IEnumerator Body() { yield return null; }

            var routine = CoroutineDisposal.UsingDispose(thrower, Body());
            Assert.DoesNotThrow(() =>
            {
                while (routine.MoveNext()) { /* drain */ }
            }, "Dispose() exceptions must not propagate to the coroutine driver");

            Assert.IsTrue(thrower.AttemptedDispose,
                "Dispose() should have been attempted even though it threw");
        }

        sealed class ThrowingDisposable : IDisposable
        {
            public bool AttemptedDispose { get; private set; }
            public void Dispose()
            {
                AttemptedDispose = true;
                throw new ObjectDisposedException("simulated");
            }
        }
    }
}
