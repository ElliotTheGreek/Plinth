using System;
using UnityEngine;
using WebSocketSharp;
using WebSocketSharp.Server;
using InventaPlay.MCP;

namespace InventaPlay.Editor.MCP
{
    /// <summary>
    /// Per-connection WebSocketBehavior. WebSocketSharp instantiates one per client.
    /// All callbacks fire on worker threads — we do NOT touch Unity APIs here.
    /// Messages are handed off to MCPSessionManager which drains on the main thread.
    /// </summary>
    public class MCPSessionBehavior : WebSocketBehavior
    {
        private MCPSession _session;

        protected override void OnOpen()
        {
            string remoteIp = Context?.UserEndPoint?.Address?.ToString() ?? "?";
            _session = new MCPSession(ID, remoteIp, this);
            MCPSessionManager.RegisterSession(_session);
        }

        protected override void OnMessage(MessageEventArgs e)
        {
            // Hard outer try/catch: WebSocketSharp's receive loop rethrows any
            // unhandled exception from OnMessage as "An exception has occurred
            // while receiving" and kills the session with code 1006.
            try
            {
                if (_session == null) return;

                string data = e.Data;
                if (string.IsNullOrEmpty(data)) return;

                // Before auth: only accept auth messages.
                if (!_session.Authenticated)
                {
                    HandleAuth(data);
                    return;
                }

                // Reverse-RPC: responses to editor-initiated requests.
                if (data.Contains("\"type\":\"editor_response\""))
                {
                    EditorRpc.HandleEditorResponse(data);
                    return;
                }

                // Forward-direction request from the MCP server.
                MCPRequest request;
                try
                {
                    request = JsonUtility.FromJson<MCPRequest>(data);
                }
                catch
                {
                    return;
                }

                if (request == null || string.IsNullOrEmpty(request.command))
                {
                    return;
                }

                _session.MessagesHandled++;
                MCPSessionManager.EnqueueRequest(_session, request);
            }
            catch (Exception ex)
            {
                MCPSessionManager.ReportBackgroundError(
                    $"OnMessage exception on session {ID}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        protected override void OnClose(CloseEventArgs e)
        {
            if (_session != null)
            {
                MCPSessionManager.ReportBackgroundError(
                    $"Session {_session.DisplayName} closed: code={e.Code} reason=\"{e.Reason}\" wasClean={e.WasClean}");
                MCPSessionManager.UnregisterSession(_session);
                _session = null;
            }
        }

        protected override void OnError(ErrorEventArgs e)
        {
            // Worker thread — avoid Debug.LogError directly; UnityEngine.Debug
            // is thread-safe enough for logging but cleaner to delegate.
            MCPSessionManager.ReportBackgroundError($"WebSocket error on session {ID}: {e.Message}");
        }

        internal void SendToClient(string json)
        {
            try
            {
                if (State == WebSocketState.Open)
                {
                    Send(json);
                }
            }
            catch (Exception ex)
            {
                MCPSessionManager.ReportBackgroundError($"Send failed on session {ID}: {ex.Message}");
            }
        }

        internal void CloseFromManager(ushort code, string reason)
        {
            try
            {
                if (Context?.WebSocket != null && Context.WebSocket.ReadyState == WebSocketState.Open)
                {
                    Context.WebSocket.Close(code, reason);
                }
            }
            catch
            {
                /* ignore */
            }
        }

        private void HandleAuth(string data)
        {
            MCPAuthMessage auth = null;
            try
            {
                auth = JsonUtility.FromJson<MCPAuthMessage>(data);
            }
            catch
            {
                /* fall through to fail below */
            }

            if (auth == null || auth.type != "auth")
            {
                SendAuthFailed("Expected auth message");
                CloseFromManager(4001, "auth required");
                return;
            }

            var result = MCPSessionManager.ValidateAuth(_session, auth);
            if (!result.ok)
            {
                SendAuthFailed(result.reason);
                CloseFromManager(4002, "auth failed");
                return;
            }

            _session.ClientName = auth.clientName ?? "";
            _session.Pid = auth.pid;
            _session.McpServerVersion = auth.mcpServerVersion ?? "";
            _session.Authenticated = true;

            MCPSessionManager.NotifyAuthenticated(_session);

            var reply = new MCPAuthResponse
            {
                type = "auth_success",
                editorVersion = MCPSessionManager.EditorVersionCached,
                projectName = MCPSessionManager.ProjectNameCached,
            };
            SendToClient(JsonUtility.ToJson(reply));
        }

        private void SendAuthFailed(string reason)
        {
            var reply = new MCPAuthResponse
            {
                type = "auth_failed",
                message = reason ?? "unauthenticated",
            };
            SendToClient(JsonUtility.ToJson(reply));
        }
    }
}
