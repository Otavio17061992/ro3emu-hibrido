using System;
using System.Text;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// A wider mouse-wheel zoom. The game camera (RD_GameCamera, Lua global Game.Camera) has its controller
    /// (GetCameraController; in the world RD_CameraController_LockTr) clamp the distance in ChangeCameraDistance to
    /// _fZoomInLimit / _fZoomOutLimit of its m_kDistanceParam, which RD_CameraTransition fills from the Camera config row of
    /// the current camera (world camera 6: 45 to 65) on every switch, as it does m_kParam. The limits of the camera's and the
    /// controller's m_kParam and of m_kDistanceParam are widened twice a second: never nearer than <see cref="ZoomIn"/> nor
    /// farther than <see cref="ZoomOut"/>, and a value already wider is left as it is. (inferred: values chosen to show about
    /// RO1's field of view at the far end) The first run logs which tables were found.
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
                var camera = LuaPatches.Global?.Obf_LuA<Obf_R.Obf_ff>("Game.Camera");
                if (camera == null)
                {
                    if (!_logged && Time.unscaledTime > 90f) { _logged = true; Debug.LogWarning("[Ro3Emu.CameraZoom] no Lua Game.Camera"); }
                    return;
                }
                var res = camera.Obf_RuA<Obf_R.Obf_Ef>("GetCameraController")?.Obf_HuA(camera);
                var controller = res != null && res.Length > 0 ? res[0] as Obf_R.Obf_ff : null;
                var log = _logged ? null : new StringBuilder("[Ro3Emu.CameraZoom]");
                Widen(camera.Obf_RuA<Obf_R.Obf_ff>("m_kParam"), "camera m_kParam", log);
                Widen(controller?.Obf_RuA<Obf_R.Obf_ff>("m_kParam"), "controller m_kParam", log);
                Widen(controller?.Obf_RuA<Obf_R.Obf_ff>("m_kDistanceParam"), "controller m_kDistanceParam", log);
                if (log != null && controller != null)
                {
                    _logged = true;
                    Debug.Log(log.ToString());
                }
            }
            catch (Exception e)
            {
                if (!_logged) { _logged = true; Debug.LogWarning("[Ro3Emu.CameraZoom] " + e.GetType().Name + ": " + e.Message); }
            }
        }

        private static void Widen(Obf_R.Obf_ff param, string name, StringBuilder log)
        {
            if (param == null) { log?.Append(' ').Append(name).Append(": none;"); return; }
            double zoomIn = Number(param.Obf_RuA<object>("_fZoomInLimit"));
            double zoomOut = Number(param.Obf_RuA<object>("_fZoomOutLimit"));
            log?.Append(' ').Append(name).Append(' ').Append(zoomIn).Append('-').Append(zoomOut).Append(';');
            if (!double.IsNaN(zoomIn) && zoomIn > ZoomIn) param.Obf_luA<string, double>("_fZoomInLimit", ZoomIn);
            if (!double.IsNaN(zoomOut) && zoomOut < ZoomOut) param.Obf_luA<string, double>("_fZoomOutLimit", ZoomOut);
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
