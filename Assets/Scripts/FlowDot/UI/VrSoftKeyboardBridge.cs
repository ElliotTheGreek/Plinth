using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using FlowDot.VR.Services;

namespace FlowDot.VR.UI
{
    /// <summary>
    /// Glue between a TMP_InputField in a world-space VR canvas and Quest's
    /// system soft keyboard.
    ///
    /// Why this exists:
    ///   TMP_InputField on Android normally auto-opens TouchScreenKeyboard
    ///   via its OnPointerClick path. On a world-space canvas with XRI ray
    ///   / poke / hand-tap inputs, that path is unreliable on Quest — the
    ///   system keyboard sometimes refuses to appear, or appears once then
    ///   doesn't re-appear on subsequent focuses. Solving it explicitly
    ///   via TouchScreenKeyboard.Open() on the field's onSelect event is
    ///   bullet-proof.
    ///
    /// Behavior:
    ///   1. When the input field is selected (XR ray click / poke / tap),
    ///      open the Quest system soft keyboard pre-populated with the
    ///      field's current text.
    ///   2. Each frame while the keyboard is open, mirror its text back into
    ///      the TMP_InputField so the visible field tracks edits.
    ///   3. When the keyboard closes (status Done / Canceled), blur the
    ///      input field. If status == Done AND SubmitButton is assigned,
    ///      simulate a click on it (so "Done" on the keyboard auto-sends).
    ///
    /// Editor / hardware-keyboard fallback:
    ///   In the Unity editor, TouchScreenKeyboard.Open returns null and we
    ///   no-op — typing works through TMP's normal hardware-keyboard path.
    ///   On Quest with a USB/Bluetooth keyboard plugged in, the on-screen
    ///   keyboard simply doesn't appear and typing flows through hardware
    ///   input — also fine.
    /// </summary>
    [RequireComponent(typeof(TMP_InputField))]
    public class VrSoftKeyboardBridge : MonoBehaviour
    {
        [Tooltip("If set, simulate a click on this button when the keyboard's Done key is pressed.")]
        public Button SubmitButton;

        [Tooltip("Open as a multi-line keyboard.")]
        public bool MultiLine = false;

        [Tooltip("Auto-open on this field's onSelect (recommended). Disable if you want to call OpenKeyboard() yourself.")]
        public bool OpenOnSelect = true;

        TMP_InputField _field;
        TouchScreenKeyboard _keyboard;
        bool _wasActive;

        void Awake()
        {
            _field = GetComponent<TMP_InputField>();
            // Keep our visible TMP field as the source of truth — Unity's
            // default mobile behavior of overlaying its own input box would
            // be confusing in VR. shouldHideMobileInput=true means "hide the
            // system overlay; show only my field".
            if (_field != null) _field.shouldHideMobileInput = true;
        }

        void OnEnable()
        {
            if (_field != null && OpenOnSelect)
            {
                _field.onSelect.AddListener(HandleSelect);
            }
        }

        void OnDisable()
        {
            if (_field != null)
            {
                _field.onSelect.RemoveListener(HandleSelect);
            }
            CloseKeyboard();
        }

        void HandleSelect(string current) => OpenKeyboard();

        public void OpenKeyboard()
        {
            if (_field == null) return;
            if (_keyboard != null && _keyboard.active) return;

            string seed = _field.text ?? string.Empty;
            string placeholder =
                _field.placeholder is TMP_Text p ? (p.text ?? string.Empty) : string.Empty;

            _keyboard = TouchScreenKeyboard.Open(
                text: seed,
                keyboardType: TouchScreenKeyboardType.Default,
                autocorrection: true,
                multiline: MultiLine,
                secure: false,
                alert: false,
                textPlaceholder: placeholder,
                characterLimit: _field.characterLimit
            );

            if (_keyboard == null)
            {
                // Editor or platform without a system keyboard. Not an error.
                TelemetryLogger.Info("Keyboard", "TouchScreenKeyboard.Open returned null (editor/no-op)");
                return;
            }

            _wasActive = true;
            TelemetryLogger.Info("Keyboard", $"Opened (multiline={MultiLine}, seedLen={seed.Length})");
        }

        public void CloseKeyboard()
        {
            if (_keyboard != null)
            {
                if (_keyboard.active) _keyboard.active = false;
                _keyboard = null;
            }
            _wasActive = false;
        }

        void Update()
        {
            if (_keyboard == null) return;

            if (_keyboard.active)
            {
                // DO NOT sync _keyboard.text into _field.text every frame on
                // Quest. The Quest VR overlay keyboard (XR_META_virtual_keyboard
                // OpenXR extension) re-evaluates its own input state when you
                // overwrite the bound field — characters end up out-of-order
                // ("hello" rendered as "olleh" was the observed symptom).
                // We sync ONCE on close instead.
                _wasActive = true;
                return;
            }

            // Keyboard transitioned active -> not active this frame.
            if (_wasActive)
            {
                _wasActive = false;
                var status = _keyboard.status;
                string finalText = _keyboard.text ?? string.Empty;
                _keyboard = null;

                TelemetryLogger.Info("Keyboard", $"Closed (status={status}, textLen={finalText.Length}, text=\"{finalText}\")");

                // Single sync on close — final keyboard buffer wins.
                if (_field != null)
                {
                    _field.text = finalText;
                }

                if (_field != null)
                {
                    // Blur the field so a subsequent click reopens the keyboard.
                    if (EventSystem.current != null
                        && EventSystem.current.currentSelectedGameObject == _field.gameObject)
                    {
                        EventSystem.current.SetSelectedGameObject(null);
                    }
                }

                if (status != TouchScreenKeyboard.Status.Done)
                {
                    TelemetryLogger.Info("Keyboard", $"Submit skipped: status={status}");
                }
                else if (SubmitButton == null)
                {
                    TelemetryLogger.Warn("Keyboard", "Submit skipped: SubmitButton not wired");
                }
                else
                {
                    // Fire onClick.Invoke regardless of isActiveAndEnabled /
                    // interactable. The bridge's job is to forward the Done
                    // signal — the chat panel decides what to do with it
                    // (its own logging will show whether it actually sent).
                    TelemetryLogger.Info("Keyboard",
                        $"Invoking SubmitButton.onClick (active={SubmitButton.isActiveAndEnabled}, interactable={SubmitButton.interactable})");
                    SubmitButton.onClick.Invoke();
                }
            }
        }
    }
}
