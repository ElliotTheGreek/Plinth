using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Templates.MR;
using Plinth.VR.Services;
using Plinth.VR.UI.Widgets;

namespace Plinth.VR.UI.Views
{
    /// <summary>
    /// Plinth settings view, body-resident in the wrist hand menu.
    ///
    /// Phase 0 shell. Real settings (units, snap-to-grid, themes, plugin
    /// auth, telemetry opt-in) land in Phase 1 and Phase 3 per ROADMAP.md.
    /// For now we expose just the passthrough toggle (carried over from the
    /// MR template's ARFeatureController) so a user can switch between MR
    /// and pure-VR background while testing.
    /// </summary>
    public class SettingsView : MonoBehaviour, IPlinthView
    {
        public string Key => "settings";
        public string Title => "Plinth";
        public bool IsVisible => gameObject.activeSelf;
        public bool IsPinned => false; // body-resident view — single-active

        PillToggle _passthroughToggle;
        ARFeatureController _arFeatures;
        TextMeshProUGUI _statusText;

        public static SettingsView Build(Transform parent)
        {
            var go = new GameObject("SettingsView", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go.AddComponent<SettingsView>();
        }

        public void Mount(RectTransform body)
        {
            var vlg = gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 8;
            vlg.padding = new RectOffset(0, 0, 8, 8);
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Passthrough toggle — drives MR Template's ARFeatureController
            // (flips ARCameraManager.enabled). Default state mirrors whatever
            // the AR Camera Manager is set to at scene load.
            _arFeatures = FindFirstObjectByType<ARFeatureController>();
            bool passthroughOn = _arFeatures != null && _arFeatures.arCameraManager != null
                && _arFeatures.arCameraManager.enabled;
            var passthroughRow = RowItem.Build(transform, "Passthrough");
            _passthroughToggle = PillToggle.Build(transform, initial: passthroughOn);
            _passthroughToggle.ValueChanged += OnPassthroughToggled;
            passthroughRow.SetControl((RectTransform)_passthroughToggle.transform);

            // Phase placeholder text row, so the empty panel doesn't look
            // broken on first install.
            var phaseGo = new GameObject("PhaseText", typeof(RectTransform));
            phaseGo.transform.SetParent(transform, false);
            var pRt = (RectTransform)phaseGo.transform;
            pRt.sizeDelta = new Vector2(0, 48);
            var phaseText = phaseGo.AddComponent<TextMeshProUGUI>();
            phaseText.fontSize = 16;
            phaseText.color = UiTokens.StatusColor;
            phaseText.alignment = TextAlignmentOptions.Center;
            phaseText.text = "Phase 0 — wrist menu only.\nMore settings ship in Phase 1.";
            phaseText.raycastTarget = false;
            var phaseLe = phaseGo.AddComponent<LayoutElement>();
            phaseLe.preferredHeight = 48;

            // Status text (small hint at bottom)
            var statusGo = new GameObject("Status", typeof(RectTransform));
            statusGo.transform.SetParent(transform, false);
            var sRt = (RectTransform)statusGo.transform;
            sRt.sizeDelta = new Vector2(0, 24);
            _statusText = statusGo.AddComponent<TextMeshProUGUI>();
            _statusText.fontSize = UiTokens.StatusFontSize;
            _statusText.color = UiTokens.StatusColor;
            _statusText.alignment = TextAlignmentOptions.Center;
            _statusText.text = "Ready.";
            _statusText.raycastTarget = false;
            var sLe = statusGo.AddComponent<LayoutElement>();
            sLe.preferredHeight = 24;
        }

        public void SetVisible(bool visible) => gameObject.SetActive(visible);
        public void Recall(Camera headCamera) { /* body-resident — no spatial pose */ }
        public void Refresh() { /* nothing dynamic in the Phase 0 shell */ }

        void OnPassthroughToggled(bool on)
        {
            try
            {
                if (_arFeatures == null) _arFeatures = FindFirstObjectByType<ARFeatureController>();
                if (_arFeatures == null)
                {
                    SetStatus("Passthrough: ARFeatureController not in scene");
                    return;
                }
                _arFeatures.TogglePassthrough(on);
                SetStatus(on ? "Passthrough on" : "Passthrough off (VR background)");
            }
            catch (System.Exception ex)
            {
                PlinthLogger.Error("Settings/Passthrough", ex);
                SetStatus($"Passthrough error: {ex.Message}");
            }
        }

        void SetStatus(string msg)
        {
            if (_statusText != null) _statusText.text = msg;
            PlinthLogger.Info("Settings", msg);
        }
    }
}
