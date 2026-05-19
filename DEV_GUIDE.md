# Plinth — Developer Guide

The single source of truth for working on Plinth. Read this first. When it drifts from the code, update it in the same commit as the change.

Sibling docs:
* `README.md` — public-facing intro, status, license
* `ROADMAP.md` — phased plan
* `PLUGINS.md` — plugin contract spec for plugin authors

## 1. What Plinth is right now (May 2026)

Plinth was forked from `E:\FlowdotPlatform\FlowDot-VR` on 2026-05-18. The fork retains FlowDot-VR's UI chrome (wrist hand-menu, draggable spatial panels, soft keyboard bridge, XRI ray + poke input) and discards the FlowDot-specific service graph (auth, OAuth, agent runtime, LiveKit calling, characters).

**The strip is not done yet.** The repo currently still contains FlowDot-specific scripts under `Assets/Scripts/FlowDot/` and a FlowDot-named scene. Phase 0 of `ROADMAP.md` performs the strip surgically through the unity-mcp bridge with Unity open, so script references stay consistent and the scene continues to load. Until Phase 0 lands, treat anything FlowDot-named as "to be removed or renamed."

The target architecture once stripped is small:

* A single scene `Plinth.unity` with an XR Origin, the wrist menu canvas, and a `Spatial Panels` root for floating windows
* A `PlinthBootstrap` MonoBehaviour that owns the scene graph, the plugin registry, and the asset library
* A `SceneGraph` model holding a list of `SceneObject` instances (id, name, transform, mesh source, material)
* A `PluginRegistry` that lists installed plugins and surfaces their capabilities into UI menus
* Built-in primitives and glTF / GLB loading are handled in the core. Everything else (AI, asset stores, mesh ops) is delegated to plugins.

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

## 3. Top-level structure (current, will evolve through Phase 0)

```
Plinth/
├── Assets/
│   ├── Scenes/
│   │   ├── SampleScene.unity            Original Meta MR Template scene (untouched, reference)
│   │   └── FlowDotMR.unity              Active scene, to be renamed Plinth.unity in Phase 0
│   ├── Scripts/FlowDot/                 To be renamed to Assets/Scripts/Plinth/ in Phase 0
│   │   ├── UI/                          Wrist panel + spatial panel chrome (KEEP)
│   │   │   ├── FlowDotPanelController.cs    → PanelController.cs
│   │   │   ├── SpatialPanel.cs              KEEP
│   │   │   ├── UiTokens.cs                  KEEP
│   │   │   ├── RoundedSpriteFactory.cs      KEEP
│   │   │   ├── VrSoftKeyboardBridge.cs      KEEP
│   │   │   ├── IFlowDotView.cs              → IPlinthView.cs
│   │   │   ├── Widgets/                     KEEP (CircleNavButton, PillButton, etc.)
│   │   │   └── Views/                       PARTIAL — keep SettingsView shell, delete FlowDot-specific views
│   │   ├── Services/                    REMOVE (HubApiClient, AuthService, CharacterService, etc.)
│   │   ├── Agent/                       REMOVE (AgentRuntime, OAuthCodexRoute, HubAgentRoute)
│   │   ├── OAuth/                       REMOVE (all)
│   │   ├── LiveKit/                     REMOVE (all)
│   │   ├── Tools/                       REMOVE (FlowDot-specific tool stubs)
│   │   ├── Navigation/                  KEEP, rename if it references FlowDot
│   │   ├── Bootstrap/
│   │   │   └── FlowDotBootstrap.cs      → PlinthBootstrap.cs, gut FlowDot service wiring
│   │   └── Config/
│   │       └── FlowDotConfig.cs         → PlinthConfig.cs, strip FlowDot-specific knobs
│   ├── Plugins/Android/
│   │   └── AndroidManifest.xml          KEEP (overlay keyboard + RECORD_AUDIO permission for plugin use)
│   ├── Editor/Tests/                    Keep generic widget tests, delete CallView / OAuth / Character tests
│   ├── UI/Icons/                        Replace logo and icons
│   ├── XR/, XRI/, Settings/             Unity-managed, keep
│   └── MRTemplateAssets/                Original MR template assets (untouched)
├── Packages/manifest.json               No scoped registries; UnityMCPBridge file: ref carries over
├── ProjectSettings/                     Update Company Name, Product Name, Bundle ID in Phase 0
├── README.md
├── DEV_GUIDE.md (this file)
├── ROADMAP.md
└── PLUGINS.md
```

`Library/`, `Temp/`, `Logs/`, `UserSettings/`, `android/`, IL2CPP backup folders, and Burst debug folders are .gitignored (regenerated on next open). The Plinth fork was created with those exclusions in place.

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

Phase 0 updates the Company Name, Product Name, and Bundle Identifier in Player Settings. Until then the project still identifies as `com.DefaultCompany.MixedRealityTemplate`.

## 5. Initial-setup checklist (one-time after fork)

This list is the operator's responsibility because every step touches a UI Unity exposes only through the editor. Treat it as the Phase 0 checklist.

1. Open `E:\FlowdotPlatform\Plinth\` in Unity Hub (Add → choose folder → Open with 6000.4.5f1).
2. Wait for the first import to complete. Unity will rebuild the Library folder (~5 minutes).
3. `Edit > Project Settings > Player`:
   * Company Name: `Inventaplay`
   * Product Name: `Plinth`
   * Override Default Package Name: `io.inventaplay.plinth`
4. `File > Save Project`.
5. Rename `Assets/Scenes/FlowDotMR.unity` to `Plinth.unity` (right-click in the Project window, Rename).
6. Open `Plinth.unity` and make it the active scene. Set it as scene `0` in Build Settings.
7. Replace `Assets/UI/Logo/flowdot.png` with the Plinth logo (placeholder Plinth wordmark for now).
8. Run the Phase 0 script strip through unity-mcp (sequence captured in `ROADMAP.md`).
9. Build once to confirm Player Settings + IL2CPP + Android NDK all align.

Until step 5 lands the inherited scene name is still `FlowDotMR.unity`. Anything in the docs that says `Plinth.unity` is forward-looking.

## 6. The service graph (target state, post-strip)

```
PlinthBootstrap (single MonoBehaviour, sits on the Plinth root GameObject)
  ├── SceneGraph              (in-memory list of SceneObjects)
  │     └── persistence to JSON on local app storage
  ├── PluginRegistry          (list of installed plugins, MCP clients per plugin)
  │     └── persistence to JSON on local app storage
  ├── AssetLibrary            (recent imports, pinned items)
  └── PanelController         (wrist menu + spatial panels)
        ├── BuildView         (primitive spawner + recent assets)
        ├── SceneView         (object list, save/load)
        ├── PluginsView       (install / configure / disable)
        ├── SettingsView      (units, snap, themes)
        └── PluginPanelHosts  (each installed plugin can register one or more panels)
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

Once Player Settings carry the Plinth identifiers (Phase 0 step 3):

```
cd E:/FlowdotPlatform/Plinth/android
./gradlew assembleRelease
```

Output: `android/app/build/outputs/apk/release/app-release.apk`. ~5 to 10 minutes on a warm cache.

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

## 10. Testing

Two layers.

### 10.1 EditMode tests through unity-mcp

`Assets/Editor/Tests/Plinth.Tests.asmdef` (renamed from `FlowDot.Tests.asmdef` in Phase 0) holds Plinth's EditMode tests. Run from Claude or any unity-mcp client:

```
unity_run_tests(mode=edit, filter=<class>, wait=true)
```

Or from the editor: `Window > General > Test Runner > EditMode > Run All`.

The FlowDot-VR widget tests carry over and continue to cover `CircleNavButton`, `PillButton`, `PillToggle`, `RowItem`. The FlowDot-specific tests (`AgentCharacterApiTests`, `BubbleRenderTest`, anything CallView-related) get removed during Phase 0.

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
