using System.Collections.Generic;
using FlowDot.VR.LiveKit;
using NUnit.Framework;

namespace FlowDot.VR.Tests
{
    /// <summary>
    /// Pure-CPU coverage for PermissionCache. Uses an in-memory backing
    /// store via the constructor's Func/Action hooks so tests don't
    /// pollute PlayerPrefs.
    /// </summary>
    public class PermissionCacheTests
    {
        Dictionary<string, string> _store;
        PermissionCache _cache;

        [SetUp]
        public void SetUp()
        {
            _store = new Dictionary<string, string>();
            _cache = new PermissionCache(
                storageKey: "_test_perm_cache",
                read: k => _store.TryGetValue(k, out var v) ? v : null,
                write: (k, v) => _store[k] = v);
        }

        [Test]
        public void EmptyCache_ContainsReturnsFalse()
        {
            Assert.IsFalse(_cache.Contains("flowdot-core__list_workflows"));
        }

        [Test]
        public void Add_PersistsAndContainsTrue()
        {
            _cache.Add("flowdot-core__list_workflows");
            Assert.IsTrue(_cache.Contains("flowdot-core__list_workflows"));
            Assert.IsTrue(_store.ContainsKey("_test_perm_cache"));
        }

        [Test]
        public void Add_ReloadsAcrossInstances()
        {
            _cache.Add("flowdot-knowledge__query_knowledge_base");
            // Construct a fresh cache against the same store — should read back.
            var fresh = new PermissionCache(
                storageKey: "_test_perm_cache",
                read: k => _store.TryGetValue(k, out var v) ? v : null,
                write: (k, v) => _store[k] = v);
            Assert.IsTrue(fresh.Contains("flowdot-knowledge__query_knowledge_base"));
        }

        [Test]
        public void Remove_DropsKey()
        {
            _cache.Add("flowdot-email__email_send");
            _cache.Remove("flowdot-email__email_send");
            Assert.IsFalse(_cache.Contains("flowdot-email__email_send"));
        }

        [Test]
        public void NullOrEmptyKey_IsIgnored()
        {
            _cache.Add(null);
            _cache.Add("");
            Assert.AreEqual(0, _cache.Grants.Count);
            Assert.IsFalse(_cache.Contains(null));
            Assert.IsFalse(_cache.Contains(""));
        }

        [Test]
        public void Clear_EmptiesAll()
        {
            _cache.Add("a__1");
            _cache.Add("b__2");
            _cache.Clear();
            Assert.AreEqual(0, _cache.Grants.Count);
        }

        [Test]
        public void Add_IsIdempotent()
        {
            _cache.Add("k");
            _cache.Add("k");
            _cache.Add("k");
            Assert.AreEqual(1, _cache.Grants.Count);
        }

        [Test]
        public void CorruptStorage_StartsClean()
        {
            _store["_test_perm_cache"] = "{not valid json}";
            var fresh = new PermissionCache(
                storageKey: "_test_perm_cache",
                read: k => _store.TryGetValue(k, out var v) ? v : null,
                write: (k, v) => _store[k] = v);
            Assert.AreEqual(0, fresh.Grants.Count);
        }

        [Test]
        public void StorageKey_MatchesMobileForCrossDevicePropagation()
        {
            // Hard-bound to mobile's AsyncStorage key for forward-compat.
            Assert.AreEqual("@flowdot_tool_permanent_permissions", PermissionCache.DefaultStorageKey);
        }
    }
}
