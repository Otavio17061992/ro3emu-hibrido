using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// Replaces the looping marker effect of BuffConfig 11439501 (<c>fx_buff_clarify_s1</c>) with an RO1-style level 99
    /// blue-and-white aura built from procedural meshes and additive HDR materials copied from the effect's own
    /// <c>HappyEngine/UberFx/Particle</c> shader:
    /// <list type="bullet">
    /// <item>two counter-rotating horizontal starburst ray planes in electric/royal blue;</item>
    /// <item>a blazing white-cyan core ring and luminous floor disc;</item>
    /// <item>two counter-rotating flared flame crowns rising from the ring rim;</item>
    /// <item>floating billboarded blue-white crystal sparks drifting upward above the character.</item>
    /// </list>
    /// </summary>
    internal static class AuraLook
    {
        private const string Effect = "fx_buff_clarify_s1";
        private const string AuraName = "Ro3Emu_Ro1Aura";
        private const float IntervalSeconds = 1f;
        private const int SparkCount = 6;
        private static readonly string[] ZeroFloats =
        {
            "_UV_Polar_Main", "_UVRot", "_UV_Speed_Rot", "_UV_Speed_U_Main", "_UV_Speed_V_Main",
            "_MainTex_Channel", "_MainTex_Clamp", "_USE_MASK", "_USE_MASK2",
            "_Toggle_USE_DISTORT_ON", "_Toggle_Use_DISSOLVE_ON", "_Toggle_USE_RIM_ON",
            "_Toggle_Use_VTF_On", "_Toggle_USE_DECAL_ON", "_zWrite", "_cull",
        };
        private static readonly HashSet<int> SeenRoots = new HashSet<int>();
        private static Mesh _raysOuterMesh, _raysInnerMesh, _coreMesh, _crownOuterMesh, _crownInnerMesh, _sparkMesh;
        private static Material _raysOuterMat, _raysInnerMat, _coreMat, _crownOuterMat, _crownInnerMat, _sparkMat;
        private static float _next;
        private static bool _logged;
        private static int _diagCount;

        /// <summary>From UiTweaks.Tick.</summary>
        public static void Tick()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + IntervalSeconds;
            try
            {
                if (SeenRoots.Count > 4096) SeenRoots.Clear();
                foreach (var ps in UnityEngine.Object.FindObjectsOfType<ParticleSystem>())
                {
                    if (ps == null) continue;
                    var root = EffectRoot(ps.transform);
                    if (root == null) continue;
                    if (root.Find(AuraName) != null)
                    {
                        SuppressOriginal(root);
                        if (_diagCount < 3)
                        {
                            _diagCount++;
                            var core = root.Find(AuraName + "/Core")?.GetComponent<Renderer>();
                            Debug.Log("[Ro3Emu.AuraLook] diag active=" + root.gameObject.activeInHierarchy
                                + " coreEnabled=" + (core != null && core.enabled)
                                + " coreVisible=" + (core != null && core.isVisible)
                                + " pos=" + root.position + " scale=" + root.lossyScale);
                        }
                        continue;
                    }
                    if (SeenRoots.Add(root.GetInstanceID())) Build(root);
                }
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
            if (!EnsureAssets(root))
            {
                SeenRoots.Remove(root.GetInstanceID());
                return;
            }
            SuppressOriginal(root);
            var auraGo = new GameObject(AuraName) { layer = EffectLayer(root) };
            var aura = auraGo.transform;
            aura.SetParent(root, false);
            var lossy = root.lossyScale;
            aura.localScale = new Vector3(1f / Safe(lossy.x), 1f / Safe(lossy.y), 1f / Safe(lossy.z));
            aura.rotation = Quaternion.identity;

            var motion = auraGo.AddComponent<AuraMotion>();
            motion.Root = root;
            motion.RaysOuter = Part(aura, "RaysOuter", _raysOuterMesh, _raysOuterMat, 0.04f);
            motion.RaysInner = Part(aura, "RaysInner", _raysInnerMesh, _raysInnerMat, 0.05f);
            motion.Core = Part(aura, "Core", _coreMesh, _coreMat, 0.06f);
            motion.CrownOuter = Part(aura, "CrownOuter", _crownOuterMesh, _crownOuterMat, 0.05f);
            motion.CrownInner = Part(aura, "CrownInner", _crownInnerMesh, _crownInnerMat, 0.05f);
            motion.CrownInner.localRotation = Quaternion.Euler(0f, 120f, 0f);
            motion.Sparks = BuildSparks(aura);

            if (!_logged)
            {
                _logged = true;
                Debug.Log("[Ro3Emu.AuraLook] built RO1 additive 3D aura on " + root.name
                    + " layer=" + auraGo.layer + " pos=" + root.position
                    + " tpl=" + _templateName + " kw=" + _templateKw);
            }
        }

        private static Transform[] BuildSparks(Transform aura)
        {
            var sparks = new Transform[SparkCount];
            for (int i = 0; i < SparkCount; i++)
                sparks[i] = Part(aura, "Spark_" + i, _sparkMesh, _sparkMat, 0.5f);
            return sparks;
        }

        private static Transform Part(Transform aura, string name, Mesh mesh, Material material, float y)
        {
            var go = new GameObject(name) { layer = aura.gameObject.layer };
            var t = go.transform;
            t.SetParent(aura, false);
            t.localPosition = new Vector3(0f, y, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return t;
        }

        private static int EffectLayer(Transform root)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                if (r != null) return r.gameObject.layer;
            return root.gameObject.layer;
        }

        /// <summary>
        /// Hides the host effect's own renderers without stopping its <see cref="ParticleSystem"/>s: RO3's effect pool
        /// watches particle playback and deactivates the whole effect if its emitters stop.
        /// </summary>
        internal static void SuppressOriginal(Transform root)
        {
            var ours = root.Find(AuraName);
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || (ours != null && r.transform.IsChildOf(ours))) continue;
                if (r.enabled) r.enabled = false;
            }
        }

        private static bool EnsureAssets(Transform root)
        {
            if (_raysOuterMesh == null) _raysOuterMesh = AuraArt.GroundMesh(1.55f);
            if (_raysInnerMesh == null) _raysInnerMesh = AuraArt.GroundMesh(1.38f);
            if (_coreMesh == null) _coreMesh = AuraArt.GroundMesh(0.86f);
            if (_crownOuterMesh == null) _crownOuterMesh = AuraArt.CrownMesh(0.55f, 0.88f, 0.80f, 48);
            if (_crownInnerMesh == null) _crownInnerMesh = AuraArt.CrownMesh(0.53f, 0.72f, 0.56f, 48);
            if (_sparkMesh == null) _sparkMesh = AuraArt.QuadMesh();

            if (_raysOuterMat != null && _crownOuterMat != null && _coreMat != null && _sparkMat != null) return true;
            var template = FindTemplate(root);
            if (template == null) return false;

            var raysTex = AuraArt.GroundRaysTexture(256);
            var coreTex = AuraArt.CoreDiscTexture(256);
            var crownTex = AuraArt.CrownTexture(512, 256);
            var sparkTex = AuraArt.SparkTexture(64);

            _raysOuterMat = MakeAdditive(template, raysTex, new Color(1.15f, 1.38f, 1.95f, 1f), 3100, "RaysOuter");
            _raysInnerMat = MakeAdditive(template, raysTex, new Color(0.85f, 1.08f, 1.60f, 1f), 3101, "RaysInner");
            _coreMat = MakeAdditive(template, coreTex, new Color(1.45f, 1.55f, 1.80f, 1f), 3102, "Core");
            _crownOuterMat = MakeAdditive(template, crownTex, new Color(1.25f, 1.55f, 2.05f, 1f), 3103, "CrownOuter");
            _crownInnerMat = MakeAdditive(template, crownTex, new Color(1.10f, 1.38f, 1.85f, 1f), 3104, "CrownInner");
            _sparkMat = MakeAdditive(template, sparkTex, new Color(1.45f, 1.65f, 2.15f, 1f), 3105, "Spark");
            return true;
        }

        private static string _templateName = "-", _templateKw = "-";

        private static Material FindTemplate(Transform root)
        {
            Material fallback = null;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var m = r != null ? r.sharedMaterial : null;
                if (m == null || !m.HasProperty("_MainTex")) continue;
                if (r.name.Contains("glow", StringComparison.OrdinalIgnoreCase))
                {
                    _templateName = m.name;
                    _templateKw = string.Join(",", m.shaderKeywords);
                    return m;
                }
                if (fallback == null) fallback = m;
            }
            if (fallback != null)
            {
                _templateName = fallback.name;
                _templateKw = string.Join(",", fallback.shaderKeywords);
            }
            return fallback;
        }

        private static Material MakeAdditive(Material template, Texture2D tex, Color hdrColor, int queue, string tag)
        {
            var m = new Material(template)
            {
                name = "Ro3Emu_Ro1Aura_" + tag,
                renderQueue = queue,
                hideFlags = HideFlags.DontSave,
                shaderKeywords = new[] { "_RECEIVE_SHADOWS_OFF" },
            };
            m.SetTexture("_MainTex", tex);
            m.SetTextureOffset("_MainTex", Vector2.zero);
            m.SetTextureScale("_MainTex", Vector2.one);
            if (m.HasProperty("_Color")) m.SetColor("_Color", hdrColor);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Alpha")) m.SetFloat("_Alpha", 1f);
            // Additive blending (SrcAlpha, One) makes black edges invisible and layers bloom white-cyan like RO1.
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.One);
            if (m.HasProperty("_LocalToggle_FX_Height")) m.SetFloat("_LocalToggle_FX_Height", 0f);
            foreach (var prop in ZeroFloats)
                if (m.HasProperty(prop)) m.SetFloat(prop, 0f);
            return m;
        }

        private static float Safe(float v) => Math.Abs(v) < 0.0001f ? 1f : v;

        /// <summary>Animates the counter-rotating ground rays, breathing flame crowns, and rising crystal sparks.</summary>
        private sealed class AuraMotion : MonoBehaviour
        {
            public Transform Root;
            public Transform RaysOuter;
            public Transform RaysInner;
            public Transform Core;
            public Transform CrownOuter;
            public Transform CrownInner;
            public Transform[] Sparks;

            private float _resuppressUntil;

            private void OnEnable()
            {
                _resuppressUntil = Time.unscaledTime + 0.6f;
                if (Root != null) SuppressOriginal(Root);
            }

            private void LateUpdate()
            {
                float t = Time.unscaledTime;
                if (t < _resuppressUntil && Root != null) SuppressOriginal(Root);
                transform.rotation = Quaternion.identity;

                if (RaysOuter != null)
                {
                    RaysOuter.localRotation = Quaternion.Euler(0f, t * 18f, 0f);
                    float s = 1f + 0.03f * Mathf.Sin(t * 2.1f);
                    RaysOuter.localScale = new Vector3(s, 1f, s);
                }
                if (RaysInner != null)
                {
                    RaysInner.localRotation = Quaternion.Euler(0f, -t * 13f + 42f, 0f);
                    float s = 1f + 0.03f * Mathf.Cos(t * 1.7f);
                    RaysInner.localScale = new Vector3(s, 1f, s);
                }
                if (Core != null)
                {
                    float s = 1f + 0.02f * Mathf.Sin(t * 3.0f);
                    Core.localScale = new Vector3(s, 1f, s);
                }
                if (CrownOuter != null)
                {
                    CrownOuter.localRotation = Quaternion.Euler(0f, t * 26f, 0f);
                    CrownOuter.localScale = new Vector3(1f, 1f + 0.05f * Mathf.Sin(t * 2.8f), 1f);
                }
                if (CrownInner != null)
                {
                    CrownInner.localRotation = Quaternion.Euler(0f, -t * 34f + 120f, 0f);
                    CrownInner.localScale = new Vector3(1f, 1f + 0.06f * Mathf.Cos(t * 3.4f), 1f);
                }
                AnimateSparks(t);
            }

            private void AnimateSparks(float t)
            {
                if (Sparks == null) return;
                var cam = Camera.main;
                var billboard = cam != null ? cam.transform.rotation : Quaternion.identity;
                for (int i = 0; i < Sparks.Length; i++)
                {
                    var s = Sparks[i];
                    if (s == null) continue;
                    float period = 3.6f + (i % 3) * 0.45f;
                    float phase = (t / period + i / (float)Sparks.Length) % 1f;
                    float angle = i * 2.0943951f + phase * 1.6f;
                    float radius = 0.44f + 0.14f * Mathf.Sin(i * 1.7f + phase * 3.14159f);
                    float y = Mathf.Lerp(0.45f, 2.35f, phase);
                    float fadeIn = Mathf.Clamp01(phase / 0.14f);
                    float fadeOut = Mathf.Clamp01((1f - phase) / 0.22f);
                    float pulse = 0.88f + 0.12f * Mathf.Sin(t * 5.2f + i * 1.9f);
                    float size = (0.115f + (i % 2) * 0.025f) * fadeIn * fadeOut * pulse;
                    s.localPosition = new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);
                    s.rotation = billboard;
                    s.localScale = new Vector3(size, size, size);
                }
            }
        }
    }
}
