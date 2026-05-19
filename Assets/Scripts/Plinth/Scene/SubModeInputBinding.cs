using UnityEngine;
using UnityEngine.InputSystem;
using Plinth.VR.Services;

namespace Plinth.VR.Scene
{
    /// <summary>
    /// Maps the left-controller Y button to PlinthEditMode.CycleSubMode().
    /// Lives on the Plinth root GameObject so it survives scene lifetime.
    /// Only fires while in Edit mode; in Object mode the action is still
    /// enabled but CycleSubMode is a no-op when nothing's relevant to cycle.
    /// </summary>
    public class SubModeInputBinding : MonoBehaviour
    {
        InputAction _cycleAction;

        void OnEnable()
        {
            _cycleAction = new InputAction(
                name: "PlinthCycleSubMode",
                type: InputActionType.Button,
                binding: "<XRController>{LeftHand}/secondaryButton");
            _cycleAction.performed += OnPerformed;
            _cycleAction.Enable();
            PlinthLogger.Info("Input", "SubModeInputBinding enabled (left Y → CycleSubMode)");
        }

        void OnDisable()
        {
            if (_cycleAction != null)
            {
                _cycleAction.performed -= OnPerformed;
                _cycleAction.Disable();
                _cycleAction.Dispose();
                _cycleAction = null;
            }
        }

        void OnPerformed(InputAction.CallbackContext ctx)
        {
            if (PlinthEditMode.Current != PlinthEditMode.Mode.Edit) return;
            try
            {
                PlinthEditMode.CycleSubMode();
            }
            catch (System.Exception ex)
            {
                PlinthLogger.Error("Input/CycleSubMode", ex);
            }
        }
    }
}
