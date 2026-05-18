using System;

namespace FlowDot.VR.LiveKit
{
    /// <summary>
    /// Coordinates the lifecycle of a single voice call. Mirrors the mount
    /// guards from mobile CallScreen.tsx (CALLING.md §5):
    ///
    ///   - storeLoaded gate — refuse to mint until characters are loaded.
    ///   - mintedRef gate   — exactly-once mint per Active session.
    ///
    /// The state machine itself does NOT touch LiveKit. It exposes:
    ///   - State transitions (Idle → Connecting → Active → Ended).
    ///   - TryBeginMint() — atomic guard that returns true only the first
    ///     call after MarkStoreLoaded(); any second call before Reset() is
    ///     ignored. This is the equivalent of the React mintedRef.
    ///   - Error transition that allows a retryable Reset().
    ///
    /// All side effects (mint HTTP, room connect, audio session, etc.)
    /// happen in CallController code that consumes this state machine.
    /// </summary>
    public class LiveCallStateMachine
    {
        public enum State { Idle, Connecting, Active, Ended, Error }

        public event Action<State> StateChanged;

        State _state = State.Idle;
        bool _storeLoaded;
        bool _mintBegun;

        public State Current => _state;
        public bool StoreLoaded => _storeLoaded;
        public bool CanMint => _storeLoaded && !_mintBegun && _state == State.Idle;

        public void MarkStoreLoaded()
        {
            _storeLoaded = true;
        }

        /// <summary>
        /// Atomically claims the right to mint once. Subsequent calls
        /// return false until Reset() is invoked. Mirrors mobile's
        /// `if (mintedRef.current) return; mintedRef.current = true;`
        /// pattern from CallScreen.tsx.
        /// </summary>
        public bool TryBeginMint()
        {
            if (!_storeLoaded) return false;
            if (_mintBegun) return false;
            if (_state != State.Idle) return false;
            _mintBegun = true;
            Transition(State.Connecting);
            return true;
        }

        public void MarkActive()
        {
            if (_state == State.Connecting || _state == State.Idle)
                Transition(State.Active);
        }

        public void MarkEnded()
        {
            if (_state == State.Active || _state == State.Connecting)
                Transition(State.Ended);
        }

        public void MarkError()
        {
            Transition(State.Error);
        }

        /// <summary>
        /// Reset back to Idle so the user can retry after Error or Ended.
        /// Releases the mint guard. Does NOT clear `storeLoaded`.
        /// </summary>
        public void Reset()
        {
            _mintBegun = false;
            Transition(State.Idle);
        }

        void Transition(State next)
        {
            if (_state == next) return;
            _state = next;
            StateChanged?.Invoke(next);
        }
    }
}
