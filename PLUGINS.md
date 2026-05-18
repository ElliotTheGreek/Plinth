# Plinth Plugin Contract (v1 draft)

This document is the contract a Plinth plugin signs. Plinth talks to plugins through this contract; the contract is the entire API surface Plinth exposes externally.

This is a v1 *draft*. The contract is frozen at the point Phase 3 of the roadmap ships and the first non-FlowDot plugin is published. Treat anything in this document as subject to refinement until then. Once frozen, breaking changes get a v2 manifest with a deprecation window for v1.

---

## 1. What a Plinth plugin is

A Plinth plugin is one of:

* **An HTTP service** (any language, any host) that responds to a small set of JSON endpoints described below.
* **A local MCP server** (stdio or HTTP) advertising tools that match the Plinth plugin shape.

Plinth never executes plugin code in its own process. Plugins are out-of-process. The only contract is the wire format. This means:

* You can write a plugin in Python, Node, Rust, Go, anything that speaks HTTP.
* Plugins run wherever you want them to: on the headset locally, on a laptop on the same LAN, on a cloud server, behind an MCP gateway.
* No SDK is required. The contract is JSON.

A plugin is identified by a **manifest** (`plugin.json`) hosted at a URL or as a local file path. The user installs a plugin by giving Plinth the manifest URL or path. Plinth fetches the manifest, validates it, opens any required auth flow, and surfaces the plugin's capabilities into the editor UI.

---

## 2. The manifest

A manifest is a JSON document. Required and optional fields:

```json
{
  "manifest_version": 1,
  "id": "com.example.remove-bg",
  "name": "Remove Background",
  "description": "Strips backgrounds from images. Useful before 3D mesh generation.",
  "version": "0.1.0",
  "homepage_url": "https://example.com/plinth-remove-bg",
  "icon_url": "https://example.com/icon-256.png",

  "protocol": "mcp",
  "endpoint": "https://example.com/mcp",

  "auth": {
    "type": "api_key",
    "key_label": "Example API Key",
    "key_help_url": "https://example.com/get-a-key"
  },

  "capabilities": {
    "asset_sources": [
      {
        "id": "remove_bg_then_import",
        "name": "Remove Background and Import",
        "description": "Remove the background from an image, then convert to a flat image plane in the scene.",
        "inputs": { "image_url": { "type": "string", "label": "Image URL", "required": true } },
        "output": "image"
      }
    ],
    "object_tools": [
      {
        "id": "remove_bg_render",
        "name": "Remove Background from Render",
        "description": "Render the selected object, remove its background, replace its texture.",
        "applies_to": ["mesh"],
        "inputs": {},
        "output": "model"
      }
    ],
    "panels": []
  },

  "plinth_min_version": "0.3.0"
}
```

Field-by-field:

| Field | Type | Required | Meaning |
|---|---|---|---|
| `manifest_version` | integer | yes | Always `1` in this version. |
| `id` | string | yes | Reverse-DNS plugin id. Used as the unique key in the registry. |
| `name` | string | yes | Display name shown to the user. Keep under 32 chars. |
| `description` | string | yes | One or two sentences explaining what the plugin does. |
| `version` | string | yes | SemVer. Plinth uses this to track plugin upgrades. |
| `homepage_url` | string | no | Where a user can read more about the plugin. |
| `icon_url` | string | no | PNG, 256x256, square. Falls back to a generated initial-letter tile. |
| `protocol` | string | yes | `"mcp"` or `"http"`. |
| `endpoint` | string | yes | URL of the MCP endpoint or HTTP base path. |
| `auth` | object | yes | Auth descriptor. See §4. |
| `capabilities` | object | yes | At least one of `asset_sources`, `object_tools`, `panels` non-empty. |
| `plinth_min_version` | string | yes | The minimum Plinth version this plugin requires. |

---

## 3. Capabilities

Three categories, all under `capabilities`:

### 3.1 `asset_sources`

A capability that produces something to put **into** the scene. Each entry has:

```json
{
  "id": "text_to_3d",
  "name": "Generate 3D Model from Text",
  "description": "Type a prompt, get a textured 3D model.",
  "inputs": {
    "prompt": {
      "type": "string",
      "label": "Prompt",
      "required": true,
      "max_length": 500
    },
    "style": {
      "type": "enum",
      "label": "Style",
      "options": ["photoreal", "stylized", "low-poly"]
    }
  },
  "output": "model",
  "estimated_duration_seconds": 30
}
```

Plinth renders an input form for each `asset_source` based on the `inputs` schema (see §6). When the user submits the form, Plinth invokes the plugin's tool / endpoint with those inputs and expects an `output` of the declared type.

Allowed output types for `asset_source`:

* `model`: returns `{ model_url: string, preview_url?: string, name?: string }`. URL must point to a GLB. Plinth loads it via glTFast and adds it to the scene.
* `image`: returns `{ image_url: string, width?: int, height?: int, name?: string }`. Plinth creates a flat image-plane scene object showing the image.
* `scene`: returns `{ scene_url: string, name?: string }`. URL must point to a Plinth Scene Format v1 JSON file. Plinth merges its contents into the current scene. (Phase 6+.)

### 3.2 `object_tools`

A capability that takes a **currently-selected** scene object and produces a new version of it. Each entry has:

```json
{
  "id": "remesh_low_poly",
  "name": "Remesh as Low Poly",
  "description": "Reduce the polygon count and bake new UVs.",
  "applies_to": ["mesh"],
  "inputs": {
    "target_polycount": {
      "type": "integer",
      "label": "Target polygons",
      "min": 100,
      "max": 50000,
      "default": 5000
    }
  },
  "output": "model",
  "replace_selected": true
}
```

Allowed `applies_to` values: `"mesh"` (any non-primitive mesh), `"primitive"`, `"image_plane"`, `"any"`.

When the user invokes the tool, Plinth sends the selected object's current GLB representation (Plinth re-exports the object as a GLB on demand) as `input.source_model_url` in addition to the schema inputs. The plugin returns a new model URL.

If `replace_selected` is `true`, the original object is removed and the new one takes its place. If `false`, the new object spawns alongside the original.

### 3.3 `panels`

A capability that displays its own UI inside Plinth. Each entry has:

```json
{
  "id": "agent_chat",
  "name": "Agent Chat",
  "description": "Chat with the FlowDot agent inside Plinth.",
  "panel_type": "wrist_tab",
  "ui": "html"
}
```

`panel_type` is one of `"wrist_tab"` (lives in the wrist menu) or `"spatial"` (spawns as a free-floating spatial panel on demand).

`ui` is one of:

* `"html"`: the plugin returns an HTML string per panel-render call. Plinth displays it inside a sandboxed in-VR webview. (Webview support lands in Phase 5+; v1 plugins should not rely on this.)
* `"native"`: the plugin describes its UI in a small JSON layout language Plinth renders with native UI elements. Lightweight, recommended for v1.

The native UI layout language is documented in `docs/plugin-ui-spec.md` (lands in Phase 3).

---

## 4. Auth

The `auth` object describes how the plugin authenticates. Allowed types:

### 4.1 `none`

```json
{ "type": "none" }
```

No credentials required. Anyone with the plugin manifest can use it. Suitable for public-API CC0 asset sources (Sketchfab CC0 search, etc.) and for local plugins running on the user's own machine.

### 4.2 `api_key`

```json
{
  "type": "api_key",
  "key_label": "fal.ai API Key",
  "key_help_url": "https://fal.ai/dashboard/keys",
  "key_pattern": "^fal-[a-zA-Z0-9-]+$"
}
```

User pastes a key in the plugin's settings panel. Plinth stores it in `Application.persistentDataPath/plugins/<plugin-id>/auth.json` (encrypted in Phase 6+). The key is sent on every plugin call as `Authorization: Plugin <key>` (or whatever the plugin's `auth_header_template` specifies — see §5).

### 4.3 `oauth`

```json
{
  "type": "oauth",
  "authorization_url": "https://example.com/oauth/authorize",
  "token_endpoint": "https://example.com/oauth/token",
  "scopes": ["read", "write"],
  "client_id": "plinth-client",
  "redirect_uri": "http://localhost:7766/auth/callback"
}
```

Plinth opens Meta Browser to the authorization URL, the user signs in, the browser redirects to `http://localhost:7766/auth/callback?code=...` which Plinth captures via a local TCP listener (same pattern as FlowDot-VR's OAuth Codex attach). Token refresh is handled by Plinth.

### 4.4 `browser_poll`

```json
{
  "type": "browser_poll",
  "initiate_url": "https://flowdot.ai/api/cli/auth/initiate",
  "verify_url": "https://flowdot.ai/api/cli/auth/verify/{token}",
  "poll_interval_ms": 2000,
  "timeout_ms": 600000
}
```

Plinth posts to `initiate_url`, opens the returned auth URL in Meta Browser, and polls `verify_url` until it returns a token. Pattern used by FlowDot CLI, FlowDot Native, and FlowDot-VR for the Hub login. The FlowDot Plinth plugin uses this mode.

### 4.5 `custom`

```json
{
  "type": "custom",
  "instructions_url": "https://example.com/plinth-auth-howto"
}
```

The plugin needs an auth mechanism that doesn't fit the above. Plinth shows the user the instructions URL and a free-form "auth blob" text input the plugin can use however it wants. Last resort; avoid if at all possible.

---

## 5. Protocol

### 5.1 MCP plugins (`protocol: "mcp"`)

Plinth opens an MCP client connection to `endpoint`. It calls `tools/list` once at startup and discovers all the plugin's tools. Each tool name must match the corresponding capability id. Plinth calls `tools/call` to invoke a capability, passing the schema-defined inputs as the tool's input arguments.

For panel capabilities Plinth additionally reads MCP resources at well-known URIs (`panel://<panel-id>/render`).

### 5.2 HTTP plugins (`protocol: "http"`)

Plinth makes HTTP requests against `endpoint`. Endpoints derived from the manifest:

* `POST {endpoint}/invoke/asset_source/{id}` body: input form values
* `POST {endpoint}/invoke/object_tool/{id}` body: input form values + `source_model_url`
* `GET {endpoint}/panel/{id}/state` (for native-UI panels)
* `POST {endpoint}/panel/{id}/event` body: event payload

Each invocation may return:

* **Synchronous JSON response**: `{ status: "ok", data: { ... } }` or `{ status: "error", error: "..." }`. Plinth proceeds immediately.
* **Async-queued response**: `{ status: "queued", poll_url: "...", cancel_url: "..." }`. Plinth polls the URL until it returns a synchronous response. Recommended for any operation longer than ~3 seconds.

### 5.3 Auth header injection

The manifest can declare `auth_header_template` if the plugin needs custom header naming:

```json
{
  "auth": {
    "type": "api_key",
    "key_label": "Example API Key",
    "auth_header_template": "Bearer {{key}}"
  }
}
```

Plinth substitutes `{{key}}` (for `api_key` and `browser_poll`) or `{{access_token}}` (for `oauth`) at call time. Default templates: `Plugin {{key}}` for `api_key`, `Bearer {{access_token}}` for `oauth`, `Bearer {{api_token}}` for `browser_poll`.

---

## 6. Input schema language

Each capability declares its `inputs` as a JSON object mapping field name to a small schema:

```json
{
  "prompt": {
    "type": "string",
    "label": "Prompt",
    "description": "What to generate",
    "required": true,
    "default": "",
    "max_length": 500,
    "placeholder": "a red squirrel on a snowboard"
  },
  "polycount": {
    "type": "integer",
    "label": "Target Polygons",
    "min": 100,
    "max": 50000,
    "default": 5000
  },
  "style": {
    "type": "enum",
    "label": "Style",
    "options": ["photoreal", "stylized", "low-poly"],
    "default": "photoreal"
  },
  "use_pbr": {
    "type": "boolean",
    "label": "Generate PBR materials",
    "default": true
  },
  "reference_image": {
    "type": "image_url",
    "label": "Reference image",
    "description": "Drag a scene image-plane onto this slot, or paste a URL."
  }
}
```

Supported field types: `string`, `integer`, `number`, `boolean`, `enum`, `image_url`, `model_url`, `color`, `vector3`.

Plinth renders the form in a spatial panel based on the field types. `image_url` and `model_url` fields can be filled either by dragging a scene object into the field (Plinth captures its URL) or by pasting a URL via the soft keyboard.

---

## 7. Output contract

Every `asset_source` and `object_tool` invocation eventually returns an object whose shape depends on `output`:

```json
// output: "model"
{
  "model_url": "https://cdn.example.com/output.glb",
  "preview_url": "https://cdn.example.com/output-thumb.png",
  "name": "Squirrel on Snowboard",
  "scale_hint": 0.5
}

// output: "image"
{
  "image_url": "https://cdn.example.com/output.png",
  "width": 1024,
  "height": 1024,
  "name": "Squirrel reference"
}

// output: "scene"
{
  "scene_url": "https://cdn.example.com/output.plinth-scene.json",
  "name": "Living Room"
}
```

URLs must be reachable from the user's Quest network. Plinth does not proxy the bytes; the GLB streams direct from the plugin's CDN to glTFast.

`scale_hint`, when present, suggests a uniform scale Plinth applies to the spawned object so it's a reasonable size on first import. Optional. Range 0.001 to 100.0. Defaults to 1.0.

---

## 8. Progress and streaming

Long-running operations (3D mesh gen takes 30+ seconds) should report progress. Two ways:

### 8.1 Polling (works for both HTTP and MCP)

When the initial invocation returns `{ status: "queued", poll_url: "..." }`, Plinth polls. Each poll response can include:

```json
{
  "status": "in_progress",
  "progress": 0.65,
  "message": "Reconstructing mesh...",
  "preview_url": "https://cdn.example.com/progress-thumb.png"
}
```

When the operation completes, the poll returns the synchronous success payload from §7.

### 8.2 Server-sent events (HTTP-only)

If the plugin's invocation endpoint returns `Content-Type: text/event-stream`, Plinth treats it as SSE. Events:

```
event: progress
data: {"progress": 0.4, "message": "Generating image..."}

event: progress
data: {"progress": 0.8, "message": "Reconstructing 3D...", "preview_url": "..."}

event: complete
data: {"model_url": "https://...", "preview_url": "..."}
```

Recommended for plugins that already speak SSE; polling is simpler and the default.

---

## 9. Audit and security

Every plugin call writes one line to `Application.persistentDataPath/plinth-audit.jsonl`:

```json
{"ts":"2026-05-18T22:11:43Z","plugin_id":"com.flowdot.plinth","cap":"asset_source/text_to_3d","input_shape":{"prompt":"string","style":"enum"},"outcome":"ok","duration_ms":31204}
```

Sensitive input values (any string field that came from a `password` or `api_key` input) are recorded only by shape, never by value. The audit file is local to the device, not uploaded anywhere by Plinth itself.

Plugins must:

* Honor reasonable rate limits and back off on 429.
* Not exfiltrate scene content beyond what's needed for the current call.
* Not log API keys or other secrets in their own service logs in plaintext.

Plinth cannot enforce these from the client side, but the registry can de-list plugins reported for violating them.

---

## 10. Worked example: a minimal Remove-Background plugin

The simplest possible Plinth plugin. HTTP-direct, anonymous, one capability.

**Server (Python, ~30 lines):**

```python
from flask import Flask, request, jsonify
import requests, io, rembg, base64

app = Flask(__name__)

@app.get("/plugin.json")
def manifest():
    return jsonify({
        "manifest_version": 1,
        "id": "com.example.remove-bg",
        "name": "Remove Background",
        "description": "Strips backgrounds from images for use in 3D pipelines.",
        "version": "0.1.0",
        "protocol": "http",
        "endpoint": "https://my-plugin.example.com",
        "auth": {"type": "none"},
        "capabilities": {
            "object_tools": [{
                "id": "remove_bg",
                "name": "Remove Background",
                "description": "Strip the background from the selected image-plane.",
                "applies_to": ["image_plane"],
                "inputs": {},
                "output": "image"
            }]
        },
        "plinth_min_version": "0.3.0"
    })

@app.post("/invoke/object_tool/remove_bg")
def remove_bg():
    src = request.json["source_image_url"]
    img = requests.get(src).content
    out = rembg.remove(img)
    # store somewhere (S3 / local /tmp / CDN) and return a URL
    url = upload(out)
    return jsonify({"image_url": url, "width": 1024, "height": 1024})
```

The user installs this plugin by giving Plinth the URL `https://my-plugin.example.com/plugin.json`. Plinth fetches the manifest, sees `auth.type: none`, surfaces "Remove Background" as an object tool on selected image planes, and calls the endpoint when the user invokes it. No SDK was used.

---

## 11. Worked example: the FlowDot plugin

The reference plugin we ship. MCP protocol, browser-poll auth, multiple capabilities.

**Manifest (excerpted):**

```json
{
  "manifest_version": 1,
  "id": "com.flowdot.plinth",
  "name": "FlowDot",
  "description": "Run FlowDot recipes, toolkits, and workflows from inside Plinth.",
  "version": "0.1.0",
  "homepage_url": "https://flowdot.ai/plinth",
  "icon_url": "https://flowdot.ai/icons/flowdot-256.png",
  "protocol": "mcp",
  "endpoint": "https://flowdot.ai/api/mcp/v1",
  "auth": {
    "type": "browser_poll",
    "initiate_url": "https://flowdot.ai/api/cli/auth/initiate",
    "verify_url": "https://flowdot.ai/api/cli/auth/verify/{token}",
    "poll_interval_ms": 2000,
    "timeout_ms": 600000
  },
  "capabilities": {
    "asset_sources": [
      {
        "id": "text_to_3d",
        "name": "Generate 3D Model from Text",
        "description": "Runs the FlowDot text-to-3d recipe (default backend: fal.ai TRELLIS).",
        "inputs": {
          "prompt": { "type": "string", "label": "Prompt", "required": true, "max_length": 500 },
          "recipe_hash": { "type": "string", "label": "Recipe (advanced)", "description": "Override the default recipe.", "required": false }
        },
        "output": "model",
        "estimated_duration_seconds": 35
      },
      {
        "id": "run_my_recipe",
        "name": "Run One of My Recipes",
        "description": "Pick any of your FlowDot recipes that conforms to the model-output contract.",
        "inputs": {
          "recipe_hash": { "type": "string", "label": "Recipe", "required": true }
        },
        "output": "model"
      }
    ],
    "object_tools": [
      {
        "id": "re_texture",
        "name": "Re-Texture",
        "description": "Re-texture the selected mesh via a FlowDot recipe.",
        "applies_to": ["mesh"],
        "inputs": {
          "prompt": { "type": "string", "label": "New texture description", "required": true }
        },
        "output": "model",
        "replace_selected": true
      }
    ],
    "panels": [
      {
        "id": "agent_chat",
        "name": "FlowDot Agent",
        "description": "Chat with your FlowDot agent inside Plinth.",
        "panel_type": "wrist_tab",
        "ui": "native"
      }
    ]
  },
  "plinth_min_version": "0.3.0"
}
```

Lives in its own repo at `inventaplay/plinth-plugin-flowdot`. The MCP endpoint is the existing FlowDot Hub MCP server (`@flowdot.ai/mcp-server`'s hosted variant) with a small Plinth-shaped adapter layer in front so the tool names match `text_to_3d`, `run_my_recipe`, etc.

---

## 12. Plugin registry

The registry is a single JSON file:

```json
{
  "registry_version": 1,
  "updated_at": "2026-05-18T22:00:00Z",
  "plugins": [
    {
      "id": "com.flowdot.plinth",
      "manifest_url": "https://flowdot.ai/plinth/plugin.json",
      "verified": true,
      "categories": ["ai", "official"],
      "stars": 0
    },
    {
      "id": "com.example.remove-bg",
      "manifest_url": "https://my-plugin.example.com/plugin.json",
      "verified": false,
      "categories": ["image"],
      "stars": 0
    }
  ]
}
```

Hosted at `https://registry.plinth.app/registry.json` (or wherever the project site ends up). Plinth fetches it on launch and caches for 24 hours.

To add a plugin to the registry, open a PR against `inventaplay/plinth-registry` adding an entry. The maintainer reviews for:

* Manifest validity (passes schema check).
* No obvious malware or sketchy redirects in the endpoint.
* Plugin actually does what it claims (best-effort review, not formal certification).

Approved plugins land in the next registry update. The `verified` flag is reserved for plugins that have been reviewed in depth and are considered safe by the maintainer; non-verified plugins are still installable but show a "community plugin, install at your own risk" badge.

---

## 13. Versioning

* The manifest format is `manifest_version: 1`. Future versions will get `2`, `3`, etc.
* Plinth supports the current manifest version plus the previous one. So v1-era plugins keep working when Plinth ships v2 of the manifest spec.
* The plugin's `version` field is purely informational for the user; bump it semver-style per release.
* `plinth_min_version` is enforced. If Plinth's runtime version is older, the plugin is shown but disabled with a "needs Plinth v{X}" badge.

---

## 14. Open questions

Pinned for resolution before the v1 freeze (Phase 3 ship):

1. **Should plugins be allowed to fetch from Plinth's persistent storage (read-only)?** Useful for plugins that want to operate on the user's saved scenes, but a privacy surface.
2. **Should the spatial-panel native UI language support arbitrary nested layouts or only flat forms?** Flat forms are easier to render and harder to mis-use; nested layouts unlock richer plugins.
3. **Plugin signing.** Should manifests be required to ship with a signature the registry verifies, similar to Sigstore? Adds complexity, blocks anonymous-but-honest plugins. Probably skip for v1.
4. **Local plugin discovery.** Should Plinth scan a "plugins/" directory in `Application.persistentDataPath` for plugin manifests, like a poor-person's filesystem-based registry? Easy to add, useful for local dev. Likely yes.
5. **Plugin call rate limits enforced by Plinth.** Should Plinth refuse to call a plugin more than N times per minute? Helps protect plugin authors from runaway scenes. Probably yes, configurable per-plugin in the manifest.

Resolutions and updates land in this file as Phase 3 progresses.
