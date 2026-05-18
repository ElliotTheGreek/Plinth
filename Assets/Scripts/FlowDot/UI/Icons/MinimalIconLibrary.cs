using System.Collections.Generic;
using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace FlowDot.VR.UI.Icons
{
    /// <summary>
    /// Mirror of FlowDot-Hub/public/images/icons/minimal/. Maps icon name (lower-case
    /// matches navigation.php's "icon" field) to a Sprite asset baked from the SVG.
    /// Used by IconImage to drive a UnityEngine.UI.Image.
    /// </summary>
    [CreateAssetMenu(fileName = "MinimalIconLibrary", menuName = "FlowDot/Icon Library", order = 1)]
    public class MinimalIconLibrary : ScriptableObject
    {
        [System.Serializable]
        public class Entry
        {
            public string name;
            public Sprite sprite;
        }

        public List<Entry> entries = new List<Entry>();

        Dictionary<string, Sprite> _index;

        void OnEnable() => Rebuild();

        public void Rebuild()
        {
            _index = new Dictionary<string, Sprite>(entries.Count);
            foreach (var e in entries)
            {
                if (e == null || string.IsNullOrEmpty(e.name) || e.sprite == null) continue;
                _index[Normalize(e.name)] = e.sprite;
            }
        }

        public Sprite Get(string name)
        {
            if (_index == null) Rebuild();
            return _index != null && _index.TryGetValue(Normalize(name), out var s) ? s : null;
        }

        public bool TryGet(string name, out Sprite s)
        {
            s = Get(name);
            return s != null;
        }

        static string Normalize(string n) => string.IsNullOrEmpty(n) ? n : n.Trim().ToLowerInvariant();

#if UNITY_EDITOR
        public string sourceFolder = "Assets/Art/Icons/Minimal";

        [ContextMenu("Populate from folder")]
        public void EditorPopulate()
        {
            entries.Clear();
            if (string.IsNullOrEmpty(sourceFolder) || !AssetDatabase.IsValidFolder(sourceFolder))
            {
                Debug.LogError($"MinimalIconLibrary: source folder invalid: {sourceFolder}");
                return;
            }
            var guids = AssetDatabase.FindAssets("t:Sprite", new[] { sourceFolder });
            // Sprites may live as sub-assets of SVGs; also handle that:
            var seen = new HashSet<string>();
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!seen.Add(path)) continue;
                AddSpritesAtPath(path);
            }
            // Also walk SVGs explicitly to catch sub-asset Sprites
            var svgGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { sourceFolder });
            foreach (var guid in svgGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".svg", System.StringComparison.OrdinalIgnoreCase)) continue;
                if (!seen.Add(path)) continue;
                AddSpritesAtPath(path);
            }
            entries.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase));
            EditorUtility.SetDirty(this);
            AssetDatabase.SaveAssets();
            Debug.Log($"MinimalIconLibrary: populated {entries.Count} entries from {sourceFolder}");
        }

        void AddSpritesAtPath(string path)
        {
            var subs = AssetDatabase.LoadAllAssetsAtPath(path);
            foreach (var obj in subs)
            {
                if (obj is Sprite s)
                {
                    var n = Path.GetFileNameWithoutExtension(path);
                    entries.Add(new Entry { name = n, sprite = s });
                    return; // one sprite per icon
                }
            }
            // Fallback: try LoadAssetAtPath<Sprite>()
            var direct = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (direct != null)
            {
                var n = Path.GetFileNameWithoutExtension(path);
                entries.Add(new Entry { name = n, sprite = direct });
            }
        }
#endif
    }
}
