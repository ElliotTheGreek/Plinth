using System;
using System.Collections.Generic;

namespace FlowDot.VR.LiveKit
{
    /// <summary>
    /// In-memory tool-event collector with FIFO drop. Mirrors mobile
    /// useLiveCall's `toolEvents` collector (CALLING.md §6.3): max 50
    /// events; older entries fall off the front.
    ///
    /// Tracks the current `phase` per `eventId` so the UI can render a
    /// chip per logical tool invocation. A `started` event creates a
    /// chip; `completed` / `failed` flips its state without spawning a
    /// new chip.
    /// </summary>
    public class ToolEventCollector
    {
        public const int DefaultCap = 50;

        readonly List<ToolEvent> _events = new List<ToolEvent>();
        readonly int _cap;

        public event Action<IReadOnlyList<ToolEvent>> EventsChanged;

        public ToolEventCollector(int cap = DefaultCap)
        {
            _cap = cap > 0 ? cap : DefaultCap;
        }

        public IReadOnlyList<ToolEvent> Events => _events;

        /// <summary>
        /// Returns true if any event is currently in `started` phase
        /// (i.e. the agent is actively running tools right now).
        /// Used by the UI to drive the "thinking dots" indicator.
        /// </summary>
        public bool AnyStarted
        {
            get
            {
                for (int i = 0; i < _events.Count; i++)
                {
                    if (_events[i].phase == ToolEventPhases.Started) return true;
                }
                return false;
            }
        }

        public void Add(ToolEvent ev)
        {
            if (ev == null || string.IsNullOrEmpty(ev.eventId)) return;

            // started → append. completed/failed → update existing.
            if (ev.phase == ToolEventPhases.Started)
            {
                _events.Add(ev);
                while (_events.Count > _cap) _events.RemoveAt(0);
            }
            else
            {
                int existing = FindIndex(ev.eventId);
                if (existing >= 0)
                {
                    // Preserve started's metadata, just flip phase + add error.
                    var prev = _events[existing];
                    prev.phase = ev.phase;
                    if (!string.IsNullOrEmpty(ev.error)) prev.error = ev.error;
                    if (ev.ts != 0) prev.ts = ev.ts;
                    _events[existing] = prev;
                }
                else
                {
                    // Out-of-order completed/failed — append as standalone.
                    _events.Add(ev);
                    while (_events.Count > _cap) _events.RemoveAt(0);
                }
            }

            EventsChanged?.Invoke(_events);
        }

        public void Clear()
        {
            if (_events.Count == 0) return;
            _events.Clear();
            EventsChanged?.Invoke(_events);
        }

        int FindIndex(string eventId)
        {
            for (int i = _events.Count - 1; i >= 0; i--)
            {
                if (_events[i].eventId == eventId) return i;
            }
            return -1;
        }
    }
}
