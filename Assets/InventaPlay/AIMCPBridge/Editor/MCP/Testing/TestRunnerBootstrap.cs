using System;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP.Testing
{
    /// <summary>
    /// Owns the TestRunnerApi instance + ICallbacks registration, re-establishing both
    /// on every domain load so Play Mode reloads don't orphan callbacks. Also drives
    /// timeout enforcement via EditorApplication.update.
    /// </summary>
    [InitializeOnLoad]
    public static class TestRunnerBootstrap
    {
        private const string ActiveRunKey = "MCPBridge.TestRuns.ActiveRunId";
        private const string DeadlineKeyPrefix = "MCPBridge.TestRuns.Deadline.";

        private static TestRunnerApi _api;
        private static TestRunCallbacks _callbacks;

        static TestRunnerBootstrap()
        {
            try
            {
                EnsureApi();
                EditorApplication.update += OnUpdate;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MCP] TestRunnerBootstrap init failed: {ex.Message}");
            }
        }

        public static TestRunnerApi Api
        {
            get { EnsureApi(); return _api; }
        }

        public static TestRunCallbacks Callbacks
        {
            get { EnsureApi(); return _callbacks; }
        }

        public static string ActiveRunId
        {
            get => SessionState.GetString(ActiveRunKey, null);
            private set
            {
                if (string.IsNullOrEmpty(value)) SessionState.EraseString(ActiveRunKey);
                else SessionState.SetString(ActiveRunKey, value);
            }
        }

        public static void SetActiveRun(string runId, float timeoutSeconds)
        {
            ActiveRunId = runId;
            if (!string.IsNullOrEmpty(runId))
            {
                var deadline = TestRunRegistry.NowUnixMs() + (long)(Mathf.Max(1f, timeoutSeconds) * 1000f);
                SessionState.SetString(DeadlineKeyPrefix + runId, deadline.ToString());
            }
        }

        public static void ClearActiveRun()
        {
            var id = ActiveRunId;
            if (!string.IsNullOrEmpty(id))
            {
                SessionState.EraseString(DeadlineKeyPrefix + id);
            }
            ActiveRunId = null;
        }

        private static void EnsureApi()
        {
            if (_api == null)
            {
                _api = ScriptableObject.CreateInstance<TestRunnerApi>();
            }
            if (_callbacks == null)
            {
                _callbacks = new TestRunCallbacks();
            }
            _api.RegisterCallbacks(_callbacks);
        }

        private static void OnUpdate()
        {
            var runId = ActiveRunId;
            if (string.IsNullOrEmpty(runId)) return;

            var deadlineStr = SessionState.GetString(DeadlineKeyPrefix + runId, null);
            if (string.IsNullOrEmpty(deadlineStr)) return;
            if (!long.TryParse(deadlineStr, out var deadlineMs)) return;
            if (TestRunRegistry.NowUnixMs() < deadlineMs) return;

            // Deadline passed — try to cancel; if UTF can't (mid-reload etc.), force exit play mode.
            var run = TestRunRegistry.Get(runId);
            if (run == null || TestRunRegistry.IsTerminal(run.status))
            {
                ClearActiveRun();
                return;
            }

            TestRunRegistry.SetError(runId, "Timed out before test run completed");
            TestRunRegistry.UpdateStatus(runId, "timeout");
            TryCancel(runId);
            ClearActiveRun();
        }

        public static bool TryCancel(string runId)
        {
            try
            {
                EnsureApi();
                // UTF 1.4.x has no public CancelTestRun; try private method via reflection,
                // then fall back to forcing exit from Play Mode. Edit-mode runs that are
                // already executing cannot be interrupted — they just have to finish.
                var cancelMethod = typeof(TestRunnerApi).GetMethod(
                    "CancelTestRun",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (cancelMethod != null)
                {
                    try
                    {
                        var ps = cancelMethod.GetParameters();
                        cancelMethod.Invoke(_api, ps.Length == 0 ? null : new object[ps.Length]);
                        return true;
                    }
                    catch { /* fall through */ }
                }
                if (EditorApplication.isPlaying)
                {
                    EditorApplication.isPlaying = false;
                    return true;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MCP] CancelTestRun failed for {runId}: {ex.Message}");
            }
            return false;
        }
    }
}
