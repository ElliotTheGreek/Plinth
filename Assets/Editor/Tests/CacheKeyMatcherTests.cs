using System.Collections.Generic;
using FlowDot.VR.LiveKit;
using NUnit.Framework;

namespace FlowDot.VR.Tests
{
    /// <summary>
    /// Coverage for CacheKeyMatcher. Mirrors the auto-approve rules from
    /// mobile useLiveCall.matchPersistentGrant (CALLING.md §4.6).
    /// </summary>
    public class CacheKeyMatcherTests
    {
        Dictionary<string, string> _store;
        PermissionCache _cache;

        [SetUp]
        public void SetUp()
        {
            _store = new Dictionary<string, string>();
            _cache = new PermissionCache(
                storageKey: "_test_match",
                read: k => _store.TryGetValue(k, out var v) ? v : null,
                write: (k, v) => _store[k] = v);
        }

        [Test]
        public void Match_NoCacheHit_ShowsDialog()
        {
            var req = new ToolPermissionRequest
            {
                toolkitName = "flowdot-core",
                toolName = "list_workflows",
                cacheKey = "flowdot-core__list_workflows",
                cacheKeyStrategy = CacheKeyStrategies.Tool,
            };
            var r = CacheKeyMatcher.Match(req, _cache);
            Assert.AreEqual(CacheKeyMatcher.Decision.ShowDialog, r.Decision);
        }

        [Test]
        public void Match_ExactCacheKey_AutoApprovesTool()
        {
            _cache.Add("flowdot-core__list_workflows");
            var req = new ToolPermissionRequest
            {
                toolkitName = "flowdot-core",
                toolName = "list_workflows",
                cacheKey = "flowdot-core__list_workflows",
                cacheKeyStrategy = CacheKeyStrategies.Tool,
            };
            var r = CacheKeyMatcher.Match(req, _cache);
            Assert.AreEqual(CacheKeyMatcher.Decision.AutoApproveTool, r.Decision);
            Assert.AreEqual(PermissionScopes.Tool, r.Scope);
        }

        [Test]
        public void Match_FallsBackToToolkitTool_WhenCacheKeyMissing()
        {
            // Worker may omit cacheKey on legacy tools; mobile's matchPersistentGrant
            // computes "{toolkit}__{tool}" as a default.
            _cache.Add("flowdot-core__list_workflows");
            var req = new ToolPermissionRequest
            {
                toolkitName = "flowdot-core",
                toolName = "list_workflows",
                cacheKey = null,
                cacheKeyStrategy = CacheKeyStrategies.Tool,
            };
            var r = CacheKeyMatcher.Match(req, _cache);
            Assert.AreEqual(CacheKeyMatcher.Decision.AutoApproveTool, r.Decision);
        }

        [Test]
        public void Match_ToolkitWildcard_ApprovesToolkitForRegularTools()
        {
            _cache.Add("flowdot-core__*");
            var req = new ToolPermissionRequest
            {
                toolkitName = "flowdot-core",
                toolName = "execute_workflow",
                cacheKey = "flowdot-core__execute_workflow",
                cacheKeyStrategy = CacheKeyStrategies.Tool,
            };
            var r = CacheKeyMatcher.Match(req, _cache);
            Assert.AreEqual(CacheKeyMatcher.Decision.AutoApproveToolkit, r.Decision);
            Assert.AreEqual(PermissionScopes.Toolkit, r.Scope);
        }

        [Test]
        public void Match_ToolkitWildcard_DoesNotApplyToToolPlusQuery()
        {
            // Per CALLING.md §4.6.3 — wildcards never match research tools.
            _cache.Add("flowdot-research__*");
            var req = new ToolPermissionRequest
            {
                toolkitName = "flowdot-research",
                toolName = "research_web_search",
                cacheKey = "flowdot-research__research_web_search__abc123",
                cacheKeyStrategy = CacheKeyStrategies.ToolPlusQuery,
            };
            var r = CacheKeyMatcher.Match(req, _cache);
            Assert.AreEqual(CacheKeyMatcher.Decision.ShowDialog, r.Decision);
        }

        [Test]
        public void Match_PerQueryExactKey_StillAutoApproves()
        {
            _cache.Add("flowdot-research__research_web_search__abc123");
            var req = new ToolPermissionRequest
            {
                toolkitName = "flowdot-research",
                toolName = "research_web_search",
                cacheKey = "flowdot-research__research_web_search__abc123",
                cacheKeyStrategy = CacheKeyStrategies.ToolPlusQuery,
            };
            var r = CacheKeyMatcher.Match(req, _cache);
            Assert.AreEqual(CacheKeyMatcher.Decision.AutoApproveTool, r.Decision);
        }

        [Test]
        public void Match_NullRequest_ShowsDialog()
        {
            var r = CacheKeyMatcher.Match(null, _cache);
            Assert.AreEqual(CacheKeyMatcher.Decision.ShowDialog, r.Decision);
        }

        [Test]
        public void BuildToolKey_HandlesNulls()
        {
            Assert.IsNull(CacheKeyMatcher.BuildToolKey(null, "x"));
            Assert.IsNull(CacheKeyMatcher.BuildToolKey("x", null));
            Assert.AreEqual("a__b", CacheKeyMatcher.BuildToolKey("a", "b"));
        }

        [Test]
        public void BuildToolkitWildcard_AppendsSuffix()
        {
            Assert.AreEqual("flowdot-core__*", CacheKeyMatcher.BuildToolkitWildcard("flowdot-core"));
            Assert.IsNull(CacheKeyMatcher.BuildToolkitWildcard(null));
        }
    }
}
