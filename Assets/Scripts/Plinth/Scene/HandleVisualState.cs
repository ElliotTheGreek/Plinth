using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Plinth.VR.Scene
{
    /// <summary>
    /// Shared three-state color machine for any handle (vertex, edge, face).
    /// Wires up to the same GameObject's XRGrabInteractable and swaps the
    /// renderer's material color on hover and grab events.
    ///
    /// Also tracks grab count on PlinthEditMode so that CycleSubMode +
    /// SetSubMode are no-ops while any handle is held. Decrements safely on
    /// destroy or disable so the counter cannot stick high if a handle dies
    /// mid-grab (sub-mode switch, scene reload, etc).
    /// </summary>
    public class HandleVisualState : MonoBehaviour
    {
        public enum State { Idle, Hovered, Grabbed }

        public Color IdleColor    = new Color(0.302f, 0.565f, 0.478f, 1f);
        public Color HoveredColor = new Color(0.42f,  0.75f,  0.62f,  1f);
        public Color GrabbedColor = new Color(1f,     1f,     1f,     1f);

        Renderer _renderer;
        XRGrabInteractable _grab;
        State _state = State.Idle;
        bool _countedGrab;

        public State CurrentState => _state;
        public bool IsGrabbed => _state == State.Grabbed;

        void Awake()
        {
            _renderer = GetComponent<Renderer>();
            _grab = GetComponent<XRGrabInteractable>();
            if (_grab != null)
            {
                _grab.hoverEntered.AddListener(OnHoverEntered);
                _grab.hoverExited.AddListener(OnHoverExited);
                _grab.selectEntered.AddListener(OnSelectEntered);
                _grab.selectExited.AddListener(OnSelectExited);
            }
            ApplyColor(IdleColor);
        }

        void OnDestroy()
        {
            if (_grab != null)
            {
                _grab.hoverEntered.RemoveListener(OnHoverEntered);
                _grab.hoverExited.RemoveListener(OnHoverExited);
                _grab.selectEntered.RemoveListener(OnSelectEntered);
                _grab.selectExited.RemoveListener(OnSelectExited);
            }
            DecrementIfCounted();
        }

        void OnDisable()
        {
            // Hiding a sub-mode group disables its handles. Make sure we don't
            // leave the grab counter stuck.
            DecrementIfCounted();
            SetState(State.Idle);
        }

        void OnHoverEntered(HoverEnterEventArgs _)
        {
            if (_state != State.Grabbed) SetState(State.Hovered);
        }

        void OnHoverExited(HoverExitEventArgs _)
        {
            if (_state != State.Grabbed) SetState(State.Idle);
        }

        void OnSelectEntered(SelectEnterEventArgs _)
        {
            SetState(State.Grabbed);
            if (!_countedGrab)
            {
                PlinthEditMode.GrabbedHandleCount++;
                _countedGrab = true;
            }
        }

        void OnSelectExited(SelectExitEventArgs _)
        {
            DecrementIfCounted();
            SetState(_grab != null && _grab.isHovered ? State.Hovered : State.Idle);
        }

        void DecrementIfCounted()
        {
            if (!_countedGrab) return;
            PlinthEditMode.GrabbedHandleCount = Mathf.Max(0, PlinthEditMode.GrabbedHandleCount - 1);
            _countedGrab = false;
        }

        void SetState(State s)
        {
            if (_state == s) return;
            _state = s;
            switch (s)
            {
                case State.Idle:    ApplyColor(IdleColor); break;
                case State.Hovered: ApplyColor(HoveredColor); break;
                case State.Grabbed: ApplyColor(GrabbedColor); break;
            }
        }

        void ApplyColor(Color c)
        {
            if (_renderer == null) return;
            // material.color maps to _BaseColor on URP/Lit (and _Color on Built-In),
            // and to the legacy alias on both, so this works regardless of pipeline.
            _renderer.material.color = c;
        }
    }
}
