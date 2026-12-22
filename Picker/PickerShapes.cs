using System;

namespace Filterwise.Picker
{
    /// <summary>
    /// The picker's two icons, "check" and "chevron-down" from Lucide (lucide.dev, ISC licence). Their paths are plain
    /// lines on a 24 unit grid with a round 2 unit stroke, so they are drawn into a texture here and the mod needs no
    /// image file. White, tinted by the Image that shows them.
    /// </summary>
    internal static class PickerShapes
    {
        private const int Size = 64;
        private static Sprite _check, _chevron;

        internal static Sprite Check => _check != null ? _check
            : (_check = Draw("Filterwise_Check", 3f, new Vector2(4f, 12f), new Vector2(9f, 17f), new Vector2(20f, 6f)));

        internal static Sprite Chevron => _chevron != null ? _chevron
            : (_chevron = Draw("Filterwise_Chevron", 2.5f, new Vector2(6f, 9f), new Vector2(12f, 15f), new Vector2(18f, 9f)));

        /// <summary>A round-capped line through <paramref name="points"/>, given in Lucide's grid (y grows downwards).</summary>
        private static Sprite Draw(string name, float stroke, params Vector2[] points)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                name = name,
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            float unit = 24f / Size;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    var p = new Vector2((x + 0.5f) * unit, 24f - (y + 0.5f) * unit);
                    float d = float.MaxValue;
                    for (int i = 0; i + 1 < points.Length; i++) d = Math.Min(d, Distance(p, points[i], points[i + 1]));
                    float alpha = Mathf.Clamp01((stroke * 0.5f - d) / unit + 0.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            tex.Apply(false, false);
            Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private static float Distance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
