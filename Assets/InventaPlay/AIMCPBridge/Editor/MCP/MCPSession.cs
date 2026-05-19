using System;
using WebSocketSharp;
using WebSocketSharp.Server;

namespace InventaPlay.Editor.MCP
{
    /// <summary>
    /// Represents one connected MCP server client. One MCP server process (e.g. one
    /// Claude Code session) corresponds to exactly one MCPSession.
    /// </summary>
    public class MCPSession
    {
        public string SessionId { get; }
        public string RemoteIp { get; }
        public DateTime ConnectedAt { get; }

        public string ClientName { get; internal set; } = "";
        public int Pid { get; internal set; }
        public string McpServerVersion { get; internal set; } = "";

        public bool Authenticated { get; internal set; }
        public int MessagesHandled { get; internal set; }

        private readonly MCPSessionBehavior _behavior;

        public MCPSession(string sessionId, string remoteIp, MCPSessionBehavior behavior)
        {
            SessionId = sessionId;
            RemoteIp = remoteIp ?? "?";
            ConnectedAt = DateTime.Now;
            _behavior = behavior;
        }

        public void Send(string json)
        {
            _behavior.SendToClient(json);
        }

        public void Close(ushort code = 1000, string reason = "")
        {
            _behavior.CloseFromManager(code, reason);
        }

        public string DisplayName =>
            string.IsNullOrEmpty(ClientName) ? $"client-{SessionId.Substring(0, 6)}" : ClientName;
    }
}
