using System;

namespace Plinth.VR.Scene
{
    /// <summary>
    /// Global edit/object mode state for Plinth's scene. Mirrors Blender's
    /// Tab-toggle between Object mode (move/rotate/scale whole objects) and
    /// Edit mode (move individual vertices).
    ///
    /// All EditableObjects in the scene subscribe to <see cref="ModeChanged"/>
    /// and re-render themselves accordingly. The mode is a global singleton
    /// rather than per-object because Blender's interaction model has one
    /// active editable at a time.
    /// </summary>
    public static class PlinthEditMode
    {
        public enum Mode { Object, Edit }

        static Mode _current = Mode.Object;

        public static Mode Current => _current;

        /// <summary>Fires after Current changes. Subscribers must be idempotent.</summary>
        public static event Action<Mode> ModeChanged;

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
    }
}
