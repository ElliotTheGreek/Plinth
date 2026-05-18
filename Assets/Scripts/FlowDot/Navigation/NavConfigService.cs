using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using FlowDot.VR.Services;

namespace FlowDot.VR.Navigation
{
    /// <summary>
    /// Pulls FlowDot-Hub/config/navigation.php (rail/more/avatar/help/public) at runtime
    /// via /api/navigation, with a JSON cache under Library/FlowDotNavCache.json so the
    /// menu paints instantly on cold launch and we never hardcode the rail in Unity.
    /// </summary>
    public class NavConfigService
    {
        [Serializable]
        public class NavItem
        {
            public string name;
            public string label;
            public string icon;
            public string url;
            public int order;
            public string permission;
            public string tier;
            public bool hidden_for_guest;
            public NavItem[] children;
        }

        [Serializable]
        public class NavConfig
        {
            public NavItem[] rail;
            public NavItem[] more;
            public NavItem[] avatar;
            public NavItem[] help;
            public NavItem[] @public;
        }

        public NavConfig Current { get; private set; }
        public event Action<NavConfig> Loaded;

        readonly HubApiClient _hub;
        readonly string _cachePath;

        public NavConfigService(HubApiClient hub)
        {
            _hub = hub;
            _cachePath = Path.Combine(Application.persistentDataPath, "FlowDotNavCache.json");
            TryLoadCache();
        }

        public async Task RefreshAsync()
        {
            try
            {
                var resp = await _hub.Get<NavConfig>("/navigation");
                if (resp != null)
                {
                    Current = resp;
                    SaveCache(resp);
                    Loaded?.Invoke(Current);
                    TelemetryLogger.Info("Nav", $"Loaded rail={Count(resp.rail)} more={Count(resp.more)} avatar={Count(resp.avatar)}");
                }
            }
            catch (Exception ex)
            {
                TelemetryLogger.Warn("Nav", $"Refresh failed: {ex.Message} — using cache");
            }
        }

        void TryLoadCache()
        {
            try
            {
                if (!File.Exists(_cachePath)) return;
                var json = File.ReadAllText(_cachePath);
                Current = JsonUtility.FromJson<NavConfig>(json);
                if (Current != null) Loaded?.Invoke(Current);
            }
            catch (Exception ex)
            {
                TelemetryLogger.Warn("Nav", $"Cache load failed: {ex.Message}");
            }
        }

        void SaveCache(NavConfig cfg)
        {
            try
            {
                File.WriteAllText(_cachePath, JsonUtility.ToJson(cfg));
            }
            catch (Exception ex)
            {
                TelemetryLogger.Warn("Nav", $"Cache save failed: {ex.Message}");
            }
        }

        static int Count<T>(T[] arr) => arr == null ? 0 : arr.Length;

        /// <summary>
        /// Built-in fallback rail used when the Hub is unreachable on first launch
        /// and there is no cached config. Mirrors navigation.php → rail order.
        /// </summary>
        public static NavConfig DefaultRail()
        {
            return new NavConfig
            {
                rail = new[]
                {
                    Item("dashboard",  "Dashboard",  "/dashboard",  10),
                    Item("search",     "Search",     "/search",     20),
                    Item("workflows",  "Workflows",  "/workflow",   30),
                    Item("agent",      "Agent",      "/agent",      40),
                    Item("recipes",    "Recipes",    "/recipes",    50),
                    Item("apps",       "Apps",       "/apps",       60),
                    Item("knowledge",  "Knowledge",  "/knowledge",  70),
                    Item("teams",      "Teams",      "/teams",      80),
                    Item("usage",      "Usage",      "/usage",      90),
                    Item("credits",    "Credits",    "/credits",   100),
                },
                more = new[]
                {
                    Item("communications", "Communications", "/communications", 10),
                    Item("schedules",      "Schedules",      "/schedules",      20),
                    Item("memories",       "Memories",       "/memories",       25),
                    Item("goals",          "Goals",          "/goals",          30),
                    Item("characters",     "Characters",     "/characters",     35),
                    Item("toolkits",       "Toolkits",       "/toolkits",       40),
                    Item("custom-nodes",   "Custom Nodes",   "/custom-nodes",   50),
                },
            };
        }

        static NavItem Item(string name, string label, string url, int order) =>
            new NavItem { name = name, label = label, icon = name, url = url, order = order };
    }
}
