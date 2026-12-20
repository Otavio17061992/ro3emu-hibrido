using System;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// A wider mouse-wheel zoom. The game camera (RD_GameCamera, Lua global Game.Camera) clamps its distance to the
    /// m_kParam fields _fZoomInLimit / _fZoomOutLimit that RD_CameraTransition copies from the Camera config row of the
    /// current camera (world camera 6: 45 to 65; RD_CameraController_LockTr.ChangeCameraDistance clamps to them). Each
    /// switch copies the row again, so the limits are widened again twice a second: never nearer than
    /// <see cref="ZoomIn"/> nor farther than <see cref="ZoomOut"/>, and a row already wider is left as it is. (inferred:
    /// values chosen to show about RO1's field of view at the far end)
    /// </summary>
    internal static class CameraZoom
    {
        private const double ZoomIn = 25, ZoomOut = 100;
        private const float IntervalSeconds = 0.5f;
        private static float _next;
        private static bool _logged;

        /// <summary>From UiTweaks.Tick.</summary>
        public static void Tick()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + IntervalSeconds;
            try
            {
                var param = LuaPatches.Global?.Obf_LuA<Obf_R.Obf_ff>("Game.Camera.m_kParam");
                if (param == null) return;
                double zoomIn = Number(param.Obf_RuA<object>("_fZoomInLimit"));
                double zoomOut = Number(param.Obf_RuA<object>("_fZoomOutLimit"));
                if (double.IsNaN(zoomIn) || double.IsNaN(zoomOut)) return;
                if (zoomIn > ZoomIn) param.Obf_luA<string, double>("_fZoomInLimit", ZoomIn);
                if (zoomOut < ZoomOut) param.Obf_luA<string, double>("_fZoomOutLimit", ZoomOut);
                if (!_logged)
                {
                    _logged = true;
                    Debug.Log("[Ro3Emu.CameraZoom] zoom " + zoomIn + "-" + zoomOut + " widened to " + Math.Min(zoomIn, ZoomIn) + "-" + Math.Max(zoomOut, ZoomOut));
                }
            }
            catch (Exception e)
            {
                if (!_logged) { _logged = true; Debug.LogWarning("[Ro3Emu.CameraZoom] " + e.GetType().Name + ": " + e.Message); }
            }
        }

        private static double Number(object value) => value switch
        {
            double d => d,
            float f => f,
            long l => l,
            int i => i,
            _ => double.NaN,
        };
    }
}
