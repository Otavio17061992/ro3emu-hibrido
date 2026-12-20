using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// The RO1 hair and clothes dyes of the hybrid server (rAthena hair_color / clothes_color, the Stylist) drawn on RO3
    /// models, which have no dye of their own. The server sends every player of the scene on 77022
    /// (<see cref="HybridTintProtocol"/>).
    /// <list type="bullet">
    /// <item>hair: the hair part's material color is multiplied by the hair color;</item>
    /// <item>clothes: the body part keeps skin and clothes in one texture (one Model_Body_* material, ROMeta/3DCharacter
    /// shaders), so a copy of the texture is dyed where a pixel is not skin-colored (ColorTint.Texture);</item>
    /// <item>the equipment window's preview model (Alt+E), which is no unit, wears the local player's colors
    /// (ColorTint.Preview).</item>
    /// </list>
    /// A unit is found through Lua (LC_UnitManager:GetInstance():GetUnit(uuid), its "transform"); a renderer belongs to
    /// the hair when its material is a Model_Hair_* and to the clothes when it is a Model_Body_* (the part prefabs hang
    /// under the body's transform, so a transform name took the head and the weapon for clothes). The tint goes into the
    /// game's own per-model material copy (PaintInPlace) or else the renderer's MaterialPropertyBlock, never into a new copy of
    /// a material: the game animates the materials it holds
    /// (the equipment preview fades in from a dark silhouette), and a copy stayed black. Re-checked twice a second, so a
    /// reloaded model (a new outfit, a mount) is tinted again. Colors and the skin test are inferred; the shaders' color
    /// properties are logged once per shader for checking.
    /// </summary>
    internal static partial class ColorTint
    {
        /// <summary>Index = RO1 color id (min_hair_color 1 = the RO3 model's own color). (inferred: RO1 classic palettes)</summary>
        internal static readonly Color[] HairColors =
        {
            Color.white, Color.white,
            new Color(1.00f, 0.85f, 0.45f), // 2 blond
            new Color(0.70f, 0.50f, 0.95f), // 3 purple
            new Color(1.00f, 0.60f, 0.30f), // 4 orange
            new Color(0.55f, 0.90f, 0.50f), // 5 green
            new Color(0.45f, 0.65f, 1.00f), // 6 blue
            new Color(1.25f, 1.25f, 1.30f), // 7 silver
            new Color(0.30f, 0.28f, 0.30f), // 8 black
            new Color(1.00f, 0.35f, 0.35f), // 9 red
        };

        /// <summary>Index = RO1 clothes color id (min_cloth_color 1 = the RO3 outfit's own color): the color the outfit's average
        /// pixel takes (ColorTint.Texture colorizes by relative luminance). (inferred)</summary>
        internal static readonly Color[] ClothesColors =
        {
            Color.white, Color.white,
            new Color(0.80f, 0.18f, 0.18f), // 2 red
            new Color(0.22f, 0.38f, 0.85f), // 3 blue
            new Color(0.28f, 0.70f, 0.30f), // 4 green
            new Color(0.92f, 0.80f, 0.28f), // 5 yellow
            new Color(0.55f, 0.28f, 0.80f), // 6 purple
            new Color(0.30f, 0.30f, 0.33f), // 7 black
            new Color(0.92f, 0.92f, 0.94f), // 8 white
        };

        private static readonly string[] ColorProperties = { "_BaseColor", "_Color", "_MainColor", "_TintColor", "_DiffuseColor" };
        private const float IntervalSeconds = 0.5f;

        private static readonly ConcurrentQueue<byte[]> Inbound = new ConcurrentQueue<byte[]>();
        private static readonly Dictionary<long, HybridTintEntry> Wanted = new Dictionary<long, HybridTintEntry>();
        /// <summary>(renderer instance id, material index) with a tint in its property block.</summary>
        private static readonly HashSet<(int Renderer, int Index)> Touched = new HashSet<(int, int)>();
        private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
        private static readonly HashSet<long> Cleared = new HashSet<long>();
        private static readonly HashSet<string> LoggedShaders = new HashSet<string>();
        private static float _next;
        private static int _misses;

        /// <summary>A 77022 frame, from the network thread.</summary>
        public static void OnServerMessage(byte[] data) => Inbound.Enqueue(data);

        public static void ResetSession()
        {
            while (Inbound.TryDequeue(out _)) { }
            Wanted.Clear();
            Touched.Clear();
            Originals.Clear();
            Cleared.Clear();
            _previewTinted = false;
        }

        /// <summary>From ServerImAdapter's per-frame pump (main thread).</summary>
        public static void Pump()
        {
            while (Inbound.TryDequeue(out var data))
            {
                if (!HybridTintProtocol.TryDecode(data, out var entries)) { Debug.LogWarning("[Ro3Emu.Tint] bad 77022 frame"); continue; }
                foreach (var id in Wanted.Keys) Cleared.Add(id); // a unit left out wears its own colors again
                Wanted.Clear();
                foreach (var e in entries) { Wanted[e.UnitId] = e; Cleared.Remove(e.UnitId); }
                _next = 0;
            }
            try { PaintSelectScreen(); }
            catch (Exception e) { if (_misses++ < 5) Debug.LogWarning("[Ro3Emu.Tint] select: " + e.GetType().Name + ": " + e.Message); }
            if ((Wanted.Count == 0 && Cleared.Count == 0 && !_previewTinted) || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + IntervalSeconds;
            try { ApplyAll(); }
            catch (Exception e) { if (_misses++ < 5) Debug.LogWarning("[Ro3Emu.Tint] " + e.GetType().Name + ": " + e.Message); }
        }

        private static void ApplyAll()
        {
            var manager = UnitManager();
            if (manager == null) return;
            foreach (var e in Wanted.Values)
            {
                var root = UnitTransform(manager, e.UnitId);
                if (root != null) Paint(root, Pick(HairColors, e.HairColor), Pick(ClothesColors, e.ClothesColor));
            }
            foreach (long id in Cleared)
            {
                var root = UnitTransform(manager, id);
                if (root != null) Paint(root, Color.white, Color.white);
            }
            Cleared.Clear();
            PaintPreviews(manager);
        }

        private static Color Pick(Color[] palette, byte id) => id < palette.Length ? palette[id] : Color.white;

        private static void Paint(Transform root, Color hair, Color clothes)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                int part = PartOf(renderer);
                if (part != 0) PaintRenderer(OwnMaterials(renderer), part, hair, clothes);
            }
        }

        /// <summary>
        /// A world or select-screen model whose materials are still the shared asset gets its own copies (Renderer.materials),
        /// so the tint goes into them in place: the game rewrites such a renderer's property block, and its selection outline
        /// copies the material only once selected, so a dye put elsewhere showed only while the model was selected. Not for
        /// the equipment preview, whose materials the game already copied and animates (a copy of those stayed black).
        /// </summary>
        private static Renderer OwnMaterials(Renderer renderer)
        {
            foreach (var material in renderer.sharedMaterials)
                if (material != null && !material.name.Contains("(Instance)", StringComparison.Ordinal)) { _ = renderer.materials; break; }
            return renderer;
        }

        private static void PaintRenderer(Renderer renderer, int part, Color hair, Color clothes)
        {
            var materials = renderer.sharedMaterials;
            var dye = part == 1 ? hair : clothes;
            for (int i = 0; i < materials.Length; i++)
            {
                var material = materials[i];
                // the blob shadow under the model (RO/Model/ModelShadowShaderSrp) is no part of it
                if (material == null || material.shader == null || material.shader.name.Contains("Shadow", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (material.name.Contains("(Instance)", StringComparison.Ordinal)) { PaintInPlace(material, part, dye); continue; }
                var key = (renderer.GetInstanceID(), i);
                if (dye == Color.white && !Touched.Contains(key)) continue;
                bool whole = materials.Length == 1; // one material: the renderer's own block, merged with the game's
                if (whole) renderer.GetPropertyBlock(Block); else renderer.GetPropertyBlock(Block, i);
                LogShader(material);
                if (part == 1) Tint(material, dye);
                else TintClothes(material, dye);
                if (whole) renderer.SetPropertyBlock(Block); else renderer.SetPropertyBlock(Block, i);
                if (dye == Color.white) Touched.Remove(key); else Touched.Add(key);
            }
        }

        /// <summary>Material instance id → its color and texture before any tint (properties 0 when it has none).</summary>
        private static readonly Dictionary<int, (int ColorProperty, Color Color, int TextureProperty, Texture Texture)> Originals =
            new Dictionary<int, (int, Color, int, Texture)>();

        /// <summary>
        /// A material the game already copied for this one model ("(Instance)": the world unit's, the preview's) is tinted in
        /// place. It is the very material the game animates (the preview's fade-in, the selection outline), so nothing is lost,
        /// and the world unit's property block, which the game rewrites for its outline, is left alone. Its own values are
        /// kept to put back when the dye is gone.
        /// </summary>
        private static void PaintInPlace(Material material, int part, Color dye)
        {
            int id = material.GetInstanceID();
            if (!Originals.TryGetValue(id, out var o))
            {
                if (dye == Color.white) return;
                LogShader(material);
                int colorProperty = FindColorProperty(material);
                int textureProperty = part == 2 ? FindTextureProperty(material) : 0;
                o = (colorProperty, colorProperty != 0 ? material.GetColor(colorProperty) : Color.white, textureProperty,
                    textureProperty != 0 ? material.GetTexture(textureProperty) : null);
                Originals[id] = o;
            }
            if (part == 2) o = Originals[id] = CurrentTexture(material, o);
            if (o.TextureProperty != 0 && o.Texture != null)
                material.SetTexture(o.TextureProperty, dye == Color.white ? o.Texture : DyedCopy(o.Texture, dye));
            else if (o.ColorProperty != 0)
                material.SetColor(o.ColorProperty, new Color(o.Color.r * dye.r, o.Color.g * dye.g, o.Color.b * dye.b, o.Color.a));
            if (dye == Color.white) Originals.Remove(id);
        }

        /// <summary>
        /// The body texture as the game holds it now: a world model's texture loads after its material, so one remembered
        /// while it was still missing left the clothes to a color multiply (no change for a light dye), and a texture the game
        /// swaps in later (a finer LOD) replaced the dyed copy. Any texture that is not one of our dyed copies becomes the
        /// one to dye.
        /// </summary>
        private static (int ColorProperty, Color Color, int TextureProperty, Texture Texture) CurrentTexture(
            Material material, (int ColorProperty, Color Color, int TextureProperty, Texture Texture) o)
        {
            int property = o.TextureProperty != 0 ? o.TextureProperty : FindTextureProperty(material);
            if (property == 0) return o;
            var current = material.GetTexture(property);
            if (current == null || current == o.Texture || current.name.EndsWith(DyedSuffix, StringComparison.Ordinal)) return o;
            return (o.ColorProperty, o.Color, property, current);
        }

        /// <summary>1 hair (Model_Hair_*), 2 body and clothes (Model_Body_*), 0 anything else (head, weapons, accessories, effects).</summary>
        private static int PartOf(Renderer renderer)
        {
            string name = renderer.sharedMaterial != null ? renderer.sharedMaterial.name : "";
            if (name.StartsWith("Model_Hair", StringComparison.OrdinalIgnoreCase)) return 1;
            if (name.StartsWith("Model_Body", StringComparison.OrdinalIgnoreCase)) return 2;
            return 0;
        }

        /// <summary>The material's own color multiplied by the tint, into <see cref="Block"/>.</summary>
        private static void Tint(Material material, Color tint)
        {
            int property = FindColorProperty(material);
            if (property == 0) return;
            var o = material.GetColor(property);
            Block.SetColor(property, new Color(o.r * tint.r, o.g * tint.g, o.b * tint.b, o.a));
        }

        private static int FindColorProperty(Material material)
        {
            foreach (var name in ColorProperties)
                if (material.HasProperty(name)) return Shader.PropertyToID(name);
            return 0;
        }

        /// <summary>Once per shader: its color and texture properties, to check which ones dye the model.</summary>
        private static void LogShader(Material material)
        {
            var shader = material.shader;
            if (shader == null || !LoggedShaders.Add(shader.name)) return;
            var colors = new List<string>();
            var textures = new List<string>();
            for (int i = 0; i < shader.GetPropertyCount(); i++)
            {
                var type = shader.GetPropertyType(i);
                if (type == UnityEngine.Rendering.ShaderPropertyType.Color) colors.Add(shader.GetPropertyName(i));
                else if (type == UnityEngine.Rendering.ShaderPropertyType.Texture) textures.Add(shader.GetPropertyName(i));
            }
            Debug.Log("[Ro3Emu.Tint] shader " + shader.name + " (" + material.name + ") colors: " + string.Join(", ", colors)
                + "; textures: " + string.Join(", ", textures));
        }

        // ---- Lua ----

        private static Obf_R.Obf_ff UnitManager()
        {
            var global = LuaPatches.Global;
            var cls = global?.Obf_RuA<Obf_R.Obf_ff>("LC_UnitManager");
            var res = cls?.Obf_RuA<Obf_R.Obf_Ef>("GetInstance")?.Obf_HuA(cls);
            var manager = res != null && res.Length > 0 ? res[0] as Obf_R.Obf_ff : null;
            if (manager == null && _misses++ < 3) Debug.Log("[Ro3Emu.Tint] LC_UnitManager instance not found");
            return manager;
        }

        private static Transform UnitTransform(Obf_R.Obf_ff manager, long uid)
        {
            var res = manager.Obf_RuA<Obf_R.Obf_Ef>("GetUnit")?.Obf_HuA(manager, uid);
            var unit = res != null && res.Length > 0 ? res[0] as Obf_R.Obf_ff : null;
            return unit?.Obf_RuA<Transform>("transform");
        }

        private static long LocalPlayerId(Obf_R.Obf_ff manager)
        {
            var res = manager.Obf_RuA<Obf_R.Obf_Ef>("GetLocalPlayerID")?.Obf_HuA(manager);
            return res != null && res.Length > 0 ? LuaPatches.ToLong(res[0]) : long.MinValue;
        }
    }
}
