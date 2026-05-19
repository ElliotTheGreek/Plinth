using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Plinth.VR.Scene;
using Plinth.VR.Services;
using Plinth.VR.UI.Widgets;

namespace Plinth.VR.UI.Views
{
    /// <summary>
    /// Build tab — body-resident in the wrist hand menu's "Build" nav
    /// circle. Phase 1b contents:
    ///   - Mode toggle pill (Object / Edit) — flips PlinthEditMode globally
    ///   - Sub-mode segmented row (Vertex / Edge / Face) — visible in Edit only
    ///   - "Reset cube" pill — restores the starter cube's shape
    ///
    /// Future phases add: primitive spawners, recent-assets list, GLB import.
    /// </summary>
    public class BuildView : MonoBehaviour, IPlinthView
    {
        public string Key => "build";
        public string Title => "Build";
        public bool IsVisible => gameObject.activeSelf;
        public bool IsPinned => false;

        PillButton _modePill;
        RowItem _subModeRow;
        PillButton _vertexPill, _edgePill, _facePill;
        PillButton _resetPill;
        TextMeshProUGUI _statusText;
        EditableObject _starterCube;

        public static BuildView Build(Transform parent)
        {
            var go = new GameObject("BuildView", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go.AddComponent<BuildView>();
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

            // Mode toggle row
            var modeRow = RowItem.Build(transform, "Mode");
            _modePill = PillButton.Build(transform, ModeLabel(), chevron: true);
            _modePill.Clicked += OnModeClicked;
            modeRow.SetControl((RectTransform)_modePill.transform);

            // Sub-mode segmented row (visible only in Edit mode)
            _subModeRow = RowItem.Build(transform, "Sub-mode");
            var holder = new GameObject("SubModeHolder", typeof(RectTransform));
            holder.transform.SetParent(transform, false);
            var hRt = (RectTransform)holder.transform;
            hRt.sizeDelta = new Vector2(0, UiTokens.PillButtonHeight);
            var hlg = holder.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            _vertexPill = PillButton.Build(holder.transform, "Vertex", chevron: false);
            _edgePill   = PillButton.Build(holder.transform, "Edge",   chevron: false);
            _facePill   = PillButton.Build(holder.transform, "Face",   chevron: false);
            _vertexPill.Clicked += () => OnSubModeClicked(PlinthEditMode.SubMode.Vertex);
            _edgePill.Clicked   += () => OnSubModeClicked(PlinthEditMode.SubMode.Edge);
            _facePill.Clicked   += () => OnSubModeClicked(PlinthEditMode.SubMode.Face);
            _subModeRow.SetControl(hRt);

            // Reset cube row
            var resetRow = RowItem.Build(transform, "Starter cube");
            _resetPill = PillButton.Build(transform, "Reset", chevron: true);
            _resetPill.Clicked += OnResetClicked;
            resetRow.SetControl((RectTransform)_resetPill.transform);

            // Status text
            var statusGo = new GameObject("Status", typeof(RectTransform));
            statusGo.transform.SetParent(transform, false);
            var sRt = (RectTransform)statusGo.transform;
            sRt.sizeDelta = new Vector2(0, 24);
            _statusText = statusGo.AddComponent<TextMeshProUGUI>();
            _statusText.fontSize = UiTokens.StatusFontSize;
            _statusText.color = UiTokens.StatusColor;
            _statusText.alignment = TextAlignmentOptions.Center;
            _statusText.text = "Object mode. Grab the cube to move it.";
            _statusText.raycastTarget = false;
            var sLe = statusGo.AddComponent<LayoutElement>();
            sLe.preferredHeight = 24;
        }

        public void SetVisible(bool visible) => gameObject.SetActive(visible);
        public void Recall(Camera headCamera) { }

        public void Refresh()
        {
            bool inEdit = PlinthEditMode.Current == PlinthEditMode.Mode.Edit;
            var sub = PlinthEditMode.CurrentSubMode;

            if (_modePill != null) _modePill.SetText(ModeLabel());

            // Sub-mode row visibility
            if (_subModeRow != null) _subModeRow.gameObject.SetActive(inEdit);

            // Highlight the active sub-mode pill
            ApplyPillActive(_vertexPill, inEdit && sub == PlinthEditMode.SubMode.Vertex);
            ApplyPillActive(_edgePill,   inEdit && sub == PlinthEditMode.SubMode.Edge);
            ApplyPillActive(_facePill,   inEdit && sub == PlinthEditMode.SubMode.Face);

            if (_statusText != null)
            {
                _statusText.text = inEdit
                    ? $"Edit mode ({SubModeLabel(sub)}). Grab a handle to deform."
                    : "Object mode. Grab the cube to move it.";
            }
        }

        void OnEnable()
        {
            PlinthEditMode.ModeChanged += OnModeChanged;
            PlinthEditMode.SubModeChanged += OnSubModeChanged;
        }

        void OnDisable()
        {
            PlinthEditMode.ModeChanged -= OnModeChanged;
            PlinthEditMode.SubModeChanged -= OnSubModeChanged;
        }

        void OnModeChanged(PlinthEditMode.Mode _) => Refresh();
        void OnSubModeChanged(PlinthEditMode.SubMode _) => Refresh();

        void OnModeClicked()
        {
            try
            {
                PlinthEditMode.Toggle();
                Refresh();
            }
            catch (System.Exception ex)
            {
                PlinthLogger.Error("BuildView/Mode", ex);
            }
        }

        void OnSubModeClicked(PlinthEditMode.SubMode s)
        {
            try
            {
                PlinthEditMode.SetSubMode(s);
                Refresh();
            }
            catch (System.Exception ex)
            {
                PlinthLogger.Error("BuildView/SubMode", ex);
            }
        }

        void OnResetClicked()
        {
            try
            {
                _starterCube ??= FindFirstObjectByType<EditableObject>();
                if (_starterCube == null)
                {
                    if (_statusText != null) _statusText.text = "No editable cube found.";
                    return;
                }
                _starterCube.ResetShape();
                if (_statusText != null) _statusText.text = "Cube reset.";
            }
            catch (System.Exception ex)
            {
                PlinthLogger.Error("BuildView/Reset", ex);
            }
        }

        void ApplyPillActive(PillButton pill, bool active)
        {
            if (pill == null || pill.Background == null) return;
            pill.Background.color = active ? UiTokens.ToggleOnFill : UiTokens.PillButtonFill;
        }

        static string ModeLabel() =>
            PlinthEditMode.Current == PlinthEditMode.Mode.Edit ? "Edit" : "Object";

        static string SubModeLabel(PlinthEditMode.SubMode s) => s switch
        {
            PlinthEditMode.SubMode.Vertex => "vertex",
            PlinthEditMode.SubMode.Edge   => "edge",
            _                              => "face"
        };
    }
}
