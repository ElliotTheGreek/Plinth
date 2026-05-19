# AI MCP Bridge — Tool Reference

Every MCP tool exposed by the bridge, grouped by category. All tools are namespaced `unity_*` so they don't collide with other MCP servers you may have configured.

## Core inspection

| Tool | Description |
|---|---|
| `unity_get_status` | Check connection status |
| `unity_get_console_logs` | Read Unity console logs, with optional log-type filter |
| `unity_clear_console` | Clear the console |
| `unity_get_hierarchy` | Get the full scene hierarchy tree, with configurable depth |
| `unity_get_gameobject` | Get a GameObject's detailed info by instance ID |
| `unity_get_component` | Read a component's property values |
| `unity_get_component_schema` | Get the schema (fields, methods, properties) of a component type |
| `unity_find_objects` | Search by name, tag, or type |
| `unity_get_scene_info` | Get current scene metadata |

## Scene editing

| Tool | Description |
|---|---|
| `unity_create_gameobject` | Create a new GameObject |
| `unity_modify_gameobject` | Change transform, name, parent, or active state |
| `unity_delete_gameobject` | Remove a GameObject |
| `unity_duplicate_gameobject` | Duplicate a GameObject |
| `unity_set_component_value` | Set a component property value |
| `unity_add_component` | Add a component to a GameObject |
| `unity_remove_component` | Remove a component from a GameObject |
| `unity_set_object_reference` | Set object reference fields (e.g. drag-and-drop equivalents) |
| `unity_add_array_element` / `unity_set_array_element` / `unity_remove_array_element` / `unity_clear_array` | Array field editing on components and ScriptableObjects |
| `unity_load_scene` | Load a scene by path |
| `unity_save_scene` | Save the current scene |
| `unity_set_static_flags` | Set static flags (BatchingStatic, LightmapStatic, etc.) |

## Transform & UI

| Tool | Description |
|---|---|
| `unity_get_transform` / `unity_reset_transform` | Read/reset transforms |
| `unity_get_rect_transform` / `unity_set_rect_transform` | RectTransform editing for UI |
| `unity_set_canvas` | Configure Canvas settings |
| `unity_set_ui_text` / `unity_set_ui_image` | Set UI Text and Image content |
| `unity_configure_button` | Set up Button onClick targets |
| `unity_set_line_renderer` / `unity_get_line_renderer` / `unity_add_line_renderer_points` | LineRenderer manipulation |

## Animator system (25+ tools)

| Tool | Description |
|---|---|
| `unity_get_animator_controller` | Inspect an animator controller |
| `unity_create_animator_state` / `unity_modify_animator_state` / `unity_delete_animator_state` / `unity_set_default_state` | State CRUD |
| `unity_create_animator_transition` / `unity_modify_animator_transition` / `unity_delete_animator_transition` / `unity_modify_transition_conditions` | Transition CRUD |
| `unity_create_blend_tree` / `unity_modify_blend_tree` / `unity_get_blend_tree` | Blend trees |
| `unity_create_sub_state_machine` / `unity_delete_sub_state_machine` | Sub-state machines |
| `unity_modify_animator_layer` / `unity_clear_animator_layer` / `unity_create_entry_transition` | Layers |
| `unity_organize_animator_states` | Auto-layout — clean up your spaghetti state machines |
| `unity_get_animator_clips` / `unity_get_animator_runtime_state` / `unity_set_animator_parameter` | Runtime control |
| `unity_get_animation_import_settings` / `unity_set_animation_import_settings` | Animation import settings |

## Materials, shaders, rendering

| Tool | Description |
|---|---|
| `unity_get_material` / `unity_create_material` / `unity_set_material_property` / `unity_assign_material` | Material CRUD |
| `unity_consolidate_materials` | Find and merge duplicate materials |
| `unity_list_materials` | Enumerate all project materials |
| `unity_get_shader` / `unity_list_shaders` / `unity_find_shader` | Shader inspection |
| `unity_get_texture` / `unity_assign_texture` / `unity_set_texture_import_settings` | Textures |
| `unity_get_render_pipeline` | Identify URP / HDRP / Built-in |
| `unity_get_urp_asset` / `unity_set_urp_asset` / `unity_get_urp_renderer_data` / `unity_set_urp_renderer_data` / `unity_get_urp_renderer_features` / `unity_set_urp_renderer_feature` / `unity_add_urp_renderer_feature` / `unity_remove_urp_renderer_feature` | URP read/write |
| `unity_get_volume_profile` / `unity_set_volume_override` | Post-processing volumes |
| `unity_get_lightmap_settings` / `unity_set_lightmap_settings` / `unity_bake_lightmaps` / `unity_get_bake_status` / `unity_clear_baked_data` | Lighting |
| `unity_get_environment_settings` / `unity_set_environment_settings` | Sky, fog, ambient |
| `unity_get_graphics_settings` / `unity_set_graphics_settings` | Graphics settings |
| `unity_get_quality_settings` / `unity_set_quality_settings` / `unity_get_quality_level` / `unity_set_quality_level` | Quality |

## Particle systems (15+ tools)

| Tool | Description |
|---|---|
| `unity_get_particle_system` / `unity_add_particle_system` / `unity_find_particle_systems` | CRUD |
| `unity_analyze_particle_system` | Audit common pitfalls (overdraw, max-particles, sub-emitters) |
| `unity_set_particle_main_module` / `unity_set_particle_emission_module` / `unity_set_particle_shape_module` / `unity_set_particle_renderer_module` / `unity_set_particle_velocity_module` / `unity_set_particle_color_module` / `unity_set_particle_size_module` / `unity_set_particle_rotation_module` / `unity_set_particle_noise_module` / `unity_set_particle_trails_module` / `unity_set_particle_collision_module` | Per-module config |
| `unity_control_particle_system` | Play / pause / stop |
| `unity_emit_particles` | Manual emission |
| `unity_get_particle_system_runtime` | Live particle count, alive state |

## Prefabs & assets

| Tool | Description |
|---|---|
| `unity_edit_prefab` / `unity_apply_prefab_changes` / `unity_revert_prefab_instance` | Prefab edit cycle |
| `unity_create_prefab_variant` / `unity_save_gameobject_as_prefab` | Create |
| `unity_replace_prefab_asset` / `unity_unpack_prefab_outermost_root` / `unity_unpack_prefab_completely` | Replace, unpack |
| `unity_get_prefab_info` | Inspect prefab instance state |
| `unity_search_assets` / `unity_find_duplicate_assets` / `unity_find_missing_components` | Search |
| `unity_create_folder` / `unity_delete_asset` / `unity_set_asset_labels` / `unity_refresh_database` | Asset DB |
| `unity_create_scriptable_object` / `unity_get_scriptable_object` / `unity_find_scriptable_objects` / `unity_set_scriptable_object_value` | ScriptableObjects |
| `unity_batch_operations` | Execute multiple operations atomically in one call |

## Build & test

| Tool | Description |
|---|---|
| `unity_get_build_settings` / `unity_set_build_scenes` | Build settings |
| `unity_get_define_symbols` / `unity_set_define_symbols` | Scripting define symbols |
| `unity_get_player_settings` / `unity_set_player_settings` | Player settings |
| `unity_get_webgl_settings` / `unity_set_webgl_settings` | WebGL build settings |
| `unity_get_xr_settings` / `unity_set_xr_settings` / `unity_list_xr_loaders` | XR Management |
| `unity_switch_build_target` | Switch active build target |
| `unity_trigger_build` / `unity_get_build_status` | Run a build |
| `unity_run_tests` / `unity_stop_tests` / `unity_get_test_results` / `unity_list_test_runs` | Test runner |

## Profiler

| Tool | Description |
|---|---|
| `unity_get_profiler_data` | Snapshot — FPS, memory, draw calls |
| `unity_profiler_recording` / `unity_profiler_capture_file` | Start/stop recording, capture to file |
| `unity_profiler_cpu_frame` / `unity_profiler_raw_frame` / `unity_profiler_frame_timing` | Per-frame CPU detail |
| `unity_profiler_hierarchy_all` / `unity_profiler_object_stats` | Profiler hierarchy |
| `unity_profiler_gpu` / `unity_profiler_memory` / `unity_profiler_rendering` | GPU, memory, render stats |
| `unity_profiler_threads` / `unity_profiler_area` / `unity_profiler_marker` | Threads, areas, markers |
| `unity_profiler_list_counters` / `unity_profiler_counters` | Counter values |
| `unity_profiler_deep_profile` | Enable deep profiling |
| `unity_profiler_watch_start` / `unity_profiler_watch_stop` / `unity_profiler_watch_list` / `unity_profiler_watch_subscribe` / `unity_profiler_watch_tail` | Watch list — long-running monitoring |
| `unity_profiler_analyze_frames` / `unity_profiler_recommendations` / `unity_profiler_report` | Synthesize findings |
| `unity_profiler_shader_stalls` / `unity_framedebugger` | Render debugging |

## Memory

| Tool | Description |
|---|---|
| `unity_memory_snapshot` / `unity_memory_snapshot_analyze` / `unity_memory_diff` | Memory profiler snapshots |

## Audits

| Tool | Description |
|---|---|
| `unity_scene_stats` / `unity_hierarchy_depth_report` | Scene-level metrics |
| `unity_mesh_stats` / `unity_lod_audit` / `unity_create_lod_group` / `unity_auto_lod` / `unity_decimate_mesh` / `unity_combine_meshes` | Mesh optimization |
| `unity_texture_audit` | Texture import audit |
| `unity_lighting_audit` / `unity_physics_audit` | Lighting and physics audits |
| `unity_batching_audit` | Static / dynamic batching audit |
| `unity_profile_optimize` | One-call top-level project audit |

## Play mode & screenshots

| Tool | Description |
|---|---|
| `unity_enter_playmode` / `unity_exit_playmode` / `unity_pause_playmode` / `unity_get_editor_mode` | Play mode control |
| `unity_capture_screenshot` | Capture Game or Scene view |
| `unity_focus` | Focus a specific GameObject in Scene view |
| `unity_get_time` / `unity_set_time` | Time control |

## Agent integration

| Tool | Description |
|---|---|
| `unity_agent` | High-level agentic action — give a natural-language goal, the bridge spins up a sub-agent that uses the tools above to accomplish it |
| `unity_learn` | Returns documentation sections for the bridge itself — handy for AI clients to read before acting |

---

If you're looking at a specific Unity workflow and don't see it covered, please file an issue at the project's GitHub Issues page — most additions are a 30-line handler away.
