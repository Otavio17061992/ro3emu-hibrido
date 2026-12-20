using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// Clothes dye: the body material's texture (_BaseMap of ROMeta/3DCharacter/BattleBase) is copied through a render
    /// texture (the asset is not CPU-readable) and every pixel that is not skin is colorized with the dye (<see cref="Colorize"/>). One copy per
    /// texture and color, shared by every model that wears it. The skin test is a color rule (inferred): light, warm,
    /// lightly saturated pixels with red ≥ green ≥ blue.
    /// </summary>
    internal static partial class ColorTint
    {
        private const string DyedSuffix = "_ro1dye";
        private static readonly string[] TextureProperties = { "_BaseMap", "_MainTex", "_BaseTex", "_Albedo" };

        /// <summary>Dyed copies by texture name and width (a reopened preview loads the same texture again) and dye.</summary>
        private static readonly Dictionary<(string Texture, int Width, Color Dye), Texture2D> Dyed =
            new Dictionary<(string, int, Color), Texture2D>();

        /// <summary>The material's own texture, dyed where it is not skin, into <see cref="Block"/>.</summary>
        private static void TintClothes(Material material, Color dye)
        {
            int property = FindTextureProperty(material);
            if (property == 0) { Tint(material, dye); return; } // no texture: the whole color, as before
            var original = material.GetTexture(property);
            Block.SetTexture(property, dye == Color.white ? original : DyedCopy(original, dye));
        }

        private static int FindTextureProperty(Material material)
        {
            foreach (var name in TextureProperties)
                if (material.HasProperty(name) && material.GetTexture(name) != null) return Shader.PropertyToID(name);
            return 0;
        }

        private static Texture DyedCopy(Texture source, Color dye)
        {
            var key = (source.name, source.width, dye);
            if (Dyed.TryGetValue(key, out var made) && made != null) return made;
            made = ReadBack(source);
            var pixels = made.GetPixels32();
            float average = AverageLuminance(pixels);
            int skin = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                if (IsSkin(p)) { skin++; continue; }
                pixels[i] = Colorize(p, dye, average);
            }
            made.SetPixels32(pixels);
            made.Apply(true);
            Dyed[key] = made;
            Debug.Log("[Ro3Emu.Tint] dyed " + source.name + " " + source.width + "x" + source.height + ": " + skin + " skin pixel(s) of " + pixels.Length);
            return made;
        }

        /// <summary>The texture's pixels, through the GPU: the client's textures are compressed and not readable.</summary>
        private static Texture2D ReadBack(Texture source)
        {
            var rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, true)
                {
                    name = source.name + DyedSuffix,
                    wrapMode = source.wrapMode,
                    filterMode = source.filterMode,
                    anisoLevel = source.anisoLevel,
                    hideFlags = HideFlags.DontSave,
                };
                copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                return copy;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>
        /// One dye on the whole outfit, as an RO1 palette: the pixel's luminance keeps its light and shade, the dye gives the
        /// color, and a tenth of the original stays for its detail. Luminance is taken relative to the texture's own average
        /// (<paramref name="average"/>), so an outfit's darker world texture (LOD0) and lighter preview texture (LODX) both
        /// put the dye on their average pixel. Multiplying instead left each part in its own tone (brown cloth, gray metal).
        /// </summary>
        internal static Color32 Colorize(Color32 p, Color dye, float average)
        {
            float lum = Math.Min(MaxRelativeLuminance, Luminance(p) / Math.Max(0.05f, average));
            return new Color32(Mix(p.r, dye.r * lum), Mix(p.g, dye.g * lum), Mix(p.b, dye.b * lum), p.a);
        }

        private const float MaxRelativeLuminance = 2.5f;

        private static float Luminance(Color32 p) => (0.299f * p.r + 0.587f * p.g + 0.114f * p.b) / 255f;

        /// <summary>The mean luminance of the cloth pixels: neither skin nor the near-black padding between the UV islands.</summary>
        private static float AverageLuminance(Color32[] pixels)
        {
            double sum = 0;
            int count = 0;
            foreach (var p in pixels)
            {
                float lum = Luminance(p);
                if (lum < 0.03f || IsSkin(p)) continue;
                sum += lum;
                count++;
            }
            return count == 0 ? 0.5f : (float)(sum / count);
        }

        private const float KeptDetail = 0.1f;

        private static byte Mix(byte original, float dyed) =>
            (byte)Math.Min(255, (int)((original / 255f * KeptDetail + Math.Min(1f, dyed) * (1f - KeptDetail)) * 255f + 0.5f));

        /// <summary>Anime skin tones: light (v ≥ 0.55), warm (hue 0-47° or 349-360°), lightly saturated, r ≥ g ≥ b. (inferred)</summary>
        internal static bool IsSkin(Color32 p)
        {
            if (p.r < p.g || p.g < p.b) return false;
            Color.RGBToHSV(p, out float h, out float s, out float v);
            return v >= 0.55f && s >= 0.06f && s <= 0.55f && (h <= 0.13f || h >= 0.97f);
        }
    }
}
