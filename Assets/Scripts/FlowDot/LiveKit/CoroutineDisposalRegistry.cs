using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using FlowDot.VR.Services;

namespace FlowDot.VR.LiveKit
{
    /// <summary>
    /// MonoBehaviour-tracked registry for IDisposable resources owned by
    /// in-flight coroutines. Solves the Unity-coroutine-finally bug:
    /// when a host GameObject is destroyed, Unity ABORTS its coroutines
    /// without running the body's `finally`. <see cref="CoroutineDisposal"/>
    /// alone leaks the resource in that case.
    ///
    /// Contract:
    /// <list type="bullet">
    /// <item>StartTracked registers <paramref name="resource"/> in <c>_tracked</c>
    /// and starts the coroutine on this MonoBehaviour.</item>
    /// <item>The coroutine wrapper calls Dispose in its `finally` AND removes
    /// the resource from the tracked set — covers normal completion + thrown
    /// exception paths.</item>
    /// <item>OnDestroy disposes everything still in <c>_tracked</c> — covers
    /// the GameObject-destroyed-mid-coroutine path that aborts the iterator.</item>
    /// <item>HashSet semantics + OnDestroy guard prevent double-dispose.</item>
    /// </list>
    ///
    /// Usage in <see cref="LiveKitRoomBinding"/>: replace
    /// <c>StartCoroutine(CoroutineDisposal.UsingDispose(reader, body))</c>
    /// with <c>_disposalRegistry.StartTracked(reader, body)</c>. When the
    /// binding's GameObject is destroyed mid-call, all in-flight
    /// <c>TextStreamReader</c> handles release their FFI buffers cleanly —
    /// previously they leaked one Rust-side reader handle per orphaned
    /// coroutine.
    /// </summary>
    public sealed class CoroutineDisposalRegistry : MonoBehaviour
    {
        readonly HashSet<IDisposable> _tracked = new HashSet<IDisposable>();
        bool _destroyed;
        // Test-only counter — lets EditMode tests confirm OnDestroy actually
        // ran (Debug.Log inside OnDestroy is sometimes lost in the test
        // runner's log capture even though the method body executed).
        public static int OnDestroyCallCount;

        public void StartTracked(IDisposable resource, IEnumerator body)
        {
            if (_destroyed)
            {
                // Host already torn down — caller raced with destruction.
                // Dispose immediately rather than starting a coroutine on a
                // destroyed object (which Unity rejects).
                SafeDispose(resource);
                return;
            }
            if (resource != null) _tracked.Add(resource);
            StartCoroutine(WrapAndDispose(resource, body));
        }

        IEnumerator WrapAndDispose(IDisposable resource, IEnumerator body)
        {
            // Same try/finally pattern as CoroutineDisposal.UsingDispose, but
            // ALSO removes the resource from _tracked so OnDestroy doesn't
            // double-dispose. The finally runs on normal completion AND on
            // body-thrown exception — but NOT on Unity coroutine abort
            // (GameObject destroyed). The OnDestroy path covers that case.
            try
            {
                if (body != null)
                {
                    while (body.MoveNext()) yield return body.Current;
                }
            }
            finally
            {
                // === FIX FOR WRIST-MODE OOM FREEZE (FIX_CALLING.md item 16) ===
                // The wrist-trace (memwatch-20260503-181755.log) showed the Unity
                // main thread freezes for 30+ s after the 4th transcript, while
                // VmRSS climbs to 4.4 GB and lowmemorykiller fires. Five statements
                // run between the last visible Unity log and the silence; the only
                // realistic candidate is reader.Dispose() →
                // FfiHandle.ReleaseHandle → FfiDropHandle (P/Invoke to Rust).
                // While the agent's audio response is mid-stream, the Rust FFI
                // thread is hot churning AudioFrame handles; FfiDropHandle from
                // the main thread contends for the same handle-map lock and can
                // block indefinitely. Audio thread is starved, native PCM queues
                // unbounded, scudo hands out 256 MB arenas → kill.
                //
                // Fix: dispatch SafeDispose to the threadpool. The resource is
                // unreferenced after _tracked.Remove (see preceding statement)
                // and SafeHandle.Dispose is documented thread-safe. The Unity
                // main thread is no longer coupled to FFI lock contention.
                //
                // Pinned by CoroutineDisposalRegistryDeferTests.cs —
                // WrapAndDispose_Body_Completes_Even_When_Dispose_Is_Slow
                // simulates the 30+s freeze with Thread.Sleep(1500) inside Dispose
                // and asserts coroutine body returns within 500ms regardless.
                //
                // Note: DisposeAll (called from OnDestroy) STAYS synchronous —
                // teardown wants immediate cleanup. Only the per-coroutine
                // normal-completion path goes async.
                if (resource != null) _tracked.Remove(resource);
                var snapshot = resource;
                if (snapshot != null)
                {
                    System.Threading.Tasks.Task.Run(() => SafeDispose(snapshot));
                }
            }
        }

        void OnDestroy()
        {
            OnDestroyCallCount++;
            DisposeAll();
        }

        /// <summary>
        /// Dispose every currently-tracked resource and mark the registry
        /// destroyed. Idempotent — repeat calls are safe. Called by both:
        /// <list type="bullet">
        /// <item>Unity via OnDestroy (real runtime path — covers GameObject
        /// destruction mid-call, which aborts coroutines without running
        /// their `finally`).</item>
        /// <item>EditMode tests directly (because Unity does NOT call
        /// OnDestroy on MonoBehaviours added during a test and destroyed
        /// via DestroyImmediate — that's a Unity test-runner quirk; the
        /// production path is unaffected).</item>
        /// </list>
        /// </summary>
        public void DisposeAll()
        {
            _destroyed = true;
            IDisposable[] snapshot;
            try
            {
                snapshot = new IDisposable[_tracked.Count];
                _tracked.CopyTo(snapshot);
                _tracked.Clear();
            }
            catch
            {
                return;
            }
            for (int i = 0; i < snapshot.Length; i++) SafeDispose(snapshot[i]);
        }

        static void SafeDispose(IDisposable resource)
        {
            if (resource == null) return;
            try { resource.Dispose(); }
            catch { /* a misbehaving Dispose must not crash the registry teardown */ }
        }
    }
}
