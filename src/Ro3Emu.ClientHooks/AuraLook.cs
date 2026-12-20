using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// The level 99 aura of the hybrid server, drawn after RO1's (inferred: from screenshots): a light cyan glow with a ragged
    /// edge on the ground, light rising around the legs and small sparks floating up. RO3 has no such effect, so the server
    /// puts the looping effect of BuffConfig 11439501 (BuffBehaviorConfig _kFxName fx_buff_clarify_s1) on the character to
    /// mark it; here that effect's own renderers are hidden and the aura is built under it from textures made in code
    /// (<see cref="AuraArt"/>), with a copy of the effect's material for the shader. Being a child of the effect, it goes
    /// when the buff ends. Checked once a second; the first effect's parts are logged.
    /// </summary>
    internal static class AuraLook
    {
        private const string Effect = "fx_buff_clarify_s1";
        private const string AuraName = "Ro3Emu_Ro1Aura";
        private const float IntervalSeconds = 1f;
        private static readonly string[] TextureProperties = { "_BaseMap", "_MainTex" };
        private static readonly string[] ColorProperties = { "_BaseColor", "_TintColor", "_Color", "_MainColor" };
        private static readonly HashSet<int> Done = new HashSet<int>();
        private static Material _ground, _column, _spark;
        private static float _next;
        private static bool _logged;
        private static int _dumps;
        private static float _nextDump = 20f;

        /// <summary>From UiTweaks.Tick.</summary>
        public static void Tick()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + IntervalSeconds;
            try
            {
                if (Done.Count > 20000) Done.Clear();
                foreach (var ps in UnityEngine.Object.FindObjectsOfType<Renderer>()) // the effect may hold meshes only
                {
                    if (ps == null || Done.Contains(ps.GetInstanceID())) continue;
                    Done.Add(ps.GetInstanceID());
                    var root = EffectRoot(ps.transform);
                    if (root != null && root.Find(AuraName) == null) Build(root);
                }
                if (!_logged && _dumps < 4 && Time.unscaledTime >= _nextDump) DumpAroundPlayer();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ro3Emu.AuraLook] " + e);
                _next = Time.unscaledTime + 30f;
            }
        }

        private static Transform EffectRoot(Transform t)
        {
            for (; t != null; t = t.parent)
                if (t.name.Contains(Effect, StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }

        private static void Build(Transform root)
        {
            if (!_logged) { _logged = true; Log(root); }
            if (_ground == null && !MakeMaterials(root)) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            var aura = new GameObject(AuraName).transform;
            aura.SetParent(root, false);
            var lossy = root.lossyScale;
            aura.localScale = new Vector3(1f / Safe(lossy.x), 1f / Safe(lossy.y), 1f / Safe(lossy.z));
            aura.rotation = Quaternion.identity;
            Part(aura, "Ground", AuraArt.GroundMesh(1.25f), _ground, 0.06f);
            Part(aura, "Column", AuraArt.ColumnMesh(0.55f, 1.3f, 24), _column, 0f);
            Sparks(aura);
        }

        private static float Safe(float v) => Math.Abs(v) < 0.0001f ? 1f : v;

        private static void Part(Transform aura, string name, Mesh mesh, Material material, float y)
        {
            var go = new GameObject(name);
            go.transform.SetParent(aura, false);
            go.transform.localPosition = new Vector3(0f, y, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private static void Sparks(Transform aura)
        {
            var go = new GameObject("Sparks");
            go.transform.SetParent(aura, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.8f, 0.95f, 1f));
            main.maxParticles = 48;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var emission = ps.emission;
            emission.rateOverTime = 14f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 1.1f;
            shape.radiusThickness = 1f;
            shape.rotation = new Vector3(90f, 0f, 0f);
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(0f);
            velocity.y = new ParticleSystem.MinMaxCurve(0.35f, 0.9f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f);
            var grow = ps.sizeOverLifetime; // a spark swells in and shrinks out (the color module's gradients are stripped from this build)
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.25f, 1f), new Keyframe(1f, 0f)));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = _spark;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play(true);
        }

        /// <summary>Copies of the effect's first textured material (its shader and blending), each with an aura texture.</summary>
        private static bool MakeMaterials(Transform root)
        {
            Material template = null;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var m = r.sharedMaterial;
                if (m != null && TextureProperty(m) != null) { template = m; break; }
            }
            if (template == null) { Debug.LogWarning("[Ro3Emu.AuraLook] no textured material in " + root.name); return false; }
            _ground = Copy(template, AuraArt.GroundTexture(128), "ground");
            _column = Copy(template, AuraArt.ColumnTexture(64, 128), "column");
            _spark = Copy(template, AuraArt.SparkTexture(32), "spark");
            Debug.Log("[Ro3Emu.AuraLook] aura materials from " + template.name + " (" + template.shader.name + "): " + Properties(template));
            return true;
        }

        /// <summary>The shader's properties with the material's values, for tuning.</summary>
        private static string Properties(Material m)
        {
            var text = new StringBuilder();
            var shader = m.shader;
            for (int i = 0; i < shader.GetPropertyCount(); i++)
            {
                string name = shader.GetPropertyName(i);
                var type = shader.GetPropertyType(i);
                text.Append(name).Append('=');
                if (type == UnityEngine.Rendering.ShaderPropertyType.Color) text.Append(m.GetColor(name));
                else if (type is UnityEngine.Rendering.ShaderPropertyType.Float or UnityEngine.Rendering.ShaderPropertyType.Range) text.Append(m.GetFloat(name));
                else if (type == UnityEngine.Rendering.ShaderPropertyType.Texture) text.Append(m.GetTexture(name) != null ? m.GetTexture(name).name : "-");
                else text.Append(m.GetVector(name));
                text.Append(' ');
            }
            return text.Append("keywords ").Append(string.Join(",", m.shaderKeywords)).ToString();
        }

        private static string TextureProperty(Material m)
        {
            foreach (var name in TextureProperties)
                if (m.HasProperty(name)) return name;
            return null;
        }

        private static Material Copy(Material template, Texture2D texture, string name)
        {
            var m = new Material(template) { name = "Ro3Emu_Ro1Aura_" + name, renderQueue = 3100 };
            foreach (var p in TextureProperties)
                if (m.HasProperty(p)) { m.SetTexture(p, texture); m.SetTextureOffset(p, Vector2.zero); m.SetTextureScale(p, Vector2.one); }
            foreach (var p in ColorProperties)
                if (m.HasProperty(p)) m.SetColor(p, Color.white);
            return m;
        }

        /// <summary>While no aura effect was found: the renderers within 2.5 m of the local player, for finding the effect's name.</summary>
        private static void DumpAroundPlayer()
        {
            _nextDump = Time.unscaledTime + 15f;
            var me = ColorTint.LocalPlayerTransform();
            if (me == null) return;
            _dumps++;
            var text = new StringBuilder("[Ro3Emu.AuraLook] no " + Effect + " yet; near the player:");
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
            {
                if (r == null || (r.transform.position - me.position).sqrMagnitude > 2.5f * 2.5f) continue;
                var t = r.transform;
                string path = t.name;
                for (int i = 0; i < 3 && t.parent != null; i++) { t = t.parent; path = t.name + "/" + path; }
                text.Append(" | ").Append(path).Append(" [").Append(r.sharedMaterial != null ? r.sharedMaterial.name : "-").Append(']');
            }
            Debug.Log(text.ToString());
        }

        private static void Log(Transform root)
        {
            var text = new StringBuilder("[Ro3Emu.AuraLook] " + root.name + " scale " + root.lossyScale + ":");
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                text.Append(" | ").Append(r.name).Append(' ').Append(r.GetType().Name)
                    .Append(" shader ").Append(r.sharedMaterial != null ? r.sharedMaterial.shader.name : "-");
            Debug.Log(text.ToString());
        }
    }
}
