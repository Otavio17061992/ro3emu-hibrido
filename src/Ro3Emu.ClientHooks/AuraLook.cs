using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// The level 99 aura of the hybrid server: RO3 has none, so the server puts the looping effect of BuffConfig 11439501
    /// (BuffBehaviorConfig _kFxName fx_buff_clarify_s1; in game Fx_Buff_Clarify_S1_High(Clone)) on the character, and this
    /// gives it RO1's colors, blue and white (inferred: from screenshots). Its parts, all HappyEngine/UberFx/Particle:
    /// <list type="bullet">
    /// <item>yinfu, the music notes: drawn as stars with an outline (<see cref="AuraArt.StarTexture"/>), <see cref="StarMore"/>
    /// times as many;</item>
    /// <item>yuepu, the music staff: hidden;</item>
    /// <item>lizi (sparks): recolored blue, at their own brightness and alpha;</item>
    /// <item>glow, the circle on the ground: drawn as white light with blue rays (<see cref="AuraArt.BurstTexture"/>),
    /// <see cref="GlowBoost"/> times brighter and <see cref="GlowGrow"/> times larger, to stand out as RO1's does, with
    /// white flames rising from it (<see cref="Crown"/>).</item>
    /// </list>
    /// The parts' color-over-lifetime and color-by-speed gradients are switched off: they turned everything gold.
    /// Checked once a second; each part is changed once.
    /// </summary>
    internal static class AuraLook
    {
        private const string Effect = "fx_buff_clarify_s1";
        private const float IntervalSeconds = 1f;
        private static readonly Color Blue = new Color(0.55f, 0.82f, 1f);
        private const float GlowBoost = 1.8f, GlowGrow = 1.3f;
        private const int StarMore = 4;
        private static readonly string[] ColorProperties = { "_Color", "_BaseColor", "_TintColor" };
        private static readonly HashSet<int> Done = new HashSet<int>();
        private static Texture2D _star, _burst, _crown;
        private const float CrownSize = 0.8f, ShownAlpha = 0.9f;
        private static float _next;
        private static bool _logged;

        /// <summary>From UiTweaks.Tick.</summary>
        public static void Tick()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + IntervalSeconds;
            try
            {
                if (Done.Count > 20000) Done.Clear();
                foreach (var ps in UnityEngine.Object.FindObjectsOfType<ParticleSystem>())
                {
                    if (ps == null || !Done.Add(ps.GetInstanceID()) || !InEffect(ps.transform)) continue;
                    Change(ps);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ro3Emu.AuraLook] " + e);
                _next = Time.unscaledTime + 30f;
            }
        }

        private static bool InEffect(Transform t)
        {
            for (; t != null; t = t.parent)
                if (t.name.Contains(Effect, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static void Change(ParticleSystem ps)
        {
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            string part = ps.name.ToLowerInvariant();
            if (part.Contains("yuepu", StringComparison.Ordinal))
            {
                if (renderer != null) renderer.enabled = false;
                return;
            }
            bool star = part.Contains("yinfu", StringComparison.Ordinal), glow = part.Contains("glow", StringComparison.Ordinal);
            var main = ps.main;
            var overLife = ps.colorOverLifetime; // the effect's own gradients turn every part gold
            overLife.enabled = false;
            var bySpeed = ps.colorBySpeed;
            bySpeed.enabled = false;
            var start = main.startColor.color;
            float alpha = Math.Max(start.a, ShownAlpha); // the switched-off gradients also carried the fade in: without them a low start alpha hid the parts
            main.startColor = new ParticleSystem.MinMaxGradient(star || glow ? new Color(1f, 1f, 1f, alpha) : Recolor(new Color(start.r, start.g, start.b, alpha)));
            if (glow) main.startSizeMultiplier *= GlowGrow;
            if (renderer == null) return;
            var material = renderer.material; // this effect's own copy
            if (star || glow)
            {
                var sheet = ps.textureSheetAnimation; // the notes come from an atlas: one picture fills the whole texture
                sheet.enabled = false;
                if (_star == null) _star = AuraArt.StarTexture(64);
                if (_burst == null) _burst = AuraArt.BurstTexture(256);
                if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", star ? _star : _burst);
            }
            foreach (var name in ColorProperties)
                if (material.HasProperty(name))
                    material.SetColor(name, star ? Bright(material.GetColor(name)) : glow ? Boost(Bright(material.GetColor(name))) : Recolor(material.GetColor(name)));
            if (star) More(ps);
            if (glow) Crown(ps, material);
            if (!_logged) { _logged = true; Debug.Log("[Ro3Emu.AuraLook] " + Effect + " recolored blue and white, notes drawn as stars"); }
        }

        /// <summary>
        /// White flames rising from the ring: a copy of the circle's emitter drawn upright, always facing the camera
        /// (vertical billboard), raised by half its height so it stands on the ground, with <see cref="AuraArt.CrownTexture"/>.
        /// </summary>
        private static void Crown(ParticleSystem glow, Material glowMaterial)
        {
            var copy = UnityEngine.Object.Instantiate(glow.gameObject, glow.transform.parent, false);
            copy.name = "ro3emu_crown"; // not "glow": never changed again
            var ps = copy.GetComponent<ParticleSystem>();
            Done.Add(ps.GetInstanceID());
            var main = ps.main;
            main.startSizeMultiplier *= CrownSize;
            var renderer = copy.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.VerticalBillboard;
            renderer.pivot = new Vector3(0f, 0.5f, 0f);
            if (_crown == null) _crown = AuraArt.CrownTexture(256, 128);
            var material = new Material(glowMaterial) { name = "Ro3Emu_Ro1Aura_Crown" };
            if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", _crown);
            renderer.sharedMaterial = material;
            ps.Play(true);
        }

        /// <summary>
        /// <see cref="StarMore"/> times the stars: copies of the star emitter next to it, each with its own random seed (the
        /// burst counts cannot be set in this build). They share its material, so they are drawn as stars too.
        /// </summary>
        private static void More(ParticleSystem ps)
        {
            for (int i = 1; i < StarMore; i++)
            {
                var copy = UnityEngine.Object.Instantiate(ps.gameObject, ps.transform.parent, false);
                copy.name = "ro3emu_stars_" + i; // not "yinfu": never copied again
                var other = copy.GetComponent<ParticleSystem>();
                Done.Add(other.GetInstanceID());
                other.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                other.randomSeed = (uint)UnityEngine.Random.Range(1, int.MaxValue);
                other.Play(true);
            }
        }

        /// <summary>Blue at the color's own brightness (its largest channel, HDR kept) and alpha.</summary>
        private static Color Recolor(Color c)
        {
            float bright = Math.Max(c.r, Math.Max(c.g, c.b));
            return new Color(Blue.r * bright, Blue.g * bright, Blue.b * bright, c.a);
        }

        private static Color Boost(Color c) => new Color(c.r * GlowBoost, c.g * GlowBoost, c.b * GlowBoost, Math.Min(1f, c.a * 1.5f));

        /// <summary>White at the color's own brightness: the star texture carries its colors.</summary>
        private static Color Bright(Color c)
        {
            float bright = Math.Max(c.r, Math.Max(c.g, c.b));
            return new Color(bright, bright, bright, c.a);
        }
    }
}
