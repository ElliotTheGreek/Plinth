using UnityEngine;
using Plinth.VR.Services;

namespace Plinth.VR.Bootstrap
{
    /// <summary>
    /// Plinth's single bootstrap MonoBehaviour. Sits on the Plinth root
    /// GameObject in the scene. Owns the scene graph, the plugin registry,
    /// and the asset library — none of which exist yet in Phase 0. For now
    /// this just establishes the singleton accessor so other components
    /// can grab a stable reference.
    ///
    /// Phase 1 (ROADMAP.md) adds SceneGraph + AssetLibrary fields.
    /// Phase 3 adds PluginRegistry.
    /// </summary>
    public class PlinthBootstrap : MonoBehaviour
    {
        public static PlinthBootstrap Instance { get; private set; }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                PlinthLogger.Warn("Bootstrap", "Duplicate PlinthBootstrap in scene; destroying extra");
                Destroy(this);
                return;
            }
            Instance = this;
            PlinthLogger.Info("Bootstrap", "Initialized (Phase 0 — scene graph and plugins land later)");
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}