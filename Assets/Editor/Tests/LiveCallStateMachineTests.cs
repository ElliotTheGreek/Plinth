using FlowDot.VR.LiveKit;
using NUnit.Framework;

namespace FlowDot.VR.Tests
{
    /// <summary>
    /// Coverage for LiveCallStateMachine. Mirrors mobile CallScreen's
    /// storeLoaded + mintedRef gates (CALLING.md §5.2 + §5.3).
    /// </summary>
    public class LiveCallStateMachineTests
    {
        [Test]
        public void NewMachine_IsIdle_NotStoreLoaded()
        {
            var sm = new LiveCallStateMachine();
            Assert.AreEqual(LiveCallStateMachine.State.Idle, sm.Current);
            Assert.IsFalse(sm.StoreLoaded);
            Assert.IsFalse(sm.CanMint);
        }

        [Test]
        public void TryBeginMint_BeforeStoreLoaded_Fails()
        {
            var sm = new LiveCallStateMachine();
            Assert.IsFalse(sm.TryBeginMint());
            Assert.AreEqual(LiveCallStateMachine.State.Idle, sm.Current);
        }

        [Test]
        public void TryBeginMint_AfterStoreLoaded_Succeeds()
        {
            var sm = new LiveCallStateMachine();
            sm.MarkStoreLoaded();
            Assert.IsTrue(sm.TryBeginMint());
            Assert.AreEqual(LiveCallStateMachine.State.Connecting, sm.Current);
        }

        [Test]
        public void TryBeginMint_SecondCall_Fails()
        {
            // Mirrors mobile mintedRef: second call MUST be rejected,
            // otherwise we'd double-mint live_sessions rows (LIVE_007 leak).
            var sm = new LiveCallStateMachine();
            sm.MarkStoreLoaded();
            Assert.IsTrue(sm.TryBeginMint());
            Assert.IsFalse(sm.TryBeginMint());
        }

        [Test]
        public void Reset_ReleasesMintGuard()
        {
            var sm = new LiveCallStateMachine();
            sm.MarkStoreLoaded();
            sm.TryBeginMint();
            sm.Reset();
            Assert.AreEqual(LiveCallStateMachine.State.Idle, sm.Current);
            Assert.IsTrue(sm.TryBeginMint());
        }

        [Test]
        public void MarkActive_OnlyFromConnectingOrIdle()
        {
            var sm = new LiveCallStateMachine();
            sm.MarkStoreLoaded();
            sm.TryBeginMint();
            sm.MarkActive();
            Assert.AreEqual(LiveCallStateMachine.State.Active, sm.Current);
        }

        [Test]
        public void MarkEnded_FromActive()
        {
            var sm = new LiveCallStateMachine();
            sm.MarkStoreLoaded();
            sm.TryBeginMint();
            sm.MarkActive();
            sm.MarkEnded();
            Assert.AreEqual(LiveCallStateMachine.State.Ended, sm.Current);
        }

        [Test]
        public void MarkError_AlwaysAllowed()
        {
            var sm = new LiveCallStateMachine();
            sm.MarkError();
            Assert.AreEqual(LiveCallStateMachine.State.Error, sm.Current);
        }

        [Test]
        public void StateChanged_FiresOnTransitions()
        {
            var sm = new LiveCallStateMachine();
            int n = 0;
            sm.StateChanged += _ => n++;
            sm.MarkStoreLoaded();      // does NOT transition
            sm.TryBeginMint();          // → Connecting (1)
            sm.MarkActive();            // → Active (2)
            sm.MarkEnded();             // → Ended (3)
            sm.Reset();                 // → Idle (4)
            Assert.AreEqual(4, n);
        }

        [Test]
        public void StateChanged_NoOpOnSameState()
        {
            var sm = new LiveCallStateMachine();
            int n = 0;
            sm.StateChanged += _ => n++;
            sm.MarkError();
            sm.MarkError();
            Assert.AreEqual(1, n);
        }
    }
}
