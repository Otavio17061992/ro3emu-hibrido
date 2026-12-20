using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>The pictures of the level 99 aura (<see cref="AuraLook"/>), made in code: a white five-pointed star with a
    /// blue outline, and the ground circle. No image of any game is used.</summary>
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
            return Make(pixels, size, "Ro3Emu_Ro1Aura_Star");
        }

        private static Texture2D Make(Color[] pixels, int size, string name)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            texture.SetPixels(pixels);
            texture.Apply(true);
            return texture;
        }

        /// <summary>
        /// The ground circle: a white ring of light with a soft white center, and rays of uneven length that turn blue
        /// towards their tips.
        /// </summary>
        public static Texture2D BurstTexture(int size)
        {
            const int Rays = 14;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy), a = Mathf.Atan2(dy, dx);
                    float ring = Mathf.Exp(-Mathf.Pow((r - 0.32f) / 0.07f, 2f));
                    float center = 0.45f * Mathf.Clamp01(1f - r / 0.34f);
                    float length = 0.7f + 0.25f * Mathf.Abs(Mathf.Sin(a * 3f + 0.8f)); // rays of uneven length
                    float spoke = Mathf.Pow(Mathf.Abs(Mathf.Cos(a * Rays / 2f)), 10f);
                    float ray = r < 0.3f ? 0f : spoke * Mathf.Clamp01(1f - (r - 0.3f) / (length - 0.3f));
                    float alpha = Mathf.Clamp01(Mathf.Max(ring + center, ray * 0.9f));
                    var c = Color.Lerp(Color.white, Outline, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((r - 0.34f) / 0.4f)));
                    pixels[y * size + x] = new Color(c.r, c.g, c.b, alpha);
                }
            return Make(pixels, size, "Ro3Emu_Ro1Aura_Burst");
        }

        /// <summary>
        /// The flames over the ring, seen from the side: a bright white band at the bottom and tongues of light of uneven
        /// height above it, fading out upwards and towards the sides, a little blue at their tips.
        /// </summary>
        public static Texture2D CrownTexture(int width, int height)
        {
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width, v = (y + 0.5f) / height;
                    float side = Mathf.Sin(u * Mathf.PI); // fades towards the left and right ends
                    float tongues = 0.35f + 0.25f * Mathf.Abs(Mathf.Sin(u * 23f)) + 0.2f * Mathf.Abs(Mathf.Sin(u * 41f + 1.7f))
                        + 0.15f * Mathf.Abs(Mathf.Sin(u * 67f + 0.4f));
                    float flame = Mathf.Pow(Mathf.Clamp01(1f - v / tongues), 1.6f);
                    float band = Mathf.Exp(-Mathf.Pow(v / 0.12f, 2f));
                    float alpha = Mathf.Clamp01((flame * 0.8f + band) * side);
                    var c = Color.Lerp(Color.white, Outline, Mathf.Clamp01(v / tongues - 0.55f));
                    pixels[y * width + x] = new Color(c.r, c.g, c.b, alpha);
                }
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = "Ro3Emu_Ro1Aura_Crown",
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
