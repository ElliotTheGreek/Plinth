using System;
using System.Threading;
using UnityEditor;
using UnityEngine;

namespace InventaPlay.Editor.MCP
{
    /// <summary>
    /// Keeps the MCP pump responsive when Unity is unfocused, and closes
    /// client sessions cleanly across assembly reloads.
    ///
    /// Why: EditorApplication.update is throttled to ~10 Hz when the editor
    /// doesn't have focus, so queued WS requests sit waiting. Posting a no-op
    /// via EditorApplication.delayCall from a background timer forces a
    /// main-thread pass on the next editor tick, keeping request latency
    /// low regardless of focus state.
    /// </summary>
    [InitializeOnLoad]
    internal static class MCPBackgroundTicker
    {
        private const int TickIntervalMs = 50;
        private static Timer _timer;

        static MCPBackgroundTicker()
        {
            _timer = new Timer(_ => PostNoop(), null, TickIntervalMs, TickIntervalMs);

            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            EditorApplication.quitting += StopTimer;
        }

        private static void PostNoop()
        {
            // delayCall is thread-safe to subscribe to; the actual invocation
            // runs on the main thread the next time the editor ticks. This
            // both nudges the editor to process its event loop and drains
            // any queued requests from MCPSessionManager.
            EditorApplication.delayCall += static () => { };
        }

        private static void OnBeforeAssemblyReload()
        {
            // The app domain is about to be torn down. Proactively close every
            // session so the Node-side client sees a clean close frame and its
            // reconnect loop fires immediately instead of waiting for TCP timeout.
            try
            {
                var sessions = MCPSessionManager.Instance?.Sessions;
                if (sessions != null)
                {
                    foreach (var s in sessions)
                    {
                        try { s.Close(1012, "editor reloading"); } catch { /* ignore */ }
                    }
                }
                MCPSessionManager.Instance?.StopServer();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MCP] beforeAssemblyReload cleanup failed: {ex.Message}");
            }
            StopTimer();
        }

        private static void StopTimer()
        {
            _timer?.Dispose();
            _timer = null;
        }
    }
}
