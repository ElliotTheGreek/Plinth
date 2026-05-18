using System;
using System.IO;
using System.Threading;
using UnityEngine;
using FlowDot.VR.Services;

namespace FlowDot.VR.LiveKit
{
    /// <summary>
    /// Background-thread memory poller. Logs VmRSS / VmSize / VmSwap from
    /// <c>/proc/self/status</c> every 250 ms via Android's logcat — INDEPENDENT
    /// of Unity's main thread, so we still get readings while
    /// <see cref="MonoBehaviour.Update"/> is frozen on a layout pass, GC,
    /// SDK lock, or pre-pause OS signal.
    ///
    /// Why this exists: <see cref="UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong"/>
    /// (used by <c>CallView.Update</c>'s <c>mem-pressure</c> log) misses
    /// FFI plugin mallocs (LiveKit Rust side) and GPU compositor allocations
    /// — the exact territory where Quest 3 reports 5+ GB right before
    /// lowmemorykiller SIGKILL even when our breadcrumb says 212 MB.
    /// <c>/proc/self/status</c> is the kernel's view: includes everything
    /// the lowmemorykiller sees.
    ///
    /// Two readings the trace will give us:
    /// <list type="bullet">
    /// <item>Time-resolved VmRSS — pinpoints the second growth begins, even if
    /// the main thread is frozen.</item>
    /// <item>VmSwap — distinguishes "process really allocated" from "kernel
    /// pushed pages out under memory pressure".</item>
    /// </list>
    ///
    /// Also subscribes (on the main thread) to <see cref="Application.lowMemory"/>
    /// as a backstop disconnect — this is Unity's hook for OS memory pressure
    /// signals and can fire even when our component's Unity messages can't.
    /// </summary>
    public sealed class MemoryWatchdog : MonoBehaviour
    {
        public event Action OnLowMemory;

        Thread _pollThread;
        volatile bool _running;
        long _startTicks;
        const int IntervalMs = 250;
        // Cached on main thread (Unity API) so the background thread can
        // write its file without touching any Unity API. Background-thread
        // Unity calls — including UnityEngine.Debug.Log and
        // AndroidJavaClass — were silently failing, leaving no output in
        // logcat at all. Plain System.IO.File works from any thread.
        string _logFilePath;

        public static MemoryWatchdog AttachTo(GameObject host)
        {
            if (host == null) return null;
            var existing = host.GetComponent<MemoryWatchdog>();
            return existing != null ? existing : host.AddComponent<MemoryWatchdog>();
        }

        public void StartPolling()
        {
            if (_running) return;
            // Resolve the per-app writable path on the MAIN thread, before the
            // background thread starts. Application.persistentDataPath is a
            // Unity API and would throw if called from the background thread.
            try
            {
                string root = Application.persistentDataPath;
                if (!string.IsNullOrEmpty(root))
                {
                    string ts = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
                    _logFilePath = System.IO.Path.Combine(root, $"memwatch-{ts}.log");
                }
            }
            catch (Exception ex) { TelemetryLogger.Warn("MemWatch", $"persistentDataPath resolve failed: {ex.Message}"); }
            _running = true;
            _startTicks = DateTime.UtcNow.Ticks;
            _pollThread = new Thread(PollLoop) { IsBackground = true, Name = "FlowDotMemWatch" };
            _pollThread.Start();
            try { Application.lowMemory += HandleLowMemory; }
            catch (Exception ex) { TelemetryLogger.Warn("MemWatch", $"lowMemory subscribe failed: {ex.Message}"); }
            TelemetryLogger.Info("MemWatch", $"started interval={IntervalMs}ms file={_logFilePath ?? "(unavailable)"}");
        }

        public void StopPolling()
        {
            if (!_running) return;
            _running = false;
            try { Application.lowMemory -= HandleLowMemory; }
            catch (Exception ex) { TelemetryLogger.Warn("MemWatch", $"lowMemory unsubscribe failed: {ex.Message}"); }
            try
            {
                // Don't Join — main thread might be in a teardown flow itself.
                // Setting _running=false guarantees the loop exits within IntervalMs.
                _pollThread = null;
            }
            catch { }
            TelemetryLogger.Info("MemWatch", "stopped");
        }

        void OnDestroy() => StopPolling();

        void HandleLowMemory()
        {
            // Fires on Unity's main thread. The actual disconnect runs from the
            // OnLowMemory subscriber so the binding can release the room cleanly.
            TelemetryLogger.Info("MemWatch", "Application.lowMemory fired — invoking subscribers");
            try { OnLowMemory?.Invoke(); }
            catch (Exception ex) { TelemetryLogger.Warn("MemWatch", $"OnLowMemory handler threw: {ex.Message}"); }
        }

        void PollLoop()
        {
            // Open the log file ONCE on this thread (FileStream is thread-safe
            // for sequential use on a single thread) and use a StreamWriter
            // with autoFlush so each line lands on disk immediately — even
            // if Unity's main thread is frozen and SIGKILL is imminent.
            System.IO.StreamWriter writer = null;
            if (!string.IsNullOrEmpty(_logFilePath))
            {
                try
                {
                    var stream = new System.IO.FileStream(
                        _logFilePath,
                        System.IO.FileMode.Create,
                        System.IO.FileAccess.Write,
                        System.IO.FileShare.Read);
                    writer = new System.IO.StreamWriter(stream) { AutoFlush = true };
                    writer.WriteLine($"# MemoryWatchdog started at {DateTime.UtcNow:O}");
                }
                catch (Exception ex)
                {
                    // Fall back to stdout — at least visible if Unity attaches
                    // a logcat console for managed stdout.
                    Console.Error.WriteLine($"[MemWatch] open log file failed: {ex.GetType().Name}: {ex.Message}");
                    writer = null;
                }
            }

            try
            {
                while (_running)
                {
                    try
                    {
                        long t = (DateTime.UtcNow.Ticks - _startTicks) / 10000L;  // ms
                        long vmRssKb = 0, vmSizeKb = 0, vmSwapKb = 0;
                        bool ok = TryReadProcStatus(out vmRssKb, out vmSizeKb, out vmSwapKb);
                        string line = ok
                            ? $"t={t}ms VmRSS={vmRssKb}KB VmSize={vmSizeKb}KB VmSwap={vmSwapKb}KB"
                            : $"t={t}ms proc/self/status unavailable";
                        if (writer != null) writer.WriteLine(line);
                        else Console.WriteLine(line);
                    }
                    catch (Exception ex)
                    {
                        // Direct file write — avoid recursing through anything
                        // that might also throw.
                        try { writer?.WriteLine($"poll error: {ex.GetType().Name}: {ex.Message}"); }
                        catch { /* nothing more we can do */ }
                    }

                    // Sleep in short slices so StopPolling responds quickly.
                    int slept = 0;
                    while (_running && slept < IntervalMs)
                    {
                        Thread.Sleep(20);
                        slept += 20;
                    }
                }
            }
            finally
            {
                try { writer?.WriteLine($"# MemoryWatchdog stopped at {DateTime.UtcNow:O}"); writer?.Dispose(); }
                catch { /* ignored */ }
            }
        }

        // Parses Linux /proc/self/status. Each line is "Key:\tValue". Memory
        // lines look like "VmRSS:    247424 kB". On non-Linux platforms the
        // file doesn't exist and we return false.
        static bool TryReadProcStatus(out long vmRssKb, out long vmSizeKb, out long vmSwapKb)
        {
            vmRssKb = vmSizeKb = vmSwapKb = 0;
#if UNITY_ANDROID || UNITY_STANDALONE_LINUX || UNITY_EDITOR_LINUX
            const string path = "/proc/self/status";
            if (!File.Exists(path)) return false;
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream);
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.StartsWith("VmRSS:")) vmRssKb = ParseKB(line);
                    else if (line.StartsWith("VmSize:")) vmSizeKb = ParseKB(line);
                    else if (line.StartsWith("VmSwap:")) vmSwapKb = ParseKB(line);
                    if (vmRssKb > 0 && vmSizeKb > 0 && vmSwapKb > 0) break;
                }
                return vmRssKb > 0 || vmSizeKb > 0;
            }
            catch
            {
                return false;
            }
#else
            return false;
#endif
        }

        static long ParseKB(string line)
        {
            // "VmRSS:    247424 kB" — split on whitespace, take the numeric token.
            var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return 0;
            return long.TryParse(parts[1], out long v) ? v : 0;
        }

        // Android's android.util.Log is thread-safe and writes directly to
        // logcat without going through Unity's main thread. Falls back to
        // UnityEngine.Debug.Log which is also documented as thread-safe but
        // routes through a queue.
        static void LogToAndroid(string line)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var logCls = new AndroidJavaClass("android.util.Log");
                logCls.CallStatic<int>("i", "FlowDotVR", line);
                return;
            }
            catch { /* fall through to Unity logger below */ }
#endif
            // UnityEngine.Debug.Log is documented as thread-safe; on Editor /
            // Standalone it's the right path.
            UnityEngine.Debug.Log(line);
        }
    }
}
