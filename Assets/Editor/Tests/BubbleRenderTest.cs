using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FlowDot.VR.Tests
{
    /// <summary>
    /// TDD harness for the chat-bubble rendering bug observed on Quest:
    ///
    ///   Logs from the live device showed:
    ///     [Chat] AppendMessage role=User contentLen=5 preview="hello"
    ///     [Chat] AppendMessage done: total bubbles=1, container=Content,
    ///                                container.childCount=1
    ///     [Chat] AppendMessage role=Assistant contentLen=36 ...
    ///     [Chat] Send completed (replyLen=36)
    ///
    ///   …i.e. the data-layer events fire, the children are reparented, the
    ///   reply round-trips. But the user sees no visible bubble.
    ///
    /// These tests isolate the most common failure modes for a runtime-
    /// created TextMeshProUGUI inside a UI canvas:
    ///   1. font asset is null after AddComponent (renders blank)
    ///   2. preferredWidth / preferredHeight resolve to 0 (collapses)
    ///   3. canvas force-update doesn't propagate sizes
    ///
    /// If a test fails, the assertion message names exactly which condition
    /// is violated. We then know which fix to apply (font assignment vs
    /// layout sizing vs canvas state).
    /// </summary>
    public class BubbleRenderTest
    {
        Canvas _canvas;

        [SetUp]
        public void SetUp()
        {
            // Mirror the real chat panel topology: WorldSpace canvas with a
            // VerticalLayoutGroup container and a ContentSizeFitter, just
            // like Assets/Scenes/FlowDotMR.unity has.
            var canvasGo = new GameObject("TestCanvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(GraphicRaycaster));
            _canvas = canvasGo.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            var canvasRt = (RectTransform)canvasGo.transform;
            canvasRt.sizeDelta = new Vector2(600, 800);
        }

        [TearDown]
        public void TearDown()
        {
            if (_canvas != null) Object.DestroyImmediate(_canvas.gameObject);
            _canvas = null;
        }

        [Test]
        public void H1_Bare_AddComponent_Produces_Null_Font()
        {
            // Hypothesis: AddComponent<TextMeshProUGUI>() does NOT auto-
            // assign a font asset, leading to a blank bubble at runtime.
            // If this asserts FALSE — font is non-null — we have to look
            // elsewhere for the rendering bug.
            var go = new GameObject("bare", typeof(RectTransform));
            go.transform.SetParent(_canvas.transform, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();

            // Document what we observe — we want this test to LOG either
            // outcome rather than asserting one way, so the diagnosis is
            // explicit.
            UnityEngine.Debug.Log(
                $"[BubbleTest] After AddComponent: " +
                $"font={(tmp.font == null ? "NULL" : tmp.font.name)} " +
                $"defaultFontAsset={(TMP_Settings.defaultFontAsset == null ? "NULL" : TMP_Settings.defaultFontAsset.name)}");

            // The actual claim we want to verify in either direction:
            Assert.That(tmp.font != null,
                "FAILURE EXPECTED if AppendMessage path leaves font=null. " +
                "If this passes, font is not the cause of invisible bubbles — " +
                "look at layout/sizing instead.");
        }

        [Test]
        public void H2_Bubble_With_Layout_Has_NonZero_Preferred_Size()
        {
            // Hypothesis: even if font is set, the LayoutElement +
            // RectTransform anchors don't yield a non-zero preferred size
            // after Canvas.ForceUpdateCanvases — meaning the bubble is
            // collapsed by the parent VerticalLayoutGroup.

            var containerGo = new GameObject("Content",
                typeof(RectTransform),
                typeof(VerticalLayoutGroup),
                typeof(ContentSizeFitter));
            containerGo.transform.SetParent(_canvas.transform, false);
            var fitter = containerGo.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var bubbleGo = new GameObject("msg_0", typeof(RectTransform));
            bubbleGo.transform.SetParent(containerGo.transform, false);
            var tmp = bubbleGo.AddComponent<TextMeshProUGUI>();

            // Same assignment AppendMessage does today:
            tmp.fontSize = 22;
            tmp.text = "<b>You:</b> hello";

            var bubbleRt = (RectTransform)tmp.transform;
            bubbleRt.anchorMin = new Vector2(0, 1);
            bubbleRt.anchorMax = new Vector2(1, 1);
            bubbleRt.pivot = new Vector2(0.5f, 1);

            var le = bubbleGo.AddComponent<LayoutElement>();
            le.minHeight = 30;
            le.flexibleHeight = 0;
            le.preferredHeight = 60;

            Canvas.ForceUpdateCanvases();

            UnityEngine.Debug.Log(
                $"[BubbleTest] Layout: " +
                $"font={(tmp.font == null ? "NULL" : tmp.font.name)} " +
                $"prefW={tmp.preferredWidth} prefH={tmp.preferredHeight} " +
                $"rect={bubbleRt.rect.width}x{bubbleRt.rect.height}");

            Assert.That(tmp.preferredHeight, Is.GreaterThan(0f),
                "preferredHeight is 0 — bubble would not display visibly");
        }

        [Test]
        public void H3_Explicit_Default_Font_Assignment_Renders()
        {
            // Hypothesis: explicitly setting tmp.font = TMP_Settings.defaultFontAsset
            // produces a visibly-renderable bubble.
            var defaultFont = TMP_Settings.defaultFontAsset;
            UnityEngine.Debug.Log(
                $"[BubbleTest] TMP_Settings.defaultFontAsset = " +
                $"{(defaultFont == null ? "NULL" : defaultFont.name)}");

            Assert.That(defaultFont, Is.Not.Null,
                "TMP_Settings.defaultFontAsset is null — the project doesn't " +
                "have TMP Essentials imported. The fix in production needs " +
                "to obtain a font from somewhere (e.g. InputField.textComponent.font).");

            var go = new GameObject("seeded", typeof(RectTransform));
            go.transform.SetParent(_canvas.transform, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.font = defaultFont;
            tmp.fontSize = 22;
            tmp.text = "hello";

            Canvas.ForceUpdateCanvases();

            Assert.That(tmp.font, Is.Not.Null);
            Assert.That(tmp.preferredHeight, Is.GreaterThan(0f),
                $"Even with default font assigned, preferredHeight={tmp.preferredHeight}");
        }
    }
}
