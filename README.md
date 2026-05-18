# Plinth

Open-source mixed-reality 3D modeling and prototyping. Built for Meta Quest first. Plugins extend it with AI generation, asset libraries, mesh operations, and anything else you can write an HTTP service for.

## Status

Alpha. Active development. Not packaged for end users yet. Follow this repo if you want to ship a plugin or contribute to the core.

## What it is

Plinth is a VR-native 3D editor. With nothing installed beyond the core app you can:

* Spawn primitives (cube, sphere, cylinder, plane, capsule, torus)
* Load glTF / GLB models from a URL or local file
* Grab, move, scale, rotate, duplicate, delete objects
* Save and reload scenes

Plugins are what make Plinth interesting. A plugin is an HTTP service or a local MCP server that conforms to a small JSON manifest. When you install one, its capabilities show up in the Plinth UI. "Generate from text," "remove background," "convert to low-poly," "import from Sketchfab," whatever the plugin author has wired.

The reference plugin we ship is the **FlowDot plugin**, which connects Plinth to a FlowDot account and surfaces every FlowDot recipe, toolkit, and workflow you have access to. Want 3D mesh generation from text? Install the FlowDot plugin, configure your fal.ai key inside FlowDot, and the "Generate 3D" option appears in Plinth's asset menu.

But you don't need FlowDot. You can write your own plugin in any language as long as it speaks HTTP, returns valid GLB URLs, and follows the manifest contract documented in `PLUGINS.md`.

## What it is not

* Not a CAD tool. No NURBS, no parametric history, no engineering drawings.
* Not a painting tool. Open Brush already owns that space.
* Not a closed product. Everything in this repo is open source. The FlowDot plugin requires a FlowDot account but is itself open source and replaceable.
* Not pinned to a specific AI vendor. Plinth talks to plugins, plugins talk to vendors. Swap a vendor by swapping a plugin.

## Status of features

| Feature | Status | Phase |
|---|---|---|
| Spatial UI (wrist menu, draggable windows, soft keyboard) | Inherited from the FlowDot-VR fork, working | (carried in) |
| Scene graph + serialization | Planned | Phase 1 |
| Primitives | Planned | Phase 1 |
| Selection + XRI manipulation (translate, scale, rotate) | Largely working from inheritance | Phase 1 |
| glTF / GLB load | Planned | Phase 2 |
| Plugin system | Planned | Phase 3 |
| FlowDot plugin | Planned | Phase 4 |
| Modeling ops (extrude, subdivide, boolean) | Planned | Phase 6 |
| Quest 3 / 3S / Pro | Yes, primary target | (current) |
| PCVR (SteamVR via OpenXR) | Planned | Phase 7 |
| Apple Vision Pro | Possible, not committed | (future) |

Full plan in `ROADMAP.md`.

## Install (developers only, for now)

Plinth is not yet packaged for end users. To run from source you need:

* Unity 6000.3.9f1 (Unity 6.3) with the Android Build Support module
* A Meta Quest device in developer mode with USB pairing
* ADB on your path
* Visual Studio Build Tools (Windows) or Xcode Command Line Tools (macOS) for IL2CPP

Open the repo as a Unity project. The active scene during early development is the inherited `Assets/Scenes/FlowDotMR.unity`; this will be renamed to `Plinth.unity` during the Phase 0 strip. Build instructions live in `DEV_GUIDE.md`.

## Contributing

Open an issue before opening a PR so we can agree on scope. Most changes belong in plugins, not in the core. The core stays small.

Plugin authors do not need to fork this repo. Write your plugin against the manifest contract in `PLUGINS.md`, host it anywhere, and submit it to the public registry once that lands in Phase 5.

## License

Apache 2.0. The `LICENSE` file lands as part of Phase 5 launch prep. Until then, treat the work as all-rights-reserved by Inventaplay and contact the maintainer before redistribution.

## Project family

Plinth is published by Inventaplay, a sole proprietorship operated by Elliot Mousseau (active since 2016).
