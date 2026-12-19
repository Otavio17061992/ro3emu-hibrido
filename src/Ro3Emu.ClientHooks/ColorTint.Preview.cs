using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// The model of the equipment window (Alt+E) and other role previews is no unit of LC_UnitManager. They are found as
    /// renderers of a hair or body part (by transform name, as in the world) on a layer other than the local player's world
    /// model, and wear the local player's colors (inferred: a preview of another player would show them too). Scanned once
    /// a second while the local player has a dye, or until a dyed preview is put back.
    /// </summary>
    internal static partial class ColorTint
    {
        private const float PreviewIntervalSeconds = 1f;
        private static float _nextPreview;
        private static bool _previewTinted;
        private static readonly HashSet<string> LoggedPreviews = new HashSet<string>();

        private static void PaintPreviews(Obf_R.Obf_ff manager)
        {
            if (Time.unscaledTime < _nextPreview) return;
            _nextPreview = Time.unscaledTime + PreviewIntervalSeconds;
            long me = LocalPlayerId(manager);
            var local = me == long.MinValue ? null : UnitTransform(manager, me);
            if (local == null) return;
            bool dyed = Wanted.TryGetValue(me, out var mine) && (mine.HairColor > 1 || mine.ClothesColor > 1);
            if (!dyed && !_previewTinted) return;
            var hair = dyed ? Pick(HairColors, mine.HairColor) : Color.white;
            var clothes = dyed ? Pick(ClothesColors, mine.ClothesColor) : Color.white;
            int worldLayer = WorldLayer(local);
            foreach (var renderer in UnityEngine.Object.FindObjectsOfType<Renderer>())
            {
                if (renderer.gameObject.layer == worldLayer || renderer.transform.IsChildOf(local)) continue;
                int part = PartOf(renderer.transform, null);
                if (part == 0 || !IsRoleModel(renderer)) continue;
                LogPreview(renderer);
                PaintRenderer(renderer, part, hair, clothes);
            }
            _previewTinted = dyed;
        }

        /// <summary>The layer of the local player's own hair or body renderer; -1 when none is loaded.</summary>
        private static int WorldLayer(Transform local)
        {
            foreach (var renderer in local.GetComponentsInChildren<Renderer>(true))
                if (PartOf(renderer.transform, local) != 0) return renderer.gameObject.layer;
            return -1;
        }

        /// <summary>A role model's own material (a ROMeta/3DCharacter shader, or Model_*), not an effect or UI mesh whose path says "body".</summary>
        private static bool IsRoleModel(Renderer renderer)
        {
            var material = renderer.sharedMaterial;
            return material != null && (material.name.StartsWith("Model_", StringComparison.OrdinalIgnoreCase)
                || material.shader != null && material.shader.name.StartsWith("ROMeta/3DCharacter", StringComparison.Ordinal));
        }

        private static void LogPreview(Renderer renderer)
        {
            string path = renderer.name;
            for (var p = renderer.transform.parent; p != null; p = p.parent) path = p.name + "/" + path;
            if (LoggedPreviews.Count < 20 && LoggedPreviews.Add(path))
                Debug.Log("[Ro3Emu.Tint] preview " + path + " layer=" + renderer.gameObject.layer);
        }
    }
}
