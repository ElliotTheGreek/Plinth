# Plinth — Roadmap

This is the canonical phased plan. Update it in the same change as any scope decision.

Style:
* Each phase has a clear **goal**, a list of **deliverables**, a defined **exit criterion**, and a rough order of operations.
* Phases are ordered by dependency, not by month. Some phases overlap in practice.
* "Operator step" means a step the maintainer performs manually in the Unity editor or on a host machine. "Bridge step" means a step performed through unity-mcp.
* Time estimates are rough. Treat them as comparative effort, not commitments.

---

## Phase 0 — Strip and rename — DONE 2026-05-19

**Goal:** turn the FlowDot-VR fork into a Plinth project that builds, deploys, and shows a clean empty wrist menu in headset. Nothing functional beyond chrome and inputs.

**Effort:** small, but touches every file with FlowDot in the name or namespace.

**Outcome:** all deliverables landed. Editor bumped to 6000.4.5f1 (Unity 6.4) from 6000.3.9f1 (Unity 6.3) baseline. ~60 FlowDot-specific scripts deleted via the unity-mcp bridge in a single session. Folder + namespace + asmdef bulk-rename via PowerShell sed. 5 new nano-banana icons generated for Build / Scene / Plugins / Settings / More + a plinth.png orb-on-pedestal logo. `Plinth.Runtime.dll` + `Plinth.Tests.dll` compile clean. APK installs and launches on Quest 3 with the Plinth-branded wrist menu rendering correctly.

### Deliverables

1. Player Settings carry Plinth identity: Company `Inventaplay`, Product `Plinth`, Bundle `io.inventaplay.plinth`.
2. Active scene renamed to `Plinth.unity`. Set as scene 0 in Build Settings.
3. Top-level script namespace renamed from `FlowDot` to `Plinth`. Directory tree under `Assets/Scripts/` moves from `FlowDot/` to `Plinth/`.
4. FlowDot-specific scripts deleted: `Services/`, `Agent/`, `OAuth/`, `LiveKit/`, `Tools/`, `Bootstrap/FlowDotBootstrap.cs`, `Config/FlowDotConfig.cs`, `UI/Views/AgentSpatialView.cs`, `UI/Views/CharactersSpatialView.cs`, `UI/Views/CallView.cs`, `UI/Views/PlaceholderSpatialView.cs`, `UI/Widgets/ToolPermissionDialog.cs`.
5. Surviving scripts renamed: `FlowDotPanelController.cs` to `PanelController.cs`, `FlowDotConfig.cs` removed entirely (Plinth has no centralized config in v1), `TelemetryLogger.cs` to `PlinthLogger.cs`, `IFlowDotView.cs` to `IPlinthView.cs`.
6. New stub `PlinthBootstrap.cs` replaces `FlowDotBootstrap.cs`. Owns nothing yet, just exists with the singleton pattern so other components can grab it.
7. Logo asset replaced: `Assets/UI/Logo/flowdot.png` becomes `Assets/UI/Logo/plinth.png`. Wrist menu title shows "Plinth".
8. FlowDot.Tests.asmdef renamed to `Plinth.Tests.asmdef`. FlowDot-specific tests deleted (`AgentCharacterApiTests`, `BubbleRenderTest`, anything CallView-related). Widget tests for `CircleNavButton`, `PillButton`, `PillToggle`, `RowItem` survive.
9. `.gitignore` reviewed for any FlowDot-specific lines, scrubbed.
10. Build APK succeeds and installs on Quest. Wrist menu appears with the new name and logo. Nothing crashes on first run.

### Order of operations

1. Operator step: open Plinth in Unity 6000.3.9f1. Wait for first import (~5 min).
2. Operator step: Player Settings rename per deliverable 1.
3. Operator step: rename scene file. Confirm Build Settings.
4. Bridge step: namespace + directory rename, file by file. Each script edited through `unity_set_component_value` is not in scope here; this is text-level rename + namespace edit. Do it through the file system with Unity closed, then reopen and let Unity refresh `.meta` files. (Closing Unity is the safer path here than trying to do mass renames through the bridge.)
5. Operator step: delete the FlowDot-only script directories listed in deliverable 4. Unity will report compile errors as references break.
6. Bridge step (Unity reopened): fix compile errors by removing references in scene objects and ScriptableObjects. The wrist menu canvas has serialized references to removed view classes; those go to `None`. Phase 1 will add new views to those slots.
7. Operator step: replace the logo asset. Recompile.
8. Build, install, smoke-test. Wrist menu opens, four placeholder circles in the bottom bar, no crashes.

### Exit criterion

A maintainer with no project context can sideload the APK, see "Plinth" on the wrist menu, and find no string `FlowDot` anywhere in the scene hierarchy or runtime logs.

### Risk notes

The bulk-rename has cascade risk. Renaming a script while another script references the old name breaks the project until both sides agree. The safer order is: rename files, fix compile errors, then rename namespaces inside the surviving files. Do not try to do both simultaneously.

---

## Phase 1 — Scene core — IN PROGRESS (started 2026-05-19)

Phase 1 is split into three sub-phases because the cube + edit-mode work has its own demo-able milestones before the scene-graph plumbing starts.

* **Phase 1a — Starter cube + Object/Edit toggle + vertex grab + two-handed scale.** Shipped 2026-05-19.
* **Phase 1b — Edit-mode sub-modes (Vertex / Edge / Face) + hover/grab visual states.** Planned next.
* **Phase 1c — Scene graph + multi-primitive palette + selection + save/load.** Planned after 1b.

**Goal:** Plinth becomes a useful 3D editor with primitives, selection, manipulation, and scene save/load. No file I/O for external models yet, no plugins yet.

**Effort:** moderate.

### What's landed so far (Phase 1a)

The Blender-style starter cube + edit-mode toggle was built ahead of the originally-planned scene-graph-first sequence because it's the most legible "Plinth feels like a modeler" demo and validates the XRI grab plumbing end-to-end.

* **`Assets/Scripts/Plinth/Scene/`** — new namespace `Plinth.VR.Scene` with four files:
  * `PlinthEditMode.cs` — static singleton, `Mode` enum (Object / Edit), `Toggle()`, `ModeChanged` event
  * `PlinthCubeMesh.cs` — procedural 24-vert cube generator + corner→mesh-vert index mapping (each of the 8 corners maps to 3 mesh verts, one per adjacent face)
  * `EditableObject.cs` — runtime cube host: owns the mesh, the root `XRGrabInteractable` (Object mode), and 8 `VertexHandle` children (Edit mode). Switches between the two via `PlinthEditMode.ModeChanged`
  * `VertexHandle.cs` — per-corner grab sphere. Uses `Owner.transform.InverseTransformPoint` to compute mesh-local positions from world (robust to the un-parenting that XRGrabInteractable's `Grab()` does)
* **Two-handed transforms** — `EditableObject` adds `XRGeneralGrabTransformer` with `allowTwoHandedScaling = true`, `allowTwoHandedRotation = FirstHandDirectedTowardsSecondHand`, `thresholdMoveRatioForScale = 0` (no dead zone), `clampScaling = false`. Root `XRGrabInteractable.selectMode = Multiple` so two interactors can grip at once.
* **`Assets/Scripts/Plinth/UI/Views/BuildView.cs`** — new wrist-menu tab. Mode toggle pill flips Object / Edit globally. Reset pill restores the cube's canonical shape.
* **`PlinthBootstrap.SpawnStarterCube()`** — spawns an `EditableObject` at world `(0, 1.0, 0.6)` on `Start`.
* **`PanelController`** — registers `BuildView` alongside `SettingsView`; defaults to `ShowView("build")` so the Build tab is the first thing the user sees.

Plinth.Runtime.dll is 51,712 bytes (up from 13 KB Phase 0 baseline). Compile clean.

### Phase 1b — Edit-mode sub-modes + hover states (planned next)

**Goal:** Blender-style Vertex / Edge / Face sub-modes inside Edit mode. All three handle types react visually to hand proximity (idle / hovered / grabbed). Three input layers feed the same state so each user picks their muscle memory.

**Effort:** moderate. Topology data is cheap; the hover-color helper is small; XRI's hover events do the heavy lifting.

#### Deliverables

1. **`PlinthEditMode.SubMode`** — new enum `{ Vertex, Edge, Face }`. New `SubModeChanged` event. `CycleSubMode()` no-ops when any handle on the active EditableObject is currently grabbed (so users can't half-finish a deformation by switching sub-modes mid-drag).
2. **Topology data on `PlinthCubeMesh`**: `EdgesByCorner` (12 edges, each a 2-corner pair) and `FacesByCorner` (6 faces, each an ordered corner-index list). Future primitives will provide their own arrays via the eventual `IEditableTopology` interface — that lands in 1c.
3. **`HandleVisualState.cs`** — shared component used by all three handle types. Listens to its `XRGrabInteractable`'s `hoverEntered` / `hoverExited` / `selectEntered` / `selectExited` events. Holds three color slots (Idle / Hovered / Grabbed). Writes to the renderer's material on every transition.
4. **`EdgeHandle.cs`** — thin cylinder spanning two corners. Visual length floors at 1 cm so degenerate-collapsed edges remain visible and grabbable. BoxCollider sized to the cylinder's local AABB. On grab, applies the translation delta to both endpoint corners (rigid edge slide).
5. **`FaceHandle.cs`** — procedural N-gon mesh built from the face's corner positions. Translucent material (face idle = olive 25% alpha → hovered 50% → grabbed white 60%). BoxCollider sized to the face polygon's local AABB. On grab, applies the translation delta to all face corners (rigid face slide).
6. **`VertexHandle.cs`** retrofitted to use `HandleVisualState` (idle olive solid → hovered brighter olive → grabbed white).
7. **`EditableObject.cs`** spawns all 26 handles at Awake (8 + 12 + 6). Three group roots (`_vertexHandlesRoot`, `_edgeHandlesRoot`, `_faceHandlesRoot`) toggle visibility on `SubModeChanged`. Whenever any corner moves (from any handle source), the currently-visible handle group repositions itself from the corner data.
8. **`BuildView.cs`** gains a "Sub-mode" segmented row (3 short pills) when `PlinthEditMode.Current == Edit`. Hidden in Object mode.
9. **`SubModeIndicator.cs`** — billboarded chip row parented to the EditableObject, ~10 cm above its bounds, always facing the head camera. Three chips: Vertex / Edge / Face. Active chip olive-filled, others outlined. Tap-to-switch directly. Visible only in Edit mode.
10. **`SubModeInputBinding.cs`** — XRI `InputActionReference` to `<XRController>{LeftHand}/secondaryButton` (Y on left controller). On performed: cycle Vertex → Edge → Face → Vertex. Respects the "grabbed = no-op" rule.

#### Exit criterion

In headset:

1. Enter Edit mode. All 8 vertex spheres appear; the cube mesh is visible behind them.
2. Tap Y on the left controller. Vertex spheres disappear; 12 thin olive cylinders appear along the edges. Sub-mode indicator above the cube shows "Edge" filled.
3. Move your controller near an edge — that one cylinder brightens. Grab it and drag — both endpoint corners follow, the cube mesh skews with them, the bordering faces and vertex positions stay coherent.
4. Tap Y again. Edges disappear, 6 translucent olive face quads appear. Grab one and drag — the face translates, taking all 4 of its corners along.
5. Tap Y once more — returns to Vertex.
6. Same flow works from the wrist menu's Sub-mode row and from the floating indicator's chips.
7. Hover behavior visible on all three types: idle is subtle, hovered is brighter, grabbed is white.

#### Risk notes

* **Face collider precision** — BoxColliders sized to local AABB are loose for non-axis-aligned faces. Cube faces are axis-aligned so it's a non-issue in 1b. When non-cube primitives land in 1c, revisit per-face: use the polygon's actual MeshCollider if the AABB approximation becomes too imprecise.
* **All-handles-cost** — 26 handles per object means 26 XRGrabInteractables per object. Cheap for one cube; can become heavy if 1c adds many objects to one scene. If that happens, pool handles globally rather than per-object.
* **Y-button conflicts** — verify nothing in the MR template's input actions already binds Y on the left controller. If it does, rebind through an InputActionReference rather than the raw path.

### Phase 1c — Scene graph + multi-primitive palette + save/load (planned after 1b)

1. **Scene graph data model** at `Assets/Scripts/Plinth/Scene/`:
   * `SceneObject` (id, name, transform, mesh source descriptor, material descriptor, optional parent id)
   * `SceneGraph` (list of SceneObjects, hierarchy, change events)
   * `EditableObject` adapts to be one kind of `SceneObject` rather than a standalone MonoBehaviour
2. **`IEditableTopology` interface** — each primitive type supplies its own `CornerToMeshIndices`, `EdgesByCorner`, `FacesByCorner`. `PlinthCubeMesh` implements it; new primitives plug in via the same interface.
3. **Full primitive palette** under `Assets/Scripts/Plinth/Scene/Primitives/`:
   * Spawners for Sphere, Cylinder, Plane, Capsule, Torus, Quad
   * Each spawner produces a `SceneObject` whose mesh source descriptor records "primitive: <kind>" rather than embedding the mesh bytes
4. **Selection** via XRI raycast on the collider attached to every spawned object. Tap to select, tap empty space to deselect. Visual selection indicator (simple child wireframe at first; outline shader in Phase 6).
5. **Action toolbar** as a spatial panel that floats near the selected object: Duplicate, Delete, Group, Ungroup, Reset Transform.
6. **Scene serialization**:
   * Save current scene to JSON at `Application.persistentDataPath/scenes/<name>.json`
   * Load scene from JSON. Re-spawn primitives, re-apply transforms, re-create scene graph.
   * Format documented as Plinth Scene Format v1, captured at `docs/scene-format-v1.md`.
7. **BuildView expansion**: list of primitives, tap to spawn. Spawn at 0.5 m in front of the user at table height.
8. **SceneView**: list of all scene objects, select / rename / delete from list. Save / Load scene buttons.

### Exit criterion

A user wearing the headset can:

1. Open the Build tab on the wrist menu.
2. Spawn a cube and a sphere.
3. Grab them, scale them, rotate them. Toggle Edit mode and deform one.
4. Duplicate one of them.
5. Save the scene as "test".
6. Quit the app.
7. Relaunch the app and load "test". The same cube and sphere are back in the same positions, including their deformations.

### Risk notes

Selection indicator implementation is the most likely friction point. Outline shaders are URP-specific and can be expensive on mobile. Start with a simple child-mesh wireframe indicator (cheap, always works), promote to a proper outline shader in Phase 6 if needed.

The XRGrabInteractable `Grab()` method calls `m_Transform.SetParent(null)` to unparent the interactable while held. Any code that reads `transform.localPosition` of a grabbed object is reading **world position**, not local. `VertexHandle.LateUpdate` learned this the hard way; use `Owner.transform.InverseTransformPoint(transform.position)` instead.

### Open device-side issues at the Phase 1a checkpoint

* **Hand tracking does not work on device** despite the XR Origin's `HandSubsystemManager` being active. OpenXR features or the AndroidManifest permission may have regressed during the editor 6.3 → 6.4 bump. Controllers work. Not blocking Phase 1 but on the punch list.

---

## Phase 2 — Mesh I/O

**Goal:** Plinth can import any glTF / GLB model from a URL or local file and treat it as a scene object.

**Effort:** small to moderate. glTFast does the heavy lifting.

### Deliverables

1. **glTFast package** installed via Unity Package Manager (operator step — see DEV_GUIDE §5).
2. **URL load** capability: a panel with a text input. Paste a URL, tap Load, the GLB streams in and parents under the scene root at the configured spawn point. Errors surface to the panel status row, never silent.
3. **Local file load**: Android storage access through `Intent.ACTION_OPEN_DOCUMENT`. Returns a file URI which the loader reads.
4. **Asset library**: persistent list of all imported models with thumbnails (extract from glTF or render to RenderTexture on import). Tap a library entry to spawn another instance.
5. **Save scene as combined GLB**: walk the scene graph, merge meshes, write a single GLB to local storage. Sharing-friendly format.
6. **Asset descriptor** added to `SceneObject`: mesh sources now include "primitive: cube" and "gltf: <local-cache-path>" and "gltf: <url>" variants. Scene format spec updated to v1.1.

### Exit criterion

A user can:

1. Paste a URL to a public GLB (e.g. one of the fal.ai outputs from the prior FlowDot-VR work).
2. Watch it load in 1 to 3 seconds.
3. Manipulate it like any other scene object.
4. Save the scene, quit, reload, and see the GLB still in place.

### Risk notes

Local file picking on Quest historically has rough edges. `ACTION_OPEN_DOCUMENT` works but the file picker UI is the Android stock one, which is jarring inside the headset. Acceptable for Phase 2; consider a custom file browser in Phase 6+.

---

## Phase 3 — Plugin system

**Goal:** Plinth loads plugins from a JSON manifest and surfaces their capabilities into the UI. No specific plugin implemented yet; that lands in Phase 4.

**Effort:** moderate to large.

### Deliverables

1. **Plugin manifest spec** at `PLUGINS.md` (already drafted, evolved here).
2. **PluginRegistry** at `Assets/Scripts/Plinth/Plugins/`:
   * Loads installed plugins from `Application.persistentDataPath/plugins.json`
   * Each plugin entry: id, name, manifest URL or local manifest path, auth state, enabled flag
3. **PluginManifestLoader**: fetches the manifest JSON, validates against the v1 schema, surfaces validation errors.
4. **MCP client**: minimal C# implementation of the Model Context Protocol over HTTP. Supports `tools/list`, `tools/call`, and resource reads. The plugin's MCP endpoint URL comes from its manifest.
5. **HTTP-direct client**: simpler client for plugins that prefer raw HTTP without MCP. The manifest declares which protocol the plugin uses.
6. **Auth handling**:
   * `none` (anonymous plugin)
   * `api_key` (user pastes a key in plugin settings)
   * `oauth` (browser-poll flow, mirrors FlowDot's CLI auth pattern)
   * Plugin-specific auth is keyed under `Application.persistentDataPath/plugins/<plugin-id>/auth.json` (encrypted in Phase 6+)
7. **Capability surfacing**:
   * `asset_source` capabilities appear in the Build tab under a "Plugins" section, one entry per source
   * `object_tool` capabilities appear in a contextual menu when the user selects an object
   * `panel` capabilities each get their own wrist-menu tab
8. **Plugins view** as a new wrist-menu tab: list of installed plugins, install (paste manifest URL), configure (auth + plugin settings), enable / disable.
9. **Audit log**: every plugin call writes to a local JSONL file with timestamp, plugin id, capability, input shape (no sensitive fields), and outcome.

### Exit criterion

A test plugin (a mock server returning a fixed GLB URL) can be installed by manifest URL, its capability appears under the Build tab, tapping the capability shows the plugin's input panel, completing the input fires an HTTP call to the mock server, the returned GLB lands in the scene.

### Risk notes

MCP is a moving spec. Plinth pins to a specific MCP version and updates deliberately. The manifest can advertise compatibility with multiple Plinth protocol versions to keep older plugins running.

The plugin auth UX in VR is non-trivial. The Quest soft keyboard works for short strings (API keys) but is painful for longer text. Browser-poll OAuth (which opens Meta Browser, the user signs in there, the app polls back) is the better UX for OAuth-style auth. Both supported.

---

## Phase 4 — First plugins

**Goal:** ship the FlowDot plugin and one or two "no-account" plugins so the bare app is useful out of the box.

**Effort:** moderate. Each plugin is small once the harness exists.

### Deliverables

1. **FlowDot plugin** in a separate repo `inventaplay/plinth-plugin-flowdot`:
   * Manifest at `https://flowdot.ai/plinth/plugin.json` (or hosted on GitHub Pages until that lives)
   * Auth: browser-poll using `POST /api/cli/auth/initiate` + `GET /api/cli/auth/verify/{token}`. Identical pattern to FlowDot CLI and FlowDot-native.
   * Capabilities exposed:
     * `asset_source: text_to_3d` — runs a configured FlowDot recipe whose output schema matches `{ model_url }`. Default recipe is the FlowDot-hosted `text-to-3d` (which calls the fal.ai toolkit internally).
     * `asset_source: my_recipes` — lists the user's own recipes that conform to the model-output contract, lets them pick one to run.
     * `asset_source: knowledge_base` — search the user's FlowDot knowledge base for 3D-relevant content (URLs to models, asset references).
     * `object_tool: re_texture` — runs a configured FlowDot recipe that takes an existing model URL and returns a re-textured one.
     * `panel: agent_chat` — embeds a small FlowDot agent chat panel for arbitrary queries.
   * Permission-gated tool calls mirror FlowDot Voice / FlowDot CLI (Allow Once / This Session / Always / Always Toolkit / Deny). Permission cache shared with the rest of the FlowDot ecosystem under `@flowdot_tool_permanent_permissions`.
2. **URL paste plugin** built into the core (not technically a plugin, but presented in the same UI for consistency): the asset source documented in Phase 2.
3. **Local file plugin** built into the core: the asset source from Phase 2.
4. **Sketchfab CC0 plugin** (optional, depends on Sketchfab API quotas):
   * No auth needed for CC0 content, anonymous Sketchfab API
   * Capability: `asset_source: sketchfab_cc0` — search by keyword, browse results, tap to import
   * Provides immediate value with zero account setup

### Exit criterion

A user installs Plinth, opens the Build tab, sees "Local file" and "URL paste" and "Sketchfab CC0" already available. After installing the FlowDot plugin and signing in, "Generate 3D" and "Re-texture" appear. The squirrel-on-snowboard demo from earlier work can be reproduced entirely from inside the headset.

### Risk notes

The Sketchfab plugin depends on whether Sketchfab's API still allows anonymous CC0 search. Verify before committing. If not, swap for OpenGameArt or Poly Pizza.

---

## Phase 5 — Public launch

**Goal:** Plinth is publicly available, on SideQuest at minimum, with a project site and a public plugin registry.

**Effort:** moderate but mostly non-code (licensing, packaging, docs, distribution).

### Deliverables

1. **LICENSE** added to repo root. Apache 2.0.
2. **CONTRIBUTING.md** describing how to file issues, scope PRs, and what belongs in core vs in plugins.
3. **CODE_OF_CONDUCT.md** (standard Contributor Covenant 2.1).
4. **Plugin authoring guide** expanded from `PLUGINS.md` into a tutorial: clone the example plugin repo, change a few values, ship it.
5. **Example plugin repo** `inventaplay/plinth-plugin-example`: minimal plugin that returns a single hardcoded GLB. Fork-and-modify template.
6. **GitHub org `inventaplay`** with the core repo and example plugin repos under it.
7. **Project site** at `inventaplay.com/plinth` or `plinth.app`. Built with whatever static-site tool fits (Astro, plain HTML, doesn't matter). Pages: what Plinth is, install, plugin gallery, docs.
8. **Plugin registry** at `registry.plinth.app` or a `registry/` subtree of the project site. JSON file listing curated plugins. PRs to add new plugins reviewed by the maintainer.
9. **SideQuest release**:
   * App listing with screenshots and a 30-second video
   * Signed APK uploaded
   * Maintainer manages the SideQuest page
10. **Trademark check**:
    * USPTO TESS search on "Plinth" (software class) and "Inventaplay"
    * Confirm clean, file applications if appropriate. Budget for a $300 to $500 attorney consultation before either filing.
11. **Domain acquisition**:
    * `plinth.app`, `plinth.dev`, or both (whichever is available and short)
    * Confirm Inventaplay-owned domains (Elliot may already hold inventaplay.com from the sole prop era; verify)

### Exit criterion

A stranger can find Plinth via search, read a clear pitch, see screenshots, install it from SideQuest, and find at least three plugins to try.

### Risk notes

Meta Store (full Horizon Store) is a longer review cycle and is out of scope for Phase 5. App Lab was sunset and merged with the Horizon Store in 2024; SideQuest remains the path of least resistance for an indie OSS release.

---

## Phase 6 — Modeling operations

**Goal:** Plinth becomes a real modeler, not just a primitive arranger. Vertex / edge / face editing, extrude, subdivide, bevel, boolean.

**Effort:** large. This is the phase where the product becomes valuable as a modeler in its own right rather than as a viewer.

### Deliverables

1. **ProBuilder integration** for runtime mesh editing. Unity ProBuilder is editor-only out of the box; the work is exposing its core mesh-ops as runtime calls. Alternative: write the ops from scratch using `MeshOperations` (Unity's geometry library) for the subset Plinth needs. Decision deferred to Phase 6 planning.
2. **Select modes**: object / vertex / edge / face. Modal switch in the action toolbar.
3. **Operations**: Extrude, Bevel, Subdivide, Smooth, Boolean (Union / Subtract / Intersect), Mirror, Flip Normals, Reset Pivot.
4. **Material editing**: color picker spatial panel for selected face / object. Metallic + roughness sliders. Texture-map URL or local file.
5. **Snap to grid** and **snap to vertex/edge/face** of nearby objects.
6. **Measurements**: tape-measure spatial tool that measures distance between two tapped points. Displays length floating between them.
7. **Custom outline shader** replacing the Phase 1 placeholder selection indicator. URP-friendly, mobile-cheap.

### Exit criterion

A user can model a recognizable object (chair, lamp, room shell) using only built-in tools in under an hour. The same scene saved at the end of Phase 6 can be loaded in Phase 1's serialization format with the new mesh data preserved.

### Risk notes

This is where the product gets compared to Gravity Sketch / Shapelab / Kodon directly. The gap there is large and they have several years of polish. The honest positioning for Plinth in Phase 6 is "competent open-source alternative with a plugin ecosystem," not "best-in-class sculptor."

---

## Phase 7 — Cross-headset, multiplayer, polish

**Goal:** the long tail. Items here are unscheduled; pick what's useful when it's useful.

### Deliverables (any or all, in any order)

1. **PCVR via SteamVR through OpenXR**. The OpenXR foundation in Plinth should mostly work on PC headsets already. Test, fix the rough edges, ship a Windows / Linux build channel.
2. **Apple Vision Pro**. visionOS deployment is a non-trivial port (Unity supports it via the PolySpatial package; controls and UI conventions differ). Evaluate after Phase 6.
3. **Multiplayer collaboration**. Two users in one scene over the network. Probably worth using Netcode for GameObjects or a custom WebSocket protocol. Out of scope until there's real demand.
4. **Cloud scene sync** through a Plinth-hosted (or FlowDot-hosted) optional sync service. Privacy-preserving, opt-in.
5. **Plugin marketplace** with paid plugins. Defer until the free plugin ecosystem has critical mass.
6. **Mobile companion app** for browsing scenes / kicking off generation jobs while away from the headset.
7. **Avatar customization** (for multiplayer).
8. **Time-based actions** (animation timeline) — already partially explored by the FlowDot-VR predecessor's UI patterns.
9. **VR-native onboarding tutorial** that walks a first-time user through the core gestures.

---

## Open decisions

Items that need a decision before they can be planned in detail:

1. **License: Apache 2.0 vs MIT.** Recommend Apache 2.0 (patent grant matters for a modeling tool with potentially novel mesh ops). Lock in before Phase 5.
2. **Trademark: file for "Plinth" + "Inventaplay" or stay informal.** Filing is ~$350 USPTO + ~$1k attorney for a clean application. Defer until Phase 5 when there's actual brand value to protect.
3. **Domain: `plinth.app` vs `inventaplay.com/plinth`.** Standalone is cleaner branding; subpath is cheaper. Pick before Phase 5.
4. **Telemetry: hard no, or opt-in?** Recommended: hard no in v1, revisit only if community asks for crash reporting. The "no phone home" story is too valuable to compromise.
5. **Plugin signing / verification.** Should the registry require plugin manifests to be signed by their authors? Adds complexity, blocks anonymous plugins. Probably no for v1; revisit if abuse appears.

---

## Operational notes

* The unity-mcp bridge is the canonical way to make scene + script changes once Unity is open on the Plinth project. Plain text edits are fine for `.md`, `.gitignore`, and other non-Unity files.
* The maintainer owns version control (git). Tooling never commits, pushes, branches, or tags. Suggested commit cadence: one commit per phase deliverable.
* Plinth lives in `E:\FlowdotPlatform\Plinth\` during development. Once it goes public it gets its own GitHub repo under the `inventaplay` org and the local working copy moves to wherever makes sense for the maintainer.
* Each phase's exit criterion is the green-light to start the next phase. Don't skip the smoke test.
