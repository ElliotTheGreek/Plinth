using UnityEngine;

namespace FlowDot.VR.UI
{
    /// <summary>
    /// Design tokens for the Meta-Hand-Menu-inspired UI language.
    /// Single source of truth for colors / radii / sizes — every widget
    /// reads from here so a token change propagates everywhere.
    ///
    /// Color hex values mirror the Meta MR Template's hand-menu visual
    /// language. Olive accent (#4D907A) keeps FlowDot brand consistent
    /// with the mobile + web apps.
    /// </summary>
    public static class UiTokens
    {
        // ---------- Card / panel ----------
        public static readonly Color CardFill = Hex("#1B202A", 0.92f);
        public const int CardCornerRadius = 24;
        public const int CardPadding = 24;

        // ---------- Section divider ----------
        public static readonly Color DividerColor = new Color(1f, 1f, 1f, 0.18f);
        public const int DividerThickness = 1;

        // ---------- Title ----------
        public const int TitleFontSize = 26;
        public const int TitleRowHeight = 60;
        public static readonly Color TitleColor = new Color(1f, 1f, 1f, 1f);

        // ---------- Row ----------
        public const int RowHeight = 56;
        public const int RowLabelFontSize = 20;
        public static readonly Color RowLabelColor = new Color(1f, 1f, 1f, 0.78f);

        // ---------- Pill button (right-side controls) ----------
        public const int PillButtonHeight = 44;
        public const int PillButtonMinWidth = 160;
        public const int PillButtonRadius = 12;
        public const int PillButtonFontSize = 18;
        public static readonly Color PillButtonFill = Hex("#262B38", 1f);
        public static readonly Color PillButtonText = new Color(1f, 1f, 1f, 0.92f);
        public static readonly Color PillButtonHoverFill = Hex("#2E3442", 1f);

        // ---------- Toggle pill ----------
        public const int ToggleWidth = 64;
        public const int ToggleHeight = 32;
        public const int ToggleKnobInset = 4;       // gap from pill edge to knob edge
        public static readonly Color ToggleOffFill = Hex("#3A4150", 1f);
        public static readonly Color ToggleOnFill = Hex("#4D907A", 1f);  // FlowDot olive
        public static readonly Color ToggleKnobColor = Color.white;

        // ---------- Bottom-bar circle nav button ----------
        // Sized so 6 circles fit the 360 px wrist canvas with margin:
        // 6×Diameter + 5×Gap = 6×48 + 5×12 = 348 ≤ 360.
        public const int CircleButtonDiameter = 48;
        public const int CircleIconSize = 24;
        public static readonly Color CircleInactiveFill = Hex("#1B202A", 1f);
        public static readonly Color CircleInactiveStroke = new Color(1f, 1f, 1f, 0.20f);
        public static readonly Color CircleInactiveIcon = new Color(1f, 1f, 1f, 0.78f);
        public static readonly Color CircleActiveFill = Hex("#4D907A", 1f);   // olive
        public static readonly Color CircleActiveIcon = Color.white;
        public const int BottomBarGap = 12;
        public const int BottomBarHeight = 72;

        // ---------- Status / hint text ----------
        public const int StatusFontSize = 14;
        public static readonly Color StatusColor = new Color(0.62f, 0.7f, 0.74f, 1f);

        // ---------- Brand accent ----------
        public static readonly Color OliveAccent = Hex("#4D907A", 1f);
        public static readonly Color WarningAccent = Hex("#C48C74", 1f);

        // ---------- Helpers ----------

        /// <summary>Parse "#RRGGBB" or "#RRGGBBAA" with an optional alpha override.</summary>
        public static Color Hex(string hex, float alphaOverride = 1f)
        {
            if (!ColorUtility.TryParseHtmlString(hex, out var c))
            {
                Debug.LogWarning($"[UiTokens] Invalid hex '{hex}', falling back to magenta");
                return Color.magenta;
            }
            c.a = Mathf.Clamp01(alphaOverride);
            return c;
        }
    }
}
