using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// The level 99 aura of the hybrid server: RO3 has none, so the server puts the looping effect of BuffConfig 11439501
    /// (BuffBehaviorConfig _kFxName fx_buff_clarify_s1) on the character, and this colors it as the RO1 aura, a light cyan
    /// and white glow (inferred: RO1's look, from screenshots). Once a second every particle system and renderer under an
    /// instance of the effect gets <see cref="Glow"/> as its color, with its own alpha kept; the first instance's parts
    /// are logged for checking.
    /// </summary>
    internal static class AuraLook
    {
        private const string Effect = "fx_buff_clarify_s1";
        private const float IntervalSeconds = 1f;
        private static readonly Color Glow = new Color(0.55f, 0.95f, 1.00f);
        private static readonly string[] ColorProperties = { "_TintColor", "_Color", "_BaseColor", "_MainColor" };
        private static readonly HashSet<int> Done = new HashSet<int>();
        private static float _next;
        private static bool _logged;

        /// <summary>From UiTweaks.Tick.</summary>
        public static void Tick()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + IntervalSeconds;
            try
            {
                foreach (var ps in UnityEngine.Object.FindObjectsOfType<ParticleSystem>())
                {
                    if (ps == null || Done.Contains(ps.GetInstanceID())) continue;
                    var root = EffectRoot(ps.transform);
                    if (root == null) continue;
                    if (!_logged) { _logged = true; Log(root); }
                    foreach (var part in root.GetComponentsInChildren<ParticleSystem>(true)) Paint(part);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ro3Emu.AuraLook] " + e.Message);
                _next = Time.unscaledTime + 30f;
            }
        }

        private static Transform EffectRoot(Transform t)
        {
            for (; t != null; t = t.parent)
                if (t.name.StartsWith(Effect, StringComparison.Ordinal)) return t;
            return null;
        }

        private static void Paint(ParticleSystem ps)
        {
            if (!Done.Add(ps.GetInstanceID())) return;
            var main = ps.main;
            var start = main.startColor;
            main.startColor = new ParticleSystem.MinMaxGradient(Recolor(start.color));
            var renderer = ps.GetComponent<Renderer>();
            if (renderer == null) return;
            foreach (var material in renderer.materials)
                foreach (var name in ColorProperties)
                    if (material != null && material.HasProperty(name)) material.SetColor(name, Recolor(material.GetColor(name)));
        }

        /// <summary>The glow at the original color's brightness (its largest channel) and alpha.</summary>
        private static Color Recolor(Color c)
        {
            float bright = Math.Max(c.r, Math.Max(c.g, c.b));
            return new Color(Glow.r * bright, Glow.g * bright, Glow.b * bright, c.a);
        }

        private static void Log(Transform root)
        {
            var text = new StringBuilder("[Ro3Emu.AuraLook] " + root.name + " scale " + root.lossyScale + ":");
            foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                var r = ps.GetComponent<Renderer>();
                text.Append(" | ").Append(ps.name).Append(" color ").Append(ps.main.startColor.color)
                    .Append(" size ").Append(ps.main.startSizeMultiplier)
                    .Append(" shader ").Append(r != null && r.sharedMaterial != null ? r.sharedMaterial.shader.name : "-");
            }
            Debug.Log(text.ToString());
        }
    }
}
