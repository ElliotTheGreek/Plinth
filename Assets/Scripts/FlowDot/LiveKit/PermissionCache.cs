using System;
using System.Collections.Generic;
using UnityEngine;

namespace FlowDot.VR.LiveKit
{
    /// <summary>
    /// Persistent permission grants for the agent's tool calls. Mirrors
    /// mobile's `@flowdot_tool_permanent_permissions` AsyncStorage list
    /// (see CALLING.md §4.5):
    ///
    ///   - `${toolkit}__${tool}`              — tool-level grant (non-research)
    ///   - `${toolkit}__${tool}__${digest}`   — tool-level grant (research, per-query)
    ///   - `${toolkit}__*`                    — toolkit wildcard (non-research only)
    ///
    /// **The storage key is shared with mobile** so that — once the agent
    /// has cross-device permission propagation — granting "Always allow"
    /// from VR will auto-approve in the mobile app and vice versa.
    ///
    /// Storage is pluggable for testing; default uses SecureStorage. The
    /// JSON shape is `{"keys":[...]}` because JsonUtility can't serialize
    /// top-level arrays.
    /// </summary>
    public class PermissionCache
    {
        public const string DefaultStorageKey = "@flowdot_tool_permanent_permissions";

        readonly HashSet<string> _grants = new HashSet<string>();
        readonly string _storageKey;
        readonly Func<string, string> _read;
        readonly Action<string, string> _write;

        public PermissionCache(
            string storageKey = DefaultStorageKey,
            Func<string, string> read = null,
            Action<string, string> write = null)
        {
            _storageKey = string.IsNullOrEmpty(storageKey) ? DefaultStorageKey : storageKey;
            // SecureStorage.Get has an optional fallback param so its signature
            // is Func<string,string,string> — wrap to match Func<string,string>.
            _read = read ?? (k => Services.SecureStorage.Get(k));
            _write = write ?? ((k, v) => Services.SecureStorage.Set(k, v));
            Load();
        }

        /// <summary>
        /// Fires whenever the in-memory grant set changes (Add/Remove/Clear that
        /// actually mutated state). The PermissionsView subscribes to repaint
        /// the row list; CacheKeyMatcher consults Grants directly so it
        /// doesn't need this event.
        /// </summary>
        public event Action GrantsChanged;

        public IReadOnlyCollection<string> Grants => _grants;

        public bool Contains(string key) =>
            !string.IsNullOrEmpty(key) && _grants.Contains(key);

        public void Add(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (_grants.Add(key))
            {
                Save();
                FireChanged();
            }
        }

        public void Remove(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (_grants.Remove(key))
            {
                Save();
                FireChanged();
            }
        }

        public void Clear()
        {
            if (_grants.Count == 0) return;
            _grants.Clear();
            Save();
            FireChanged();
        }

        void FireChanged()
        {
            try { GrantsChanged?.Invoke(); }
            catch { /* one bad subscriber must not block the others; PermissionsView/CallView handle errors locally */ }
        }

        void Load()
        {
            string json = _read?.Invoke(_storageKey);
            _grants.Clear();
            if (string.IsNullOrEmpty(json)) return;
            try
            {
                var data = JsonUtility.FromJson<PermissionCacheData>(json);
                if (data?.keys == null) return;
                foreach (var k in data.keys)
                    if (!string.IsNullOrEmpty(k)) _grants.Add(k);
            }
            catch
            {
                // Corrupt JSON — start fresh. The next Save() will overwrite.
                _grants.Clear();
            }
        }

        void Save()
        {
            var data = new PermissionCacheData { keys = new string[_grants.Count] };
            int i = 0;
            foreach (var k in _grants) data.keys[i++] = k;
            _write?.Invoke(_storageKey, JsonUtility.ToJson(data));
        }

        [Serializable]
        class PermissionCacheData
        {
            public string[] keys;
        }
    }
}
