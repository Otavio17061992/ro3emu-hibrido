using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>The star of the level 99 aura (<see cref="AuraLook"/>), made in code: a white five-pointed star with a blue
    /// outline on a clear background. No image of any game is used.</summary>
    internal static class AuraArt
    {
        private static readonly Color Fill = Color.white;
        private static readonly Color Outline = new Color(0.15f, 0.5f, 1f);

        public static Texture2D StarTexture(int size)
        {
            var star = StarPoints(size * 0.38f, size * 0.17f, new Vector2(size / 2f, size / 2f));
            float line = size * 0.09f, soft = 1.2f; // the outline lies outside the star's edge, so the white stays whole
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = EdgeDistance(star, p), inside = Inside(star, p) ? 1f : -1f;
                    float alpha = Mathf.Clamp01((inside * d + line + soft) / (2f * soft)); // soft outer edge
                    var c = Color.Lerp(Outline, Fill, Mathf.Clamp01((inside * d + soft) / (2f * soft)));
                    pixels[y * size + x] = new Color(c.r, c.g, c.b, alpha);
                }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "Ro3Emu_Ro1Aura_Star",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            texture.SetPixels(pixels);
            texture.Apply(true);
            return texture;
        }

        /// <summary>The ten corners of a star, outer and inner in turn, the first pointing up.</summary>
        private static Vector2[] StarPoints(float outer, float inner, Vector2 center)
        {
            var points = new Vector2[10];
            for (int i = 0; i < 10; i++)
            {
                float a = Mathf.PI / 2f + i * Mathf.PI / 5f, r = i % 2 == 0 ? outer : inner;
                points[i] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            }
            return points;
        }

        private static bool Inside(Vector2[] poly, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                if ((poly[i].y > p.y) != (poly[j].y > p.y)
                    && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            return inside;
        }

        private static float EdgeDistance(Vector2[] poly, Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                var a = poly[j];
                var ab = poly[i] - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, (a + ab * t - p).magnitude);
            }
            return best;
        }
    }
}
