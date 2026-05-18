using System;
using System.Collections;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using FlowDot.VR.LiveKit;

namespace FlowDot.VR.Tests
{
    /// <summary>
    /// Regression tests for the deferred-dispose fix in
    /// <see cref="CoroutineDisposalRegistry"/>.
    ///
    /// Bug: in wrist-mode voice calls, the Unity main thread froze for 30+ s
    /// inside <c>WrapAndDispose</c>'s <c>finally</c> when calling
    /// <c>TextStreamReader.Dispose()</c>. The reader's <c>FfiHandle.ReleaseHandle</c>
    /// invokes <c>FfiDropHandle</c> (P/Invoke to Rust), which contends with the
    /// LiveKit FFI thread for the handle-map lock while the FFI thread is mid
    /// audio-frame decode. The starved audio thread cannot drain the C# ring
    /// buffer, Rust queues decoded PCM unbounded, scudo hands out 256 MB arenas
    /// every ~1.3 s, and <c>lowmemorykiller</c> fires at 4.4 GB.
    /// (Trace: memwatch-20260503-181755.log + logcat 14:18:19.714 onward.)
    ///
    /// Fix: <see cref="CoroutineDisposalRegistry"/>'s WrapAndDispose finally now
    /// dispatches <c>SafeDispose</c> to the threadpool via <c>Task.Run</c>
    /// AFTER removing the resource from the tracked set. The Unity main thread
    /// returns to the coroutine driver immediately; the dispose runs on a
    /// worker thread where it cannot block frame-loop progression even if the
    /// FFI lock is held for seconds.
    ///
    /// Why drive the IEnumerator manually via reflection instead of
    /// [UnityTest]: in EditMode, MonoBehaviour StartCoroutine is not
    /// reliably advanced by the test framework — the inner coroutine's
    /// finally never runs in some test-runner runs (verified empirically:
    /// same code passed one cycle, failed the next with no source change).
    /// Driving WrapAndDispose's IEnumerator directly bypasses the flake and
    /// exercises the EXACT production code path. The threadpool side is
    /// then synchronized via ManualResetEventSlim.Wait — that's the
    /// standard .NET pattern for testing async-on-threadpool dispatch.
    /// </summary>
    public class CoroutineDisposalRegistryDeferTests
    {
        sealed class SignalingDisposable : IDisposable
        {
            readonly ManualResetEventSlim _signal;
            readonly int _disposeDelayMs;
            volatile int _disposeCount;
            volatile int _disposingThreadId;
            public int DisposeCount => _disposeCount;
            public int DisposingThreadId => _disposingThreadId;
            public bool WasDisposed => _disposeCount > 0;

            public SignalingDisposable(ManualResetEventSlim signal, int disposeDelayMs = 0)
            {
                _signal = signal;
                _disposeDelayMs = disposeDelayMs;
            }

            public void Dispose()
            {
                _disposingThreadId = Thread.CurrentThread.ManagedThreadId;
                if (_disposeDelayMs > 0) Thread.Sleep(_disposeDelayMs);
                _disposeCount++;
                _signal?.Set();
            }
        }

        static IEnumerator EmptyBody()
        {
            yield return null;
        }

        // Reflection access to the private WrapAndDispose IEnumerator factory
        // so we can drive it manually. The production code path is identical
        // (StartTracked calls StartCoroutine on this same iterator).
        static IEnumerator InvokeWrapAndDispose(
            CoroutineDisposalRegistry registry, IDisposable resource, IEnumerator body)
        {
            var method = typeof(CoroutineDisposalRegistry).GetMethod(
                "WrapAndDispose",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(method, "WrapAndDispose IEnumerator factory must exist on the registry.");
            return (IEnumerator)method.Invoke(registry, new object[] { resource, body });
        }

        // Reflection access to the private _tracked HashSet so we can pre-add
        // resources for the DisposeAll synchronous-teardown contract test.
        static System.Collections.Generic.HashSet<IDisposable> GetTrackedSet(
            CoroutineDisposalRegistry registry)
        {
            var field = typeof(CoroutineDisposalRegistry).GetField(
                "_tracked",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(field, "Registry's _tracked HashSet must exist.");
            return (System.Collections.Generic.HashSet<IDisposable>)field.GetValue(registry);
        }

        [Test]
        public void WrapAndDispose_Disposes_On_NonMain_Thread()
        {
            // PROVES THE FIX: after the coroutine body completes, the resource
            // gets disposed but on a thread other than the Unity main thread.
            int unityMainTid = Thread.CurrentThread.ManagedThreadId;
            var go = new GameObject("defer-dispose-test");
            try
            {
                var registry = go.AddComponent<CoroutineDisposalRegistry>();
                using var disposed = new ManualResetEventSlim(false);
                var captor = new SignalingDisposable(disposed);

                // Mimic StartTracked's _tracked.Add (the production code does
                // this before kicking off the coroutine).
                GetTrackedSet(registry).Add(captor);

                // Drive the IEnumerator to completion (body completes after one
                // yield). The finally block then dispatches SafeDispose via
                // Task.Run.
                var iter = InvokeWrapAndDispose(registry, captor, EmptyBody());
                while (iter.MoveNext()) { /* drain */ }

                // Wait synchronously for the threadpool worker to fire Dispose.
                Assert.IsTrue(disposed.Wait(2000),
                    "Resource must be disposed by the threadpool within 2s after body completion.");
                Assert.AreEqual(1, captor.DisposeCount,
                    "Resource must be disposed exactly once.");
                Assert.AreNotEqual(unityMainTid, captor.DisposingThreadId,
                    "Dispose must run on a non-Unity-main thread (deferred-dispose contract). " +
                    $"unityMainTid={unityMainTid} disposingTid={captor.DisposingThreadId}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void WrapAndDispose_Body_Completes_Even_When_Dispose_Is_Slow()
        {
            // PROVES THE FIX prevents main-thread freeze: even if Dispose
            // takes seconds (simulating the 30+ s FFI lock contention seen
            // in the wrist trace), the IEnumerator returns control to the
            // caller immediately after the body's MoveNext finishes.
            //
            // Without the fix, the IEnumerator would block on SafeDispose
            // INSIDE its finally — so the while-loop driving MoveNext would
            // observe a long delay before MoveNext returned false. With the
            // fix, MoveNext returns false promptly while Dispose runs on
            // the threadpool.
            var go = new GameObject("slow-dispose-test");
            try
            {
                var registry = go.AddComponent<CoroutineDisposalRegistry>();
                using var disposed = new ManualResetEventSlim(false);
                var slowDispose = new SignalingDisposable(disposed, disposeDelayMs: 1500);
                GetTrackedSet(registry).Add(slowDispose);

                var startTime = DateTime.UtcNow;
                var iter = InvokeWrapAndDispose(registry, slowDispose, EmptyBody());
                while (iter.MoveNext()) { /* drain */ }
                var bodyDuration = (DateTime.UtcNow - startTime).TotalSeconds;

                Assert.Less(bodyDuration, 0.5,
                    "Coroutine driver must return promptly after body completes — " +
                    "if it waits on a slow synchronous Dispose, the Unity main " +
                    "thread is starved and the wrist-mode OOM reproduces. " +
                    $"observed bodyDuration={bodyDuration:F3}s");

                // At this point Dispose should NOT have completed yet (it's
                // sleeping on the threadpool). This further proves the
                // deferral.
                Assert.IsFalse(slowDispose.WasDisposed,
                    "Dispose must not have completed before its delay expires; " +
                    "this proves it is running asynchronously.");

                // Wait synchronously for the slow Dispose to finally complete
                // (1.5s sleep + threadpool scheduling slack).
                Assert.IsTrue(disposed.Wait(3000),
                    "Slow Dispose must eventually complete on the threadpool within 3s.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void WrapAndDispose_Disposes_Even_When_Body_Throws()
        {
            // The deferred-dispose path must still run when the coroutine
            // body throws (mirrors CoroutineDisposalTests.UsingDispose_…
            // except that test exercises the synchronous CoroutineDisposal
            // helper; this one exercises the registry's threadpool dispatch).
            var go = new GameObject("throwing-body-test");
            try
            {
                var registry = go.AddComponent<CoroutineDisposalRegistry>();
                using var disposed = new ManualResetEventSlim(false);
                var captor = new SignalingDisposable(disposed);
                GetTrackedSet(registry).Add(captor);

                IEnumerator ThrowingBody()
                {
                    yield return null;
                    throw new InvalidOperationException("simulated reader read failure");
                }

                var iter = InvokeWrapAndDispose(registry, captor, ThrowingBody());
                Assert.Throws<InvalidOperationException>(() =>
                {
                    while (iter.MoveNext()) { /* drain */ }
                }, "Exception from body must propagate out of the IEnumerator.");

                // Even though the body threw, the finally must have dispatched
                // the threadpool dispose.
                Assert.IsTrue(disposed.Wait(2000),
                    "Resource must be disposed even when the coroutine body throws.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void DisposeAll_Stays_Synchronous_For_Teardown_Path()
        {
            // CONTRACT: DisposeAll (called from OnDestroy) is the teardown
            // path. It must dispose synchronously on the calling thread —
            // NOT defer to the threadpool — because the GameObject is being
            // torn down and we want guaranteed cleanup before this method
            // returns. The deferred-dispose pattern only applies to the
            // per-coroutine normal-completion path in WrapAndDispose's
            // finally.
            var go = new GameObject("dispose-all-test");
            try
            {
                var registry = go.AddComponent<CoroutineDisposalRegistry>();
                using var signalA = new ManualResetEventSlim(false);
                using var signalB = new ManualResetEventSlim(false);
                var resourceA = new SignalingDisposable(signalA);
                var resourceB = new SignalingDisposable(signalB);

                var tracked = GetTrackedSet(registry);
                tracked.Add(resourceA);
                tracked.Add(resourceB);

                int callerTid = Thread.CurrentThread.ManagedThreadId;
                registry.DisposeAll();

                // DisposeAll is synchronous — both resources should already
                // be disposed by the time it returns. No threadpool
                // round-trip needed.
                Assert.IsTrue(resourceA.WasDisposed,
                    "DisposeAll must dispose all tracked resources before returning.");
                Assert.IsTrue(resourceB.WasDisposed,
                    "DisposeAll must dispose all tracked resources before returning.");
                Assert.AreEqual(callerTid, resourceA.DisposingThreadId,
                    "DisposeAll must dispose synchronously on the caller's thread (teardown contract).");
                Assert.AreEqual(callerTid, resourceB.DisposingThreadId,
                    "DisposeAll must dispose synchronously on the caller's thread (teardown contract).");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
