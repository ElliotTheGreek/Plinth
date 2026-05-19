using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Plinth.VR.Services;
using Plinth.VR.UI;

namespace Plinth.VR.Scene
{
    /// <summary>
    /// Floating chip-row indicator that hovers above an EditableObject and
    /// shows the current Edit-mode sub-mode. Three chips: Vertex / Edge /
    /// Face. Active chip is olive-filled; tap any chip to switch directly.
    ///
    /// Built procedurally — no prefab. Parented under the EditableObject so
    /// it follows when the cube moves. LateUpdate billboards the chip row to
    /// the head camera and snaps its world position to ~5 cm above the
    /// renderer's current world AABB top.
    ///
    /// Visible only while PlinthEditMode.Current == Edit.
    /// </summary>
    public class SubModeIndicator : MonoBehaviour
    {
        const float HoverHeightAboveBoundsMeters = 0.05f;

        Renderer _hostRenderer;
        Camera _camera;
        Button _vertexBtn, _edgeBtn, _faceBtn;
        Image  _vertexBg,  _edgeBg,  _faceBg;

        public static SubModeIndicator Build(EditableObject host)
        {
            var go = new GameObject("SubModeIndicator", typeof(RectTransform));
            go.transform.SetParent(host.transform, false);
            go.layer = 5; // UI

            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 10;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 8;
            scaler.referencePixelsPerUnit = 100;

            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<TrackedDeviceGraphicRaycaster>();

            // Canvas size: 120 mm wide, 30 mm tall in world space.
            // Set canvas scale so 1 px = 1 mm.
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(120f, 30f);
            go.transform.localScale = Vector3.one * 0.001f;

            // Backdrop so the chips have a panel to sit on.
            var bgGo = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(go.transform, false);
            var bgRt = (RectTransform)bgGo.transform;
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.color = new Color(0f, 0f, 0f, 0.55f);
            bgImg.raycastTarget = true;

            // Horizontal layout for the three chips.
            var layoutGo = new GameObject("ChipRow", typeof(RectTransform));
            layoutGo.transform.SetParent(go.transform, false);
            var layoutRt = (RectTransform)layoutGo.transform;
            layoutRt.anchorMin = Vector2.zero;
            layoutRt.anchorMax = Vector2.one;
            layoutRt.offsetMin = new Vector2(4, 4);
            layoutRt.offsetMax = new Vector2(-4, -4);
            var hlg = layoutGo.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4;
            hlg.padding = new RectOffset(0, 0, 0, 0);
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            var indicator = go.AddComponent<SubModeIndicator>();
            indicator._hostRenderer = host.GetComponent<Renderer>();
            indicator._vertexBtn = BuildChip(layoutGo.transform, "Vertex", out indicator._vertexBg, () => OnTap(PlinthEditMode.SubMode.Vertex));
            indicator._edgeBtn   = BuildChip(layoutGo.transform, "Edge",   out indicator._edgeBg,   () => OnTap(PlinthEditMode.SubMode.Edge));
            indicator._faceBtn   = BuildChip(layoutGo.transform, "Face",   out indicator._faceBg,   () => OnTap(PlinthEditMode.SubMode.Face));

            indicator.RefreshChipColors();
            indicator.RefreshVisibility();
            return indicator;
        }

        static void OnTap(PlinthEditMode.SubMode s)
        {
            try { PlinthEditMode.SetSubMode(s); }
            catch (System.Exception ex) { PlinthLogger.Error("SubModeIndicator/Tap", ex); }
        }

        static Button BuildChip(Transform parent, string label, out Image bgOut, System.Action onClick)
        {
            var go = new GameObject($"Chip_{label}", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var img = go.GetComponent<Image>();
            img.color = UiTokens.PillButtonFill;
            bgOut = img;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => onClick?.Invoke());

            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(go.transform, false);
            var labelRt = (RectTransform)labelGo.transform;
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = Vector2.zero;
            labelRt.offsetMax = Vector2.zero;
            var tmp = labelGo.AddComponent<TextMeshProUGUI>();
            tmp.text = label;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = 12;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            // Pill chips with auto-sizing collapse to one char when wrap is on
            // — disable via reflection (TMP API drift between Unity versions).
            DisableTmpWordWrap(tmp);

            return btn;
        }

        static void DisableTmpWordWrap(TextMeshProUGUI tmp)
        {
            // TMP 2.x exposes `textWrappingMode`; older versions use
            // `enableWordWrapping`. Either may be present; set whichever we
            // find by reflection to dodge Unity-version drift.
            var t = tmp.GetType();
            var twm = t.GetProperty("textWrappingMode");
            if (twm != null && twm.PropertyType.IsEnum)
            {
                var none = System.Enum.ToObject(twm.PropertyType, 0);
                twm.SetValue(tmp, none);
                return;
            }
            var eww = t.GetProperty("enableWordWrapping");
            if (eww != null)
            {
                eww.SetValue(tmp, false);
            }
        }

        void OnEnable()
        {
            PlinthEditMode.ModeChanged    += OnModeChanged;
            PlinthEditMode.SubModeChanged += OnSubModeChanged;
            RefreshChipColors();
            RefreshVisibility();
        }

        void OnDisable()
        {
            PlinthEditMode.ModeChanged    -= OnModeChanged;
            PlinthEditMode.SubModeChanged -= OnSubModeChanged;
        }

        void OnModeChanged(PlinthEditMode.Mode _)    { RefreshVisibility(); RefreshChipColors(); }
        void OnSubModeChanged(PlinthEditMode.SubMode _) => RefreshChipColors();

        void RefreshVisibility()
        {
            // Hide entirely when not in Edit mode so it doesn't clutter the scene.
            bool show = PlinthEditMode.Current == PlinthEditMode.Mode.Edit;
            for (int i = 0; i < transform.childCount; i++)
            {
                transform.GetChild(i).gameObject.SetActive(show);
            }
        }

        void RefreshChipColors()
        {
            var sub = PlinthEditMode.CurrentSubMode;
            if (_vertexBg != null) _vertexBg.color = sub == PlinthEditMode.SubMode.Vertex ? UiTokens.ToggleOnFill : UiTokens.PillButtonFill;
            if (_edgeBg   != null) _edgeBg.color   = sub == PlinthEditMode.SubMode.Edge   ? UiTokens.ToggleOnFill : UiTokens.PillButtonFill;
            if (_faceBg   != null) _faceBg.color   = sub == PlinthEditMode.SubMode.Face   ? UiTokens.ToggleOnFill : UiTokens.PillButtonFill;
        }

        void LateUpdate()
        {
            if (PlinthEditMode.Current != PlinthEditMode.Mode.Edit) return;
            if (_camera == null) _camera = Camera.main;
            if (_camera == null) return;

            // Position 5 cm above the host's current world-space AABB top.
            // Using the renderer's bounds means we follow the deformed cube
            // correctly, not just the GameObject's pivot.
            if (_hostRenderer != null)
            {
                var bounds = _hostRenderer.bounds;
                transform.position = new Vector3(
                    bounds.center.x,
                    bounds.max.y + HoverHeightAboveBoundsMeters,
                    bounds.center.z);
            }

            // Billboard: canvas's +Z faces the camera, so the chips read.
            transform.LookAt(_camera.transform.position, Vector3.up);
            // LookAt makes +Z point AT the target. Canvas renders facing -Z
            // toward camera, so we need +Z pointing AWAY. Flip 180°.
            transform.Rotate(0f, 180f, 0f, UnityEngine.Space.Self);
        }
    }
}
