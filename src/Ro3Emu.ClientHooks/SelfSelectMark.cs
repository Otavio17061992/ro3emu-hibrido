using System;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// Selecting one's own character draws the HUD select frame around it (LC_HudElement_Select.OnSelected: the
    /// meshui_select_img_green_01 corner sprites of the SelectPlate) on top of the model's green outline. The frame is
    /// left out for the local player only: OnSelected returns without acting when the element's unit (m_kUnit.m_kUUID)
    /// is LC_UnitManager:GetLocalPlayerID(). The outline is the model's material (_SelectedOutColor) and stays.
    /// </summary>
    internal static class SelfSelectMark
    {
        public delegate object Any4(object self, object a, object b, object c);

        // Kept alive here: Lua holds pushed delegates only weakly.
        private static readonly Any4 Wrapper = OnSelected;
        private static Obf_R.Obf_Ef _original;
        private static Obf_R.Obf_ff _global;

        /// <summary>From LuaPatches.Tick, once per LuaEnv.</summary>
        public static void Install(LA_LuaManager manager, Obf_R.Obf_ff global)
        {
            _original = null;
            _global = global;
            Obf_R.Obf_ff element = null;
            try { element = global.Obf_RuA<Obf_R.Obf_ff>("LC_HudElement_Select") ?? LuaPatches.Module(manager, global, "lc_hudelement_select"); }
            catch (Exception ex) { Debug.Log("[Ro3Emu.SelfSelectMark] lc_hudelement_select: " + ex.Message); }
            var original = element?.Obf_RuA<Obf_R.Obf_Ef>("OnSelected");
            if (original == null) { Debug.Log("[Ro3Emu.SelfSelectMark] LC_HudElement_Select.OnSelected not found: not installed"); return; }
            _original = original;
            element.Obf_luA<string, Any4>("OnSelected", Wrapper);
            Debug.Log("[Ro3Emu.SelfSelectMark] LC_HudElement_Select.OnSelected wrapped: no frame on the local player");
        }

        private static object OnSelected(object self, object a, object b, object c)
        {
            try { if (IsLocalPlayer(self)) return null; }
            catch (Exception ex) { Debug.LogWarning("[Ro3Emu.SelfSelectMark] " + ex.Message); }
            var res = _original?.Obf_HuA(self, a, b, c);
            return res != null && res.Length > 0 ? res[0] : null;
        }

        private static bool IsLocalPlayer(object self)
        {
            var unit = (self as Obf_R.Obf_ff)?.Obf_RuA<Obf_R.Obf_ff>("m_kUnit");
            if (unit == null) return false;
            long uid = LuaPatches.ToLong(unit.Obf_RuA<object>("m_kUUID"));
            var cls = _global?.Obf_RuA<Obf_R.Obf_ff>("LC_UnitManager");
            var res = cls?.Obf_RuA<Obf_R.Obf_Ef>("GetInstance")?.Obf_HuA(cls);
            var manager = res != null && res.Length > 0 ? res[0] as Obf_R.Obf_ff : null;
            var me = manager?.Obf_RuA<Obf_R.Obf_Ef>("GetLocalPlayerID")?.Obf_HuA(manager);
            return uid != long.MinValue && me != null && me.Length > 0 && LuaPatches.ToLong(me[0]) == uid;
        }
    }
}
