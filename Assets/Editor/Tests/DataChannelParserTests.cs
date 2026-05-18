using FlowDot.VR.LiveKit;
using NUnit.Framework;

namespace FlowDot.VR.Tests
{
    /// <summary>
    /// Coverage for the data-channel JSON dispatcher. The wire shapes are
    /// frozen against mobile CALLING.md §4.2 — these tests guard against
    /// drift either side.
    /// </summary>
    public class DataChannelParserTests
    {
        [Test]
        public void PeekKind_ToolPermissionRequest()
        {
            var json = "{\"kind\":\"tool_permission_request\",\"requestId\":\"r1\"}";
            Assert.AreEqual(DataChannelParser.Kind.ToolPermissionRequest, DataChannelParser.PeekKind(json));
        }

        [Test]
        public void PeekKind_ToolEvent()
        {
            var json = "{\"kind\":\"tool_event\",\"phase\":\"started\"}";
            Assert.AreEqual(DataChannelParser.Kind.ToolEvent, DataChannelParser.PeekKind(json));
        }

        [Test]
        public void PeekKind_Error()
        {
            var json = "{\"kind\":\"error\",\"message\":\"oh no\"}";
            Assert.AreEqual(DataChannelParser.Kind.Error, DataChannelParser.PeekKind(json));
        }

        [Test]
        public void PeekKind_Unknown()
        {
            var json = "{\"kind\":\"future_kind\"}";
            Assert.AreEqual(DataChannelParser.Kind.Unknown, DataChannelParser.PeekKind(json));
            Assert.AreEqual(DataChannelParser.Kind.Unknown, DataChannelParser.PeekKind(""));
            Assert.AreEqual(DataChannelParser.Kind.Unknown, DataChannelParser.PeekKind(null));
        }

        [Test]
        public void ParsePermissionRequest_ReadsAllFields()
        {
            var json =
                "{" +
                "\"kind\":\"tool_permission_request\"," +
                "\"requestId\":\"req-1\"," +
                "\"toolkitName\":\"flowdot-research\"," +
                "\"toolkitTitle\":\"Research\"," +
                "\"toolName\":\"research_web_search\"," +
                "\"toolTitle\":\"Web search\"," +
                "\"toolDescription\":\"Search the web\"," +
                "\"inputs\":{\"query\":\"current price of gas\"}," +
                "\"cacheKey\":\"flowdot-research__research_web_search__abc\"," +
                "\"cacheKeyStrategy\":\"tool+query\"" +
                "}";
            var req = DataChannelParser.ParsePermissionRequest(json);
            Assert.IsNotNull(req);
            Assert.AreEqual("req-1", req.requestId);
            Assert.AreEqual("flowdot-research", req.toolkitName);
            Assert.AreEqual("research_web_search", req.toolName);
            Assert.AreEqual("flowdot-research__research_web_search__abc", req.cacheKey);
            Assert.AreEqual("tool+query", req.cacheKeyStrategy);
        }

        [Test]
        public void ParseToolEvent_StartedPhase()
        {
            var json =
                "{\"kind\":\"tool_event\"," +
                "\"phase\":\"started\"," +
                "\"eventId\":\"e-1\"," +
                "\"toolkitName\":\"flowdot-core\"," +
                "\"toolName\":\"list_workflows\"," +
                "\"toolTitle\":\"List workflows\"," +
                "\"ts\":1777000000000," +
                "\"inputsPreview\":\"\"," +
                "\"cacheKey\":\"flowdot-core__list_workflows\"," +
                "\"cacheKeyStrategy\":\"tool\"}";
            var ev = DataChannelParser.ParseToolEvent(json);
            Assert.IsNotNull(ev);
            Assert.AreEqual("started", ev.phase);
            Assert.AreEqual("e-1", ev.eventId);
            Assert.AreEqual("flowdot-core", ev.toolkitName);
            Assert.AreEqual(1777000000000L, ev.ts);
        }

        [Test]
        public void ParseErrorFrame_ReadsMessage()
        {
            var json = "{\"kind\":\"error\",\"message\":\"agent crashed\",\"source\":\"worker\"}";
            var ef = DataChannelParser.ParseErrorFrame(json);
            Assert.IsNotNull(ef);
            Assert.AreEqual("agent crashed", ef.message);
            Assert.AreEqual("worker", ef.source);
        }

        [Test]
        public void ExtractInputsJson_ReturnsBalancedObject()
        {
            var raw = "{\"x\":1,\"inputs\":{\"query\":\"foo\",\"meta\":{\"k\":[1,2]}},\"y\":2}";
            var got = DataChannelParser.ExtractInputsJson(raw);
            Assert.AreEqual("{\"query\":\"foo\",\"meta\":{\"k\":[1,2]}}", got);
        }

        [Test]
        public void ExtractInputsJson_StringValue()
        {
            var raw = "{\"inputs\":\"just a string\"}";
            var got = DataChannelParser.ExtractInputsJson(raw);
            Assert.AreEqual("\"just a string\"", got);
        }

        [Test]
        public void ExtractInputsJson_AbsentReturnsNull()
        {
            var raw = "{\"foo\":1}";
            Assert.IsNull(DataChannelParser.ExtractInputsJson(raw));
        }

        [Test]
        public void Serialize_DecisionMatchesWireFormat()
        {
            var d = ToolPermissionDecision.Approve("req-1", PermissionScopes.Tool);
            var json = DataChannelParser.Serialize(d);
            Assert.IsNotNull(json);
            StringAssert.Contains("\"kind\":\"tool_permission_decision\"", json);
            StringAssert.Contains("\"requestId\":\"req-1\"", json);
            StringAssert.Contains("\"decision\":\"approve\"", json);
            StringAssert.Contains("\"scope\":\"tool\"", json);
        }

        [Test]
        public void Decision_Deny_ScopeIsOnce()
        {
            var d = ToolPermissionDecision.Deny("req-2");
            Assert.AreEqual(PermissionDecisions.Deny, d.decision);
            Assert.AreEqual(PermissionScopes.Once, d.scope);
        }
    }
}
