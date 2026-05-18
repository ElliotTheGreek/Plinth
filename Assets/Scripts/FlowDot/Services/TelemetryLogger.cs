using UnityEngine;

namespace FlowDot.VR.Services
{
    /// <summary>
    /// Single logging chokepoint for the FlowDot-VR client.
    ///
    /// Writes every log line through TWO channels in parallel:
    ///
    ///   1. UnityEngine.Debug.Log — tagged "Unity" by Unity in adb logcat,
    ///      visible in editor and on device.
    ///
    ///   2. android.util.Log on Android device — tagged with the literal
    ///      "FlowDotVR" tag. Lets us run `adb logcat -s FlowDotVR:V` on
    ///      Quest and see ONLY our logs, no Unity-internal noise. This is
    ///      important: during the last QA pass we couldn't tell whether our
    ///      Debug.Log calls were reaching device because they get drowned
    ///      in the Unity-tagged firehose.
    ///
    /// Both channels are best-effort — if the JNI call fails we silently
    /// drop the second channel and continue with Debug.Log.
    /// </summary>
    public static class TelemetryLogger
    {
        const string Prefix = "[FlowDotVR]";
        const string AndroidTag = "FlowDotVR";

        public static void Info(string msg)
        {
            Debug.Log($"{Prefix} {msg}");
            AndroidLog("i", msg);
        }
        public static void Info(string scope, string msg)
        {
            Debug.Log($"{Prefix}[{scope}] {msg}");
            AndroidLog("i", $"[{scope}] {msg}");
        }

        public static void Warn(string msg)
        {
            Debug.LogWarning($"{Prefix} {msg}");
            AndroidLog("w", msg);
        }
        public static void Warn(string scope, string msg)
        {
            Debug.LogWarning($"{Prefix}[{scope}] {msg}");
            AndroidLog("w", $"[{scope}] {msg}");
        }

        public static void Error(string msg)
        {
            Debug.LogError($"{Prefix} {msg}");
            AndroidLog("e", msg);
        }
        public static void Error(string scope, string msg)
        {
            Debug.LogError($"{Prefix}[{scope}] {msg}");
            AndroidLog("e", $"[{scope}] {msg}");
        }
        public static void Error(string scope, System.Exception ex)
        {
            string formatted = $"{ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}";
            Debug.LogError($"{Prefix}[{scope}] {formatted}");
            AndroidLog("e", $"[{scope}] {formatted}");
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        // Cache the AndroidJavaClass so we don't pay the JNI lookup on every call.
        // android.util.Log: int v(tag,msg) / d(tag,msg) / i / w / e
        static AndroidJavaClass _androidLogClass;
        static AndroidJavaClass AndroidLogClass
        {
            get
            {
                if (_androidLogClass == null)
                {
                    try { _androidLogClass = new AndroidJavaClass("android.util.Log"); }
                    catch { _androidLogClass = null; }
                }
                return _androidLogClass;
            }
        }

        static void AndroidLog(string level, string msg)
        {
            try
            {
                var cls = AndroidLogClass;
                if (cls == null) return;
                cls.CallStatic<int>(level, AndroidTag, msg ?? string.Empty);
            }
            catch
            {
                // JNI is best-effort; never throw out of a logger.
            }
        }
#else
        static void AndroidLog(string level, string msg) { /* no-op off-device */ }
#endif
    }
}
