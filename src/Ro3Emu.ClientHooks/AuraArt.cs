using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// Procedural meshes and textures for the RO1-style level 99 aura (<see cref="AuraLook"/>): horizontal starburst ground
    /// rays, a blazing white-cyan core ring, a flared upward-sweeping flame crown, and floating blue-white crystal sparks.
    /// Designed for additive blending (<c>SrcAlpha, One</c>) on <c>HappyEngine/UberFx/Particle</c>.
    /// </summary>
    internal static class AuraArt
    {
        /// <summary>A flat horizontal quad on the ground, <paramref name="half"/> metres from center to each side.</summary>
        public static Mesh GroundMesh(float half)
        {
            var mesh = new Mesh
            {
                name = "Ro3Emu_Ro1Aura_Ground",
                hideFlags = HideFlags.DontSave,
                vertices = new[]
                {
                    new Vector3(-half, 0f, -half),
                    new Vector3(-half, 0f, half),
                    new Vector3(half, 0f, half),
                    new Vector3(half, 0f, -half),
                },
                uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) },
                colors = White(4),
                triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 },
            };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A unit quad centered at origin in XY for billboarded floating sparks.</summary>
        public static Mesh QuadMesh()
        {
            var mesh = new Mesh
            {
                name = "Ro3Emu_Ro1Aura_Quad",
                hideFlags = HideFlags.DontSave,
                vertices = new[]
                {
                    new Vector3(-0.5f, -0.5f, 0f),
                    new Vector3(-0.5f, 0.5f, 0f),
                    new Vector3(0.5f, 0.5f, 0f),
                    new Vector3(0.5f, -0.5f, 0f),
                },
                uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) },
                colors = White(4),
                triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 },
            };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// An open flared frustum rising from <paramref name="bottomRadius"/> to <paramref name="topRadius"/> over
        /// <paramref name="height"/> metres: <c>u</c> wraps once around the ring, <c>v</c> runs from base (0) to tip (1).
        /// </summary>
        public static Mesh CrownMesh(float bottomRadius, float topRadius, float height, int segments)
        {
            var vertices = new Vector3[(segments + 1) * 2];
            var uv = new Vector2[vertices.Length];
            for (int i = 0; i <= segments; i++)
            {
                float u = (float)i / segments;
                float a = u * 2f * Mathf.PI;
                float cos = Mathf.Cos(a), sin = Mathf.Sin(a);
                vertices[i * 2] = new Vector3(cos * bottomRadius, 0f, sin * bottomRadius);
                vertices[i * 2 + 1] = new Vector3(cos * topRadius, height, sin * topRadius);
                uv[i * 2] = new Vector2(u, 0f);
                uv[i * 2 + 1] = new Vector2(u, 1f);
            }
            var triangles = new int[segments * 12];
            for (int i = 0, t = 0; i < segments; i++)
            {
                int b = i * 2;
                triangles[t++] = b;
                triangles[t++] = b + 1;
                triangles[t++] = b + 3;
                triangles[t++] = b;
                triangles[t++] = b + 3;
                triangles[t++] = b + 2;
                triangles[t++] = b;
                triangles[t++] = b + 3;
                triangles[t++] = b + 1;
                triangles[t++] = b;
                triangles[t++] = b + 2;
                triangles[t++] = b + 3;
            }
            var mesh = new Mesh
            {
                name = "Ro3Emu_Ro1Aura_Crown",
                hideFlags = HideFlags.DontSave,
                vertices = vertices,
                uv = uv,
                colors = White(vertices.Length),
                triangles = triangles,
            };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Horizontal radial starburst beams in rich electric/royal blue with fine silky streaks radiating from the base ring.
        /// </summary>
        public static Texture2D GroundRaysTexture(int size)
        {
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r >= 1f) { pixels[y * size + x] = Color.clear; continue; }
                    float a = Mathf.Atan2(dy, dx);
                    float c1 = 0.5f + 0.5f * Mathf.Cos(5f * a + 0.2f);
                    float c2 = 0.5f + 0.5f * Mathf.Cos(3f * a - 0.9f);
                    float c3 = 0.5f + 0.5f * Mathf.Sin(8f * a + 1.4f);
                    float bundle = Mathf.Pow(Mathf.Clamp01(0.45f * c1 + 0.35f * c2 + 0.28f * c3), 1.55f);
                    float rayLen = 0.52f + 0.48f * bundle;
                    float fine = 0.48f + 0.22f * Mathf.Sin(23f * a + 0.3f) + 0.16f * Mathf.Cos(41f * a + 1.7f)
                        + 0.12f * Mathf.Sin(67f * a - 0.9f) + 0.08f * Mathf.Cos(97f * a + 2.2f);
                    float streak = Mathf.Clamp01((0.28f + 0.95f * bundle) * (0.35f + 0.85f * Mathf.Clamp01(fine)));
                    const float r0 = 0.32f;
                    float t = Mathf.Clamp01((r - r0) / Mathf.Max(0.08f, rayLen - r0));
                    float radial = Mathf.Pow(1f - t, 1.25f) * SmoothStep(0.18f, 0.35f, r) * SmoothStep(1f, 0.88f, r);
                    float alpha = Mathf.Clamp01(streak * radial * 1.35f);
                    pixels[y * size + x] = RayColor(t, alpha);
                }
            return Make(pixels, size, size, TextureWrapMode.Clamp, TextureWrapMode.Clamp, "Ro3Emu_Ro1Aura_Rays");
        }

        /// <summary>Blazing white-cyan ring on the ground with a soft luminous floor core and sky-blue outer halo.</summary>
        public static Texture2D CoreDiscTexture(int size)
        {
            const float ringR = 0.64f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r >= 1f) { pixels[y * size + x] = Color.clear; continue; }
                    float ring = Mathf.Exp(-Mathf.Pow((r - ringR) / 0.052f, 2f));
                    float halo = 0.52f * Mathf.Exp(-Mathf.Pow((r - ringR) / 0.16f, 2f)) * SmoothStep(1f, 0.82f, r);
                    float inner = 0f;
                    if (r < ringR)
                    {
                        float u = r / ringR;
                        inner = 0.90f * (1f - 0.30f * u * u) * SmoothStep(1.02f, 0.86f, u);
                    }
                    float alpha = Mathf.Clamp01(Mathf.Max(ring * 1.05f + inner * 0.85f, halo));
                    float k = SmoothStep(0.58f, 0.86f, r);
                    pixels[y * size + x] = new Color(Mathf.Lerp(1f, 0.10f, k), Mathf.Lerp(1f, 0.66f, k), 1f, alpha);
                }
            return Make(pixels, size, size, TextureWrapMode.Clamp, TextureWrapMode.Clamp, "Ro3Emu_Ro1Aura_Core");
        }

        /// <summary>
        /// Seamless horizontal curtain of rising white-cyan-to-blue energy flames for the flared crown mesh.
        /// </summary>
        public static Texture2D CrownTexture(int width, int height)
        {
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = (y + 0.5f) / height;
                float topFade = SmoothStep(1f, 0.78f, v);
                float band = Mathf.Exp(-Mathf.Pow(v / 0.16f, 2f)) * 0.95f;
                for (int x = 0; x < width; x++)
                {
                    float a = (x + 0.5f) / width * 2f * Mathf.PI;
                    float h = Mathf.Clamp01(0.68f + 0.13f * Mathf.Sin(5f * a + 0.4f) + 0.10f * Mathf.Cos(8f * a - 1.1f)
                        + 0.08f * Mathf.Sin(13f * a + 2.3f) + 0.06f * Mathf.Cos(21f * a + 0.7f));
                    float wisps = 0.58f + 0.20f * Mathf.Sin(29f * a + 0.2f) + 0.15f * Mathf.Cos(53f * a + 1.4f)
                        + 0.10f * Mathf.Sin(89f * a - 0.8f);
                    float nv = Mathf.Clamp01(v / Mathf.Max(0.20f, h));
                    float flame = Mathf.Pow(1f - nv, 1.08f) * Mathf.Clamp01(wisps) * topFade;
                    float alpha = Mathf.Clamp01(band + flame * 0.92f);
                    pixels[y * width + x] = CrownColor(nv, alpha);
                }
            }
            return Make(pixels, width, height, TextureWrapMode.Repeat, TextureWrapMode.Clamp, "Ro3Emu_Ro1Aura_Crown");
        }

        /// <summary>Small glowing rounded-triangle crystal mote: white pinpoint core, royal-blue body, cyan outer rim.</summary>
        public static Texture2D SparkTexture(int size)
        {
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Atan2(dy, dx);
                    float rs = r * (1f + 0.18f * Mathf.Cos(3f * a + Mathf.PI * 0.5f));
                    if (rs >= 1f) { pixels[y * size + x] = Color.clear; continue; }
                    float core = Mathf.Exp(-Mathf.Pow(rs / 0.22f, 2f));
                    float mid = Mathf.Exp(-Mathf.Pow((rs - 0.42f) / 0.22f, 2f)) * 0.82f;
                    float rim = Mathf.Exp(-Mathf.Pow((rs - 0.60f) / 0.14f, 2f)) * 0.60f;
                    float alpha = Mathf.Clamp01((core + mid + rim) * SmoothStep(1f, 0.65f, rs));
                    pixels[y * size + x] = SparkColor(rs, alpha);
                }
            return Make(pixels, size, size, TextureWrapMode.Clamp, TextureWrapMode.Clamp, "Ro3Emu_Ro1Aura_Spark");
        }

        private static Color RayColor(float t, float alpha)
        {
            if (t < 0.18f)
            {
                float k = t / 0.18f;
                return new Color(Mathf.Lerp(0.82f, 0.28f, k), Mathf.Lerp(0.98f, 0.84f, k), 1f, alpha);
            }
            if (t < 0.55f)
            {
                float k = (t - 0.18f) / 0.37f;
                return new Color(Mathf.Lerp(0.28f, 0.04f, k), Mathf.Lerp(0.84f, 0.46f, k), 1f, alpha);
            }
            float m = (t - 0.55f) / 0.45f;
            return new Color(Mathf.Lerp(0.04f, 0.01f, m), Mathf.Lerp(0.46f, 0.20f, m), Mathf.Lerp(1f, 0.95f, m), alpha);
        }

        private static Color CrownColor(float nv, float alpha)
        {
            if (nv < 0.38f)
            {
                float k = nv / 0.38f;
                return new Color(Mathf.Lerp(1f, 0.62f, k), Mathf.Lerp(1f, 0.94f, k), 1f, alpha);
            }
            if (nv < 0.74f)
            {
                float k = (nv - 0.38f) / 0.36f;
                return new Color(Mathf.Lerp(0.62f, 0.14f, k), Mathf.Lerp(0.94f, 0.60f, k), 1f, alpha);
            }
            float m = (nv - 0.74f) / 0.26f;
            return new Color(Mathf.Lerp(0.14f, 0.04f, m), Mathf.Lerp(0.60f, 0.30f, m), 1f, alpha);
        }

        private static Color SparkColor(float rs, float alpha)
        {
            if (rs < 0.26f)
            {
                float k = rs / 0.26f;
                return new Color(Mathf.Lerp(1f, 0.55f, k), Mathf.Lerp(0.92f, 0.58f, k), 1f, alpha);
            }
            if (rs < 0.55f)
            {
                float k = (rs - 0.26f) / 0.29f;
                return new Color(Mathf.Lerp(0.55f, 0.18f, k), Mathf.Lerp(0.58f, 0.52f, k), 1f, alpha);
            }
            float m = (rs - 0.55f) / 0.45f;
            return new Color(Mathf.Lerp(0.18f, 0.35f, m), Mathf.Lerp(0.52f, 0.88f, m), 1f, alpha);
        }

        private static float SmoothStep(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private static Color[] White(int count)
        {
            var colors = new Color[count];
            for (int i = 0; i < count; i++) colors[i] = Color.white;
            return colors;
        }

        private static Texture2D Make(Color[] pixels, int width, int height, TextureWrapMode wrapU, TextureWrapMode wrapV, string name)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapModeU = wrapU,
                wrapModeV = wrapV,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            texture.SetPixels(pixels);
            texture.Apply(true);
            return texture;
        }
    }
}
