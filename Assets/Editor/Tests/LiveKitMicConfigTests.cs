using NUnit.Framework;
using UnityEngine;
using FlowDot.VR.LiveKit;

namespace FlowDot.VR.Tests
{
    /// <summary>
    /// Regression tests for <see cref="LiveKitMicConfig.ResolveSampleRate"/>.
    ///
    /// Bug context: a hardcoded `RtcAudioSource.DefaultMicrophoneSampleRate
    /// = 24000` in LiveKitRoomBinding was forcing the FFI source to expect
    /// 24 kHz mic input, while Unity's audio thread on Quest 3 actually
    /// delivers 48 kHz stereo float. The SDK's `RtcAudioSource.OnAudioRead`
    /// detects the mismatch, logs a warning, and pushes the frame through
    /// to the FFI anyway — every mic frame becomes a contract violation.
    /// On the second agent response the cumulative Rust-side allocation
    /// crosses Android's lowmemorykiller threshold (~6 GB) and the process
    /// is SIGKILLed.
    ///
    /// Fix: pick the SDK's expected rate to match what Unity actually
    /// delivers. iOS players keep the SDK's 24 kHz default (where Unity's
    /// AVAudioSession surfaces 24 kHz mic capture); every other platform
    /// (Editor, Android/Quest) uses Unity's <c>AudioSettings.outputSampleRate</c>
    /// so the rate the FFI sees matches the rate the audio thread sends.
    /// </summary>
    public class LiveKitMicConfigTests
    {
        [Test]
        public void Android_Returns_Unity_Output_Rate()
        {
            // Quest 3 reports 48000 via Unity's audio system. Anything else
            // creates the metadata mismatch that causes the OOM.
            int rate = LiveKitMicConfig.ResolveSampleRate(RuntimePlatform.Android, 48000);
            Assert.AreEqual(48000, rate,
                "Android must follow Unity's actual output rate; hardcoded overrides cause an FFI metadata mismatch and a downstream native leak.");
        }

        [Test]
        public void Android_Honors_Non_Default_Output_Rate()
        {
            // If the project ever changes its sample rate (e.g. 44100 for
            // legacy reasons), the helper must still match Unity, not
            // hardcode 48000.
            int rate = LiveKitMicConfig.ResolveSampleRate(RuntimePlatform.Android, 44100);
            Assert.AreEqual(44100, rate, "Android must mirror Unity's actual output rate exactly.");
        }

        [Test]
        public void IPhone_Returns_24kHz_To_Match_SDK_Default()
        {
            // The LiveKit SDK's DefaultMicrophoneSampleRate on iOS is 24000
            // (per RtcAudioSource.cs lines 49-57) because AVAudioSession's
            // mic capture path delivers 24 kHz mono. Mobile FlowDot on iOS
            // works without OOM at 24 kHz, so preserve that.
            int rate = LiveKitMicConfig.ResolveSampleRate(RuntimePlatform.IPhonePlayer, 48000);
            Assert.AreEqual(24000, rate, "iPhone must keep the SDK's iOS-specific 24 kHz default.");
        }

        [Test]
        public void Editor_Returns_Unity_Output_Rate()
        {
            // EditMode tests run as the Editor platform. Helper must be
            // deterministic here (so CI/local runs are reproducible) and
            // match whatever Unity reports.
            int rate = LiveKitMicConfig.ResolveSampleRate(RuntimePlatform.WindowsEditor, 48000);
            Assert.AreEqual(48000, rate, "Editor must follow Unity's reported rate so EditMode tests are deterministic.");
        }
    }
}
