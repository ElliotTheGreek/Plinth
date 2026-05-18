using System.Collections.Generic;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FlowDot.VR.Agent;
using FlowDot.VR.Bootstrap;
using FlowDot.VR.Services;

namespace FlowDot.VR.UI
{
    /// <summary>
    /// Spatial chat panel. Components are wired in the Inspector:
    ///   - InputField: TMP input where the user types a message
    ///   - SendButton: triggers AgentRuntime.SendAsync
    ///   - MessageContainer: vertical layout group; chat bubbles instantiate here
    ///   - MessagePrefab: a TMP_Text prefab for each chat bubble
    /// Auto-creates a simple TMP-based bubble if MessagePrefab is null.
    /// </summary>
    public class FlowDotChatPanel : MonoBehaviour
    {
        [Header("Inputs")]
        public TMP_InputField InputField;
        public Button SendButton;

        [Header("Outputs")]
        public RectTransform MessageContainer;
        public ScrollRect ScrollRect;
        public TMP_Text MessagePrefab; // optional; falls back to a generated text element

        [Header("Style")]
        public Color UserColor = new Color(0.85f, 0.85f, 0.85f, 1f);
        public Color AssistantColor = new Color(0.302f, 0.565f, 0.478f, 1f); // olive

        FlowDotBootstrap _boot;
        CancellationTokenSource _sendCts;
        readonly List<TMP_Text> _bubbles = new List<TMP_Text>();

        // Guards against duplicate subscriptions when OnEnable fires multiple
        // times (which it does in the current scene — see logs showing two
        // back-to-back OnEnable cycles within 16ms). Without these guards we
        // either double-fire AppendMessage on every conversation event, or
        // double-trigger OnSendClicked from a single button click.
        bool _buttonListenerWired;
        bool _conversationSubscribed;

        void OnEnable()
        {
            // Register the button listener once. OnEnable can fire multiple
            // times rapidly (observed in logs); guard with _buttonListenerWired
            // so a second OnEnable doesn't double-fire OnSendClicked.
            if (SendButton != null && !_buttonListenerWired)
            {
                SendButton.onClick.AddListener(OnSendClicked);
                _buttonListenerWired = true;
                TelemetryLogger.Info("Chat", $"OnEnable: SendButton listener registered (button={SendButton.name})");
            }
            else if (SendButton == null)
            {
                TelemetryLogger.Warn("Chat", "OnEnable: SendButton is null — cannot register listener");
            }

            _boot = FlowDotBootstrap.Instance;
            if (_boot != null && _boot.Agent != null && !_conversationSubscribed)
            {
                _boot.Agent.Conversation.MessageAdded += AppendMessage;
                _conversationSubscribed = true;
                TelemetryLogger.Info("Chat", "OnEnable: subscribed to Conversation.MessageAdded");
            }
            else if (_boot == null || _boot.Agent == null)
            {
                TelemetryLogger.Warn("Chat",
                    $"OnEnable: bootstrap not ready (bootNull={(_boot == null)}); will retry binding in OnSendClicked");
            }
        }

        void OnDisable()
        {
            if (SendButton != null && _buttonListenerWired)
            {
                SendButton.onClick.RemoveListener(OnSendClicked);
                _buttonListenerWired = false;
            }
            if (_boot != null && _boot.Agent != null && _conversationSubscribed)
            {
                _boot.Agent.Conversation.MessageAdded -= AppendMessage;
                _conversationSubscribed = false;
            }
            _sendCts?.Cancel();
        }

        async void OnSendClicked()
        {
            // EVERY async void handler must wrap the whole body in try/catch
            // and log explicitly. The previous version silently returned on
            // every failure path, leaving us blind in adb logs.
            try
            {
                // Late-bind the bootstrap if OnEnable ran before
                // FlowDotBootstrap.Awake (script execution order race).
                if (_boot == null)
                {
                    _boot = FlowDotBootstrap.Instance;
                    if (_boot != null && _boot.Agent != null && !_conversationSubscribed)
                    {
                        _boot.Agent.Conversation.MessageAdded += AppendMessage;
                        _conversationSubscribed = true;
                        TelemetryLogger.Info("Chat", "Late-bound bootstrap on first Send (subscribed to MessageAdded)");
                    }
                }

                TelemetryLogger.Info("Chat",
                    $"OnSendClicked: bootNull={(_boot == null)} inputNull={(InputField == null)} text=\"{(InputField != null ? InputField.text : null)}\"");

                if (_boot == null) { TelemetryLogger.Warn("Chat", "Send aborted: bootstrap null"); return; }
                if (InputField == null) { TelemetryLogger.Warn("Chat", "Send aborted: InputField null"); return; }

                string msg = InputField.text;
                if (string.IsNullOrWhiteSpace(msg))
                {
                    TelemetryLogger.Warn("Chat", "Send aborted: input is empty/whitespace");
                    return;
                }

                TelemetryLogger.Info("Chat", $"Sending msg (len={msg.Length}): \"{msg}\"");
                InputField.text = string.Empty;
                if (SendButton != null) SendButton.interactable = false;

                _sendCts?.Cancel();
                _sendCts = new CancellationTokenSource();
                try
                {
                    string reply = await _boot.Agent.SendAsync(msg, _sendCts.Token);
                    TelemetryLogger.Info("Chat", $"Send completed (replyLen={(reply?.Length ?? 0)})");
                }
                finally
                {
                    if (SendButton != null) SendButton.interactable = true;
                    ScrollToBottom();
                }
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("Chat", ex);
            }
        }

        void AppendMessage(ChatMessage msg)
        {
            string preview = msg.content == null ? "(null)"
                : (msg.content.Length > 60 ? msg.content.Substring(0, 60) + "…" : msg.content);
            TelemetryLogger.Info("Chat",
                $"AppendMessage role={msg.role} contentLen={(msg.content?.Length ?? 0)} preview=\"{preview}\"");

            if (MessageContainer == null)
            {
                TelemetryLogger.Warn("Chat", "AppendMessage skipped: MessageContainer is null");
                return;
            }

            TMP_Text bubble;
            if (MessagePrefab != null)
            {
                bubble = Instantiate(MessagePrefab, MessageContainer);
            }
            else
            {
                var go = new GameObject($"msg_{_bubbles.Count}", typeof(RectTransform));
                go.transform.SetParent(MessageContainer, false);

                // World-space canvas is at 0.001 scale (1px = 1mm). The
                // chat panel is ~600 wide. fontSize=14 is invisible at this
                // scale. Bumping to 22 — matches the input field's font.
                var tmp = go.AddComponent<TextMeshProUGUI>();
                tmp.fontSize = 22;
                EnableWordWrap(tmp);

                // Without an explicit RectTransform width, ContentSizeFitter
                // on the layout group can collapse the bubble to 0x0. Make
                // it stretch to the container width and auto-size vertically.
                var rt = (RectTransform)tmp.transform;
                rt.anchorMin = new Vector2(0, 1);
                rt.anchorMax = new Vector2(1, 1);
                rt.pivot = new Vector2(0.5f, 1);

                // Layout element with preferred height so VerticalLayoutGroup
                // gives the bubble actual vertical space.
                var le = go.AddComponent<UnityEngine.UI.LayoutElement>();
                le.minHeight = 30;
                le.flexibleHeight = 0;
                le.preferredHeight = 60;

                bubble = tmp;
            }

            string prefix = msg.role == ChatRole.User ? "You" :
                            msg.role == ChatRole.Assistant ? "FlowDot" : "system";
            bubble.text = $"<b>{prefix}:</b> {msg.content}";
            bubble.color = msg.role == ChatRole.User ? UserColor : AssistantColor;
            _bubbles.Add(bubble);

            TelemetryLogger.Info("Chat",
                $"AppendMessage done: total bubbles={_bubbles.Count}, container={MessageContainer.name}, container.childCount={MessageContainer.childCount}");
        }

        void ScrollToBottom()
        {
            if (ScrollRect == null) return;
            Canvas.ForceUpdateCanvases();
            ScrollRect.verticalNormalizedPosition = 0f;
        }

        /// <summary>
        /// Enable word-wrapping across TMP versions. New TMP exposes
        /// `textWrappingMode` (TextWrappingModes enum); old TMP exposes
        /// `enableWordWrapping`. Reflection picks whichever is present.
        /// </summary>
        static void EnableWordWrap(TMP_Text tmp)
        {
            var t = tmp.GetType();
            var prop = t.GetProperty("textWrappingMode");
            if (prop != null)
            {
                // TextWrappingModes.Normal == 1
                prop.SetValue(tmp, System.Enum.ToObject(prop.PropertyType, 1));
                return;
            }
            var legacy = t.GetProperty("enableWordWrapping");
            if (legacy != null) legacy.SetValue(tmp, true);
        }
    }
}
