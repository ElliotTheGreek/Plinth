using System;
using System.Collections.Generic;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FlowDot.VR.Bootstrap;
using FlowDot.VR.LiveKit;
using FlowDot.VR.Services;
using FlowDot.VR.UI.Widgets;

namespace FlowDot.VR.UI.Views
{
    /// <summary>
    /// Spatial panel for a voice call with the selected character. Mirrors
    /// mobile CallScreen.tsx (CALLING.md §5 + §6) — same five-leg lifecycle,
    /// same data-channel wire format, same permission semantics.
    ///
    /// Composition:
    ///   - LiveCallStateMachine — Idle / Connecting / Active / Ended / Error
    ///   - PermissionCache       — persistent grants (shared key with mobile)
    ///   - ToolEventCollector    — capped chip-row source
    ///   - LiveKitApi            — token mint + end-session
    ///
    /// Without the FLOWDOT_LIVEKIT scripting define the panel still mints a
    /// token + transitions to Connecting, but no room is joined. Once the
    /// LiveKit Unity SDK is installed (DEV_GUIDE §22), the
    /// `OnIncomingFrame(json)` and `OnPublishDecision` hooks light up.
    /// </summary>
    public class CallView : MonoBehaviour, IFlowDotView
    {
        /// <summary>
        /// Presentation shape for an active call. The session GameObject
        /// (and the LiveKitRoomBinding it hosts) lives across all shapes —
        /// only the visible shell flips. See plan: dual-shape call (wrist
        /// ↔ spatial).
        /// </summary>
        public enum Shape { Spatial, Wrist, Hidden }

        public string Key => "call";
        public string Title => "Call";
        public bool IsVisible =>
            (_currentShape == Shape.Spatial && _panel != null && _panel.IsRendered) ||
            (_currentShape == Shape.Wrist && _wristShell != null && _wristShell.gameObject.activeSelf);
        public bool IsPinned => _panel != null && _panel.IsPinned;

        public event Action<string> OnPublishDecision;

        Shape _currentShape = Shape.Wrist;
        // Remembers the user's last explicit shape choice so SetVisible(true)
        // restores it rather than reverting to the default. Without this,
        // ShowView's SetVisible(false) → SetVisible(true) round-trip after a
        // shape switch would silently revert one shape back to the other.
        // Default Wrist — calls open compact in the wrist body and the user
        // can promote to spatial via the wrist shell's "Open" pill.
        Shape _lastVisibleShape = Shape.Wrist;
        public Shape CurrentShape => _currentShape;

        SpatialPanel _panel;
        FlowDotBootstrap _boot;

        // Wrist-shell root (built lazily on first SetShape(Wrist)).
        // Lives under FlowDotPanelController.BodyContainer; its GameObject
        // toggles between the call's wrist render and hidden.
        RectTransform _wristShell;
        RectTransform _wristBodyContainer; // parent passed via Mount(body)
        TextMeshProUGUI _wristCharacterText;
        TextMeshProUGUI _wristTimerText;
        TextMeshProUGUI _wristStatusText;
        RectTransform _wristStripContent;
        TextMeshProUGUI _wristStripHint;
        RectTransform _wristTranscriptContent;
        ScrollRect _wristTranscriptScroll;
        PillButton _wristMuteBtn;
        PillButton _wristEndBtn;
        PillButton _wristCallBtn;
        PillButton _wristOpenSpatialBtn;

        // Transcript log — replayed when the shape switches so the new
        // shell shows the same conversation history.
        readonly List<TranscriptEntry> _transcriptLog = new List<TranscriptEntry>();
        struct TranscriptEntry { public string Role; public string Text; }
        const int WristTranscriptMaxLines = 3;
        // Hard caps so a long agent response (e.g. reading a workflow
        // list) cannot wedge the Unity main thread inside TMP's mesh
        // rebuild. A single 5,000+ char TMP element can block the main
        // thread for many seconds on Quest 3; while it blocks, the
        // LiveKit FFI background thread keeps allocating native audio
        // buffers and event queues unbounded, which OOM-kills the app.
        // Splitting into ≤700-char chunks keeps each rebuild fast.
        const int TranscriptChunkMaxChars = 700;
        const int SpatialTranscriptMaxLines = 60;

        // Header
        TextMeshProUGUI _characterText;
        TextMeshProUGUI _timerText;

        // Status
        TextMeshProUGUI _statusText;

        // Tool strip
        RectTransform _stripContent;

        // Transcript
        RectTransform _transcriptContent;
        ScrollRect _transcriptScroll;

        // Controls
        PillButton _muteBtn;
        PillButton _speakerBtn;
        PillButton _callBtn;
        PillButton _endBtn;

        // Permission dialog overlay (one at a time)
        ToolPermissionDialog _activeDialog;
        readonly Queue<PendingPermission> _pendingRequests = new Queue<PendingPermission>();

        // Persistent AudioSource for the permission-prompt alert. Lives on
        // the CallView GameObject (the spatial panel) which stays active
        // across every shape — including when the wrist body is hidden by
        // palm-down. We play the cue from here instead of the dialog so the
        // user hears it even if the dialog itself is currently invisible.
        AudioSource _permissionAlertSource;
        AudioClip _permissionAlertClip;
        const string PermissionAlertResourcePath = "Audio/permission_prompt";

        // State + collectors
        readonly LiveCallStateMachine _state = new LiveCallStateMachine();
        readonly ToolEventCollector _toolEvents = new ToolEventCollector();
        PermissionCache _grants;
        LiveKitRoomBinding _binding;

        CancellationTokenSource _cts;
        string _activeRoom;
        DateTime _connectedAt;
        bool _muted;
        bool _speakerOn = true;

        public LiveCallStateMachine StateMachine => _state;
        public ToolEventCollector ToolEvents => _toolEvents;
        public PermissionCache Grants => _grants;

        public static CallView Build(Transform sceneRoot, Camera headCamera)
        {
            // Position a bit further away (1.7m vs 1.5m) so the larger panel
            // doesn't fill the user's whole field of view on first summon.
            var pos = headCamera != null
                ? headCamera.transform.position + headCamera.transform.forward * 1.7f
                  + headCamera.transform.up * 0.1f
                : new Vector3(0, 1.5f, 1.7f);
            // Bigger than the default spatial panel so the chip strip and
            // transcript get real estate. User can resize from the bottom-
            // right handle if they want it bigger or smaller.
            var panel = SpatialPanel.Build(sceneRoot, "Call", pos, new Vector2(1000, 1200));
            var view = panel.gameObject.AddComponent<CallView>();
            view._panel = panel;
            // Shared PermissionCache from Bootstrap so the PermissionsView's
            // revoke during a live call takes effect for the next gated tool
            // request without waiting for a fresh Build/CallView reload.
            view._grants = FlowDotBootstrap.Instance != null
                ? FlowDotBootstrap.Instance.Permissions
                : new PermissionCache();
            view.BuildBody(panel.Body);
            view.SetVisible(false);
            view._state.StateChanged += view.OnStateChanged;
            view._toolEvents.EventsChanged += _ => view.RebuildToolStrip();
            // Self-wire the publish-decision event to the binding so dialog
            // approvals get sent over the data channel without view callers
            // having to know the LiveKit binding exists.
            view.OnPublishDecision += view.PublishDecisionToRoom;
            return view;
        }

        // Mount is called once at registration with the wrist body container
        // (FlowDotPanelController.BodyContainer). We don't build the wrist
        // shell here — defer until the first SetShape(Wrist) so we don't
        // pay the cost for users who never minimize a call.
        public void Mount(RectTransform body) { _wristBodyContainer = body; }

        // SetVisible/Recall are shape-aware: they activate/deactivate the
        // shell that matches the CURRENT shape rather than the spatial panel
        // unconditionally. The session GameObject (and its LiveKitRoomBinding)
        // is never deactivated by these — we only flip shells.
        public void SetVisible(bool visible)
        {
            if (visible)
            {
                // Restore the user's last-chosen shape (Wrist or Spatial) —
                // NOT a hardcoded default. The controller's hide-then-show
                // round-trip during navigation would otherwise lose the
                // user's "To wrist" / "Open in space" preference.
                SetShape(_lastVisibleShape);
            }
            else
            {
                // Stash the current shape before hiding so the next show
                // restores it. Skip stash if already Hidden (preserves the
                // earlier remembered value).
                if (_currentShape != Shape.Hidden) _lastVisibleShape = _currentShape;
                SetShape(Shape.Hidden);
            }
        }
        public void Recall(Camera cam)
        {
            if (_currentShape == Shape.Spatial) _panel?.Recall(cam);
        }
        public void Refresh() => UpdateForCharacter();

        /// <summary>
        /// Park the spatial panel to the user's right when another view
        /// takes wrist-body focus, recall to center when this view does.
        /// Only meaningful in Spatial shape with a still-visible panel
        /// (pinned). Wrist + Hidden are no-ops.
        /// </summary>
        public void OnFocusChanged(bool focused, Camera cam)
        {
            TelemetryLogger.Info("CallView", $"OnFocusChanged focused={focused} shape={_currentShape} panelRendered={_panel?.IsRendered} pinned={_panel?.IsPinned} cam={(cam != null ? "set" : "null")}");
            if (_currentShape != Shape.Spatial) return;
            if (_panel == null || !_panel.IsRendered) return;
            if (focused) _panel.Recall(cam);
            else _panel.ParkRight(cam);
        }

        /// <summary>
        /// Switch presentation shape. Spatial = the existing big floating
        /// panel; Wrist = compact body-resident render in the wrist menu;
        /// Hidden = both shells off but the session keeps running.
        ///
        /// Building the wrist shell is lazy — we only construct its UI
        /// the first time the user requests Wrist.
        /// </summary>
        public void SetShape(Shape s)
        {
            // Track the user's most recent visible shape so SetVisible(true)
            // post-navigation restores the right one.
            if (s != Shape.Hidden) _lastVisibleShape = s;
            _currentShape = s;

            // Critical invariant: the panel GameObject (which hosts this
            // CallView component AND the LiveKitRoomBinding + child mic
            // source) must STAY ACTIVE across every shape including Hidden.
            // Deactivating it would freeze Update() (timer stalls) and
            // deactivate the mic GameObject (no audio publish — agent goes
            // deaf). Only the visible chrome toggles via SetRendered.
            if (_panel != null && !_panel.gameObject.activeSelf)
                _panel.gameObject.SetActive(true);

            if (s == Shape.Spatial)
            {
                _panel?.SetRendered(true);
                if (_wristShell != null) _wristShell.gameObject.SetActive(false);
                // Mirror of the wrist-shape replay below: AppendTranscriptChunk
                // now only writes to the currently-visible shell, so the
                // spatial transcript needs a one-shot replay from the log
                // when the user switches back from wrist to spatial.
                RebuildSpatialTranscript();
                RebuildToolStrip();
            }
            else if (s == Shape.Wrist)
            {
                _panel?.SetRendered(false);
                if (_wristShell == null) BuildWristShell();
                if (_wristShell != null)
                {
                    _wristShell.gameObject.SetActive(true);
                    // Replay any transcript history into the freshly-built
                    // wrist shell. Tool chips re-render via the next event;
                    // we also rebuild on demand here in case the call has
                    // been quiet between shape switches.
                    RebuildWristTranscript();
                    RebuildToolStrip();
                    SyncWristHeader();
                }
            }
            else // Hidden
            {
                _panel?.SetRendered(false);
                if (_wristShell != null) _wristShell.gameObject.SetActive(false);
            }
        }

        void BuildBody(RectTransform body)
        {
            // Layout (top→bottom):
            //   header row    (40 px)  — character name (left) + timer (right)
            //   status row    (44 px)  — single-line status text
            //   tool strip    (52 px)  — horizontal scroll of chips
            //   transcript    (fill)   — vertical scroll
            //   controls row  (60 px)  — 4 pills

            float yTop = 0;
            yTop = BuildHeaderRow(body, yTop, 40);
            yTop = BuildStatusRow(body, yTop, 44);
            yTop = BuildToolStrip(body, yTop, 52);

            // Controls anchored to bottom of body, so transcript fills the rest.
            BuildControlsRow(body, 60);
            BuildTranscript(body, yTop, 60 + 12);
        }

        float BuildHeaderRow(RectTransform body, float yTop, float height)
        {
            var go = new GameObject("Header", typeof(RectTransform));
            go.transform.SetParent(body, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(0, height);
            rt.anchoredPosition = new Vector2(0, -yTop);

            var nameGo = new GameObject("Character", typeof(RectTransform));
            nameGo.transform.SetParent(go.transform, false);
            var nRt = (RectTransform)nameGo.transform;
            nRt.anchorMin = Vector2.zero;
            nRt.anchorMax = new Vector2(0.65f, 1);
            nRt.offsetMin = new Vector2(8, 0);
            nRt.offsetMax = Vector2.zero;
            _characterText = nameGo.AddComponent<TextMeshProUGUI>();
            _characterText.text = "(no character)";
            _characterText.fontSize = 22;
            _characterText.fontStyle = FontStyles.Bold;
            _characterText.color = Color.white;
            _characterText.alignment = TextAlignmentOptions.MidlineLeft;
            _characterText.raycastTarget = false;

            var timerGo = new GameObject("Timer", typeof(RectTransform));
            timerGo.transform.SetParent(go.transform, false);
            var tRt = (RectTransform)timerGo.transform;
            tRt.anchorMin = new Vector2(0.65f, 0);
            tRt.anchorMax = new Vector2(1, 1);
            tRt.offsetMin = Vector2.zero;
            tRt.offsetMax = new Vector2(-8, 0);
            _timerText = timerGo.AddComponent<TextMeshProUGUI>();
            _timerText.text = "00:00";
            _timerText.fontSize = 22;
            _timerText.color = UiTokens.StatusColor;
            _timerText.alignment = TextAlignmentOptions.MidlineRight;
            _timerText.raycastTarget = false;

            return yTop + height + 4;
        }

        float BuildStatusRow(RectTransform body, float yTop, float height)
        {
            var go = new GameObject("Status", typeof(RectTransform));
            go.transform.SetParent(body, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(0, height);
            rt.anchoredPosition = new Vector2(0, -yTop);

            _statusText = go.AddComponent<TextMeshProUGUI>();
            _statusText.text = "Ready.";
            _statusText.fontSize = 18;
            _statusText.color = UiTokens.StatusColor;
            _statusText.alignment = TextAlignmentOptions.Center;
            _statusText.raycastTarget = false;

            return yTop + height + 4;
        }

        float BuildToolStrip(RectTransform body, float yTop, float height)
        {
            var scrollGo = new GameObject("ToolStrip",
                typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            scrollGo.transform.SetParent(body, false);
            var rt = (RectTransform)scrollGo.transform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(0, height);
            rt.anchoredPosition = new Vector2(0, -yTop);
            var bg = scrollGo.GetComponent<Image>();
            bg.color = new Color(0, 0, 0, 0.18f);
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;

            var viewportGo = new GameObject("Viewport",
                typeof(RectTransform), typeof(Image), typeof(Mask));
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var vRt = (RectTransform)viewportGo.transform;
            vRt.anchorMin = Vector2.zero;
            vRt.anchorMax = Vector2.one;
            vRt.offsetMin = new Vector2(8, 6);
            vRt.offsetMax = new Vector2(-8, -6);
            viewportGo.GetComponent<Image>().color = new Color(0, 0, 0, 0.01f);
            viewportGo.GetComponent<Mask>().showMaskGraphic = false;

            var contentGo = new GameObject("Content",
                typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(viewportGo.transform, false);
            var cRt = (RectTransform)contentGo.transform;
            cRt.anchorMin = new Vector2(0, 0);
            cRt.anchorMax = new Vector2(0, 1);
            cRt.pivot = new Vector2(0, 0.5f);
            cRt.sizeDelta = Vector2.zero;
            cRt.anchoredPosition = Vector2.zero;
            var hlg = contentGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6;
            hlg.padding = new RectOffset(4, 4, 0, 0);
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            var fit = contentGo.GetComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            _stripContent = cRt;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.viewport = vRt;
            scroll.content = cRt;

            // Empty-state hint inside the viewport.
            var hintGo = new GameObject("Hint", typeof(RectTransform));
            hintGo.transform.SetParent(viewportGo.transform, false);
            var hRt = (RectTransform)hintGo.transform;
            hRt.anchorMin = Vector2.zero;
            hRt.anchorMax = Vector2.one;
            hRt.offsetMin = Vector2.zero;
            hRt.offsetMax = Vector2.zero;
            var hint = hintGo.AddComponent<TextMeshProUGUI>();
            hint.text = "(tools the agent invokes appear here)";
            hint.fontSize = 14;
            hint.color = new Color(1, 1, 1, 0.35f);
            hint.alignment = TextAlignmentOptions.Center;
            hint.raycastTarget = false;
            _toolStripHint = hint;

            return yTop + height + 4;
        }

        TextMeshProUGUI _toolStripHint;

        void BuildTranscript(RectTransform body, float yTop, float bottomMargin)
        {
            var scrollGo = new GameObject("Transcript",
                typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            scrollGo.transform.SetParent(body, false);
            var rt = (RectTransform)scrollGo.transform;
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 1);
            rt.offsetMin = new Vector2(0, bottomMargin);
            rt.offsetMax = new Vector2(0, -yTop);
            var bg = scrollGo.GetComponent<Image>();
            bg.color = new Color(0, 0, 0, 0.18f);
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;

            var vpGo = new GameObject("Viewport",
                typeof(RectTransform), typeof(Image), typeof(Mask));
            vpGo.transform.SetParent(scrollGo.transform, false);
            var vRt = (RectTransform)vpGo.transform;
            vRt.anchorMin = Vector2.zero;
            vRt.anchorMax = Vector2.one;
            vRt.offsetMin = new Vector2(8, 8);
            vRt.offsetMax = new Vector2(-8, -8);
            vpGo.GetComponent<Image>().color = new Color(0, 0, 0, 0.01f);
            vpGo.GetComponent<Mask>().showMaskGraphic = false;

            var contentGo = new GameObject("Content",
                typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(vpGo.transform, false);
            var cRt = (RectTransform)contentGo.transform;
            cRt.anchorMin = new Vector2(0, 1);
            cRt.anchorMax = new Vector2(1, 1);
            cRt.pivot = new Vector2(0.5f, 1);
            cRt.sizeDelta = Vector2.zero;
            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 4;
            vlg.padding = new RectOffset(8, 8, 8, 8);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var fit = contentGo.GetComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _transcriptContent = cRt;

            _transcriptScroll = scrollGo.GetComponent<ScrollRect>();
            _transcriptScroll.horizontal = false;
            _transcriptScroll.vertical = true;
            _transcriptScroll.viewport = vRt;
            _transcriptScroll.content = cRt;
        }

        void BuildControlsRow(RectTransform body, float height)
        {
            var go = new GameObject("Controls", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            go.transform.SetParent(body, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.sizeDelta = new Vector2(0, height);
            rt.anchoredPosition = new Vector2(0, 4);
            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 12;
            hlg.padding = new RectOffset(8, 8, 0, 0);
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;

            _muteBtn = PillButton.Build(go.transform, "Mute");
            _muteBtn.Clicked += OnMuteClicked;

            _speakerBtn = PillButton.Build(go.transform, "Speaker");
            _speakerBtn.Clicked += OnSpeakerClicked;

            _callBtn = PillButton.Build(go.transform, "Call");
            _callBtn.Background.color = UiTokens.OliveAccent;
            _callBtn.Clicked += OnCallClicked;

            _endBtn = PillButton.Build(go.transform, "End");
            _endBtn.Background.color = UiTokens.WarningAccent;
            _endBtn.Clicked += OnEndClicked;

            // "Send to wrist" pill — minimizes the spatial panel and pops
            // the call into the wrist body. Call session keeps running.
            var sendToWristBtn = PillButton.Build(go.transform, "To wrist");
            sendToWristBtn.Background.color = UiTokens.PillButtonFill;
            sendToWristBtn.Clicked += OnSendToWristClicked;
        }

        // ---------- Lifecycle ----------

        void OnEnable()
        {
            _boot ??= FlowDotBootstrap.Instance;
            // Ready to mint as soon as the Characters service has loaded.
            if (_boot?.Characters != null && _boot.Characters.IsLoaded)
            {
                _state.MarkStoreLoaded();
            }
            UpdateForCharacter();
            ApplyStateToControls();
        }

        float _nextMemLogAt;
        // Tracks whether the wrist shell was visible last frame, so we can
        // detect "user put their hand back up after putting it down" and
        // replay the transcript log into the freshly-reactivated wrist
        // shell. Without this, any transcripts that arrived while the
        // wrist menu was hidden would be missing when the user reopens it.
        // Initial value true so the first frame doesn't trigger a spurious
        // rebuild.
        bool _wristShellWasActive = true;
        void Update()
        {
            // Detect wrist-menu reactivation (palm-up gesture closes/opens the
            // wrist menu without going through SetShape). When the parent
            // FlowDotPalmMenu reactivates, our wrist shell follows; we then
            // need to replay the transcript log because AppendTranscriptChunk
            // skipped writes while the shell was hidden.
            if (_currentShape == Shape.Wrist && _wristShell != null)
            {
                bool nowActive = _wristShell.gameObject.activeInHierarchy;
                if (nowActive && !_wristShellWasActive)
                {
                    RebuildWristTranscript();
                    RebuildToolStrip();
                    SyncWristHeader();
                }
                _wristShellWasActive = nowActive;
            }

            if (_state.Current == LiveCallStateMachine.State.Active)
            {
                var elapsed = DateTime.UtcNow - _connectedAt;
                string timer = $"{(int)elapsed.TotalMinutes:00}:{elapsed.Seconds:00}";
                if (_timerText != null) _timerText.text = timer;
                if (_wristTimerText != null) _wristTimerText.text = timer;
            }

            // Render at most one queued transcript chunk this frame. Producer
            // (AppendTranscriptChunk) only enqueues; the actual TMP element
            // creation happens here so a single 50-chunk burst spreads
            // across 50 frames (~700 ms at 72 fps) instead of blocking the
            // main thread for tens of seconds. See the
            // PendingTranscriptRenderCap comment for the rationale.
            DrainPendingTranscriptRenders();

            // Drain pending scroll-to-bottom requests AFTER Unity has had a
            // chance to lay out the canvas (which it does between frames in
            // CanvasRenderer.PreRender). Setting verticalNormalizedPosition
            // here gets a stable result without us calling
            // Canvas.ForceUpdateCanvases() inside the per-chunk hot path.
            if (_scrollsToPin.Count > 0)
            {
                for (int i = 0; i < _scrollsToPin.Count; i++)
                {
                    var s = _scrollsToPin[i];
                    if (s != null) s.verticalNormalizedPosition = 0f;
                }
                _scrollsToPin.Clear();
            }

            // Mem pressure breadcrumb runs UNCONDITIONALLY — last test the
            // log stopped at t=00:30 even though the OOM kill came 38 s
            // later, suggesting state flipped from Active during the
            // explosion. Logging from the GameObject's Update (which now
            // stays active across all shapes) gives us continuous coverage.
            if (Time.unscaledTime >= _nextMemLogAt)
            {
                _nextMemLogAt = Time.unscaledTime + 5f;
                long monoMB = GC.GetTotalMemory(false) / (1024 * 1024);
                long nativeMB = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024);
                long reservedMB = UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / (1024 * 1024);
                int tools = _toolEvents?.Events.Count ?? 0;
                int transcript = _transcriptLog.Count;
                string state = _state?.Current.ToString() ?? "?";
                TelemetryLogger.Info("CallView",
                    $"mem-pressure state={state} mono={monoMB}MB nativeAlloc={nativeMB}MB nativeReserved={reservedMB}MB toolEvents={tools} transcript={transcript}");
            }
        }

        void OnDisable()
        {
            _cts?.Cancel();
        }

        void OnStateChanged(LiveCallStateMachine.State s)
        {
            ApplyStateToControls();
            string label = s switch
            {
                LiveCallStateMachine.State.Idle => "Ready.",
                LiveCallStateMachine.State.Connecting => "Connecting…",
                LiveCallStateMachine.State.Active => "Listening",
                LiveCallStateMachine.State.Ended => "Call ended",
                _ => null,
            };
            if (label != null)
            {
                if (_statusText != null) _statusText.text = label;
                if (_wristStatusText != null) _wristStatusText.text = label;
            }
            // Drive the persistent Call nav circle: appear on Active, vanish
            // on Ended/Idle. Look up the controller include-inactive because
            // the wrist menu may be hidden (palm-down).
            try
            {
                var ctrl = FindFirstObjectByType<FlowDotPanelController>(FindObjectsInactive.Include);
                if (ctrl != null)
                {
                    if (s == LiveCallStateMachine.State.Active) ctrl.EnsureCallNavCircle();
                    else if (s == LiveCallStateMachine.State.Ended || s == LiveCallStateMachine.State.Idle)
                        ctrl.RemoveCallNavCircle();
                }
            }
            catch (Exception ex) { TelemetryLogger.Warn("CallView", $"nav-circle wire failed: {ex.Message}"); }
        }

        void ApplyStateToControls()
        {
            bool active = _state.Current == LiveCallStateMachine.State.Active
                       || _state.Current == LiveCallStateMachine.State.Connecting;
            // Spatial controls
            if (_callBtn != null) _callBtn.gameObject.SetActive(!active);
            if (_endBtn != null) _endBtn.gameObject.SetActive(active);
            if (_muteBtn != null) _muteBtn.gameObject.SetActive(active);
            if (_speakerBtn != null) _speakerBtn.gameObject.SetActive(active);
            // Wrist controls (mirror)
            if (_wristCallBtn != null) _wristCallBtn.gameObject.SetActive(!active);
            if (_wristEndBtn != null) _wristEndBtn.gameObject.SetActive(active);
            if (_wristMuteBtn != null) _wristMuteBtn.gameObject.SetActive(active);
            // _wristOpenSpatialBtn — always visible (works in both states)
        }

        void UpdateForCharacter()
        {
            _boot ??= FlowDotBootstrap.Instance;
            var c = _boot?.Characters?.Selected;
            string name = c?.Name ?? "(pick a character)";
            if (_characterText != null) _characterText.text = name;
            if (_wristCharacterText != null) _wristCharacterText.text = name;
        }

        void SyncWristHeader()
        {
            UpdateForCharacter();
            // Force timer text to current value if a call is active.
            if (_state.Current == LiveCallStateMachine.State.Active)
            {
                var elapsed = DateTime.UtcNow - _connectedAt;
                if (_wristTimerText != null)
                    _wristTimerText.text = $"{(int)elapsed.TotalMinutes:00}:{elapsed.Seconds:00}";
            }
            // Sync the status label.
            if (_wristStatusText != null && _statusText != null)
                _wristStatusText.text = _statusText.text;
        }

        // ---------- Call lifecycle ----------

        async void OnCallClicked()
        {
            try
            {
                _boot ??= FlowDotBootstrap.Instance;
                if (_boot == null) { ShowStatus("Bootstrap not ready"); return; }
                if (!_boot.Auth.IsAuthenticated) { ShowStatus("Sign in first"); return; }
                var c = _boot.Characters?.Selected;
                if (c == null) { ShowStatus("Pick a character first"); return; }

                // Client-side voice-config pre-check (mobile parity).
                var check = CharacterVoiceConfigCheck.Check(c);
                if (!check.IsComplete)
                {
                    ShowStatus("Finish voice setup: missing " + string.Join(", ", check.Missing));
                    return;
                }

                // Mark the store loaded if not already (e.g. user opened CallView
                // before Characters had finished loading).
                if (_boot.Characters.IsLoaded) _state.MarkStoreLoaded();

                if (!_state.TryBeginMint())
                {
                    TelemetryLogger.Warn("CallView", "TryBeginMint refused — already minting / not loaded");
                    return;
                }

                _cts?.Cancel();
                _cts = new CancellationTokenSource();
                // Wipe every per-session UI artifact from any prior call —
                // transcript log, pending renders, permission queue, tool
                // chips, timer text, mute/speaker toggles. Without this the
                // next call inherits the previous session's UI and the user
                // sees a stuck timer + stale transcripts when switching
                // characters.
                ResetCallSessionUi();

                var req = new LiveKitTokenRequest
                {
                    character_id = c.Id,
                    audio_provider = c.VoiceProvider,
                    voice_id = c.VoiceId,
                    tts_model = c.TtsModel,
                    llm_provider = c.LlmProvider,
                    llm_model = c.LlmModel,
                    llm_temperature = c.LlmTemperature ?? 0.7f,
                    stt_provider = c.SttProvider,
                    stt_model = c.SttModel,
                };
                var api = new LiveKitApi(_boot.Hub, _boot.OAuth);
                LiveKitTokenResponse resp;
                try
                {
                    resp = await api.IssueTokenAsync(req, _cts.Token);
                }
                catch (CharacterVoiceConfigIncompleteException ex)
                {
                    _state.MarkError();
                    ShowStatus("Voice setup incomplete: missing " + string.Join(", ", ex.Missing));
                    _state.Reset();
                    return;
                }
                catch (LiveCallQuotaExceededException ex)
                {
                    _state.MarkError();
                    ShowStatus($"Call cap reached ({ex.Current}/{ex.Limit} on {ex.Tier}).");
                    _state.Reset();
                    return;
                }

                _activeRoom = resp.room;

#if FLOWDOT_LIVEKIT
                // Hand off to the LiveKitRoomBinding — it opens the Room,
                // publishes the mic, and pumps DataReceived → OnIncomingFrame.
                EnsureBinding();
                ShowStatus($"Connecting to {c.Name}…");
                StartCoroutine(_binding.Connect(
                    resp.url,
                    resp.token,
                    OnIncomingFrame,
                    onConnected: () =>
                    {
                        _state.MarkActive();
                        _connectedAt = DateTime.UtcNow;
                        ShowStatus("Listening");
                        TelemetryLogger.Info("CallView", $"LiveKit join OK: room={resp.room}");
                    },
                    onDisconnected: () =>
                    {
                        TelemetryLogger.Info("CallView", "Room disconnected");
                        _state.MarkEnded();
                        _state.Reset();
                    },
                    onError: msg =>
                    {
                        TelemetryLogger.Warn("CallView", $"LiveKit error: {msg}");
                        _state.MarkError();
                        ShowStatus("Call failed: " + msg);
                        // Best-effort release the freshly-minted room.
                        _ = SafeReleaseAsync(resp.room);
                        _state.Reset();
                    },
                    onTranscript: (role, text) => AppendTranscript(role, text)));
#else
                // SDK-disabled path: surface the room name + IMMEDIATELY end
                // the session so the live_sessions row releases. Without this
                // every dry-run Call leaks a row and the user hits the per-
                // user concurrent-call cap (LIVE_007) until the Hub's auto-
                // reaper sweeps (default 60 min).
                ShowStatus($"Token minted, room={resp.room} (LiveKit SDK not yet installed) — releasing");
                TelemetryLogger.Info("CallView",
                    $"Token mint OK: room={resp.room} url={resp.url}. Skip room-join (FLOWDOT_LIVEKIT not defined)");
                try { await api.EndSessionAsync(resp.room, _cts.Token); }
                catch (Exception relEx) { TelemetryLogger.Warn("CallView", $"release failed (best-effort): {relEx.Message}"); }
                _activeRoom = null;
                _state.MarkEnded();
                _state.Reset();
#endif
            }
            catch (System.Exception ex)
            {
                _state.MarkError();
                ShowStatus($"Call failed: {ex.Message}");
                TelemetryLogger.Error("CallView", ex);
                _state.Reset();
            }
        }

        async void OnEndClicked()
        {
            try
            {
                if (_boot == null || string.IsNullOrEmpty(_activeRoom))
                {
                    ShowStatus("No active call");
                    return;
                }
                ShowStatus("Ending…");
                var api = new LiveKitApi(_boot.Hub, _boot.OAuth);
                // CALLING.md §15 invariant: end-session BEFORE Disconnect so
                // the Hub immediately releases the row even if the LiveKit
                // webhook for participant_left is delayed.
                await api.EndSessionAsync(_activeRoom);
                if (_binding != null) _binding.Disconnect();
                _activeRoom = null;
                _state.MarkEnded();
                ShowStatus("Call ended");
                _state.Reset();
                // Wipe per-session UI so the next call starts clean even if
                // the user switches characters or reopens the view.
                ResetCallSessionUi();
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("CallView", ex);
                ShowStatus($"End error: {ex.Message}");
                _state.Reset();
                ResetCallSessionUi();
            }
        }

        async System.Threading.Tasks.Task SafeReleaseAsync(string room)
        {
            try
            {
                if (string.IsNullOrEmpty(room) || _boot == null) return;
                var api = new LiveKitApi(_boot.Hub, _boot.OAuth);
                await api.EndSessionAsync(room);
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Warn("CallView", $"release ignored: {ex.Message}");
            }
        }

        void EnsureBinding()
        {
            if (_binding == null)
            {
                _binding = gameObject.GetComponent<LiveKitRoomBinding>();
                if (_binding == null) _binding = gameObject.AddComponent<LiveKitRoomBinding>();
                // The binding tears the room down on OnApplicationPause(true);
                // we still need to release the live_sessions row server-side
                // and flip the call into Ended state so the UI updates and
                // the persistent nav-circle vanishes. Subscribe-once via
                // EnsureBinding so a second Call tap on the same view doesn't
                // double-register the handler.
                _binding.OnPausedDuringCall -= HandleAppPaused;
                _binding.OnPausedDuringCall += HandleAppPaused;
            }
        }

        // Invoked from LiveKitRoomBinding when the OS pauses the activity
        // mid-call (Guardian boundary, headset removal, system overlay).
        // The binding itself has already torn the room down by the time we
        // run; our job is to release the Hub-side live_sessions row and
        // surface the end-state to the UI.
        void HandleAppPaused()
        {
            if (string.IsNullOrEmpty(_activeRoom))
            {
                _state.MarkEnded();
                _state.Reset();
                ResetCallSessionUi();
                return;
            }
            TelemetryLogger.Info("CallView", $"app paused — releasing room {_activeRoom}");
            // Fire-and-forget: the binding has already disconnected, the
            // user can't see the UI during the pause, and we want this
            // running on the way out without blocking the main thread.
            _ = SafeReleaseAsync(_activeRoom);
            _activeRoom = null;
            _state.MarkEnded();
            ShowStatus("Call ended (app paused)");
            _state.Reset();
            ResetCallSessionUi();
        }

        void PublishDecisionToRoom(string json)
        {
            if (_binding == null || !_binding.IsConnected) return;
            _binding.PublishDecisionJson(json);
        }

        void OnMuteClicked()
        {
            _muted = !_muted;
            if (_muteBtn != null) _muteBtn.SetText(_muted ? "Unmute" : "Mute");
            if (_binding != null) _binding.SetMicMuted(_muted);
            TelemetryLogger.Info("CallView", $"Mute={_muted}");
        }

        void OnSpeakerClicked()
        {
            _speakerOn = !_speakerOn;
            if (_speakerBtn != null) _speakerBtn.SetText(_speakerOn ? "Speaker" : "Earpiece");
            TelemetryLogger.Info("CallView", $"Speaker={_speakerOn}");
        }

        // ---------- Public hook points (called by the LiveKit binding) ----------

        /// <summary>Called by the LiveKit binding for every JSON frame
        /// received on the data channel. Routes to the right handler.</summary>
        public void OnIncomingFrame(string json)
        {
            switch (DataChannelParser.PeekKind(json))
            {
                case DataChannelParser.Kind.ToolPermissionRequest:
                    HandlePermissionRequest(DataChannelParser.ParsePermissionRequest(json), json);
                    break;
                case DataChannelParser.Kind.ToolEvent:
                    var ev = DataChannelParser.ParseToolEvent(json);
                    if (ev != null) _toolEvents.Add(ev);
                    break;
                case DataChannelParser.Kind.Error:
                    var err = DataChannelParser.ParseErrorFrame(json);
                    if (err != null)
                    {
                        _state.MarkError();
                        ShowStatus("Agent error: " + (err.message ?? "(unknown)"));
                    }
                    break;
            }
        }

        /// <summary>Append a transcript line. Called by the LiveKit binding
        /// when a TranscriptionReceived event lands.</summary>
        public void AppendTranscript(string role, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            // Log the full pre-chunk text so the next crash trace records
            // exactly what the agent said in the moments before the OOM.
            // FIX_CALLING.md §"What I do not yet know" flagged this as the
            // load-bearing missing data point — every previous crash had
            // only `transcript=N` (count), never the words.
            TelemetryLogger.Info("CallView",
                $"transcript role={role} len={text.Length} text={text}");
            // Bump the binding's per-second counter so binding-tick can
            // correlate chunk arrival rate with native-memory growth.
            if (_binding != null) _binding.RecordTranscriptChunk();
            // Split long text into ≤TranscriptChunkMaxChars chunks BEFORE
            // creating any TMP element. TMP rebuilds the entire text mesh
            // synchronously on the main thread; a multi-thousand-char
            // string blocks for seconds and lets the LiveKit FFI thread
            // burn native memory until Android OOM-kills us.
            int n = text.Length;
            if (n <= TranscriptChunkMaxChars)
            {
                AppendTranscriptChunk(role, text);
            }
            else
            {
                int offset = 0;
                while (offset < n)
                {
                    int len = Math.Min(TranscriptChunkMaxChars, n - offset);
                    AppendTranscriptChunk(role, text.Substring(offset, len));
                    offset += len;
                }
            }
            // Wrist shell shows only the last N lines — trim the front
            // when we exceed the cap so the user always sees recent traffic.
            TrimWristTranscript();
            TrimSpatialTranscript();
        }

        void AppendTranscriptChunk(string role, string chunk)
        {
            // Producer side is now SYNCHRONOUSLY CHEAP — append to the in-
            // memory log + enqueue a render request. The actual TMP element
            // creation happens in Update at a per-frame cap (one render per
            // frame). This guarantees the main thread stays responsive even
            // when the agent reads back a long tool result that splits into
            // many chunks; without the cap, a synchronous `for` over 50+
            // chunks freezes Unity for tens of seconds, which lets the FFI's
            // UnitySynchronizationContext queue (TextStreamReaderEvent,
            // RoomEvent, etc. — see FFIClient.cs:280-300) absorb GBs of
            // protobuf events before lowmemorykiller SIGKILL.
            // Reference: device-log trace 2026-05-02 17:56:41 — auto-approve
            // list_workflows → 24 s freeze → kill at 6.6 GB.
            _transcriptLog.Add(new TranscriptEntry { Role = role, Text = chunk });
            _pendingTranscriptRender.Enqueue(new PendingTranscriptChunk { Role = role, Text = chunk });
            // Cap the pending queue: the user only ever sees the latest 3
            // (wrist) or 60 (spatial) lines — older queued items are
            // unreachable. Drop oldest to keep the queue bounded under
            // pathological agent burst patterns.
            while (_pendingTranscriptRender.Count > PendingTranscriptRenderCap)
                _pendingTranscriptRender.Dequeue();
        }

        struct PendingTranscriptChunk { public string Role; public string Text; }
        readonly Queue<PendingTranscriptChunk> _pendingTranscriptRender = new Queue<PendingTranscriptChunk>();
        // Generous cap — way larger than the visible 60 spatial lines so we
        // don't drop legitimate transcript history during normal flow, but
        // still bounded so a runaway agent reply can't grow the queue
        // without limit.
        const int PendingTranscriptRenderCap = 200;
        // Render at most this many queued chunks per Update tick. 1 keeps the
        // main thread budget < ~50 ms per frame even for large TMP rebuilds
        // on Quest 3. With 72 fps that drains ~70 chunks/sec — fast enough
        // to keep up with any real-world agent reply.
        const int TranscriptChunksPerFrame = 1;

        void DrainPendingTranscriptRenders()
        {
            if (_pendingTranscriptRender.Count == 0) return;
            // Resolve which shell is visible ONCE per frame, not per chunk.
            bool wristActive = _currentShape == Shape.Wrist
                && _wristShell != null && _wristShell.gameObject.activeInHierarchy;
            bool spatialActive = _currentShape == Shape.Spatial
                && _panel != null && _panel.IsRendered;

            // Fast-skip: if no shell is visible right now, drop the queued
            // renders entirely. The transcript log still has them; the next
            // shape switch / wrist-reactivate will replay from
            // _transcriptLog via Rebuild{Wrist,Spatial}Transcript. This is
            // the critical case for the user-puts-palm-down scenario during
            // a long agent reply.
            if (!wristActive && !spatialActive)
            {
                _pendingTranscriptRender.Clear();
                return;
            }

            int budget = TranscriptChunksPerFrame;
            while (budget-- > 0 && _pendingTranscriptRender.Count > 0)
            {
                var p = _pendingTranscriptRender.Dequeue();
                if (spatialActive)
                    AppendTranscriptToShell(_transcriptContent, _transcriptScroll, p.Role, p.Text, isWrist: false);
                if (wristActive)
                    AppendTranscriptToShell(_wristTranscriptContent, _wristTranscriptScroll, p.Role, p.Text, isWrist: true);
            }
            // Trim AFTER each batch render — keeps the visible row count
            // bounded so the next render's layout stays cheap.
            TrimWristTranscript();
            TrimSpatialTranscript();
        }

        void TrimSpatialTranscript()
        {
            if (_transcriptContent == null) return;
            int destroyed = 0;
            while (_transcriptContent.childCount > SpatialTranscriptMaxLines)
            {
                Destroy(_transcriptContent.GetChild(0).gameObject);
                destroyed++;
                if (destroyed > 1000)
                {
                    TelemetryLogger.Warn("CallView",
                        $"trim-spatial-runaway destroyed={destroyed} remaining={_transcriptContent.childCount}");
                    break;
                }
            }
            // Keep the in-memory log bounded too so wrist-shell rebuilds
            // (RebuildWristTranscript) don't replay an ever-growing list.
            int excess = _transcriptLog.Count - SpatialTranscriptMaxLines;
            if (excess > 0) _transcriptLog.RemoveRange(0, excess);
        }

        void AppendTranscriptToShell(RectTransform content, ScrollRect scroll,
            string role, string text, bool isWrist)
        {
            if (content == null) return;
            var go = new GameObject("turn", typeof(RectTransform));
            go.transform.SetParent(content, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();

            bool isUser = string.Equals(role, "user", StringComparison.OrdinalIgnoreCase);
            string header;
            string subtitle = null;
            if (isUser)
            {
                header = "You";
            }
            else
            {
                _boot ??= FlowDotBootstrap.Instance;
                string charName = _boot?.Characters?.Selected?.Name;
                header = string.IsNullOrEmpty(charName) ? "FlowDot" : charName;
                subtitle = _boot?.Agent?.ProviderChain;
            }

            // Mirror the chat bubble layout from AgentSpatialView: header on
            // its own line, dim provider-chain subtitle for assistant turns,
            // body underneath.
            tmp.text = !string.IsNullOrEmpty(subtitle)
                ? $"<b>{header}</b>\n<size=70%><color=#9AA4B0>{subtitle}</color></size>\n{text}"
                : $"<b>{header}:</b> {text}";
            tmp.fontSize = 18;
            tmp.color = isUser
                ? new Color(0.85f, 0.85f, 0.85f, 1f)
                : UiTokens.OliveAccent;
            tmp.raycastTarget = false;
            // Word-wrap reflection — TMP version-tolerant.
            var t = tmp.GetType();
            var p = t.GetProperty("textWrappingMode");
            if (p != null) p.SetValue(tmp, System.Enum.ToObject(p.PropertyType, 1));
            else
            {
                var legacy = t.GetProperty("enableWordWrapping");
                if (legacy != null) legacy.SetValue(tmp, true);
            }
            // Mark the scroll for an auto-pin-to-bottom on the next Update tick.
            // The previous version called Canvas.ForceUpdateCanvases() + set
            // verticalNormalizedPosition = 0f synchronously here. ForceUpdateCanvases
            // is a *global* Unity call: it iterates every enabled canvas in the
            // scene and forces a full mesh + layout rebuild. Two of those per
            // chunk (spatial + wrist) during a long agent response burned
            // hundreds of milliseconds per chunk on Quest 3, blocked the main
            // thread for tens of seconds, and let the FFI's
            // UnitySynchronizationContext queue swallow GBs of native memory
            // before lowmemorykiller killed us. Defer the scroll instead — Unity
            // lays out canvases at end-of-frame anyway; one frame of "not yet
            // pinned to bottom" is invisible to the user.
            if (scroll != null) _scrollsToPin.Add(scroll);
        }

        // ScrollRects whose verticalNormalizedPosition needs to be pinned to 0
        // on the next Update tick (after Unity's normal canvas rebuild has run).
        // Replaces the synchronous `Canvas.ForceUpdateCanvases()` per chunk that
        // used to block the main thread during burst transcript writes.
        readonly List<ScrollRect> _scrollsToPin = new List<ScrollRect>();

        void TrimWristTranscript()
        {
            if (_wristTranscriptContent == null) return;
            int destroyed = 0;
            while (_wristTranscriptContent.childCount > WristTranscriptMaxLines)
            {
                Destroy(_wristTranscriptContent.GetChild(0).gameObject);
                destroyed++;
                if (destroyed > 1000)
                {
                    TelemetryLogger.Warn("CallView",
                        $"trim-wrist-runaway destroyed={destroyed} remaining={_wristTranscriptContent.childCount}");
                    break;
                }
            }
        }

        void RebuildWristTranscript()
        {
            if (_wristTranscriptContent == null) return;
            for (int i = _wristTranscriptContent.childCount - 1; i >= 0; i--)
            {
                Destroy(_wristTranscriptContent.GetChild(i).gameObject);
            }
            int start = Math.Max(0, _transcriptLog.Count - WristTranscriptMaxLines);
            for (int i = start; i < _transcriptLog.Count; i++)
            {
                var e = _transcriptLog[i];
                AppendTranscriptToShell(_wristTranscriptContent, _wristTranscriptScroll, e.Role, e.Text, isWrist: true);
            }
        }

        // Mirror of RebuildWristTranscript for the spatial shell. Needed because
        // AppendTranscriptChunk now only renders into the currently-visible
        // shell — so when the user switches from wrist back to spatial, the
        // spatial transcript needs a one-shot replay from _transcriptLog.
        void RebuildSpatialTranscript()
        {
            if (_transcriptContent == null) return;
            for (int i = _transcriptContent.childCount - 1; i >= 0; i--)
            {
                Destroy(_transcriptContent.GetChild(i).gameObject);
            }
            int start = Math.Max(0, _transcriptLog.Count - SpatialTranscriptMaxLines);
            for (int i = start; i < _transcriptLog.Count; i++)
            {
                var e = _transcriptLog[i];
                AppendTranscriptToShell(_transcriptContent, _transcriptScroll, e.Role, e.Text, isWrist: false);
            }
        }

        // ---------- Permission flow ----------

        void HandlePermissionRequest(ToolPermissionRequest req, string raw)
        {
            if (req == null) return;

            // Auto-approve via persistent grants (mobile parity §4.6).
            var match = CacheKeyMatcher.Match(req, _grants);
            if (match.Decision != CacheKeyMatcher.Decision.ShowDialog)
            {
                Publish(ToolPermissionDecision.Approve(req.requestId, match.Scope));
                TelemetryLogger.Info("CallView",
                    $"auto-approve {req.toolkitName}/{req.toolName} scope={match.Scope}");
                return;
            }

            // Modal queue — only one dialog at a time. Subsequent requests
            // wait until the current one resolves.
            _pendingRequests.Enqueue(new PendingPermission { Request = req, Raw = raw });
            ShowNextDialog();
        }

        void EnsurePermissionAlertSource()
        {
            if (_permissionAlertSource != null) return;
            try
            {
                _permissionAlertClip = Resources.Load<AudioClip>(PermissionAlertResourcePath);
                if (_permissionAlertClip == null)
                {
                    TelemetryLogger.Warn("CallView",
                        $"Permission alert clip not found at Resources/{PermissionAlertResourcePath}");
                    return;
                }
                _permissionAlertSource = gameObject.AddComponent<AudioSource>();
                _permissionAlertSource.clip = _permissionAlertClip;
                _permissionAlertSource.spatialBlend = 0f; // 2D — uniform regardless of head pose
                _permissionAlertSource.playOnAwake = false;
                _permissionAlertSource.loop = false;
                _permissionAlertSource.volume = 0.6f;
            }
            catch (Exception ex)
            {
                TelemetryLogger.Warn("CallView",
                    $"Permission alert source init failed: {ex.GetType().Name}: {ex.Message}");
            }
        }

        void PlayPermissionAlert()
        {
            EnsurePermissionAlertSource();
            if (_permissionAlertSource == null || _permissionAlertClip == null) return;
            try { _permissionAlertSource.PlayOneShot(_permissionAlertClip); }
            catch (Exception ex)
            {
                TelemetryLogger.Warn("CallView",
                    $"Permission alert play failed: {ex.GetType().Name}: {ex.Message}");
            }
        }

        void ShowNextDialog()
        {
            if (_activeDialog != null) return;
            if (_pendingRequests.Count == 0) return;
            var pending = _pendingRequests.Dequeue();
            var req = pending.Request;

            string toolName = !string.IsNullOrEmpty(req.toolTitle) ? req.toolTitle : req.toolName;
            string toolkitName = !string.IsNullOrEmpty(req.toolkitTitle) ? req.toolkitTitle : req.toolkitName;
            string description = string.IsNullOrEmpty(req.toolDescription)
                ? $"The agent wants to call {toolName} from {toolkitName}."
                : req.toolDescription;
            string inputsPreview = DataChannelParser.ExtractInputsJson(pending.Raw);
            bool isPerQuery = string.Equals(req.cacheKeyStrategy,
                CacheKeyStrategies.ToolPlusQuery, StringComparison.Ordinal);

            // Permission gate ALWAYS renders in the wrist body (consistent UX
            // regardless of call shape). Play the alert cue FIRST so the
            // sound starts even if the wrist body is currently hidden
            // (palm-down) — the user hears it from the always-active spatial
            // panel host and raises their palm to see the prompt. The wrist
            // body container is wired via Mount(body) at view registration;
            // if missing the dialog auto-denies as a fail-safe so the agent
            // worker doesn't hang.
            PlayPermissionAlert();
            _activeDialog = ToolPermissionDialog.Build(
                _wristBodyContainer,
                toolName, toolkitName,
                description, inputsPreview,
                isPerQuery,
                result => OnPermissionResolved(req, result));
        }

        void OnPermissionResolved(ToolPermissionRequest req, ToolPermissionDialog.Result result)
        {
            try
            {
                bool approved = result.Decision == PermissionDecisions.Approve;

                // Persist tool/toolkit-scope grants to the local cache so
                // future identical requests auto-approve without prompting.
                if (approved)
                {
                    if (result.Scope == PermissionScopes.Tool)
                    {
                        string exactKey = !string.IsNullOrEmpty(req.cacheKey)
                            ? req.cacheKey
                            : CacheKeyMatcher.BuildToolKey(req.toolkitName, req.toolName);
                        if (!string.IsNullOrEmpty(exactKey)) _grants.Add(exactKey);
                    }
                    else if (result.Scope == PermissionScopes.Toolkit)
                    {
                        string wildcard = CacheKeyMatcher.BuildToolkitWildcard(req.toolkitName);
                        if (!string.IsNullOrEmpty(wildcard)) _grants.Add(wildcard);
                    }
                    Publish(ToolPermissionDecision.Approve(req.requestId, result.Scope));
                }
                else
                {
                    Publish(ToolPermissionDecision.Deny(req.requestId));
                }
                TelemetryLogger.Info("CallView",
                    $"permission {result.Decision}/{result.Scope} for {req.toolkitName}/{req.toolName}");
            }
            finally
            {
                _activeDialog = null;
                ShowNextDialog();
            }
        }

        struct PendingPermission
        {
            public ToolPermissionRequest Request;
            public string Raw;
        }

        void Publish(ToolPermissionDecision decision)
        {
            string json = DataChannelParser.Serialize(decision);
            OnPublishDecision?.Invoke(json);
        }

        // ---------- UI helpers ----------

        void RebuildToolStrip()
        {
            int n = _toolEvents.Events.Count;
            RebuildStripInto(_stripContent, _toolStripHint, n);
            RebuildStripInto(_wristStripContent, _wristStripHint, n);
        }

        void RebuildStripInto(RectTransform stripContent, TextMeshProUGUI hint, int eventCount)
        {
            if (stripContent == null) return;
            for (int i = stripContent.childCount - 1; i >= 0; i--)
            {
                Destroy(stripContent.GetChild(i).gameObject);
            }
            if (hint != null) hint.gameObject.SetActive(eventCount == 0);
            for (int i = 0; i < eventCount; i++)
            {
                BuildChip(stripContent, _toolEvents.Events[i]);
            }
        }

        void BuildChip(RectTransform parent, ToolEvent ev)
        {
            var go = new GameObject($"chip_{ev.eventId}",
                typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = 36;
            le.minHeight = 36;
            // Min width keeps even short labels (e.g., "x", "ok") from
            // collapsing to a sliver if the ContentSizeFitter ever sees a
            // sub-pixel preferredWidth from TMP during the first layout pass.
            le.minWidth = 56;
            le.flexibleWidth = 0;
            var bg = go.GetComponent<Image>();
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = ToolkitColor(ev.toolkitName);

            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(go.transform, false);
            var lRt = (RectTransform)labelGo.transform;
            lRt.anchorMin = Vector2.zero;
            lRt.anchorMax = Vector2.one;
            lRt.offsetMin = new Vector2(10, 0);
            lRt.offsetMax = new Vector2(-10, 0);
            var label = labelGo.AddComponent<TextMeshProUGUI>();
            string title = !string.IsNullOrEmpty(ev.toolTitle) ? ev.toolTitle : ev.toolName;
            string glyph = ev.phase switch
            {
                ToolEventPhases.Started => "...",
                ToolEventPhases.Completed => "ok",
                ToolEventPhases.Failed => "x",
                _ => "",
            };
            label.text = $"{title}  {glyph}";
            label.fontSize = 14;
            label.color = Color.white;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            // Pills must NOT word-wrap. With wrapping on (TMP default), the
            // chip's ContentSizeFitter reads the label's "smallest possible
            // wrapped width" — which collapses to ~1 char wide. NoWrap forces
            // TMP to report the full unwrapped text width as preferredWidth,
            // which the ContentSizeFitter then uses to size the chip.
            // Property name varies across TMP versions: textWrappingMode in
            // newer (uses TextWrappingModes enum, 0=NoWrap), enableWordWrapping
            // in older. Reflect to stay version-tolerant.
            var lt = label.GetType();
            var modeProp = lt.GetProperty("textWrappingMode");
            if (modeProp != null) modeProp.SetValue(label, System.Enum.ToObject(modeProp.PropertyType, 0));
            else
            {
                var legacyProp = lt.GetProperty("enableWordWrapping");
                if (legacyProp != null) legacyProp.SetValue(label, false);
            }

            var fit = go.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fit.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
        }

        static Color ToolkitColor(string toolkitName)
        {
            // Mobile uses tokens.primary/secondary/warning/info; we approximate
            // with FlowDot-VR palette here.
            return toolkitName switch
            {
                "flowdot-core" => UiTokens.OliveAccent,
                "flowdot-knowledge" => new Color(0.30f, 0.45f, 0.78f, 0.85f),
                "flowdot-email" => UiTokens.WarningAccent,
                "flowdot-research" => new Color(0.46f, 0.32f, 0.74f, 0.85f),
                _ => new Color(0.30f, 0.36f, 0.46f, 0.85f),
            };
        }

        void ClearTranscript()
        {
            if (_transcriptContent == null) return;
            for (int i = _transcriptContent.childCount - 1; i >= 0; i--)
            {
                Destroy(_transcriptContent.GetChild(i).gameObject);
            }
        }

        // Reset every per-session piece of UI state so the next call starts
        // from a clean slate. Called on End (so the user sees an immediate
        // reset) AND at the start of OnCallClicked (defensive — covers the
        // case where end was skipped, e.g. an error path that didn't run
        // OnEndClicked).
        //
        // Does NOT touch _binding (kept across calls — its Disconnect already
        // tore down the room state) or _state (the LiveCallStateMachine has
        // its own Reset and is the source of truth for session phase).
        void ResetCallSessionUi()
        {
            // In-memory transcript history.
            _transcriptLog.Clear();
            _pendingTranscriptRender.Clear();
            // Permission queue + active dialog from prior session.
            _pendingRequests.Clear();
            if (_activeDialog != null)
            {
                try { Destroy(_activeDialog.gameObject); } catch { /* best-effort */ }
                _activeDialog = null;
            }
            // Tool-event chip strip.
            _toolEvents.Clear();
            // Spatial transcript children.
            if (_transcriptContent != null)
            {
                for (int i = _transcriptContent.childCount - 1; i >= 0; i--)
                    Destroy(_transcriptContent.GetChild(i).gameObject);
            }
            // Wrist transcript children.
            if (_wristTranscriptContent != null)
            {
                for (int i = _wristTranscriptContent.childCount - 1; i >= 0; i--)
                    Destroy(_wristTranscriptContent.GetChild(i).gameObject);
            }
            // Tool strip chips on both shells.
            RebuildToolStrip();
            // Reset timer texts so the user doesn't see the prior session's
            // elapsed time bleed into the new call before onConnected fires.
            _connectedAt = default;
            if (_timerText != null) _timerText.text = "00:00";
            if (_wristTimerText != null) _wristTimerText.text = "00:00";
            // Reset toggle controls so the new session opens with default
            // mic-on / speaker-on.
            _muted = false;
            _speakerOn = true;
            if (_muteBtn != null) _muteBtn.SetText("Mute");
            if (_wristMuteBtn != null) _wristMuteBtn.SetText("Mute");
            if (_speakerBtn != null) _speakerBtn.SetText("Speaker");
            // Pin queue is per-frame transient; clear so we don't pin a
            // ScrollRect that was just destroyed.
            _scrollsToPin.Clear();
        }

        void ShowStatus(string msg)
        {
            if (_statusText != null) _statusText.text = msg;
            if (_wristStatusText != null) _wristStatusText.text = msg;
            TelemetryLogger.Info("CallView", msg);
        }

        // ---------- Shape switch button handlers ----------

        void OnSendToWristClicked()
        {
            SetShape(Shape.Wrist);
            // Re-show the call as the wrist body's active view so the user
            // sees their compact call. Goes through the controller so the
            // nav-circle olive ring lights on "call".
            try
            {
                var ctrl = FindFirstObjectByType<FlowDotPanelController>(FindObjectsInactive.Include);
                ctrl?.ShowView("call");
            }
            catch (Exception ex) { TelemetryLogger.Warn("CallView", $"send-to-wrist nav failed: {ex.Message}"); }
        }

        void OnOpenInSpaceClicked()
        {
            // Promote shape FIRST so the wrist shell hides + spatial panel
            // shows. Then auto-pin the spatial panel so the subsequent
            // ShowView("settings") doesn't reflexively call SetVisible(false)
            // on us and tear the panel down.
            SetShape(Shape.Spatial);
            _panel?.SetPinned(true);
            try
            {
                var ctrl = FindFirstObjectByType<FlowDotPanelController>(FindObjectsInactive.Include);
                if (ctrl != null)
                {
                    _panel?.Recall(ctrl.HeadCamera);
                    // Pop the wrist body back to settings — user has the
                    // spatial panel visible now and Settings is a safe
                    // landing spot for the body slot.
                    ctrl.ShowView("settings");
                }
            }
            catch (Exception ex) { TelemetryLogger.Warn("CallView", $"open-in-space nav failed: {ex.Message}"); }
        }

        // ---------- Wrist shell construction ----------

        void BuildWristShell()
        {
            if (_wristBodyContainer == null)
            {
                TelemetryLogger.Warn("CallView", "BuildWristShell: no body container — Mount() not called");
                return;
            }

            // Shell root: fills the wrist body container.
            var go = new GameObject("CallWristShell", typeof(RectTransform));
            go.transform.SetParent(_wristBodyContainer, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            _wristShell = rt;

            // Header: name on left, timer on right, 32 px tall.
            var header = AddChild(rt, "Header", 32);
            var name = AddTmp(header, "Name", anchorL: 0, anchorR: 0.6f);
            name.fontSize = 16;
            name.fontStyle = FontStyles.Bold;
            name.color = Color.white;
            name.alignment = TextAlignmentOptions.MidlineLeft;
            _wristCharacterText = name;

            var timer = AddTmp(header, "Timer", anchorL: 0.6f, anchorR: 1f);
            timer.fontSize = 16;
            timer.color = UiTokens.StatusColor;
            timer.alignment = TextAlignmentOptions.MidlineRight;
            timer.text = "00:00";
            _wristTimerText = timer;

            // Status row, 24 px tall.
            var status = AddChild(rt, "Status", 24);
            var statusTmp = AddTmp(status, "StatusText", anchorL: 0, anchorR: 1f);
            statusTmp.fontSize = 14;
            statusTmp.color = UiTokens.StatusColor;
            statusTmp.alignment = TextAlignmentOptions.Center;
            statusTmp.text = "Ready.";
            _wristStatusText = statusTmp;

            // Tool strip (compact horizontal scroll), 32 px.
            BuildWristToolStrip(rt, height: 32);

            // Controls row at the bottom (44 px).
            BuildWristControls(rt, height: 44);

            // Transcript fills the rest between status+strip and controls.
            BuildWristTranscript(rt, topInset: 32 + 24 + 32 + 8, bottomInset: 44 + 8);
        }

        RectTransform AddChild(RectTransform parent, string name, float height)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(0, height);
            // Stack children top-down based on existing siblings' total height.
            float yOffset = 0;
            for (int i = 0; i < parent.childCount - 1; i++)
            {
                var sib = parent.GetChild(i) as RectTransform;
                if (sib != null) yOffset += sib.sizeDelta.y + 4;
            }
            rt.anchoredPosition = new Vector2(0, -yOffset);
            return rt;
        }

        TextMeshProUGUI AddTmp(RectTransform parent, string name, float anchorL, float anchorR)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(anchorL, 0);
            rt.anchorMax = new Vector2(anchorR, 1);
            rt.offsetMin = new Vector2(4, 0);
            rt.offsetMax = new Vector2(-4, 0);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.raycastTarget = false;
            // Wrist shell is narrow (≈344 px wide); long character names,
            // status strings, and tool labels must truncate rather than
            // bleed past their anchor band into siblings or off the panel.
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            return tmp;
        }

        void BuildWristToolStrip(RectTransform parent, float height)
        {
            var scrollGo = new GameObject("ToolStrip",
                typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            scrollGo.transform.SetParent(parent, false);
            var rt = (RectTransform)scrollGo.transform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.sizeDelta = new Vector2(0, height);
            rt.anchoredPosition = new Vector2(0, -(32 + 24 + 4));
            var bg = scrollGo.GetComponent<Image>();
            bg.color = new Color(0, 0, 0, 0.18f);
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;

            var vpGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            vpGo.transform.SetParent(scrollGo.transform, false);
            var vRt = (RectTransform)vpGo.transform;
            vRt.anchorMin = Vector2.zero;
            vRt.anchorMax = Vector2.one;
            vRt.offsetMin = new Vector2(4, 4);
            vRt.offsetMax = new Vector2(-4, -4);
            vpGo.GetComponent<Image>().color = new Color(0, 0, 0, 0.01f);
            vpGo.GetComponent<Mask>().showMaskGraphic = false;

            var contentGo = new GameObject("Content",
                typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(vpGo.transform, false);
            var cRt = (RectTransform)contentGo.transform;
            cRt.anchorMin = new Vector2(0, 0);
            cRt.anchorMax = new Vector2(0, 1);
            cRt.pivot = new Vector2(0, 0.5f);
            var hlg = contentGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4;
            hlg.padding = new RectOffset(2, 2, 0, 0);
            hlg.childControlWidth = false;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            var fit = contentGo.GetComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            _wristStripContent = cRt;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.viewport = vRt;
            scroll.content = cRt;

            var hintGo = new GameObject("Hint", typeof(RectTransform));
            hintGo.transform.SetParent(vpGo.transform, false);
            var hRt = (RectTransform)hintGo.transform;
            hRt.anchorMin = Vector2.zero;
            hRt.anchorMax = Vector2.one;
            hRt.offsetMin = Vector2.zero;
            hRt.offsetMax = Vector2.zero;
            var hint = hintGo.AddComponent<TextMeshProUGUI>();
            hint.text = "(no tools yet)";
            hint.fontSize = 12;
            hint.color = new Color(1, 1, 1, 0.35f);
            hint.alignment = TextAlignmentOptions.Center;
            hint.raycastTarget = false;
            _wristStripHint = hint;
        }

        void BuildWristTranscript(RectTransform parent, float topInset, float bottomInset)
        {
            var scrollGo = new GameObject("Transcript",
                typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            scrollGo.transform.SetParent(parent, false);
            var rt = (RectTransform)scrollGo.transform;
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 1);
            rt.offsetMin = new Vector2(0, bottomInset);
            rt.offsetMax = new Vector2(0, -topInset);
            var bg = scrollGo.GetComponent<Image>();
            bg.color = new Color(0, 0, 0, 0.18f);
            bg.sprite = RoundedSpriteFactory.PillSprite;
            bg.type = Image.Type.Sliced;

            var vpGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            vpGo.transform.SetParent(scrollGo.transform, false);
            var vRt = (RectTransform)vpGo.transform;
            vRt.anchorMin = Vector2.zero;
            vRt.anchorMax = Vector2.one;
            vRt.offsetMin = new Vector2(6, 6);
            vRt.offsetMax = new Vector2(-6, -6);
            vpGo.GetComponent<Image>().color = new Color(0, 0, 0, 0.01f);
            vpGo.GetComponent<Mask>().showMaskGraphic = false;

            var contentGo = new GameObject("Content",
                typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(vpGo.transform, false);
            var cRt = (RectTransform)contentGo.transform;
            cRt.anchorMin = new Vector2(0, 1);
            cRt.anchorMax = new Vector2(1, 1);
            cRt.pivot = new Vector2(0.5f, 1);
            // Default GameObject sizeDelta is (100,100); without pinning to
            // zero the wrist transcript content was 100 px wider than the
            // viewport, which clipped each line by ~50 px on both edges
            // (text bleeds under the panel chrome).
            cRt.sizeDelta = Vector2.zero;
            cRt.anchoredPosition = Vector2.zero;
            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 2;
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var fit = contentGo.GetComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _wristTranscriptContent = cRt;
            _wristTranscriptScroll = scrollGo.GetComponent<ScrollRect>();
            _wristTranscriptScroll.horizontal = false;
            _wristTranscriptScroll.vertical = true;
            _wristTranscriptScroll.viewport = vRt;
            _wristTranscriptScroll.content = cRt;
        }

        void BuildWristControls(RectTransform parent, float height)
        {
            var go = new GameObject("Controls", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.sizeDelta = new Vector2(0, height);
            rt.anchoredPosition = new Vector2(0, 4);
            var hlg = go.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 4;
            hlg.padding = new RectOffset(4, 4, 0, 0);
            hlg.childAlignment = TextAnchor.MiddleCenter;
            // Let the layout group control widths so each pill stretches to
            // an even share of the narrow wrist body. PillButton's default
            // 160-px min width would overflow off-screen.
            hlg.childControlWidth = true;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = false;

            // While Idle, show Call (mint). While Active, show Mute + End.
            // ApplyStateToControls toggles their visibility based on state.
            _wristCallBtn = PillButton.Build(go.transform, "Call");
            _wristCallBtn.Background.color = UiTokens.OliveAccent;
            _wristCallBtn.Clicked += OnCallClicked;
            ApplyWristPillSize(_wristCallBtn);

            _wristMuteBtn = PillButton.Build(go.transform, "Mute");
            _wristMuteBtn.Clicked += OnMuteClicked;
            ApplyWristPillSize(_wristMuteBtn);

            _wristEndBtn = PillButton.Build(go.transform, "End");
            _wristEndBtn.Background.color = UiTokens.WarningAccent;
            _wristEndBtn.Clicked += OnEndClicked;
            ApplyWristPillSize(_wristEndBtn);

            _wristOpenSpatialBtn = PillButton.Build(go.transform, "Open");
            _wristOpenSpatialBtn.Background.color = UiTokens.PillButtonFill;
            _wristOpenSpatialBtn.Clicked += OnOpenInSpaceClicked;
            ApplyWristPillSize(_wristOpenSpatialBtn);

            // Sync visibility to current state immediately so a freshly-built
            // shell doesn't flash all 4 buttons before ApplyStateToControls.
            ApplyStateToControls();
        }

        static void ApplyWristPillSize(PillButton pill)
        {
            // Override PillButton's default 160-px min-width and add a
            // LayoutElement so the HorizontalLayoutGroup distributes
            // evenly across the narrow wrist body.
            var rt = (RectTransform)pill.transform;
            rt.sizeDelta = new Vector2(0, 36);
            var le = pill.gameObject.GetComponent<LayoutElement>();
            if (le == null) le = pill.gameObject.AddComponent<LayoutElement>();
            le.minWidth = 64;
            le.preferredWidth = 100;
            le.flexibleWidth = 1;
            le.preferredHeight = 36;
            // Smaller font so the label fits in the narrower pill.
            if (pill.Label != null) pill.Label.fontSize = 14;
        }
    }
}
