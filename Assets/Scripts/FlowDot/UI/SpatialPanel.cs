using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FlowDot.VR.UI
{
    /// <summary>
    /// Base for a draggable, resizable, pinnable spatial UI panel.
    ///
    /// Chrome:
    ///   - Title row at top with a centered title and two right-aligned
    ///     buttons (Pin + Close).
    ///   - Card body below the title.
    ///   - Soft drag bar at the bottom — XRGrabInteractable lives on the
    ///     panel root so grabbing the bar moves the whole panel.
    ///   - Resize handle overlapping the bottom-right corner — XRSimple
    ///     Interactable; while selected, the interactor's world delta drives
    ///     the panel's RectTransform sizeDelta.
    ///
    /// Pinning: when <see cref="IsPinned"/> is true the FlowDotPanelController
    /// skips hiding this panel on a nav-circle tap, so the user can keep
    /// multiple windows open side-by-side.
    /// </summary>
    public class SpatialPanel : MonoBehaviour
    {
        public RectTransform Body { get; private set; }
        public RectTransform DragBar { get; private set; }
        public RectTransform Card { get; private set; }
        public TextMeshProUGUI TitleLabel { get; private set; }

        public bool IsPinned { get; private set; }
        public event Action<bool> PinnedChanged;
        public event Action CloseRequested;

        Canvas _canvas;
        GraphicRaycaster _raycaster;
        XRGrabInteractable _grab;
        Image _pinBg;
        TextMeshProUGUI _pinLabel;
        bool _rendered = true;

        /// <summary>
        /// True when the panel's chrome is currently rendered + interactive.
        /// Distinct from <c>gameObject.activeSelf</c>: a panel can be alive
        /// (GameObject active so MonoBehaviours keep ticking) while its
        /// chrome is hidden via <see cref="SetRendered"/>. CallView relies
        /// on this when it goes to the wrist shape — the spatial chrome
        /// hides but the LiveKitRoomBinding + mic source stay active.
        /// </summary>
        public bool IsRendered => _rendered;

        const float CanvasScale = 0.001f;
        const float DefaultWidth = 720f;
        const float DefaultHeight = 800f;
        const float DragBarHeight = 36f;
        const float TitleRowHeight = 56f;
        const float ChromeButtonSize = 40f;
        const float ResizeHandleSize = 72f;
        const float ResizeHandleOffset = 12f;  // distance from panel corner

        public static SpatialPanel Build(Transform sceneRoot, string title,
            Vector3 worldPosition, Vector2? size = null)
        {
            // Root world-space Canvas.
            var rootGo = new GameObject($"SpatialPanel_{title.Replace(" ", "")}",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            rootGo.transform.SetParent(sceneRoot, worldPositionStays: false);

            var canvas = rootGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            // XRI raycaster routes ray + poke + hand-tap clicks into the canvas.
            rootGo.AddComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>();

            var rootRt = (RectTransform)rootGo.transform;
            var (w, h) = size.HasValue
                ? (size.Value.x, size.Value.y)
                : (DefaultWidth, DefaultHeight);
            rootRt.sizeDelta = new Vector2(w, h);
            rootRt.localScale = Vector3.one * CanvasScale;
            rootRt.position = worldPosition;

            // Card spans the full root, MINUS the drag bar at the bottom.
            var cardGo = new GameObject("Card", typeof(RectTransform), typeof(Image));
            cardGo.transform.SetParent(rootGo.transform, false);
            var cardRt = (RectTransform)cardGo.transform;
            cardRt.anchorMin = new Vector2(0, 0);
            cardRt.anchorMax = new Vector2(1, 1);
            cardRt.offsetMin = new Vector2(0, DragBarHeight);
            cardRt.offsetMax = Vector2.zero;
            var cardImg = cardGo.GetComponent<Image>();
            cardImg.sprite = RoundedSpriteFactory.CardSprite;
            cardImg.type = Image.Type.Sliced;
            cardImg.color = UiTokens.CardFill;

            // Title row across top of card.
            var titleGo = new GameObject("Title", typeof(RectTransform));
            titleGo.transform.SetParent(cardGo.transform, false);
            var titleRt = (RectTransform)titleGo.transform;
            titleRt.anchorMin = new Vector2(0, 1);
            titleRt.anchorMax = new Vector2(1, 1);
            titleRt.pivot = new Vector2(0.5f, 1);
            titleRt.sizeDelta = new Vector2(0, TitleRowHeight);
            titleRt.anchoredPosition = Vector2.zero;
            var titleTmp = titleGo.AddComponent<TextMeshProUGUI>();
            titleTmp.text = title;
            titleTmp.fontSize = UiTokens.TitleFontSize;
            titleTmp.color = UiTokens.TitleColor;
            titleTmp.alignment = TextAlignmentOptions.Center;
            titleTmp.fontStyle = FontStyles.Bold;
            titleTmp.raycastTarget = false;
            titleTmp.margin = new Vector4(16, 0, ChromeButtonSize * 2 + 24, 0);

            // Body fills under the title row.
            var bodyGo = new GameObject("Body", typeof(RectTransform));
            bodyGo.transform.SetParent(cardGo.transform, false);
            var bodyRt = (RectTransform)bodyGo.transform;
            bodyRt.anchorMin = new Vector2(0, 0);
            bodyRt.anchorMax = new Vector2(1, 1);
            bodyRt.offsetMin = new Vector2(UiTokens.CardPadding, UiTokens.CardPadding);
            bodyRt.offsetMax = new Vector2(-UiTokens.CardPadding,
                                           -(TitleRowHeight + UiTokens.CardPadding));

            // Drag bar — soft translucent strip at the bottom. Sized as a
            // sibling of the card so it sits flush below.
            var dragGo = new GameObject("DragBar", typeof(RectTransform), typeof(Image));
            dragGo.transform.SetParent(rootGo.transform, false);
            var dragRt = (RectTransform)dragGo.transform;
            dragRt.anchorMin = new Vector2(0, 0);
            dragRt.anchorMax = new Vector2(1, 0);
            dragRt.pivot = new Vector2(0.5f, 0);
            dragRt.sizeDelta = new Vector2(-32, DragBarHeight);
            dragRt.anchoredPosition = Vector2.zero;
            var dragImg = dragGo.GetComponent<Image>();
            dragImg.sprite = RoundedSpriteFactory.PillSprite;
            dragImg.type = Image.Type.Sliced;
            dragImg.color = new Color(1f, 1f, 1f, 0.16f); // soft gray
            dragImg.raycastTarget = true;

            // Tiny "grip" indicator centered in the drag bar.
            var gripGo = new GameObject("Grip", typeof(RectTransform), typeof(Image));
            gripGo.transform.SetParent(dragGo.transform, false);
            var gripRt = (RectTransform)gripGo.transform;
            gripRt.anchorMin = new Vector2(0.5f, 0.5f);
            gripRt.anchorMax = new Vector2(0.5f, 0.5f);
            gripRt.pivot = new Vector2(0.5f, 0.5f);
            gripRt.sizeDelta = new Vector2(64, 4);
            var gripImg = gripGo.GetComponent<Image>();
            gripImg.sprite = RoundedSpriteFactory.PillSprite;
            gripImg.type = Image.Type.Sliced;
            gripImg.color = new Color(1f, 1f, 1f, 0.55f);
            gripImg.raycastTarget = false;

            // Drag collider lives on the drag bar, in canvas-space pre-scale.
            var dragCollider = dragGo.AddComponent<BoxCollider>();
            dragCollider.size = new Vector3(w - 32, DragBarHeight, 8);
            dragCollider.center = Vector3.zero;
            dragCollider.isTrigger = false;

            // The grab itself is on the panel root so the WHOLE panel moves
            // when the user picks up the drag bar.
            var grab = rootGo.AddComponent<XRGrabInteractable>();
            grab.useDynamicAttach = true;
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
            grab.throwOnDetach = false;
            grab.colliders.Clear();
            grab.colliders.Add(dragCollider);

            // Rigidbody must be kinematic + no gravity (otherwise XRGrab
            // gravity-falls the panel between holds). Also avoids an
            // unintended physics push if the user pokes the card.
            var rb = rootGo.GetComponent<Rigidbody>();
            if (rb == null) rb = rootGo.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.isKinematic = true;

            // Bind core refs first so chrome buttons can call back into the
            // SpatialPanel component as it's being constructed.
            var panel = rootGo.AddComponent<SpatialPanel>();
            panel._canvas = canvas;
            panel._raycaster = rootGo.GetComponent<GraphicRaycaster>();
            panel._grab = grab;
            panel.Body = bodyRt;
            panel.DragBar = dragRt;
            panel.Card = cardRt;
            panel.TitleLabel = titleTmp;

            // Chrome buttons (top-right of title row): Pin + Close.
            BuildPinAndClose(titleGo.transform, panel);

            // Resize handle overlapping the bottom-right corner of the card.
            BuildResizeHandle(rootGo.transform, rootRt);

            return panel;
        }

        static void BuildPinAndClose(Transform titleParent, SpatialPanel panel)
        {
            // Pin toggle — sized wider than Close so the "Pin"/"Pinned" word
            // fits cleanly. Plain ASCII text — TMP's default LiberationSans
            // doesn't ship with thumbtack/bullseye glyphs and renders them
            // as tofu boxes.
            const float pinWidth = 84f;
            var pinGo = new GameObject("PinButton", typeof(RectTransform), typeof(Image), typeof(Button));
            pinGo.transform.SetParent(titleParent, false);
            var pinRt = (RectTransform)pinGo.transform;
            pinRt.anchorMin = new Vector2(1, 1);
            pinRt.anchorMax = new Vector2(1, 1);
            pinRt.pivot = new Vector2(1, 1);
            pinRt.sizeDelta = new Vector2(pinWidth, ChromeButtonSize);
            pinRt.anchoredPosition = new Vector2(-(ChromeButtonSize + 8 + 8), -8);
            var pinBg = pinGo.GetComponent<Image>();
            pinBg.sprite = RoundedSpriteFactory.PillSprite;
            pinBg.type = Image.Type.Sliced;
            pinBg.color = new Color(1f, 1f, 1f, 0.10f);
            pinBg.raycastTarget = true;

            var pinLabelGo = new GameObject("Label", typeof(RectTransform));
            pinLabelGo.transform.SetParent(pinGo.transform, false);
            var pinLabelRt = (RectTransform)pinLabelGo.transform;
            pinLabelRt.anchorMin = Vector2.zero;
            pinLabelRt.anchorMax = Vector2.one;
            pinLabelRt.offsetMin = Vector2.zero;
            pinLabelRt.offsetMax = Vector2.zero;
            var pinLabel = pinLabelGo.AddComponent<TextMeshProUGUI>();
            pinLabel.text = "Pin";
            pinLabel.fontSize = 18;
            pinLabel.color = new Color(1f, 1f, 1f, 0.92f);
            pinLabel.alignment = TextAlignmentOptions.Center;
            pinLabel.fontStyle = FontStyles.Bold;
            pinLabel.raycastTarget = false;

            var pinBtn = pinGo.GetComponent<Button>();
            pinBtn.onClick.AddListener(() => panel.SetPinned(!panel.IsPinned));
            panel._pinBg = pinBg;
            panel._pinLabel = pinLabel;

            // Close button — uppercase X, also safe ASCII.
            var closeGo = new GameObject("CloseButton", typeof(RectTransform), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(titleParent, false);
            var closeRt = (RectTransform)closeGo.transform;
            closeRt.anchorMin = new Vector2(1, 1);
            closeRt.anchorMax = new Vector2(1, 1);
            closeRt.pivot = new Vector2(1, 1);
            closeRt.sizeDelta = new Vector2(ChromeButtonSize, ChromeButtonSize);
            closeRt.anchoredPosition = new Vector2(-8, -8);
            var closeBg = closeGo.GetComponent<Image>();
            closeBg.sprite = RoundedSpriteFactory.PillSprite;
            closeBg.type = Image.Type.Sliced;
            closeBg.color = new Color(1f, 1f, 1f, 0.10f);
            closeBg.raycastTarget = true;
            var closeIconGo = new GameObject("Icon", typeof(RectTransform));
            closeIconGo.transform.SetParent(closeGo.transform, false);
            var closeIconRt = (RectTransform)closeIconGo.transform;
            closeIconRt.anchorMin = Vector2.zero;
            closeIconRt.anchorMax = Vector2.one;
            closeIconRt.offsetMin = Vector2.zero;
            closeIconRt.offsetMax = Vector2.zero;
            var closeIconText = closeIconGo.AddComponent<TextMeshProUGUI>();
            closeIconText.text = "X";
            closeIconText.fontSize = 22;
            closeIconText.color = new Color(1f, 1f, 1f, 0.92f);
            closeIconText.alignment = TextAlignmentOptions.Center;
            closeIconText.fontStyle = FontStyles.Bold;
            closeIconText.raycastTarget = false;
            var closeBtn = closeGo.GetComponent<Button>();
            closeBtn.onClick.AddListener(() => panel.RequestClose());
        }

        static void BuildResizeHandle(Transform rootParent, RectTransform rootRt)
        {
            var rezGo = new GameObject("ResizeHandle", typeof(RectTransform), typeof(Image));
            rezGo.transform.SetParent(rootParent, false);
            var rezRt = (RectTransform)rezGo.transform;
            // Top-left pivot pinned to the root's bottom-right corner so the
            // visible handle sits in free space DIAGONALLY OUTSIDE the panel.
            // Easier to aim at and doesn't compete with card content for taps.
            rezRt.anchorMin = new Vector2(1, 0);
            rezRt.anchorMax = new Vector2(1, 0);
            rezRt.pivot = new Vector2(0, 1);
            rezRt.sizeDelta = new Vector2(ResizeHandleSize, ResizeHandleSize);
            rezRt.anchoredPosition = new Vector2(ResizeHandleOffset, -ResizeHandleOffset);
            var rezBg = rezGo.GetComponent<Image>();
            rezBg.sprite = RoundedSpriteFactory.PillSprite;
            rezBg.type = Image.Type.Sliced;
            // Slightly brighter so it reads as a separate floating widget.
            rezBg.color = new Color(1f, 1f, 1f, 0.28f);
            // raycastTarget MUST stay true — the IDragHandler relies on the
            // canvas raycaster (TrackedDeviceGraphicRaycaster) to route XR
            // pointer events into our drag callbacks, same as the buttons.
            rezBg.raycastTarget = true;

            // Two thin diagonal bars forming an L-corner inset toward the
            // bottom-right. Avoids text-glyph fonts entirely (no tofu).
            BuildResizeMark(rezGo.transform, new Vector2(0.55f, 0.18f), new Vector2(0.92f, 0.22f));
            BuildResizeMark(rezGo.transform, new Vector2(0.78f, 0.18f), new Vector2(0.82f, 0.55f));

            var resize = rezGo.AddComponent<SpatialPanelResizeHandle>();
            resize.PanelRoot = rootRt;
        }

        static void BuildResizeMark(Transform parent, Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject("Mark", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0.7f);
            img.raycastTarget = false;
        }

        public void Recall(Camera headCamera)
        {
            gameObject.SetActive(true);
            if (headCamera == null) return;
            var t = headCamera.transform;
            transform.position = t.position + t.forward * 1.5f + Vector3.up * (-0.1f);
            transform.rotation = Quaternion.LookRotation(transform.position - t.position);
        }

        /// <summary>
        /// Slide the panel out to the user's right side. Used for pinned
        /// panels that lose focus — they stay visible (still alive) but
        /// move out of the user's central view so the new active surface
        /// has the spotlight. Pair with Recall() to bring back to center.
        /// </summary>
        public void ParkRight(Camera headCamera)
        {
            gameObject.SetActive(true);
            if (headCamera == null) return;
            var t = headCamera.transform;
            transform.position = t.position + t.forward * 1.4f + t.right * 1.0f + Vector3.up * (-0.05f);
            transform.rotation = Quaternion.LookRotation(transform.position - t.position);
        }

        public void SetVisible(bool visible) => gameObject.SetActive(visible);

        /// <summary>
        /// Toggle just the visible chrome (Canvas + GraphicRaycaster) without
        /// touching <c>gameObject.activeSelf</c>. Use this when a host
        /// component on the panel root needs to keep ticking (Update,
        /// coroutines, child audio sources) while the user is looking at a
        /// different surface. CallView uses it to switch between spatial
        /// and wrist shapes without dropping the call.
        /// </summary>
        public void SetRendered(bool rendered)
        {
            _rendered = rendered;
            if (_canvas != null) _canvas.enabled = rendered;
            if (_raycaster != null) _raycaster.enabled = rendered;
        }

        public void SetPinned(bool pinned)
        {
            if (IsPinned == pinned) return;
            IsPinned = pinned;
            if (_pinBg != null)
            {
                _pinBg.color = pinned
                    ? UiTokens.OliveAccent
                    : new Color(1f, 1f, 1f, 0.10f);
            }
            if (_pinLabel != null)
            {
                _pinLabel.text = pinned ? "Pinned" : "Pin";
            }
            PinnedChanged?.Invoke(pinned);
        }

        public void RequestClose()
        {
            CloseRequested?.Invoke();
            // If no listener handled it, fall back to just hiding.
            if (CloseRequested == null) SetVisible(false);
        }
    }

    /// <summary>
    /// Bottom-right resize handle for SpatialPanel. Uses Unity's UI drag
    /// pipeline — IBeginDragHandler/IDragHandler — so it rides the same
    /// canvas raycaster (TrackedDeviceGraphicRaycaster) the chrome buttons
    /// already use. The earlier XRSimpleInteractable + 3D collider variant
    /// didn't fire any selectEntered events on the live canvas; switching
    /// to the UI event pipeline matches the path that's known to work for
    /// XR pointer input on this canvas.
    ///
    /// While dragging, the pointer's world-space hit point is reprojected
    /// onto the panel's local axes and applied to RectTransform.sizeDelta,
    /// clamped to MinSize/MaxSize.
    /// </summary>
    public class SpatialPanelResizeHandle : MonoBehaviour, IBeginDragHandler, IDragHandler
    {
        public RectTransform PanelRoot;
        public Vector2 MinSize = new Vector2(360, 280);
        public Vector2 MaxSize = new Vector2(1600, 1600);

        Vector3 _startWorld;
        Vector2 _startSize;
        bool _hasStart;

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (PanelRoot == null) return;
            _startSize = PanelRoot.sizeDelta;
            _startWorld = eventData.pointerCurrentRaycast.worldPosition;
            _hasStart = _startWorld != Vector3.zero || eventData.pointerCurrentRaycast.isValid;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_hasStart || PanelRoot == null) return;
            Vector3 worldNow = eventData.pointerCurrentRaycast.worldPosition;
            Vector3 delta = worldNow - _startWorld;
            float lossyX = Mathf.Max(PanelRoot.lossyScale.x, 0.0001f);
            float lossyY = Mathf.Max(PanelRoot.lossyScale.y, 0.0001f);
            float dx = Vector3.Dot(delta, PanelRoot.right) / lossyX;
            float dy = Vector3.Dot(delta, PanelRoot.up) / lossyY;
            // Bottom-right corner: drag right → wider, drag down → taller.
            Vector2 size = _startSize + new Vector2(dx, -dy);
            size.x = Mathf.Clamp(size.x, MinSize.x, MaxSize.x);
            size.y = Mathf.Clamp(size.y, MinSize.y, MaxSize.y);
            PanelRoot.sizeDelta = size;
        }
    }
}
