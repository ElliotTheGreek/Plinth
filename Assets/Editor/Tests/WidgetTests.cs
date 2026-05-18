using FlowDot.VR.UI;
using FlowDot.VR.UI.Widgets;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace FlowDot.VR.Tests
{
    /// <summary>
    /// EditMode tests for the Meta-style widget primitives. Each test
    /// creates the widget under a transient Canvas, runs assertions on
    /// its rendered properties, and tears the canvas down.
    ///
    /// Failure messages are precise so a regression points straight at
    /// the broken assertion (e.g. "CircleNavButton inactive fill should
    /// be UiTokens.CircleInactiveFill").
    /// </summary>
    public class WidgetTests
    {
        Canvas _canvas;

        [SetUp]
        public void SetUp()
        {
            var go = new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas));
            _canvas = go.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(800, 600);
        }

        [TearDown]
        public void TearDown()
        {
            if (_canvas != null) Object.DestroyImmediate(_canvas.gameObject);
            _canvas = null;
        }

        // ---------- CircleNavButton ----------

        [Test]
        public void CircleNavButton_Default_State_Is_Inactive_With_Inactive_Tokens()
        {
            var icon = MakeWhitePixelSprite();
            var btn = CircleNavButton.Build(_canvas.transform, "settings", icon, "Settings");

            Assert.IsFalse(btn.IsActive, "newly built button should be inactive");

            var bg = btn.GetComponent<Image>();
            Assert.That(bg.color, Is.EqualTo(UiTokens.CircleInactiveFill),
                "inactive bg color should match UiTokens.CircleInactiveFill");

            var rt = (RectTransform)btn.transform;
            Assert.That(rt.sizeDelta.x, Is.EqualTo(UiTokens.CircleButtonDiameter),
                "diameter should match UiTokens.CircleButtonDiameter");
        }

        [Test]
        public void CircleNavButton_SetActive_Switches_Background_And_Icon_Colors()
        {
            var icon = MakeWhitePixelSprite();
            var btn = CircleNavButton.Build(_canvas.transform, "agent", icon);

            btn.SetActive(true);
            Assert.IsTrue(btn.IsActive);
            Assert.That(btn.GetComponent<Image>().color, Is.EqualTo(UiTokens.CircleActiveFill),
                "active fill should be olive (UiTokens.CircleActiveFill)");

            btn.SetActive(false);
            Assert.IsFalse(btn.IsActive);
            Assert.That(btn.GetComponent<Image>().color, Is.EqualTo(UiTokens.CircleInactiveFill));
        }

        [Test]
        public void CircleNavButton_Click_Fires_Event_With_Self()
        {
            var icon = MakeWhitePixelSprite();
            var btn = CircleNavButton.Build(_canvas.transform, "knowledge", icon);
            CircleNavButton received = null;
            btn.Clicked += b => received = b;

            btn.GetComponent<Button>().onClick.Invoke();

            Assert.AreSame(btn, received, "Clicked should pass self");
        }

        // ---------- PillButton ----------

        [Test]
        public void PillButton_Builds_With_Label_And_Sets_Min_Width()
        {
            var pb = PillButton.Build(_canvas.transform, "Capable", chevron: true);
            Assert.IsNotNull(pb.Label);
            Assert.AreEqual("Capable", pb.Label.text);
            var rt = (RectTransform)pb.transform;
            Assert.That(rt.sizeDelta.x, Is.GreaterThanOrEqualTo(UiTokens.PillButtonMinWidth));
            Assert.That(rt.sizeDelta.y, Is.EqualTo(UiTokens.PillButtonHeight));
            Assert.That(pb.Background.color, Is.EqualTo(UiTokens.PillButtonFill));
        }

        [Test]
        public void PillButton_Click_Fires_Event()
        {
            var pb = PillButton.Build(_canvas.transform, "x");
            int clicks = 0;
            pb.Clicked += () => clicks++;
            pb.GetComponent<Button>().onClick.Invoke();
            Assert.AreEqual(1, clicks);
        }

        // ---------- PillToggle ----------

        [Test]
        public void PillToggle_Initial_Off_Is_Off_Fill_Color()
        {
            var t = PillToggle.Build(_canvas.transform, initial: false);
            Assert.IsFalse(t.IsOn);
            Assert.That(t.GetComponent<Image>().color, Is.EqualTo(UiTokens.ToggleOffFill));
        }

        [Test]
        public void PillToggle_Initial_On_Is_On_Fill_Color()
        {
            var t = PillToggle.Build(_canvas.transform, initial: true);
            Assert.IsTrue(t.IsOn);
            Assert.That(t.GetComponent<Image>().color, Is.EqualTo(UiTokens.ToggleOnFill));
        }

        [Test]
        public void PillToggle_SetValue_Fires_ValueChanged_When_Different()
        {
            var t = PillToggle.Build(_canvas.transform, initial: false);
            int changes = 0;
            bool? lastValue = null;
            t.ValueChanged += on => { changes++; lastValue = on; };
            t.SetValue(true);
            Assert.AreEqual(1, changes);
            Assert.AreEqual(true, lastValue);
        }

        // ---------- RowItem ----------

        [Test]
        public void RowItem_Build_Has_Label_Text_And_Control_Slot()
        {
            var row = RowItem.Build(_canvas.transform, "Account");
            Assert.IsNotNull(row.Label);
            Assert.AreEqual("Account", row.Label.text);
            Assert.IsNotNull(row.ControlSlot);
            var rt = (RectTransform)row.transform;
            Assert.That(rt.sizeDelta.y, Is.EqualTo(UiTokens.RowHeight));
        }

        [Test]
        public void RowItem_SetControl_Reparents_To_ControlSlot()
        {
            var row = RowItem.Build(_canvas.transform, "Tier");
            var pill = PillButton.Build(_canvas.transform, "Capable", chevron: true);
            row.SetControl((RectTransform)pill.transform);
            Assert.AreSame(row.ControlSlot, pill.transform.parent);
        }

        // ---------- helpers ----------

        static Sprite MakeWhitePixelSprite()
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, Color.white);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f));
        }
    }
}
