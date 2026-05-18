#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace FlowDot.VR.UI.Icons.EditorOnly
{
    /// <summary>
    /// One-shot auto-populator. On editor load (domain reload), finds any
    /// MinimalIconLibrary asset whose entries list is empty and fills it from
    /// its sourceFolder. Idempotent: if entries already exist, it's a no-op.
    /// </summary>
    public static class IconLibraryAutoPopulator
    {
        [InitializeOnLoadMethod]
        static void Run()
        {
            EditorApplication.delayCall += Populate;
        }

        [MenuItem("FlowDot/Populate Icon Libraries")]
        static void Populate()
        {
            var guids = AssetDatabase.FindAssets("t:" + nameof(MinimalIconLibrary));
            int total = 0;
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var lib = AssetDatabase.LoadAssetAtPath<MinimalIconLibrary>(path);
                if (lib == null) continue;
                if (lib.entries != null && lib.entries.Count > 0) continue;
                lib.EditorPopulate();
                total += lib.entries.Count;
            }
            if (total > 0) Debug.Log($"IconLibraryAutoPopulator: populated {total} icon entries.");
        }
    }
}
#endif
