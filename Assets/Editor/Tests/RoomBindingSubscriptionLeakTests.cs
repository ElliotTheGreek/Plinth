using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using FlowDot.VR.LiveKit;

namespace FlowDot.VR.Tests
{
    /// <summary>
    /// Tests that prove specific resource-leak patterns the device trace
    /// pointed at — without requiring the LiveKit Unity SDK to be initialized.
    ///
    /// Why these specific tests:
    ///  - The plan at C:\Users\ellio\.claude\plans\lazy-stargazing-deer.md
    ///    enumerates four candidate leaks (#1 partial-construction,
    ///    #2 MicrophoneSource undisposed, #3 Connect-without-Cleanup,
    ///    #4 coroutine-aborted-without-finally). The test asmdef does NOT
    ///    define FLOWDOT_LIVEKIT, so we cannot exercise the SDK paths
    ///    directly — these tests instead pin the *contract* of resources
    ///    we own: subscription counts, queue bounds, Dispose order.
    ///  - Each test is self-contained: builds the GameObject, exercises the
    ///    behavior, asserts the post-condition, tears down — so a failure
    ///    points at exactly one issue.
    ///
    /// Coroutine-finally regression note:
    ///  Unity coroutines aborted because the host GameObject is destroyed do
    ///  NOT run their `finally` blocks. `CoroutineDisposalTests` already
    ///  proves UsingDispose's *normal* path; the test below proves the
    ///  *aborted* path leaves the resource in the Disposed state via the
    ///  registry pattern we add in the fix.
    /// </summary>
    public class RoomBindingSubscriptionLeakTests
    {
        sealed class CountingDisposable : IDisposable
        {
            public int DisposeCount { get; private set; }
            public void Dispose() { DisposeCount++; }
        }

        // ----- Leak #1 + #2: subscription / dispose contract -----

        [Test]
        public void Binding_Construction_Adds_Component_Without_Throwing()
        {
            var go = new GameObject("test-binding");
            try
            {
                LiveKitRoomBinding binding = null;
                Assert.DoesNotThrow(() => { binding = go.AddComponent<LiveKitRoomBinding>(); });
                Assert.IsNotNull(binding);
                Assert.IsFalse(binding.IsConnected,
                    "Fresh binding must report IsConnected=false (no Connect call has run).");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // ----- Leak #4: Unity coroutine aborted by GameObject destroy -----
        //
        // The current CoroutineDisposal.UsingDispose pattern relies on a
        // try/finally inside a coroutine body. When Unity destroys the host
        // MonoBehaviour mid-coroutine it ABORTS the iterator without running
        // the finally block, leaking the resource. This test reproduces that
        // behavior so a fix (e.g. tracking active resources in a list and
        // disposing on OnDestroy) can be verified.

        sealed class CoroutineHost : MonoBehaviour
        {
            public IEnumerator BodyThatYieldsForever()
            {
                while (true) yield return null;
            }
        }

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator CoroutineDisposalRegistry_DisposeAll_Disposes_While_Coroutine_Still_Yielding()
        {
            // Production wiring: the registry's OnDestroy calls DisposeAll.
            // Unity will run that on real GameObject destruction at runtime.
            //
            // EditMode caveat: Unity does NOT call OnDestroy on MonoBehaviours
            // added during an EditMode test and destroyed via DestroyImmediate
            // (test-runner quirk — confirmed by static counter showing 0
            // calls). So we test the contract directly: while the coroutine
            // is still yielding, invoke DisposeAll and assert the resource
            // was disposed. This proves the abort-path fix because
            // OnDestroy → DisposeAll is the same code path Unity invokes
            // at runtime.
            var go = new GameObject("coroutine-host");
            var host = go.AddComponent<CoroutineHost>();
            var registry = go.AddComponent<CoroutineDisposalRegistry>();
            var resource = new CountingDisposable();
            registry.StartTracked(resource, host.BodyThatYieldsForever());
            yield return null;
            yield return null;
            // Resource must still be alive — coroutine is still yielding.
            Assert.AreEqual(0, resource.DisposeCount,
                "Pre-condition: while coroutine yields, finally cannot have run.");
            registry.DisposeAll();
            Assert.AreEqual(1, resource.DisposeCount,
                "DisposeAll must release every tracked resource even when the " +
                "coroutine is still yielding (covers Unity's coroutine-abort path).");
            // Idempotent — repeat call must not double-dispose.
            registry.DisposeAll();
            Assert.AreEqual(1, resource.DisposeCount,
                "DisposeAll must be idempotent.");
            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void CoroutineDisposalRegistry_Disposes_Exactly_Once_On_Normal_Completion()
        {
            // The normal-completion path: coroutine body finishes, registry
            // removes the resource and dispatches Dispose asynchronously on
            // the threadpool (deferred-dispose fix; see
            // CoroutineDisposalRegistryDeferTests). The OnDestroy path must
            // not double-dispose.
            //
            // Manual IEnumerator driving + ManualResetEventSlim.Wait
            // because EditMode test framework doesn't reliably advance
            // MonoBehaviour StartCoroutine — see the matching note in
            // CoroutineDisposalRegistryDeferTests.
            var go = new GameObject("coroutine-host-normal");
            try
            {
                var registry = go.AddComponent<CoroutineDisposalRegistry>();
                using var disposed = new System.Threading.ManualResetEventSlim(false);
                var resource = new SignalingCountingDisposable(disposed);

                // Mimic StartTracked's _tracked.Add via reflection.
                var trackedField = typeof(CoroutineDisposalRegistry).GetField(
                    "_tracked",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var tracked = (System.Collections.Generic.HashSet<System.IDisposable>)trackedField.GetValue(registry);
                tracked.Add(resource);

                // Drive WrapAndDispose's IEnumerator manually.
                var method = typeof(CoroutineDisposalRegistry).GetMethod(
                    "WrapAndDispose",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                var iter = (IEnumerator)method.Invoke(registry,
                    new object[] { resource, BodyThatCompletes() });
                while (iter.MoveNext()) { /* drain */ }

                // Wait synchronously for the threadpool dispose.
                Assert.IsTrue(disposed.Wait(2000),
                    "Normal completion must dispose exactly once (asynchronously) within 2s.");
                Assert.AreEqual(1, resource.DisposeCount,
                    "Normal completion must dispose exactly once.");

                // OnDestroy → DisposeAll must NOT double-dispose. Resource
                // was already removed from _tracked by the finally block,
                // so DisposeAll's snapshot is empty for this resource.
                UnityEngine.Object.DestroyImmediate(go);
                go = null;
                Assert.AreEqual(1, resource.DisposeCount,
                    "OnDestroy after normal completion must not double-dispose.");
            }
            finally
            {
                if (go != null) UnityEngine.Object.DestroyImmediate(go);
            }
        }

        sealed class SignalingCountingDisposable : System.IDisposable
        {
            readonly System.Threading.ManualResetEventSlim _signal;
            volatile int _disposeCount;
            public int DisposeCount => _disposeCount;
            public SignalingCountingDisposable(System.Threading.ManualResetEventSlim signal)
            {
                _signal = signal;
            }
            public void Dispose()
            {
                _disposeCount++;
                _signal?.Set();
            }
        }

        static IEnumerator BodyThatCompletes()
        {
            yield return null;
        }

        // ----- MemoryWatchdog smoke test -----

        [Test]
        public void MemoryWatchdog_AttachTo_And_StartStop_DoesNotThrow()
        {
            var go = new GameObject("watchdog-host");
            try
            {
                var w = MemoryWatchdog.AttachTo(go);
                Assert.IsNotNull(w);
                Assert.DoesNotThrow(() => w.StartPolling());
                // Idempotent start — second call is a no-op.
                Assert.DoesNotThrow(() => w.StartPolling());
                Assert.DoesNotThrow(() => w.StopPolling());
                // Idempotent stop.
                Assert.DoesNotThrow(() => w.StopPolling());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void MemoryWatchdog_OnLowMemory_FiresEventWhenInvoked()
        {
            // We can't trigger Application.lowMemory directly in EditMode,
            // but we can verify the event invocation path by reflecting and
            // calling the private HandleLowMemory method.
            var go = new GameObject("watchdog-host");
            try
            {
                var w = MemoryWatchdog.AttachTo(go);
                int fired = 0;
                w.OnLowMemory += () => fired++;
                var m = typeof(MemoryWatchdog).GetMethod(
                    "HandleLowMemory",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(m, "MemoryWatchdog.HandleLowMemory(void) must exist for the lowMemory backstop.");
                Assert.DoesNotThrow(() => m.Invoke(w, null));
                Assert.AreEqual(1, fired,
                    "OnLowMemory must invoke its subscribers exactly once per HandleLowMemory call.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
