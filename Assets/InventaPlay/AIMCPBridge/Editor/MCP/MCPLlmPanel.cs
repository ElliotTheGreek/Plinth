using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace InventaPlay.Editor.MCP
{
    /// <summary>
    /// LLM provider control panel. Embedded in MCPEditorWindow.
    ///
    /// Talks to the connected MCP server via reverse-RPC (EditorRpc.SendAsync).
    /// Lets the user see which providers are available, list models, run a
    /// connection test, and pick a session-scoped default provider/model.
    /// </summary>
    public class MCPLlmPanel
    {
        // ---------- DTOs (must be [Serializable] for JsonUtility) ----------

        [Serializable] private class ProviderEntry
        {
            public bool available;
            public string defaultModel = "";
        }

        [Serializable] private class CurrentSelection
        {
            public string provider = "";
            public string model = "";
        }

        // JsonUtility can't deserialize a Dictionary, so the wire format below
        // hand-mirrors the five providers as named fields.
        [Serializable] private class StatusResponse
        {
            public CurrentSelection current;
            public ProviderEntry openai;
            public ProviderEntry openrouter;
            public ProviderEntry flowdot;
            public ProviderEntry anthropic;
            public ProviderEntry gemini;
        }

        [Serializable] private class TestResponse
        {
            public bool ok;
            public int latencyMs;
            public string model = "";
            public string message = "";
        }

        [Serializable] private class ListModelsResponse
        {
            public string provider = "";
            public string[] models = Array.Empty<string>();
            public bool cached;
        }

        [Serializable] private class SetDefaultResponse
        {
            public CurrentSelection current;
        }

        [Serializable] private class TestRequest
        {
            public string provider;
            public string model;
        }

        [Serializable] private class ListModelsRequest
        {
            public string provider;
        }

        [Serializable] private class SetDefaultRequest
        {
            public string provider;
            public string model;
        }

        // ---------- Per-row state ----------

        private class Row
        {
            public string Name;            // canonical: openai / openrouter / ...
            public string DisplayName;
            public string EnvVarHint;
            public bool Available;
            public string DefaultModel = "";
            public List<string> Models = new List<string>();
            public int SelectedModelIndex = 0; // 0 == "(default)"
            public bool Loading;
            public string TestResult = "";
            public Color TestColor = Color.gray;
        }

        private static readonly (string Name, string Display, string Env)[] PROVIDERS = new[]
        {
            ("openrouter", "OpenRouter", "OPENROUTER_API_KEY"),
            ("anthropic",  "Anthropic",  "ANTHROPIC_API_KEY"),
            ("openai",     "OpenAI",     "OPENAI_API_KEY"),
            ("gemini",     "Gemini",     "GEMINI_API_KEY"),
            ("flowdot",    "Flowdot",    "FLOWDOT_API_KEY"),
        };

        private readonly Dictionary<string, Row> _rows = new Dictionary<string, Row>();
        private CurrentSelection _current;
        private string _statusMessage = "";
        private bool _refreshing;
        private MCPSession _lastSession;

        public MCPLlmPanel()
        {
            foreach (var p in PROVIDERS)
            {
                _rows[p.Name] = new Row { Name = p.Name, DisplayName = p.Display, EnvVarHint = p.Env };
            }
        }

        public void Draw(MCPSession session)
        {
            if (session != _lastSession)
            {
                _lastSession = session;
                // Reset transient UI state when the user switches sessions.
                foreach (var row in _rows.Values)
                {
                    row.TestResult = "";
                    row.Loading = false;
                }
            }

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            // Header row: refresh + status
            EditorGUILayout.BeginHorizontal();
            GUI.enabled = session != null && session.Authenticated && !_refreshing;
            if (GUILayout.Button(_refreshing ? "Refreshing..." : "Refresh", GUILayout.Width(110)))
            {
                _ = RefreshAsync(session);
            }
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            if (_current != null && !string.IsNullOrEmpty(_current.provider))
            {
                EditorGUILayout.LabelField(
                    $"Default: {_current.provider} / {_current.model}",
                    EditorStyles.miniLabel
                );
            }
            EditorGUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(_statusMessage))
            {
                EditorGUILayout.HelpBox(_statusMessage, MessageType.Info);
            }

            EditorGUILayout.Space(4);

            // Provider rows
            foreach (var p in PROVIDERS)
            {
                DrawRow(session, _rows[p.Name]);
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawRow(MCPSession session, Row row)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            EditorGUILayout.BeginHorizontal();
            var prev = GUI.color;
            GUI.color = row.Available ? Color.green : Color.gray;
            EditorGUILayout.LabelField("●", GUILayout.Width(14));
            GUI.color = prev;

            EditorGUILayout.LabelField(row.DisplayName, EditorStyles.boldLabel, GUILayout.Width(110));

            if (!row.Available)
            {
                EditorGUILayout.LabelField($"set {row.EnvVarHint}", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
                return;
            }

            // Model dropdown
            string[] options;
            if (row.Models.Count == 0)
            {
                options = new[] { $"(default: {row.DefaultModel})" };
            }
            else
            {
                var list = new List<string> { $"(default: {row.DefaultModel})" };
                list.AddRange(row.Models);
                options = list.ToArray();
            }
            row.SelectedModelIndex = EditorGUILayout.Popup(row.SelectedModelIndex, options, GUILayout.MinWidth(180));

            GUI.enabled = session != null && session.Authenticated && !row.Loading;
            if (GUILayout.Button("Use", GUILayout.Width(50)))
            {
                string chosenModel = row.SelectedModelIndex == 0 ? row.DefaultModel : row.Models[row.SelectedModelIndex - 1];
                _ = SetDefaultAsync(session, row.Name, chosenModel);
            }
            if (GUILayout.Button(row.Loading ? "..." : "Test", GUILayout.Width(60)))
            {
                string chosenModel = row.SelectedModelIndex == 0 ? null : row.Models[row.SelectedModelIndex - 1];
                _ = TestProviderAsync(session, row, chosenModel);
            }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(row.TestResult))
            {
                var prevC = GUI.color;
                GUI.color = row.TestColor;
                EditorGUILayout.LabelField(row.TestResult, EditorStyles.miniLabel);
                GUI.color = prevC;
            }

            EditorGUILayout.EndVertical();
        }

        // ---------- RPC fan-out ----------

        private async Task RefreshAsync(MCPSession session)
        {
            if (session == null) return;
            _refreshing = true;
            _statusMessage = "";
            try
            {
                var status = await EditorRpc.CallAsync<StatusResponse>(session, "llm.status", null, 10000);
                if (status == null) { _statusMessage = "no status returned"; return; }
                _current = status.current;

                ApplyEntry("openai",     status.openai);
                ApplyEntry("openrouter", status.openrouter);
                ApplyEntry("flowdot",    status.flowdot);
                ApplyEntry("anthropic",  status.anthropic);
                ApplyEntry("gemini",     status.gemini);

                // Serialize listModels calls. WebSocketSharp's client-side
                // receive loop in Unity can blow up with "exception while
                // receiving" when several 50-200 KB frames arrive back-to-back
                // from parallel fetches; sequential fetches stay well clear.
                foreach (var row in _rows.Values)
                {
                    if (row.Available) await LoadModelsAsync(session, row);
                }
            }
            catch (Exception ex)
            {
                _statusMessage = ex.Message;
            }
            finally
            {
                _refreshing = false;
                EditorApplication.delayCall += () => EditorWindow.GetWindow<MCPEditorWindow>(false, null, false)?.Repaint();
            }
        }

        private void ApplyEntry(string name, ProviderEntry e)
        {
            if (!_rows.TryGetValue(name, out var row)) return;
            row.Available = e?.available ?? false;
            row.DefaultModel = e?.defaultModel ?? "";
            // Don't blow away the user's current dropdown selection if it's still valid.
            if (row.SelectedModelIndex < 0 || row.SelectedModelIndex > row.Models.Count) row.SelectedModelIndex = 0;
        }

        private async Task LoadModelsAsync(MCPSession session, Row row)
        {
            try
            {
                var req = new ListModelsRequest { provider = row.Name };
                var resp = await EditorRpc.CallAsync<ListModelsResponse>(
                    session, "llm.listModels", JsonUtility.ToJson(req), 20000);
                if (resp != null && resp.models != null)
                {
                    row.Models = resp.models.ToList();
                }
            }
            catch (Exception ex)
            {
                row.TestResult = $"models: {ex.Message}";
                row.TestColor = new Color(1f, 0.6f, 0.4f);
            }
        }

        private async Task TestProviderAsync(MCPSession session, Row row, string model)
        {
            row.Loading = true;
            row.TestResult = "";
            try
            {
                var req = new TestRequest { provider = row.Name, model = model ?? "" };
                var resp = await EditorRpc.CallAsync<TestResponse>(
                    session, "llm.test", JsonUtility.ToJson(req), 30000);
                if (resp == null)
                {
                    row.TestResult = "no response";
                    row.TestColor = Color.red;
                }
                else if (resp.ok)
                {
                    row.TestResult = $"✓ {resp.latencyMs}ms · {resp.model}";
                    row.TestColor = Color.green;
                }
                else
                {
                    row.TestResult = $"✗ {Truncate(resp.message, 200)}";
                    row.TestColor = Color.red;
                }
            }
            catch (Exception ex)
            {
                row.TestResult = $"✗ {Truncate(ex.Message, 200)}";
                row.TestColor = Color.red;
            }
            finally
            {
                row.Loading = false;
                EditorApplication.delayCall += () => EditorWindow.GetWindow<MCPEditorWindow>(false, null, false)?.Repaint();
            }
        }

        private async Task SetDefaultAsync(MCPSession session, string provider, string model)
        {
            try
            {
                var req = new SetDefaultRequest { provider = provider, model = model ?? "" };
                var resp = await EditorRpc.CallAsync<SetDefaultResponse>(
                    session, "llm.setDefault", JsonUtility.ToJson(req), 10000);
                if (resp?.current != null)
                {
                    _current = resp.current;
                    _statusMessage = $"Default set: {_current.provider} / {_current.model}";
                }
            }
            catch (Exception ex)
            {
                _statusMessage = $"setDefault failed: {ex.Message}";
            }
            finally
            {
                EditorApplication.delayCall += () => EditorWindow.GetWindow<MCPEditorWindow>(false, null, false)?.Repaint();
            }
        }

        private static string Truncate(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            return s.Length <= max ? s : s.Substring(0, max) + "…";
        }
    }
}
