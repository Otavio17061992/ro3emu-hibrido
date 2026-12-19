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
    /// the hair when a transform between it and the unit is named "...hair..." (model_hair_*.prefab) and to the clothes
    /// when one is named "...body..." (enum_RoleModelPartType Body). Re-checked twice a second, so a reloaded model (a new
    /// outfit, a mount) is tinted again. Colors, part names and the skin test are inferred; the shaders' color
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

        /// <summary>Index = RO1 clothes color id (min_cloth_color 1 = the RO3 outfit's own color). (inferred)</summary>
        internal static readonly Color[] ClothesColors =
        {
            Color.white, Color.white,
            new Color(1.00f, 0.45f, 0.45f), // 2 red
            new Color(0.50f, 0.65f, 1.00f), // 3 blue
            new Color(0.55f, 0.95f, 0.55f), // 4 green
            new Color(1.00f, 0.95f, 0.50f), // 5 yellow
            new Color(0.80f, 0.55f, 1.00f), // 6 purple
            new Color(0.40f, 0.40f, 0.42f), // 7 black
            new Color(1.20f, 1.20f, 1.20f), // 8 white
        };

        private static readonly string[] ColorProperties = { "_BaseColor", "_Color", "_MainColor", "_TintColor", "_DiffuseColor" };
        private const float IntervalSeconds = 0.5f;

        private static readonly ConcurrentQueue<byte[]> Inbound = new ConcurrentQueue<byte[]>();
        private static readonly Dictionary<long, HybridTintEntry> Wanted = new Dictionary<long, HybridTintEntry>();
        /// <summary>Material instance id → its color before any tint, and the tint last put on it.</summary>
        private static readonly Dictionary<int, (int Property, Color Original, Color Applied)> Painted = new Dictionary<int, (int, Color, Color)>();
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
            Painted.Clear();
            Retextured.Clear();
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
                int part = PartOf(renderer.transform, root);
                if (part != 0) PaintRenderer(renderer, part, hair, clothes);
            }
        }

        private static void PaintRenderer(Renderer renderer, int part, Color hair, Color clothes)
        {
            foreach (var material in renderer.materials)
            {
                // the blob shadow under the model (RO/Model/ModelShadowShaderSrp) is no part of it
                if (material == null || material.shader == null || material.shader.name.Contains("Shadow", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (part == 1) Tint(material, hair);
                else TintClothes(material, clothes);
            }
        }

        /// <summary>1 hair, 2 body (clothes), 0 anything else (head, weapons, accessories, effects).</summary>
        private static int PartOf(Transform t, Transform root)
        {
            for (var p = t; p != null && p != root; p = p.parent)
            {
                string name = p.name;
                if (name.Contains("hair", StringComparison.OrdinalIgnoreCase)) return 1;
                if (name.Contains("body", StringComparison.OrdinalIgnoreCase)) return 2;
            }
            return 0;
        }

        private static void Tint(Material material, Color tint)
        {
            int id = material.GetInstanceID();
            if (!Painted.TryGetValue(id, out var state))
            {
                LogShader(material);
                int property = FindColorProperty(material);
                if (property == 0) return;
                state = (property, material.GetColor(property), Color.white);
            }
            if (state.Applied == tint) return;
            var o = state.Original;
            material.SetColor(state.Property, new Color(o.r * tint.r, o.g * tint.g, o.b * tint.b, o.a));
            Painted[id] = (state.Property, o, tint);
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
