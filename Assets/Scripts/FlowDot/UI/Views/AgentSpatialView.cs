using System.Collections.Generic;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FlowDot.VR.Agent;
using FlowDot.VR.Bootstrap;
using FlowDot.VR.Services;
using FlowDot.VR.UI.Widgets;

namespace FlowDot.VR.UI.Views
{
    /// <summary>
    /// Agent chat as a draggable spatial panel. Owns a SpatialPanel
    /// instance with chat content (input, scroll list, send button).
    ///
    /// Subscribes to AgentRuntime.Conversation.MessageAdded so user +
    /// assistant turns render as bubbles. Hooks the existing
    /// VrSoftKeyboardBridge on the input field so Quest's overlay
    /// keyboard fires Send on Done.
    /// </summary>
    public class AgentSpatialView : MonoBehaviour, IFlowDotView
    {
        public string Key => "agent";
        public string Title => "Agent";
        public bool IsVisible => _panel != null && _panel.gameObject.activeSelf;
        public bool IsPinned => _panel != null && _panel.IsPinned;

        SpatialPanel _panel;
        FlowDotBootstrap _boot;
        TMP_InputField _input;
        Button _send;
        RectTransform _content;
        ScrollRect _scroll;
        CancellationTokenSource _sendCts;
        readonly List<TMP_Text> _bubbles = new List<TMP_Text>();
        bool _conversationSubscribed;

        public static AgentSpatialView Build(Transform sceneRoot, Camera headCamera)
        {
            // Default position — 1.5m in front, slightly to the right so it
            // doesn't overlap the wrist menu.
            var pos = headCamera != null
                ? headCamera.transform.position + headCamera.transform.forward * 1.5f
                  + headCamera.transform.right * 0.4f + Vector3.up * 0.0f
                : new Vector3(0.4f, 1.4f, 1.5f);

            var panel = SpatialPanel.Build(sceneRoot, "Agent", pos, new Vector2(720, 800));
            var view = panel.gameObject.AddComponent<AgentSpatialView>();
            view._panel = panel;
            view.BuildBody(panel.Body);
            view.SetVisible(false);
            return view;
        }

        public void Mount(RectTransform body) { /* this view is a spatial panel — body comes from SpatialPanel.Body */ }
        public void SetVisible(bool visible) => _panel?.SetVisible(visible);

        public void Recall(Camera cam) => _panel?.Recall(cam);

        public void Refresh()
        {
            // Title could surface the active provider chain if we want.
        }

        void BuildBody(RectTransform body)
        {
            // Layout: scroll list at top (most of body), input row at bottom.
            // ScrollRect setup
            var scrollGo = new GameObject("Scroll", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            scrollGo.transform.SetParent(body, false);
            var scrollRt = (RectTransform)scrollGo.transform;
            scrollRt.anchorMin = new Vector2(0, 0);
            scrollRt.anchorMax = new Vector2(1, 1);
            scrollRt.offsetMin = new Vector2(0, 80);
            scrollRt.offsetMax = Vector2.zero;
            var scrollImg = scrollGo.GetComponent<Image>();
            scrollImg.sprite = RoundedSpriteFactory.PillSprite;
            scrollImg.type = Image.Type.Sliced;
            scrollImg.color = new Color(0.04f, 0.06f, 0.10f, 1f);

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var vRt = (RectTransform)viewportGo.transform;
            vRt.anchorMin = Vector2.zero;
            vRt.anchorMax = Vector2.one;
            vRt.offsetMin = new Vector2(8, 8);
            vRt.offsetMax = new Vector2(-8, -8);
            viewportGo.GetComponent<Image>().color = new Color(0, 0, 0, 0.01f);
            viewportGo.GetComponent<Mask>().showMaskGraphic = false;

            var contentGo = new GameObject("Content", typeof(RectTransform),
                typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(viewportGo.transform, false);
            var cRt = (RectTransform)contentGo.transform;
            cRt.anchorMin = new Vector2(0, 1);
            cRt.anchorMax = new Vector2(1, 1);
            cRt.pivot = new Vector2(0.5f, 1);
            cRt.sizeDelta = Vector2.zero;
            cRt.anchoredPosition = Vector2.zero;
            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 8;
            vlg.padding = new RectOffset(8, 8, 8, 8);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var fitter = contentGo.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _content = cRt;
            _scroll = scrollGo.GetComponent<ScrollRect>();
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.viewport = vRt;
            _scroll.content = cRt;

            // Input field at the bottom
            var inputGo = new GameObject("Input", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            inputGo.transform.SetParent(body, false);
            var iRt = (RectTransform)inputGo.transform;
            iRt.anchorMin = new Vector2(0, 0);
            iRt.anchorMax = new Vector2(1, 0);
            iRt.pivot = new Vector2(0.5f, 0);
            iRt.sizeDelta = new Vector2(-160, 64);
            iRt.anchoredPosition = new Vector2(-72, 8);
            inputGo.GetComponent<Image>().color = UiTokens.PillButtonFill;
            inputGo.GetComponent<Image>().sprite = RoundedSpriteFactory.PillSprite;
            inputGo.GetComponent<Image>().type = Image.Type.Sliced;

            // TMP_InputField requires textArea + text + placeholder children.
            var textAreaGo = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            textAreaGo.transform.SetParent(inputGo.transform, false);
            var taRt = (RectTransform)textAreaGo.transform;
            taRt.anchorMin = Vector2.zero; taRt.anchorMax = Vector2.one;
            taRt.offsetMin = new Vector2(16, 8); taRt.offsetMax = new Vector2(-16, -8);

            var phGo = new GameObject("Placeholder", typeof(RectTransform));
            phGo.transform.SetParent(textAreaGo.transform, false);
            var phRt = (RectTransform)phGo.transform;
            phRt.anchorMin = Vector2.zero; phRt.anchorMax = Vector2.one;
            phRt.offsetMin = phRt.offsetMax = Vector2.zero;
            var phTmp = phGo.AddComponent<TextMeshProUGUI>();
            phTmp.text = "Type a message...";
            phTmp.color = new Color(0.5f, 0.55f, 0.6f, 1f);
            phTmp.fontSize = 18;
            phTmp.fontStyle = FontStyles.Italic;
            phTmp.raycastTarget = false;

            var textGo = new GameObject("Text", typeof(RectTransform));
            textGo.transform.SetParent(textAreaGo.transform, false);
            var txRt = (RectTransform)textGo.transform;
            txRt.anchorMin = Vector2.zero; txRt.anchorMax = Vector2.one;
            txRt.offsetMin = txRt.offsetMax = Vector2.zero;
            var txTmp = textGo.AddComponent<TextMeshProUGUI>();
            txTmp.color = Color.white;
            txTmp.fontSize = 18;
            txTmp.raycastTarget = false;

            _input = inputGo.GetComponent<TMP_InputField>();
            _input.textViewport = taRt;
            _input.textComponent = txTmp;
            _input.placeholder = phTmp;
            _input.shouldHideMobileInput = true;

            // Send button (right of input)
            var sendGo = new GameObject("Send", typeof(RectTransform), typeof(Image), typeof(Button));
            sendGo.transform.SetParent(body, false);
            var sRt = (RectTransform)sendGo.transform;
            sRt.anchorMin = new Vector2(1, 0);
            sRt.anchorMax = new Vector2(1, 0);
            sRt.pivot = new Vector2(1, 0);
            sRt.sizeDelta = new Vector2(140, 64);
            sRt.anchoredPosition = new Vector2(0, 8);
            sendGo.GetComponent<Image>().color = UiTokens.OliveAccent;
            sendGo.GetComponent<Image>().sprite = RoundedSpriteFactory.PillSprite;
            sendGo.GetComponent<Image>().type = Image.Type.Sliced;
            _send = sendGo.GetComponent<Button>();

            var sendLabelGo = new GameObject("Label", typeof(RectTransform));
            sendLabelGo.transform.SetParent(sendGo.transform, false);
            var slRt = (RectTransform)sendLabelGo.transform;
            slRt.anchorMin = Vector2.zero; slRt.anchorMax = Vector2.one;
            slRt.offsetMin = slRt.offsetMax = Vector2.zero;
            var slTmp = sendLabelGo.AddComponent<TextMeshProUGUI>();
            slTmp.text = "Send";
            slTmp.color = Color.white;
            slTmp.fontSize = 22;
            slTmp.fontStyle = FontStyles.Bold;
            slTmp.alignment = TextAlignmentOptions.Center;
            slTmp.raycastTarget = false;

            // Wire send + keyboard bridge
            _send.onClick.AddListener(OnSendClicked);
            var bridge = inputGo.AddComponent<VrSoftKeyboardBridge>();
            bridge.SubmitButton = _send;
        }

        void OnEnable()
        {
            _boot ??= FlowDotBootstrap.Instance;
            if (_boot != null && !_conversationSubscribed)
            {
                _boot.Agent.Conversation.MessageAdded += AppendMessage;
                _conversationSubscribed = true;
            }
        }

        void OnDisable()
        {
            if (_boot != null && _conversationSubscribed)
            {
                _boot.Agent.Conversation.MessageAdded -= AppendMessage;
                _conversationSubscribed = false;
            }
            _sendCts?.Cancel();
        }

        async void OnSendClicked()
        {
            try
            {
                _boot ??= FlowDotBootstrap.Instance;
                if (_boot == null) { TelemetryLogger.Warn("AgentView", "Bootstrap null"); return; }
                if (!_conversationSubscribed)
                {
                    _boot.Agent.Conversation.MessageAdded += AppendMessage;
                    _conversationSubscribed = true;
                }
                if (_input == null) return;
                string msg = _input.text;
                if (string.IsNullOrWhiteSpace(msg)) return;
                _input.text = string.Empty;
                _send.interactable = false;
                _sendCts?.Cancel();
                _sendCts = new CancellationTokenSource();
                try
                {
                    string reply = await _boot.Agent.SendAsync(msg, _sendCts.Token);
                    TelemetryLogger.Info("AgentView", $"Send completed (replyLen={(reply?.Length ?? 0)})");
                }
                finally
                {
                    if (_send != null) _send.interactable = true;
                    if (_scroll != null)
                    {
                        Canvas.ForceUpdateCanvases();
                        _scroll.verticalNormalizedPosition = 0f;
                    }
                }
            }
            catch (System.Exception ex)
            {
                TelemetryLogger.Error("AgentView", ex);
            }
        }

        void AppendMessage(ChatMessage msg)
        {
            if (_content == null) return;
            var go = new GameObject($"msg_{_bubbles.Count}", typeof(RectTransform));
            go.transform.SetParent(_content, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);

            var le = go.AddComponent<LayoutElement>();
            le.minHeight = 30;
            le.preferredHeight = 60;
            le.flexibleHeight = 0;

            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = 20;

            // Header line: "You" / "<character name or FlowDot>" / "system"
            // For assistant turns, also surface the live provider chain on
            // a small subtitle line (e.g. "oauth/openai/gpt-5.4" or
            // "flowdot/redpill/google/gemini-2.5-flash-lite") — same
            // mechanism the mobile app uses so users can see exactly which
            // model produced the reply.
            string header;
            string subtitle = null;
            if (msg.role == ChatRole.User)
            {
                header = "You";
            }
            else if (msg.role == ChatRole.Assistant)
            {
                _boot ??= FlowDotBootstrap.Instance;
                string charName = _boot?.Characters?.Selected?.Name;
                header = string.IsNullOrEmpty(charName) ? "FlowDot" : charName;
                subtitle = _boot?.Agent?.ProviderChain;
            }
            else
            {
                header = "system";
            }

            string body;
            if (!string.IsNullOrEmpty(subtitle))
            {
                // Provider chain line uses size + dimmer color so the message
                // body still reads as the primary content.
                body = $"<b>{header}</b>\n<size=70%><color=#9AA4B0>{subtitle}</color></size>\n{msg.content}";
            }
            else
            {
                body = $"<b>{header}:</b> {msg.content}";
            }
            tmp.text = body;
            tmp.color = msg.role == ChatRole.User
                ? new Color(0.85f, 0.85f, 0.85f, 1f)
                : UiTokens.OliveAccent;

            // Word-wrap via reflection (TMP version compat)
            var t = tmp.GetType();
            var p = t.GetProperty("textWrappingMode");
            if (p != null) p.SetValue(tmp, System.Enum.ToObject(p.PropertyType, 1));
            else
            {
                var legacy = t.GetProperty("enableWordWrapping");
                if (legacy != null) legacy.SetValue(tmp, true);
            }

            _bubbles.Add(tmp);
        }
    }
}
