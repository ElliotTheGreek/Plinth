# AI MCP Bridge — Setup Guide

This guide gets you from "just imported the asset" to "Claude is editing my scene" in under five minutes.

## 1. Install Newtonsoft.Json (one-time)

The auto-config feature uses Newtonsoft.Json. If it's not already in your project:

1. **Window > Package Manager**
2. Click **+** > **Add package by name**
3. Enter `com.unity.nuget.newtonsoft-json` and click **Add**

(If your project already had Newtonsoft installed — most Unity 6 projects do — skip this step.)

## 2. Open the bridge window

**Window > InventaPlay > AI MCP Bridge**

You'll see two tabs:
- **Status** — server state, connected clients, live message log
- **Setup** — first-run configuration (this is where you start)

Switch to **Setup**.

## 3. Verify the server binary

Under **Server binary** you should see:

> ✓ Found  
> `C:\...\Assets\InventaPlay\AIMCPBridge\Editor\Server~\unity-mcp-server.exe`  
> Size: 42 MB · Built: ...

If you see a warning instead, you're on macOS or Linux. Download the matching binary from the [GitHub Releases page](https://github.com/inventaplay/unity-mcp-bridge/releases) — the warning panel has a direct link — and place it in the `Editor/Server~/` folder with the name shown in the message (`unity-mcp-server-macos` or `unity-mcp-server-linux`).

## 4. Configure your AI client

Under **AI client configuration**, find the row for your client and click **Configure**.

The button:
1. Reads any existing config at the path shown (e.g. `%APPDATA%\Claude\claude_desktop_config.json`)
2. Saves a timestamped `.bak` backup
3. Adds (or updates) a `unity` entry in `mcpServers`, pointing at the bundled binary
4. Leaves every other MCP server you've configured untouched

Status badges:

| Badge | Meaning |
|---|---|
| **Configured** | Existing entry points at this binary. No action needed. |
| **Configured (different binary)** | An entry exists but points elsewhere. Clicking Configure will prompt before overwriting. |
| **Not configured** | Config file exists, but has no `unity` entry. Safe to click Configure. |
| **Config file not yet present** | We'll create the file on first Configure. |

## 5. Restart your AI client

The MCP config is read once at startup. Quit and relaunch the client.

## 6. Start the bridge server

Switch back to the **Status** tab. The server auto-starts on editor launch by default; if it's stopped, click **Start Server**. The status row should turn green: `Listening — 0 client(s)`.

## 7. Connect from your AI

Open a new chat in your AI client and try:

> "What's in the active Unity scene?"

The client should connect (you'll see the session appear in the **Connected Clients** list), call `unity_get_scene_info` and `unity_get_hierarchy`, and describe what's there.

## Daily use

The Setup tab is a one-time thing. Day-to-day, you only need the **Status** tab — it shows you who's connected, what they're doing, and lets you start/stop/restart the server.

## Troubleshooting

| Issue | Fix |
|---|---|
| Setup tab says "Newtonsoft.Json not found" or you see compile errors mentioning `Newtonsoft` | Install `com.unity.nuget.newtonsoft-json` via Package Manager. |
| AI client says "MCP server failed to start" | Run the binary directly from a terminal — `C:\path\to\unity-mcp-server.exe` — and check the error message. Most often port `9876` is taken. |
| WebSocket port `9876` is in use | **Window > InventaPlay > AI MCP Bridge/Settings**, change the port, then re-run Configure for each client. |
| "Disconnected" in Unity | The bridge must be running (Status tab > Start Server) before the AI client connects. |
| Commands time out | Unity may be compiling scripts or importing assets. Wait for the spinner to clear, then retry. |
| Auth failures | If you enabled `RequireAuthToken` in Settings, the same token must be set in the AI client's MCP `env` block as `AUTH_TOKEN=<token>`. |

## Security notes

- The WebSocket binds to **127.0.0.1 only**. Other machines on your network cannot connect.
- The bundled MCP server runs as a child process of your AI client — same user permissions as your AI client.
- Per-feature toggles (Settings tab) let you disable scene modification, build trigger, or test runner if you want a read-only setup.
