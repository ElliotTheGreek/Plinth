using UnityEngine;

namespace FlowDot.VR.LiveKit
{
    /// <summary>
    /// Picks the right mic sample-rate to hand to the LiveKit SDK so the
    /// rate the FFI expects matches the rate Unity's audio thread actually
    /// delivers.
    ///
    /// Why this is load-bearing:
    /// <list type="bullet">
    /// <item><c>RtcAudioSource.OnAudioRead</c> compares each captured frame's
    ///   <c>sampleRate</c>/<c>channels</c> to the values the source was
    ///   constructed with. If they differ, the SDK logs a warning and
    ///   pushes the frame through to the FFI <i>anyway</i>, with the actual
    ///   rate stamped on a source the Rust side was told to expect at the
    ///   wrong rate.</item>
    /// <item>On Quest 3 / Android, Unity's audio output runs at 48 kHz stereo
    ///   (<c>m_SampleRate: 0</c> in AudioManager.asset = system default,
    ///   <c>Default Speaker Mode: 2</c> = Stereo). The SDK's Android default
    ///   for <c>DefaultMicrophoneSampleRate</c> is also 48 kHz — so the
    ///   correct config is a no-op override.</item>
    /// <item>iOS keeps the SDK's 24 kHz default because <c>AVAudioSession</c>
    ///   surfaces 24 kHz mono mic capture; mobile FlowDot ships with that
    ///   and doesn't OOM.</item>
    /// </list>
    ///
    /// An incorrect override (e.g. forcing 24 kHz on Android) creates a
    /// metadata mismatch on every mic frame for the entire call. Per
    /// observed device logs, Android's lowmemorykiller SIGKILLs the process
    /// at ~6 GB RSS during the second agent response.
    /// </summary>
    public static class LiveKitMicConfig
    {
        /// <summary>
        /// Returns the sample rate to set on
        /// <c>RtcAudioSource.DefaultMicrophoneSampleRate</c> before
        /// constructing <c>MicrophoneSource</c>. iOS keeps the SDK's
        /// 24 kHz default; every other platform mirrors Unity's actual
        /// output rate.
        /// </summary>
        public static int ResolveSampleRate(RuntimePlatform platform, int unityOutputRate)
        {
            return platform == RuntimePlatform.IPhonePlayer ? 24000 : unityOutputRate;
        }
    }
}
