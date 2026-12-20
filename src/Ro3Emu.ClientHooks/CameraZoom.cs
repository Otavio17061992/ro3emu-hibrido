using System;
using System.Text;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// A wider mouse-wheel zoom. The camera controller (RD_CameraController_LockTr.ChangeCameraDistance) clamps the distance
    /// to _fZoomInLimit / _fZoomOutLimit, which RD_CameraTransition copies from the Camera config row of the current camera
    /// on every switch (scene load). The rows of the free player cameras (_iDefineCamera 1: 6, 14, 93, 94, 3100002, 3500001;
    /// world camera 6: 45 to 65) are widened in the client's config (Lua_DBManager m_kCFG_Camera:GetEntryPtr): never nearer
    /// than <see cref="ZoomIn"/> nor farther than <see cref="ZoomOut"/>, a value already wider left as it is. (inferred:
    /// values chosen to show about RO1's field of view at the far end) Checked every few seconds, so a config reload is
    /// widened again; the camera in use takes it at its next switch. The rows' values are logged when they change.
    /// </summary>
    internal static class CameraZoom
    {
        private const double ZoomIn = 25, ZoomOut = 100;
        private const float IntervalSeconds = 3f;
        private static readonly long[] FreeCameras = { 6, 14, 93, 94, 3100002, 3500001 };
        private static float _next;
        private static int _warnings, _logs;

        /// <summary>From UiTweaks.Tick.</summary>
        public static void Tick()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + IntervalSeconds;
            try
            {
                var global = LuaPatches.Global;
                var db = global?.Obf_RuA<Obf_R.Obf_ff>("Lua_DBManager");
                var res = db?.Obf_RuA<Obf_R.Obf_Ef>("GetInstance")?.Obf_HuA(db);
                var manager = res != null && res.Length > 0 ? res[0] as Obf_R.Obf_ff : null;
                var config = manager?.Obf_RuA<Obf_R.Obf_ff>("m_kCFG_Camera");
                var entry = config?.Obf_RuA<Obf_R.Obf_Ef>("GetEntryPtr");
                if (entry == null) return;
                StringBuilder log = null;
                foreach (long id in FreeCameras)
                {
                    var got = entry.Obf_HuA(config, id);
                    if (got != null && got.Length > 0 && got[0] is Obf_R.Obf_ff row) Widen(row, id, ref log);
                }
                if (log != null && _logs++ < 5) Debug.Log(log.ToString());
            }
            catch (Exception e)
            {
                if (_warnings++ < 3) Debug.LogWarning("[Ro3Emu.CameraZoom] " + e.GetType().Name + ": " + e.Message);
            }
        }

        private static void Widen(Obf_R.Obf_ff row, long id, ref StringBuilder log)
        {
            double zoomIn = Number(row.Obf_RuA<object>("_fZoomInLimit"));
            double zoomOut = Number(row.Obf_RuA<object>("_fZoomOutLimit"));
            if (double.IsNaN(zoomIn) || double.IsNaN(zoomOut) || (zoomIn <= ZoomIn && zoomOut >= ZoomOut)) return;
            if (zoomIn > ZoomIn) row.Obf_luA<string, double>("_fZoomInLimit", ZoomIn);
            if (zoomOut < ZoomOut) row.Obf_luA<string, double>("_fZoomOutLimit", ZoomOut);
            log ??= new StringBuilder("[Ro3Emu.CameraZoom] zoom widened:");
            log.Append(" camera ").Append(id).Append(' ').Append(zoomIn).Append('-').Append(zoomOut).Append(" now ")
                .Append(Number(row.Obf_RuA<object>("_fZoomInLimit"))).Append('-').Append(Number(row.Obf_RuA<object>("_fZoomOutLimit"))).Append(';');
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
