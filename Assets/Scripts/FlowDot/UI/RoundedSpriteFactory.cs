using UnityEngine;

namespace FlowDot.VR.UI
{
    /// <summary>
    /// Procedural sprite factory for rounded UI surfaces.
    ///
    /// Generates Texture2D + Sprite at runtime (cached) for:
    ///   - Rounded rectangle ("card") with 9-slice borders
    ///   - Rounded rectangle ("pill") at smaller radius
    ///   - Filled circle (also ring with stroke)
    ///
    /// Why procedural: zero external asset imports, zero manifest changes.
    /// We can swap to hand-authored sprites later by replacing each
    /// CreateXxx call site — the API surface here doesn't change.
    ///
    /// All sprites are anti-aliased white-on-transparent. Tint via
    /// Image.color at the call site.
    /// </summary>
    public static class RoundedSpriteFactory
    {
        // ---------- Cache ----------
        static Sprite _cardCorner;
        static Sprite _pillCorner;
        static Sprite _circle;
        static Sprite _circleRing;

        // ---------- Public API ----------

        /// <summary>9-slice rounded-rect sprite for the main card surface (radius=24).</summary>
        public static Sprite CardSprite => _cardCorner ??= BuildRoundedRect(UiTokens.CardCornerRadius);

        /// <summary>9-slice rounded-rect sprite for pills/buttons (radius=12).</summary>
        public static Sprite PillSprite => _pillCorner ??= BuildRoundedRect(UiTokens.PillButtonRadius);

        /// <summary>Filled circle sprite, edge-AA. Apply Image.preserveAspect for clean scaling.</summary>
        public static Sprite CircleSprite => _circle ??= BuildCircle(filled: true);

        /// <summary>1px-stroke ring sprite for circle outlines.</summary>
        public static Sprite CircleRingSprite => _circleRing ??= BuildCircle(filled: false);

        // ---------- Implementation ----------

        /// <summary>
        /// Generate a square rounded-rect sprite sized (2*r + 2) px and
        /// configured as a 9-slice with `r` px borders. Tile-able horizontally
        /// and vertically — Unity's UI Image with Image.Type.Sliced will
        /// stretch the center safely.
        /// </summary>
        static Sprite BuildRoundedRect(int radius)
        {
            int size = radius * 2 + 4;     // small interior so the slice has a center pixel
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color32[size * size];
            float fr = radius;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // distance from the nearest corner-center
                    float dx = 0f, dy = 0f;
                    if (x < radius) dx = radius - x;
                    else if (x >= size - radius) dx = x - (size - radius - 1);

                    if (y < radius) dy = radius - y;
                    else if (y >= size - radius) dy = y - (size - radius - 1);

                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    // 1px AA band around the radius
                    float alpha;
                    if (dist <= fr - 0.5f) alpha = 1f;
                    else if (dist >= fr + 0.5f) alpha = 0f;
                    else alpha = 1f - (dist - (fr - 0.5f));

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            // 9-slice borders (left, bottom, right, top) all = radius.
            var border = new Vector4(radius, radius, radius, radius);
            return Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                pixelsPerUnit: 100f,
                extrude: 0,
                meshType: SpriteMeshType.FullRect,
                border: border);
        }

        static Sprite BuildCircle(bool filled, int diameter = 128, int strokePx = 4)
        {
            int size = diameter;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color32[size * size];
            float r = (diameter - 2) * 0.5f;
            float cx = (size - 1) * 0.5f;
            float cy = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - cx;
                    float dy = y - cy;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    float alpha;
                    if (filled)
                    {
                        if (dist <= r - 0.5f) alpha = 1f;
                        else if (dist >= r + 0.5f) alpha = 0f;
                        else alpha = 1f - (dist - (r - 0.5f));
                    }
                    else
                    {
                        // Ring: opaque between [r - strokePx, r], with AA on both edges.
                        float inner = r - strokePx;
                        if (dist < inner - 0.5f || dist > r + 0.5f) alpha = 0f;
                        else if (dist >= inner + 0.5f && dist <= r - 0.5f) alpha = 1f;
                        else if (dist < inner + 0.5f) alpha = dist - (inner - 0.5f);
                        else alpha = 1f - (dist - (r - 0.5f));
                    }

                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            return Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                pixelsPerUnit: 100f);
        }
    }
}
