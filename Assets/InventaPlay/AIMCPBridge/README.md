# AI MCP Bridge for Unity

Connect AI assistants — **Claude Code, Cursor, Claude Desktop**, and any other Model Context Protocol (MCP) client — directly to your Unity 6 Editor.

90+ tools give your AI agent full read/write access to the editor: hierarchy, components, animator state machines, materials, particle systems, profiler, builds, and tests. No prompting workarounds, no copy-paste loops.

## What's included

| Component | What it does |
|---|---|
| **Editor package** (this folder) | Hosts a localhost WebSocket inside the Unity Editor, listens for MCP clients, executes 90+ commands on Unity's main thread. |
| **MCP server** (`Editor/Server~/unity-mcp-server.exe`) | Standalone Windows binary. Speaks MCP over stdio to your AI client, relays to the Unity bridge. No Node.js install required. |
| **Setup window** | One-click registration into Claude Desktop, Claude Code, and Cursor — auto-writes the MCP config. |

## Quick start

1. **Open the AI MCP Bridge window** — `Window > InventaPlay > AI MCP Bridge`
2. **Switch to the Setup tab** — verify the bundled server binary is found.
3. **Click "Configure"** next to your AI client of choice. A backup of any existing config is saved alongside.
4. **Restart your AI client** so it picks up the new MCP server.
5. **Open a new chat in Claude Code / Cursor / Claude Desktop** and ask it to inspect or modify your Unity scene.

Your AI agent now has full editor control.

## Requirements

- Unity **6 (6000.0+)**
- **Newtonsoft.Json** (`com.unity.nuget.newtonsoft-json` 3.x) — required for the auto-config feature. Install via **Window > Package Manager > +/Add package by name** if it isn't already present in your project.
- An MCP-compatible AI client: Claude Code, Cursor, Claude Desktop, or any other.

## Platforms

The bundled server binary is for **Windows x64**. For macOS or Linux editors, download the matching binary from the project's GitHub Releases page (linked from the Setup tab) and the bridge will detect it automatically.

## Documentation

- `Documentation~/SetupGuide.md` — full setup walkthrough with screenshots
- `Documentation~/ToolReference.md` — every MCP tool, grouped by category
- `CHANGELOG.md` — version history

## Support

elliotmousseau.com · Asset Store support tickets are answered within 2 business days.

## License

See `LICENSE.md`. Standard Unity Asset Store EULA applies.
