using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP
{
    /// <summary>
    /// Reverse-RPC client: Unity sends `editor_request` messages on a session
    /// socket and awaits the matching `editor_response`.
    ///
    /// Used by the LLM provider control panel to query/test providers and set
    /// the session-scoped default provider/model.
    /// </summary>
    public static class EditorRpc
    {
        private static readonly ConcurrentDictionary<string, TaskCompletionSource<MCPEditorResponse>> _pending
            = new ConcurrentDictionary<string, TaskCompletionSource<MCPEditorResponse>>();

        /// <summary>
        /// Send a reverse-RPC request and await the matching response.
        /// Returns the raw MCPEditorResponse; callers parse `result` or `error` as needed.
        /// </summary>
        /// <param name="parametersJson">
        /// Pre-serialized JSON string. Callers build it with JsonUtility.ToJson() on
        /// a [Serializable] class — anonymous types don't work with JsonUtility.
        /// Pass "{}" (or null) for empty parameters.
        /// </param>
        public static async Task<MCPEditorResponse> SendAsync(
            MCPSession session,
            string command,
            string parametersJson,
            int timeoutMs = 30000)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            if (string.IsNullOrEmpty(command)) throw new ArgumentException("command required", nameof(command));

            string id = Guid.NewGuid().ToString();
            var request = new MCPEditorRequest
            {
                type = "editor_request",
                id = id,
                command = command,
                parameters = string.IsNullOrEmpty(parametersJson) ? "{}" : parametersJson,
            };

            var tcs = new TaskCompletionSource<MCPEditorResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending[id] = tcs;

            using var cts = new CancellationTokenSource(timeoutMs);
            using var reg = cts.Token.Register(() =>
            {
                if (_pending.TryRemove(id, out var dead))
                {
                    dead.TrySetException(new TimeoutException($"editor_request '{command}' timed out after {timeoutMs}ms"));
                }
            });

            try
            {
                session.Send(JsonUtility.ToJson(request));
            }
            catch (Exception ex)
            {
                _pending.TryRemove(id, out _);
                throw new Exception($"editor_request '{command}' send failed: {ex.Message}");
            }

            return await tcs.Task;
        }

        /// <summary>
        /// Called by MCPSessionBehavior when an editor_response arrives. Routes
        /// to the matching pending TaskCompletionSource.
        /// </summary>
        internal static void HandleEditorResponse(string rawJson)
        {
            MCPEditorResponse resp;
            try
            {
                resp = JsonUtility.FromJson<MCPEditorResponse>(rawJson);
            }
            catch
            {
                return;
            }
            if (resp == null || string.IsNullOrEmpty(resp.id)) return;

            if (_pending.TryRemove(resp.id, out var tcs))
            {
                tcs.TrySetResult(resp);
            }
        }

        /// <summary>
        /// Convenience: execute an RPC and return the deserialized result as T,
        /// or throw with the redacted error message from the server.
        /// </summary>
        public static async Task<T> CallAsync<T>(
            MCPSession session,
            string command,
            string parametersJson,
            int timeoutMs = 30000) where T : class
        {
            var resp = await SendAsync(session, command, parametersJson, timeoutMs);
            if (!resp.success)
            {
                string msg = "unknown error";
                if (!string.IsNullOrEmpty(resp.error))
                {
                    try
                    {
                        var err = JsonUtility.FromJson<MCPError>(resp.error);
                        if (err != null && !string.IsNullOrEmpty(err.message)) msg = err.message;
                    }
                    catch { /* fall through with default msg */ }
                }
                throw new Exception($"{command}: {msg}");
            }
            if (string.IsNullOrEmpty(resp.result)) return null;
            return JsonUtility.FromJson<T>(resp.result);
        }
    }
}
