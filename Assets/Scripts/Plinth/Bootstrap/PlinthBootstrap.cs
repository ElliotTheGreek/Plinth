using UnityEngine;
using Plinth.VR.Scene;
using Plinth.VR.Services;

namespace Plinth.VR.Bootstrap
{
    /// <summary>
    /// Plinth's single bootstrap MonoBehaviour. Sits on the Plinth root
    /// GameObject in the scene. Owns the scene graph, the plugin registry,
    /// and the asset library — none of which exist yet beyond Phase 1's
    /// starter cube.
    ///
    /// Phase 1 (ROADMAP.md): spawns one editable cube on Start so the user
    /// can immediately see, move, and edit something. Future phases swap
    /// this hardcoded spawn for a proper SceneGraph + persisted scene
    /// (re)load.
    /// </summary>
    public class PlinthBootstrap : MonoBehaviour
    {
        public static PlinthBootstrap Instance { get; private set; }

        [Header("Phase 1 starter cube")]
        [Tooltip("World position where the starter cube spawns on first launch.")]
        public Vector3 StarterCubePosition = new Vector3(0f, 1.0f, 0.6f);

        [Tooltip("World rotation (Euler) for the starter cube.")]
        public Vector3 StarterCubeEuler = Vector3.zero;

        [Tooltip("Half-extent of the starter cube in meters. Default 0.1 = 20 cm cube.")]
        public float StarterCubeHalfExtent = 0.1f;

        EditableObject _starterCube;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                PlinthLogger.Warn("Bootstrap", "Duplicate PlinthBootstrap in scene; destroying extra");
                Destroy(this);
                return;
            }
            Instance = this;

            // Phase 1b: left-controller Y button cycles edit-mode sub-modes.
            // Attached to the same GameObject so its lifetime tracks the
            // bootstrap. The component handles its own input registration.
            if (GetComponent<SubModeInputBinding>() == null)
            {
                gameObject.AddComponent<SubModeInputBinding>();
            }

            PlinthLogger.Info("Bootstrap", "Initialized (Phase 1b — starter cube + sub-modes)");
        }

        void Start()
        {
            SpawnStarterCube();
        }

        void SpawnStarterCube()
        {
            try
            {
                _starterCube = EditableObject.Spawn(
                    StarterCubePosition,
                    Quaternion.Euler(StarterCubeEuler));
                _starterCube.HalfExtent = StarterCubeHalfExtent;
                PlinthLogger.Info("Bootstrap", $"Starter cube spawned at {StarterCubePosition}");
            }
            catch (System.Exception ex)
            {
                PlinthLogger.Error("Bootstrap/StarterCube", ex);
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
