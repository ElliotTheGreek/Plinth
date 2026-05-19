using UnityEditor;
using UnityEngine;
using InventaPlay.Editor.MCP.Profiling;

namespace InventaPlay.Editor.MCP
{
    /// <summary>
    /// Draws a "Profiler Sessions" foldout inside MCPEditorWindow. Not wired up
    /// here — wire-up step calls `Draw(window)` from the main window's OnGUI.
    /// </summary>
    public static class MCPProfilerSessionsPanel
    {
        private static bool s_expanded = true;

        public static void Draw(EditorWindow window)
        {
            s_expanded = EditorGUILayout.Foldout(s_expanded, "Profiler Sessions", true);
            if (!s_expanded) return;

            var sessions = ProfilerWatcher.AllSessions;
            int count = 0;
            foreach (var s in sessions)
            {
                count++;
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField($"{s.name} ({s.id})", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(s.active ? "Active" : "Stopped");
                EditorGUILayout.LabelField($"Frames: {s.frames.Count}    Events: {s.events.Count}");
                EditorGUILayout.LabelField($"Folder: {s.sessionFolderPath}");
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Reveal in Explorer"))
                {
                    if (!string.IsNullOrEmpty(s.sessionFolderPath))
                        EditorUtility.RevealInFinder(s.sessionFolderPath);
                }
                if (s.active && GUILayout.Button("Stop"))
                {
                    ProfilerWatcher.StopSession(s.id, saveCapture: true);
                }
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
            }
            if (count == 0)
            {
                EditorGUILayout.HelpBox("No profiler watch sessions. Start one via the profiler_watch_start MCP tool.", MessageType.Info);
            }
        }
    }
}
