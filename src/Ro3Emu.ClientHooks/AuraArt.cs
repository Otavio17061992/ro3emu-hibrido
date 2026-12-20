using System;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// Meshes and textures of the level 99 aura (<see cref="AuraLook"/>), made in code: no image of any game is used. The
    /// colors run from white at the center to a light cyan at the edge.
    /// </summary>
    internal static class AuraArt
    {
        private static readonly Color Center = Color.white;
        private static readonly Color Edge = new Color(0.45f, 0.92f, 1f);

        /// <summary>A flat square on the ground, <paramref name="half"/> metres from its center to each side.</summary>
        public static Mesh GroundMesh(float half)
        {
            var mesh = new Mesh { name = "Ro3Emu_Ro1Aura_Ground" };
            mesh.vertices = new[] { new Vector3(-half, 0, -half), new Vector3(-half, 0, half), new Vector3(half, 0, half), new Vector3(half, 0, -half) };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            mesh.colors = White(4); // the game's particle shader (HappyEngine/UberFx/Particle) multiplies by the vertex color
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 }; // both faces
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>An open cylinder seen from inside and out: u around it, v from the ground (0) to the top (1).</summary>
        public static Mesh ColumnMesh(float radius, float height, int segments)
        {
            var vertices = new Vector3[(segments + 1) * 2];
            var uv = new Vector2[vertices.Length];
            for (int i = 0; i <= segments; i++)
            {
                float u = (float)i / segments, a = u * 2f * Mathf.PI;
                var ring = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                vertices[i * 2] = ring;
                vertices[i * 2 + 1] = ring + new Vector3(ring.x * 0.25f, height, ring.z * 0.25f); // a little wider at the top
                uv[i * 2] = new Vector2(u, 0f);
                uv[i * 2 + 1] = new Vector2(u, 1f);
            }
            var triangles = new int[segments * 12];
            for (int i = 0, t = 0; i < segments; i++)
            {
                int b = i * 2;
                foreach (int v in new[] { b, b + 1, b + 3, b, b + 3, b + 2, b, b + 3, b + 1, b, b + 2, b + 3 }) triangles[t++] = v;
            }
            var mesh = new Mesh { name = "Ro3Emu_Ro1Aura_Column", vertices = vertices, uv = uv, colors = White(vertices.Length), triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Color[] White(int count)
        {
            var colors = new Color[count];
            for (int i = 0; i < count; i++) colors[i] = Color.white;
            return colors;
        }

        /// <summary>A round glow with a ragged, spiky edge.</summary>
        public static Texture2D GroundTexture(int size)
        {
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy), a = Mathf.Atan2(dy, dx);
                    float spikes = 0.5f * Mathf.Abs(Mathf.Sin(a * 7f)) + 0.3f * Mathf.Abs(Mathf.Sin(a * 11f + 1.3f)) + 0.2f * Mathf.Abs(Mathf.Sin(a * 17f + 2.1f));
                    float edge = 0.62f + 0.3f * spikes;
                    float alpha = Mathf.Pow(Mathf.Clamp01(1f - r / edge), 0.8f);
                    pixels[y * size + x] = Glow(Mathf.Clamp01(r / edge), alpha);
                }
            return Make(pixels, size, size, TextureWrapMode.Clamp);
        }

        /// <summary>Light that fades out upwards, in soft vertical streaks.</summary>
        public static Texture2D ColumnTexture(int width, int height)
        {
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    float u = (float)x / width * 2f * Mathf.PI, v = (float)y / (height - 1);
                    float streaks = 0.55f + 0.25f * Mathf.Sin(u * 5f) + 0.2f * Mathf.Sin(u * 9f + 0.7f);
                    float alpha = Mathf.Pow(1f - v, 2.2f) * Mathf.Clamp01(streaks) * 0.75f;
                    pixels[y * width + x] = Glow(v, alpha);
                }
            return Make(pixels, width, height, TextureWrapMode.Repeat);
        }

        /// <summary>A small soft dot.</summary>
        public static Texture2D SparkTexture(int size)
        {
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                    pixels[y * size + x] = Glow(r, Mathf.Pow(1f - r, 2f));
                }
            return Make(pixels, size, size, TextureWrapMode.Clamp);
        }

        /// <summary>White to cyan along <paramref name="t"/>; the color is multiplied by its alpha too, so an additive shader
        /// fades it as well.</summary>
        private static Color Glow(float t, float alpha)
        {
            var c = Color.Lerp(Center, Edge, Mathf.SmoothStep(0f, 1f, t));
            return new Color(c.r * alpha, c.g * alpha, c.b * alpha, alpha);
        }

        private static Texture2D Make(Color[] pixels, int width, int height, TextureWrapMode wrap)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                name = "Ro3Emu_Ro1Aura",
                wrapMode = wrap,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            texture.SetPixels(pixels);
            texture.Apply(true);
            return texture;
        }
    }
}
