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
    /// <item>yinfu, the music notes: drawn as stars with an outline (<see cref="AuraArt.StarTexture"/>);</item>
    /// <item>yuepu, the music staff: hidden;</item>
    /// <item>lizi (sparks) and glow: recolored blue and white, at their own brightness and alpha; the glow, the circle on the
    /// ground, <see cref="GlowBoost"/> times brighter and <see cref="GlowGrow"/> times larger, to stand out as RO1's does.</item>
    /// </list>
    /// Checked once a second; each part is changed once.
    /// </summary>
    internal static class AuraLook
    {
        private const string Effect = "fx_buff_clarify_s1";
        private const float IntervalSeconds = 1f;
        private static readonly Color Blue = new Color(0.55f, 0.82f, 1f);
        private const float GlowBoost = 2.2f, GlowGrow = 1.3f;
        private static readonly string[] ColorProperties = { "_Color", "_BaseColor", "_TintColor" };
        private static readonly HashSet<int> Done = new HashSet<int>();
        private static Texture2D _star;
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
            main.startColor = new ParticleSystem.MinMaxGradient(star ? Color.white : Recolor(main.startColor.color));
            if (glow) main.startSizeMultiplier *= GlowGrow;
            if (renderer == null) return;
            var material = renderer.material; // this effect's own copy
            if (star)
            {
                var sheet = ps.textureSheetAnimation; // the notes come from an atlas: one star fills the whole texture
                sheet.enabled = false;
                if (_star == null) _star = AuraArt.StarTexture(64);
                if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", _star);
            }
            foreach (var name in ColorProperties)
                if (material.HasProperty(name))
                    material.SetColor(name, star ? Bright(material.GetColor(name)) : glow ? Boost(Recolor(material.GetColor(name))) : Recolor(material.GetColor(name)));
            if (!_logged) { _logged = true; Debug.Log("[Ro3Emu.AuraLook] " + Effect + " recolored blue and white, notes drawn as stars"); }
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
