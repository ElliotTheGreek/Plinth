using UnityEngine;
using UnityEngine.UI;

namespace FlowDot.VR.UI.Icons
{
    /// <summary>
    /// Drives a UnityEngine.UI.Image by icon name from a MinimalIconLibrary.
    /// Mirrors web's &lt;NavIcon name="..."&gt;.
    /// </summary>
    [RequireComponent(typeof(Image))]
    public class IconImage : MonoBehaviour
    {
        public MinimalIconLibrary library;
        public string iconName;
        public Color tint = Color.white;

        Image _img;

        void Awake() => _img = GetComponent<Image>();

        void OnEnable()
        {
            if (_img == null) _img = GetComponent<Image>();
            Apply();
        }

        public void SetIcon(string name)
        {
            iconName = name;
            Apply();
        }

        public void SetTint(Color c)
        {
            tint = c;
            if (_img != null) _img.color = c;
        }

        void Apply()
        {
            if (_img == null) return;
            _img.color = tint;
            if (library == null || string.IsNullOrEmpty(iconName)) return;
            var s = library.Get(iconName);
            if (s != null) _img.sprite = s;
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            if (!Application.isPlaying)
            {
                _img = GetComponent<Image>();
                Apply();
            }
        }
#endif
    }
}
