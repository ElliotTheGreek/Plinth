using UnityEngine;

namespace FlowDot.VR.UI.Theme
{
    [CreateAssetMenu(fileName = "FlowDotPalette", menuName = "FlowDot/Palette", order = 0)]
    public class FlowDotPalette : ScriptableObject
    {
        [Header("Primary (olive)")]
        public Color primary50  = HexColor("#edf7f4");
        public Color primary100 = HexColor("#d6ece5");
        public Color primary200 = HexColor("#b3d8cc");
        public Color primary300 = HexColor("#8ec2b0");
        public Color primary400 = HexColor("#6aac95");
        public Color primary500 = HexColor("#4d907a");
        public Color primary600 = HexColor("#3d7363");
        public Color primary700 = HexColor("#32604f");
        public Color primary800 = HexColor("#274941");
        public Color primary900 = HexColor("#1e3731");
        public Color primary950 = HexColor("#112320");

        [Header("Surface")]
        public Color panelDark   = HexColor("#1e2424");
        public Color panelLight  = HexColor("#f5f5f4");
        public Color textPrimary = HexColor("#f5f5f4");
        public Color textMuted   = HexColor("#a8a29e");
        public Color border      = HexColor("#3a4140");

        [Header("Semantic")]
        public Color success = HexColor("#22c55e");
        public Color warning = HexColor("#eab308");
        public Color error   = HexColor("#ef4444");

        public Color Cta       => primary600;
        public Color CtaHover  => primary700;
        public Color Accent    => primary400;

        static Color HexColor(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }
    }
}
