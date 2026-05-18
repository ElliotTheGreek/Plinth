using FlowDot.VR.LiveKit;
using NUnit.Framework;

namespace FlowDot.VR.Tests
{
    /// <summary>
    /// Coverage for ToolEventCollector. Mirrors mobile useLiveCall's
    /// `toolEvents` collector + `TOOL_EVENT_CAP=50` behavior.
    /// </summary>
    public class ToolEventCollectorTests
    {
        [Test]
        public void Started_AppendsNewEntry()
        {
            var col = new ToolEventCollector();
            col.Add(new ToolEvent { eventId = "e1", phase = "started", toolName = "t" });
            Assert.AreEqual(1, col.Events.Count);
            Assert.IsTrue(col.AnyStarted);
        }

        [Test]
        public void Completed_FlipsExistingEntryNotAppend()
        {
            var col = new ToolEventCollector();
            col.Add(new ToolEvent { eventId = "e1", phase = "started", toolName = "t" });
            col.Add(new ToolEvent { eventId = "e1", phase = "completed" });
            Assert.AreEqual(1, col.Events.Count);
            Assert.AreEqual("completed", col.Events[0].phase);
            Assert.IsFalse(col.AnyStarted);
        }

        [Test]
        public void Failed_FlipsAndKeepsError()
        {
            var col = new ToolEventCollector();
            col.Add(new ToolEvent { eventId = "e1", phase = "started", toolName = "t" });
            col.Add(new ToolEvent { eventId = "e1", phase = "failed", error = "boom" });
            Assert.AreEqual("failed", col.Events[0].phase);
            Assert.AreEqual("boom", col.Events[0].error);
        }

        [Test]
        public void Started_RespectsCap_DropsOldest()
        {
            var col = new ToolEventCollector(cap: 3);
            col.Add(new ToolEvent { eventId = "e1", phase = "started" });
            col.Add(new ToolEvent { eventId = "e2", phase = "started" });
            col.Add(new ToolEvent { eventId = "e3", phase = "started" });
            col.Add(new ToolEvent { eventId = "e4", phase = "started" });
            Assert.AreEqual(3, col.Events.Count);
            Assert.AreEqual("e2", col.Events[0].eventId);
            Assert.AreEqual("e4", col.Events[2].eventId);
        }

        [Test]
        public void EventsChanged_FiresOnAdd()
        {
            var col = new ToolEventCollector();
            int fired = 0;
            col.EventsChanged += _ => fired++;
            col.Add(new ToolEvent { eventId = "e1", phase = "started" });
            col.Add(new ToolEvent { eventId = "e1", phase = "completed" });
            Assert.AreEqual(2, fired);
        }

        [Test]
        public void Clear_EmptiesAll()
        {
            var col = new ToolEventCollector();
            col.Add(new ToolEvent { eventId = "e1", phase = "started" });
            col.Add(new ToolEvent { eventId = "e2", phase = "started" });
            col.Clear();
            Assert.AreEqual(0, col.Events.Count);
        }

        [Test]
        public void NullOrEmptyId_Ignored()
        {
            var col = new ToolEventCollector();
            col.Add(null);
            col.Add(new ToolEvent { eventId = null, phase = "started" });
            Assert.AreEqual(0, col.Events.Count);
        }

        [Test]
        public void OutOfOrderCompleted_AppendsStandalone()
        {
            // If completed lands before started (race), don't drop it.
            var col = new ToolEventCollector();
            col.Add(new ToolEvent { eventId = "e1", phase = "completed" });
            Assert.AreEqual(1, col.Events.Count);
            Assert.AreEqual("completed", col.Events[0].phase);
        }
    }
}
