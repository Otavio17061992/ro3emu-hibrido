using System;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// Selecting one's own character draws the HUD select frame around it (LC_HudElement_Select: the
    /// meshui_select_img_green_01 corner sprites of the SelectPlate) on top of the model's green outline. The frame is
    /// left out for the local player only: the element's entry points that set the frame up (OnSelected, RefreshAll,
    /// OnSettingChanged) return without acting when its unit (m_kUnit.m_kUUID) is LC_UnitManager:GetLocalPlayerID().
    /// The outline is the model's material (_SelectedOutColor) and stays. The first calls are logged, to see which one
    /// draws it. (inferred: no Lua source here)
    /// </summary>
    internal static class SelfSelectMark
    {
        public delegate object Any4(object self, object a, object b, object c);

        private static readonly string[] Methods = { "OnSelected", "RefreshAll", "OnSettingChanged" };

        // Kept alive here: Lua holds pushed delegates only weakly. One wrapper per method.
        private static readonly Any4[] Wrappers = { (s, a, b, c) => Call(0, s, a, b, c), (s, a, b, c) => Call(1, s, a, b, c),
            (s, a, b, c) => Call(2, s, a, b, c) };
        private static readonly Obf_R.Obf_Ef[] Originals = new Obf_R.Obf_Ef[3];
        private static Obf_R.Obf_ff _global;
        private static int _logged;

        /// <summary>From LuaPatches.Tick, once per LuaEnv.</summary>
        public static void Install(LA_LuaManager manager, Obf_R.Obf_ff global)
        {
            Array.Clear(Originals, 0, Originals.Length);
            _global = global;
            Obf_R.Obf_ff element = null;
            try { element = global.Obf_RuA<Obf_R.Obf_ff>("LC_HudElement_Select") ?? LuaPatches.Module(manager, global, "lc_hudelement_select"); }
            catch (Exception ex) { Debug.Log("[Ro3Emu.SelfSelectMark] lc_hudelement_select: " + ex.Message); }
            if (element == null) { Debug.Log("[Ro3Emu.SelfSelectMark] LC_HudElement_Select not found: not installed"); return; }
            var wrapped = new System.Collections.Generic.List<string>();
            for (int i = 0; i < Methods.Length; i++)
            {
                var original = element.Obf_RuA<Obf_R.Obf_Ef>(Methods[i]);
                if (original == null) continue;
                Originals[i] = original;
                element.Obf_luA<string, Any4>(Methods[i], Wrappers[i]);
                wrapped.Add(Methods[i]);
            }
            Debug.Log("[Ro3Emu.SelfSelectMark] LC_HudElement_Select wrapped (" + string.Join(", ", wrapped) + "): no frame on the local player");
        }

        private static object Call(int which, object self, object a, object b, object c)
        {
            try
            {
                bool local = IsLocalPlayer(self);
                if (_logged++ < 12) Debug.Log("[Ro3Emu.SelfSelectMark] " + Methods[which] + " local=" + local);
                if (local) return null;
            }
            catch (Exception ex) { Debug.LogWarning("[Ro3Emu.SelfSelectMark] " + ex.Message); }
            var res = Originals[which]?.Obf_HuA(self, a, b, c);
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
