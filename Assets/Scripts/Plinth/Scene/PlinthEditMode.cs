using System;

namespace Plinth.VR.Scene
{
    /// <summary>
    /// Global edit-mode state for Plinth's scene. Mirrors Blender's Tab toggle
    /// between Object mode (translate/scale/rotate whole objects) and Edit mode
    /// (move individual mesh elements). In Edit mode a sub-mode further selects
    /// which element type the user is acting on: vertices, edges, or faces.
    ///
    /// All EditableObjects in the scene subscribe to ModeChanged and
    /// SubModeChanged and re-render their handle groups accordingly. The mode
    /// is a global singleton rather than per-object because Blender's
    /// interaction model has one active editable at a time.
    /// </summary>
    public static class PlinthEditMode
    {
        public enum Mode { Object, Edit }
        public enum SubMode { Vertex, Edge, Face }

        static Mode _current = Mode.Object;
        static SubMode _subMode = SubMode.Vertex;

        public static Mode Current => _current;
        public static SubMode CurrentSubMode => _subMode;

        /// <summary>Fires after Current changes. Subscribers must be idempotent.</summary>
        public static event Action<Mode> ModeChanged;
        /// <summary>Fires after CurrentSubMode changes. Only meaningful while in Edit mode.</summary>
        public static event Action<SubMode> SubModeChanged;

        /// <summary>
        /// Counter incremented/decremented by HandleVisualState as handles are
        /// grabbed/released. CycleSubMode + SetSubMode no-op while > 0 so users
        /// cannot accidentally interrupt a deformation by switching sub-modes
        /// mid-drag.
        /// </summary>
        public static int GrabbedHandleCount { get; set; }
        public static bool IsAnyHandleGrabbed => GrabbedHandleCount > 0;

        public static void Set(Mode mode)
        {
            if (mode == _current) return;
            _current = mode;
            ModeChanged?.Invoke(_current);
        }

        public static void Toggle()
        {
            Set(_current == Mode.Object ? Mode.Edit : Mode.Object);
        }

        public static void SetSubMode(SubMode sub)
        {
            if (sub == _subMode) return;
            if (IsAnyHandleGrabbed) return;
            _subMode = sub;
            SubModeChanged?.Invoke(_subMode);
        }

        /// <summary>Cycle Vertex -> Edge -> Face -> Vertex. No-op while grabbing.</summary>
        public static void CycleSubMode()
        {
            if (IsAnyHandleGrabbed) return;
            var next = _subMode switch
            {
                SubMode.Vertex => SubMode.Edge,
                SubMode.Edge   => SubMode.Face,
                _              => SubMode.Vertex
            };
            SetSubMode(next);
        }
    }
}
