# Plinth — Developer Guide

The single source of truth for working on Plinth. Read this first. When it drifts from the code, update it in the same commit as the change.

Sibling docs:
* `README.md` — public-facing intro, status, license
* `ROADMAP.md` — phased plan
* `PLUGINS.md` — plugin contract spec for plugin authors

## 1. What Plinth is right now (May 2026)

Plinth was forked from `E:\FlowdotPlatform\FlowDot-VR` on 2026-05-18 and stripped clean on 2026-05-19. The fork retains FlowDot-VR's UI chrome (wrist hand-menu, draggable spatial panels, soft keyboard bridge, XRI ray + poke input) and discards the FlowDot-specific service graph (auth, OAuth, agent runtime, LiveKit calling, characters).

**Phase 0 strip is complete.** All FlowDot-named scripts, icons, scenes, namespaces, and asmdefs have been renamed or removed. The project compiles clean as `Plinth.Runtime.dll` + `Plinth.Tests.dll` under namespace `Plinth.VR.*`. The active scene is `Assets/Scenes/PlinthMR.unity`. Player Settings carry `Inventaplay` / `Plinth` / `io.inventaplay.plinth`.

**Phase 1 is in progress.** A starter cube auto-spawns on launch at world position (0, 1.0, 0.6). The wrist menu opens to the Build tab, where a Mode pill toggles between Object mode (grab the whole cube, two-handed scale + rotate via XRGeneralGrabTransformer) and Edit mode (eight vertex handles on the corners; grab one to deform the mesh in real time). Reset pill restores the cube to a unit shape. Single-object only; the full scene-graph / multi-primitive / save-load work is the rest of Phase 1.

Current architecture:

* Scene `PlinthMR.unity` with an XR Origin (controllers + hand tracking subsystem), the wrist menu canvas, and a `Plinth` root GameObject hosting `PlinthBootstrap`.
* `PlinthBootstrap` (singleton) spawns the starter cube on `Start()`. Phase 1 rest will swap this hardcoded spawn for a `SceneGraph` + persisted scene load.
* `PanelController` runs the wrist menu — five nav circles (Settings, Build, Scene, Plugins, More), title row with the Plinth logo and active-view text. Currently registers `SettingsView` and `BuildView`. Scene / Plugins / More log "view not registered yet" with a phase hint when tapped.
* `EditableObject` is the cube's runtime host. Owns the procedural mesh (24-vert flat-shaded cube), the root `XRGrabInteractable` for Object mode, and 8 `VertexHandle` spheres for Edit mode. Subscribes to `PlinthEditMode.ModeChanged` to flip between the two modes.
* `PlinthEditMode` is a static singleton with a `Mode` enum (Object / Edit) and a `ModeChanged` event.
* Built-in primitives and glTF / GLB loading are handled in the core. Everything else (AI, asset stores, mesh ops) will be delegated to plugins from Phase 3 onward.

## 2. Hard rules

These come from project hygiene and lessons inherited from FlowDot-VR. Break one, the build is wrong.

1. **Plinth is plugin-agnostic.** The Plinth core does not import any FlowDot, fal.ai, Replicate, Sketchfab, or any other vendor type. Vendor integration happens entirely inside plugins. If you find yourself adding `if (provider == "flowdot")` in core code, stop and reshape it.
2. **The plugin protocol is the only API surface.** New capabilities ship as plugins, not as core features. The exception is the small set of universally-needed primitives (cube, sphere, etc.) and glTF I/O.
3. **No git operations from any automation.** The maintainer owns version control. Tooling does not commit, push, branch, or tag.
4. **No hardcoded URLs or credentials anywhere in the core.** Plugins handle their own auth. The core never reaches out to the internet on its own.
5. **All scripted project changes go through the unity-mcp bridge.** No direct hand-edits to `Packages/manifest.json` with guessed versions, no scoped-registry guesses, no `ProjectSettings/*.asset` text edits. Scene and script edits also go through the bridge to keep `.meta` files coherent.
6. **No fallbacks that hide errors.** Errors surface to the in-headset status line and to logs. Silent fallback to "default behavior" masks real bugs.
7. **No telemetry, no analytics, no auto-update.** Plinth does not phone home. The user installs plugins consciously; those plugins may call the network, but Plinth itself does not.
8. **Privacy story is the brand.** "Your VR doesn't phone home unless you install a plugin that does." Don't undermine it.

## 3. Top-level structure (current as of 2026-05-19)

```
Plinth/
├── Assets/
│   ├── Scenes/
│   │   ├── SampleScene.unity            Original Meta MR Template scene (untouched, reference)
│   │   └── PlinthMR.unity               THE scene we ship
│   ├── Scripts/Plinth/                  All Plinth code, namespace Plinth.VR.*
│   │   ├── Plinth.Runtime.asmdef        Assembly definition (Plinth.VR root namespace)
│   │   ├── Bootstrap/
│   │   │   └── PlinthBootstrap.cs       Singleton; spawns the starter cube on Start
│   │   ├── Scene/
│   │   │   ├── PlinthEditMode.cs        Static singleton: Object / Edit mode + ModeChanged event
│   │   │   ├── PlinthCubeMesh.cs        Procedural 24-vert cube + corner→mesh-vert index mapping
│   │   │   ├── EditableObject.cs        Runtime cube host: mesh + root grab + 8 VertexHandles
│   │   │   └── VertexHandle.cs          One grabbable sphere per corner (Edit mode)
│   │   ├── Services/
│   │   │   ├── PlinthLogger.cs          Dual-channel logger (Debug.Log + android.util.Log tag "Plinth")
│   │   │   ├── SecureStorage.cs         PlayerPrefs-backed storage (carryover, used by plugins later)
│   │   │   └── UnityWebRequestExtensions.cs  Task-based async over UnityWebRequest
│   │   └── UI/
│   │       ├── PanelController.cs       Wrist menu controller (5 nav circles, view registration)
│   │       ├── IPlinthView.cs           Interface: Mount / Refresh / SetVisible / Recall / OnFocusChanged
│   │       ├── SpatialPanel.cs          Draggable spatial-panel factory (carryover)
│   │       ├── UiTokens.cs              Design system (colors, sizes)
│   │       ├── RoundedSpriteFactory.cs  Procedural rounded sprites at runtime
│   │       ├── VrSoftKeyboardBridge.cs  TouchScreenKeyboard ↔ TMP_InputField glue
│   │       ├── Icons/                   IconImage + MinimalIconLibrary (icon-by-name lookup)
│   │       ├── Widgets/                 CircleNavButton, PillButton, PillToggle, RowItem
│   │       └── Views/
│   │           ├── SettingsView.cs      Phase 0 shell — passthrough toggle + placeholder text
│   │           └── BuildView.cs         Phase 1 — Mode toggle pill + Reset cube pill
│   ├── Plugins/Android/
│   │   └── AndroidManifest.xml          oculus.software.overlay_keyboard + RECORD_AUDIO
│   ├── Editor/Tests/
│   │   ├── Plinth.Tests.asmdef          EditMode test assembly
│   │   └── WidgetTests.cs               Widget coverage (CircleNavButton, PillButton, PillToggle, RowItem)
│   ├── UI/Icons/                        Build.png, Scene.png, Plugins.png, Settings.png, More.png
│   ├── UI/Logo/                         plinth.png (orb-on-pedestal mark)
│   ├── XR/, XRI/, Settings/             Unity-managed, keep
│   └── MRTemplateAssets/                Original MR template assets (untouched)
├── Packages/manifest.json               No scoped registries; UnityMCPBridge file: ref
├── ProjectSettings/                     Inventaplay / Plinth / io.inventaplay.plinth
├── README.md
├── DEV_GUIDE.md (this file)
├── ROADMAP.md
└── PLUGINS.md
```

`Library/`, `Temp/`, `Logs/`, `UserSettings/`, `android/`, IL2CPP backup folders, and Burst debug folders are .gitignored (regenerated on next open).

## 4. Prerequisites

| Tool | Version | Notes |
|---|---|---|
| Unity Editor | **6000.4.5f1** (Unity 6.4) | Open through Unity Hub. The project requires this version. Bumped from the FlowDot-VR baseline of 6000.3.9f1 on 2026-05-19 during the Plinth fork. |
| Unity modules | Android Build Support, OpenJDK, Android SDK, Android NDK | Installed alongside the editor by Unity Hub. |
| ADB | 1.0.41+ | On the maintainer's machine: `C:\adb\adb.exe`. |
| Quest device | Quest 3, 3S, or Pro (Quest 2 works with reduced passthrough features) | Developer mode + USB pairing. |
| `unity-mcp-server` | Built from `C:/Users/ellio/SCW/unity-mcp-server` | Driven by Claude via the unity-mcp bridge. See `e:\FlowdotPlatform\.mcp.json` `unity` entry. |
| `UnityMCPBridge` package | UPM `file://` to `C:/Users/ellio/SCW/SuperContraption2/Packages/UnityMCPBridge` | Already wired in `Packages/manifest.json`. Open the Bridge window in Unity (`Window > ElliotTheGreek > MCP Bridge`) before invoking unity-mcp tools. |

Current build settings inherited from the fork:

* Active build target: **Android**
* IL2CPP, ARM64-only, ASTC texture compression, Min API 29
* OpenXR with Meta and Android XR feature groups
* URP, single-pass instanced
* `androidApplicationEntry: 2` (GameActivity)
* Scripting defines: `USE_INPUT_SYSTEM_POSE_CONTROL;USE_STICK_CONTROL_THUMBSTICKS`

Player Settings carry `Inventaplay` / `Plinth` / `io.inventaplay.plinth` as of 2026-05-19. Build commands are in §9.

## 5. First-run smoke test

After `Window > ElliotTheGreek > MCP Bridge` is open and the project compiles clean, sideload with the §9 commands. In headset you should see:

* Wrist menu opens to the Build tab (Build is the default in Phase 1).
* Title row: small Plinth logo on the left, "Build" text centered.
* Five nav circles in the bottom bar: Settings, Build, Scene, Plugins, More. Tapping Scene / Plugins / More logs a "view not registered yet (Phase X feature)" message.
* A 20 cm light-gray cube floats 60 cm in front of you at 1 m height.
* Build view shows "Mode: Object" pill, "Starter cube: Reset" pill, and status text.

Try:
1. Grab the cube with one controller. It follows the trigger ray, maintaining the original grab distance.
2. Grab with both controllers. Pull apart to scale up, push together to scale down. Rotate by moving one controller around the other.
3. Tap the Mode pill. It flips to "Mode: Edit". Eight olive-green spheres appear at the cube corners; the root-grab is disabled.
4. Grab a corner sphere. Its center stays at your grip; the mesh corner follows in real time. Release to drop.
5. Tap Mode again to return to Object. Spheres disappear; the deformed cube is grabbable again.
6. Tap Reset to restore the canonical 20 cm cube.

## 6. The service graph

Current state (Phase 0 done + Phase 1 starter cube):

```
PlinthBootstrap                                  (singleton on the Plinth root GameObject)
  └── EditableObject (starter cube)              (spawned on Start at world (0, 1.0, 0.6))
        ├── XRGrabInteractable (Object mode)     selectMode=Multiple + XRGeneralGrabTransformer for two-handed scale
        ├── MeshFilter + MeshRenderer            24-vert procedural cube (PlinthCubeMesh)
        ├── MeshCollider (convex)                rebuilt on every vertex move
        └── VertexHandles                        8 child spheres, one per corner (Edit mode)
              └── VertexHandle × 8               XRGrabInteractable each, push corner moves to mesh via Owner.InverseTransformPoint

PanelController                                  (wrist menu controller, on the Spatial Panel Scroll canvas)
  ├── BuildView                                  Mode pill + Reset pill (active by default in Phase 1)
  └── SettingsView                               Passthrough toggle + Phase 0 placeholder text

PlinthEditMode (static)                          Object / Edit toggle + ModeChanged event
```

Planned for the rest of Phase 1 and beyond:

```
PlinthBootstrap
  ├── SceneGraph                                 in-memory list of SceneObjects (Phase 1 rest)
  │     └── persistence to JSON                  Application.persistentDataPath/scenes/*.json
  ├── AssetLibrary                               recent imports + pinned items (Phase 1 rest / Phase 2)
  └── PluginRegistry                             MCP clients per installed plugin (Phase 3)

PanelController
  ├── BuildView                                  expands: full primitive palette + plugin asset sources
  ├── SceneView                                  object list, save/load (Phase 1 rest)
  ├── PluginsView                                install / configure / disable (Phase 3)
  ├── SettingsView                               units / snap / themes (Phase 1+)
  └── PluginPanelHosts                           one wrist tab per installed plugin's panel capability
```

`PlinthBootstrap.Instance` is the static singleton. UI components grab it lazily, never in `OnEnable` early-return branches (the original FlowDot-VR codebase taught us why; see Section 12 — Common Pitfalls).

## 7. Inputs

### 7.1 World-space UI is XRI-driven

Same setup that worked in FlowDot-VR: world-space canvases at scale 0.001 (1 pixel = 1 mm), every interactive control is plain uGUI (`Button`, `TMP_InputField`), every canvas has both `GraphicRaycaster` and `TrackedDeviceGraphicRaycaster`. Ray click, controller trigger, hand-tap finger-poke all fire the same `Button.onClick`.

Application Entry stays `GameActivity` (`androidApplicationEntry: 2`). The custom `Assets/Plugins/Android/AndroidManifest.xml` declares the activity name `com.unity3d.player.UnityPlayerGameActivity` to match. Flipping the Application Entry without updating the manifest breaks the build.

### 7.2 Soft keyboard

Quest's overlay keyboard, not an in-scene 3D keyboard. `Assets/Plugins/Android/AndroidManifest.xml` declares:

```xml
<uses-feature android:name="oculus.software.overlay_keyboard" android:required="false" />
```

`VrSoftKeyboardBridge.cs` sits on `TMP_InputField` GameObjects. On `onSelect` it calls `TouchScreenKeyboard.Open(seedText, Default)`. It writes `_field.text = finalText` only once on close, never per-frame (the per-frame pattern reverses characters because of a Quest virtual-keyboard feedback loop with TMP).

## 8. Logging

All log lines go through `PlinthLogger.Info | Warn | Error(scope, msg)` (renamed from `TelemetryLogger` during Phase 0). Each line lands in two places:

* Unity's standard `Debug.Log` (logcat tag `Unity`, prefixed `[Plinth][scope] message`)
* `android.util.Log` with literal tag `Plinth` so `adb logcat -s Plinth:V` filters cleanly

Useful filters:

```
adb -s 2G0YC1ZG4M00H0 logcat -d -s Plinth:V
adb -s 2G0YC1ZG4M00H0 logcat -s Plinth:V "*:E"
adb -s 2G0YC1ZG4M00H0 logcat -c    # clear before reproducing a bug
```

If logs go missing from a buffer dump the per-app rate limiter probably rolled them. Bump with `adb logcat -G 4M` and try again.

## 9. Build, sign, sideload, run

Player Settings already carry the Plinth identifiers, so the standard flow is:

```
cd E:/FlowdotPlatform/Plinth/android
./gradlew assembleRelease
```

Output: `android/app/build/outputs/apk/release/app-release.apk`. ~5 to 10 minutes on a warm cache; first build takes longer because `android/` is regenerated from scratch.

Install on Quest:

```
adb -s <device-id> install -r android/app/build/outputs/apk/release/app-release.apk
# After signing changes:
adb -s <device-id> uninstall io.inventaplay.plinth
adb -s <device-id> install android/app/build/outputs/apk/release/app-release.apk
```

Launch:

```
adb -s <device-id> shell am start -n io.inventaplay.plinth/com.unity3d.player.UnityPlayerGameActivity
```

Alternative: Unity's `Build And Run` in `Build Profiles` builds + installs + launches in one shot. Watch the editor console for "launch failed" popups; if you see one, dismiss it before doing more work — modal dialogs there block the bridge.

## 10. Testing

Two layers.

### 10.1 EditMode tests through unity-mcp

`Assets/Editor/Tests/Plinth.Tests.asmdef` holds Plinth's EditMode tests. Run from Claude or any unity-mcp client:

```
unity_run_tests(mode=edit, filter=<class>, wait=true)
```

Or from the editor: `Window > General > Test Runner > EditMode > Run All`.

The surviving FlowDot-VR widget tests cover `CircleNavButton`, `PillButton`, `PillToggle`, `RowItem`. FlowDot-specific tests (AgentCharacterApi, BubbleRender, CallView, PermissionCache, LiveKit, etc.) were removed during the Phase 0 strip. Phase 1 tests for `PlinthCubeMesh` corner-mapping and `PlinthEditMode` toggle are open work.

### 10.2 Live device inspection through unity-mcp

The bridge reads scene state directly so most diagnosis avoids the rebuild loop:

* `unity_get_console_logs`
* `unity_find_objects`, `unity_get_gameobject`, `unity_get_component`
* `unity_get_hierarchy(depth=N)`
* `unity_capture_screenshot(viewType="game"|"scene")`
* `unity_set_component_value`

For on-device behavior that the editor cannot reproduce (overlay keyboard, passthrough camera) use `adb logcat -s Plinth:V` against the Quest.

## 11. The plugin architecture, in one paragraph

A Plinth plugin is an HTTP service or a local MCP server that conforms to the manifest contract in `PLUGINS.md`. The manifest tells Plinth what categories of capability the plugin exposes (`asset_source`, `object_tool`, `panel`) and how to authenticate. Plinth's `PluginRegistry` loads each manifest at startup, opens the corresponding HTTP / MCP client, and surfaces capabilities into the UI. Asset sources show up under the "+" menu in the Scene view. Object tools show up in the context menu when an object is selected. Panels show up as wrist-menu tabs. None of this requires a recompile or a plugin SDK.

Full spec, examples, and the FlowDot plugin walkthrough are in `PLUGINS.md`.

## 12. Common pitfalls (inherited from FlowDot-VR)

### 12.1 Build / project plumbing

* Do not hand-edit `Packages/manifest.json`. Versions, scoped registries, package names go through Unity's Package Manager. The unity-mcp bridge wraps this.
* The custom `AndroidManifest.xml` must declare exactly one `<activity>` matching `Player Settings > Application Entry`. Declaring zero produces `Missing 'name' key attribute on element activity` because the Meta XR Core SDK injects a nameless overlay-activity needing a host to merge into. Declaring two produces `Element activity duplicated`.
* `androidApplicationEntry: 2` = GameActivity, `1` = Activity. If you flip the setting, update the manifest activity name to match.

### 12.2 Unity script-execution-order

* `OnEnable` early-returns hide bugs forever. Always register button listeners unconditionally and late-bind the bootstrap inside the handler.
* `async void` swallows exceptions to `SynchronizationContext.UnhandledException` and they vanish from logs. Wrap every async-void UI handler in `try { ... } catch (Exception ex) { PlinthLogger.Error(scope, ex); SetStatus(...); }`.
* `OnEnable` can fire twice (parent reactivates ~16 ms apart). Use subscription guards (`_buttonListenerWired`, `_conversationSubscribed`) so re-subscribes are idempotent.

### 12.3 Scene / canvas hygiene

* Do not keep duplicate canvases active at the same world position. Either delete the old one or disable its `Canvas` component.
* Bubble-style auto-creating layout needs explicit sizing. `LayoutElement.preferredHeight` plus `RectTransform.anchorMin / Max = (0,1) / (1,1)` so `VerticalLayoutGroup` actually allocates vertical space.

### 12.4 Glyphs

* TMP's bundled LiberationSans SDF lacks many Unicode points. Use plain ASCII glyphs in chrome elements, draw graphic icons with `Image` rather than text where you need symbols. Em-dashes and smart quotes will render as missing-glyph tofu boxes inside the app.

## 13. Quick reference

| Task | File |
|---|---|
| Change scene structure | `Assets/Scenes/Plinth.unity` (current: `FlowDotMR.unity`) |
| Read live scene state | unity-mcp bridge (`unity_find_objects`, `unity_get_component`, etc.) |
| Inspect device behavior | `adb -s <device-id> logcat -s Plinth:V` |
| Modify keyboard manifest | `Assets/Plugins/Android/AndroidManifest.xml` |
| Add an EditMode test | `Assets/Editor/Tests/*.cs` |
| Build APK | `cd android && ./gradlew assembleRelease` |
| Install APK | `adb install -r android/app/build/outputs/apk/release/app-release.apk` |
| Plugin manifest spec | `PLUGINS.md` |
| Phase roadmap | `ROADMAP.md` |

## 14. Things we do not do

* Talk to any cloud service from the core. Plugins do that.
* Hand-edit `Packages/manifest.json` with guessed versions.
* Hardcode any vendor name in the core.
* Touch git from any automation.
* Add telemetry, analytics, or auto-update without an explicit opt-in.
* Use `OVRCameraRig` or Meta Interaction SDK alongside XRI (they conflict).
* Return early from `OnEnable` and skip listener registration.
* Sync `_field.text = _keyboard.text` per frame in the soft keyboard bridge.

---

If this guide is wrong, fix it. It is the source of truth, not a snapshot. Update in the same change as any behavior change.
