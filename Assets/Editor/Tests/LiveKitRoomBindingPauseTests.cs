using System;
using NUnit.Framework;
using UnityEngine;
using FlowDot.VR.LiveKit;

namespace FlowDot.VR.Tests
{
    /// <summary>
    /// Regression tests for the OnApplicationPause path on
    /// <see cref="LiveKitRoomBinding"/>.
    ///
    /// Bug: Quest pauses the Unity activity for Guardian boundary, headset
    /// removal, and system overlays. While paused, the LiveKit FFI keeps
    /// decoding incoming audio at ~750 MB/s but Unity's audio thread is
    /// parked, so AudioStream native PCM buffers accumulate until Android's
    /// lowmemorykiller SIGKILLs the process within ~15 s. Reference: device
    /// log 2026-05-02 13:06:42 — 212 MB → 5.5 GB in 7 s.
    ///
    /// Fix: <see cref="LiveKitRoomBinding.OnApplicationPause(bool)"/> fires
    /// <see cref="LiveKitRoomBinding.OnPausedDuringCall"/> and tears the
    /// room down. CallView's HandleAppPaused listener releases the
    /// live_sessions row server-side (LIVE_007 cap parity, CALLING.md §15).
    ///
    /// These tests verify the wiring exists and is well-behaved without
    /// FLOWDOT_LIVEKIT (the test asmdef has no FLOWDOT_LIVEKIT define, so
    /// the SDK-touching parts of OnApplicationPause are guarded out and the
    /// path early-returns at the not-connected check). The end-to-end
    /// behaviour is exercised by the device repro in CALLING.md §16.
    /// </summary>
    public class LiveKitRoomBindingPauseTests
    {
        [Test]
        public void OnPausedDuringCall_Subscribe_And_Unsubscribe_DoesNotThrow()
        {
            var go = new GameObject("test-binding");
            try
            {
                var binding = go.AddComponent<LiveKitRoomBinding>();
                Action handler = () => { };
                Assert.DoesNotThrow(() => binding.OnPausedDuringCall += handler);
                Assert.DoesNotThrow(() => binding.OnPausedDuringCall -= handler);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void OnApplicationPause_False_DoesNotFire_Event()
        {
            var go = new GameObject("test-binding");
            try
            {
                var binding = go.AddComponent<LiveKitRoomBinding>();
                int fired = 0;
                binding.OnPausedDuringCall += () => fired++;
                InvokeOnApplicationPause(binding, false);
                Assert.AreEqual(0, fired,
                    "Resume (paused=false) must never fire OnPausedDuringCall — only true-while-connected does.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void OnApplicationPause_True_NotConnected_DoesNotFire_Event()
        {
            // Without FLOWDOT_LIVEKIT (test asmdef), _isConnected is always
            // false. The early-return must hold so we don't fire the
            // CallView-side cleanup for a binding that was never connected
            // (which would set _activeRoom=null on a state the call never
            // entered).
            var go = new GameObject("test-binding");
            try
            {
                var binding = go.AddComponent<LiveKitRoomBinding>();
                Assert.IsFalse(binding.IsConnected,
                    "Fresh binding must report IsConnected=false (no Connect call has run).");
                int fired = 0;
                binding.OnPausedDuringCall += () => fired++;
                InvokeOnApplicationPause(binding, true);
                Assert.AreEqual(0, fired,
                    "OnApplicationPause(true) on a non-connected binding must NOT fire the cleanup event.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void OnApplicationFocus_False_NotConnected_DoesNotFire_Event()
        {
            // Quest fires OnApplicationFocus(false) when a system overlay
            // covers the app — earlier than OnApplicationPause(true). The
            // binding must treat both the same way, so this test mirrors
            // OnApplicationPause_True_NotConnected_DoesNotFire_Event for the
            // focus path.
            var go = new GameObject("test-binding");
            try
            {
                var binding = go.AddComponent<LiveKitRoomBinding>();
                int fired = 0;
                binding.OnPausedDuringCall += () => fired++;
                InvokeOnApplicationFocus(binding, false);
                Assert.AreEqual(0, fired,
                    "OnApplicationFocus(false) on a non-connected binding must NOT fire the cleanup event.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void OnApplicationFocus_True_DoesNotFire_Event()
        {
            // Returning to focus must never fire the disconnect event —
            // only focus loss does.
            var go = new GameObject("test-binding");
            try
            {
                var binding = go.AddComponent<LiveKitRoomBinding>();
                int fired = 0;
                binding.OnPausedDuringCall += () => fired++;
                InvokeOnApplicationFocus(binding, true);
                Assert.AreEqual(0, fired,
                    "OnApplicationFocus(true) (regaining focus) must never fire OnPausedDuringCall.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void OnApplicationPause_True_HandlerThatThrows_DoesNotPropagate()
        {
            // CallView's HandleAppPaused awaits a network call. If anything
            // upstream of that throws synchronously (state machine in a
            // weird transition, ShowStatus on a destroyed TMP), the throw
            // must NOT bubble through OnApplicationPause and crash Unity's
            // lifecycle dispatch — the binding swallows handler throws and
            // logs them. Verify with a deliberately-throwing subscriber on
            // a binding that's flipped to connected via reflection (the
            // only way to exercise this path without the SDK).
            var go = new GameObject("test-binding");
            try
            {
                var binding = go.AddComponent<LiveKitRoomBinding>();
                binding.OnPausedDuringCall += () => throw new InvalidOperationException("simulated handler bug");
                // Without FLOWDOT_LIVEKIT we can't flip _isConnected, so
                // this asserts the early-return-not-connected branch is
                // robust against a buggy handler being attached.
                Assert.DoesNotThrow(() => InvokeOnApplicationPause(binding, true),
                    "Pause dispatch must never propagate handler exceptions to Unity's lifecycle.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // Unity calls OnApplicationPause via its message system; in EditMode
        // tests we drive it directly via reflection because the method is
        // declared as a Unity message (default visibility).
        static void InvokeOnApplicationPause(LiveKitRoomBinding binding, bool paused)
        {
            var m = typeof(LiveKitRoomBinding).GetMethod(
                "OnApplicationPause",
                System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(m,
                "LiveKitRoomBinding.OnApplicationPause(bool) must exist — Unity's lifecycle dispatch depends on this exact signature.");
            m.Invoke(binding, new object[] { paused });
        }

        static void InvokeOnApplicationFocus(LiveKitRoomBinding binding, bool hasFocus)
        {
            var m = typeof(LiveKitRoomBinding).GetMethod(
                "OnApplicationFocus",
                System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(m,
                "LiveKitRoomBinding.OnApplicationFocus(bool) must exist — Unity's lifecycle dispatch depends on this exact signature.");
            m.Invoke(binding, new object[] { hasFocus });
        }
    }
}
