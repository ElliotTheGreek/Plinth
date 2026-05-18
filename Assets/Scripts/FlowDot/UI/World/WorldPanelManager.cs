using System.Collections.Generic;
using UnityEngine;
using FlowDot.VR.Services;

namespace FlowDot.VR.UI.World
{
    /// <summary>
    /// Singleton: spawns FlowDotWorldPanel prefabs by surface name, keeps the
    /// open registry, arranges them in a soft front arc around the user, and
    /// recalls them all on demand. Surface name → prefab lookup lives in the
    /// inspector list.
    /// </summary>
    public class WorldPanelManager : MonoBehaviour
    {
        public static WorldPanelManager Instance { get; private set; }

        [System.Serializable]
        public class SurfacePrefab
        {
            public string surfaceName;
            public FlowDotWorldPanel prefab;
        }

        public List<SurfacePrefab> surfaces = new List<SurfacePrefab>();
        public Transform spawnAnchor;        // typically Camera.main (or the rig head)
        public float spawnDistance = 0.7f;
        public float arcSpreadDegrees = 60f;
        public int maxOpen = 5;

        readonly List<FlowDotWorldPanel> _open = new List<FlowDotWorldPanel>();

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            if (spawnAnchor == null && Camera.main != null) spawnAnchor = Camera.main.transform;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public FlowDotWorldPanel Spawn(string surfaceName)
        {
            var prefab = FindPrefab(surfaceName);
            if (prefab == null)
            {
                TelemetryLogger.Warn("WorldPanel", $"No prefab for surface '{surfaceName}'");
                return null;
            }
            if (_open.Count >= maxOpen)
            {
                Despawn(_open[0]);
            }
            var inst = Instantiate(prefab);
            inst.SetTitle(surfaceName);
            _open.Add(inst);
            ArrangeArc();
            TelemetryLogger.Info("WorldPanel", $"Spawned '{surfaceName}' (open={_open.Count})");
            return inst;
        }

        public void Despawn(FlowDotWorldPanel panel)
        {
            if (panel == null) return;
            _open.Remove(panel);
            Destroy(panel.gameObject);
            ArrangeArc();
        }

        public void RecallAll()
        {
            ArrangeArc();
            foreach (var p in _open)
            {
                if (p != null && p.follow != null) p.follow.SnapToTarget();
            }
        }

        // Iterate in reverse so Despawn's list mutation is safe.
        public void DespawnAll()
        {
            for (int i = _open.Count - 1; i >= 0; i--)
            {
                var p = _open[i];
                if (p != null) Despawn(p);
            }
        }

        FlowDotWorldPanel FindPrefab(string name)
        {
            foreach (var s in surfaces)
            {
                if (s != null && s.prefab != null && string.Equals(s.surfaceName, name, System.StringComparison.OrdinalIgnoreCase))
                    return s.prefab;
            }
            // Fallback: first prefab acts as a generic stub during MVP
            foreach (var s in surfaces)
            {
                if (s != null && s.prefab != null) return s.prefab;
            }
            return null;
        }

        void ArrangeArc()
        {
            if (spawnAnchor == null || _open.Count == 0) return;
            var fwd = spawnAnchor.forward; fwd.y = 0; fwd.Normalize();
            var head = spawnAnchor.position;
            float step = _open.Count == 1 ? 0f : arcSpreadDegrees / (_open.Count - 1);
            float start = -arcSpreadDegrees * 0.5f;

            for (int i = 0; i < _open.Count; i++)
            {
                var panel = _open[i];
                if (panel == null) continue;
                var dir = Quaternion.AngleAxis(start + step * i, Vector3.up) * fwd;
                var pos = head + dir.normalized * spawnDistance + Vector3.up * -0.05f;
                panel.transform.position = pos;
                panel.transform.rotation = Quaternion.LookRotation(-dir, Vector3.up);
                if (panel.follow != null && panel.follow.enabled) panel.follow.SnapToTarget();
            }
        }
    }
}
