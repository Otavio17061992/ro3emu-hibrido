using System;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// Hybrid server: keeps the local player chasing the monster it attacks, as RO1 does. A click on an enemy with
    /// ContinuousAttackAfterTargetSelected (LC_Actor_ControlMove.HandleColliderBase) presses the normal attack once:
    /// LC_Event:DispatchEvent(LC_ModuleId.Battle, LC_NotifyId.Battle.RJ_onClickSkill, {iSkillId = the asset's
    /// CurrentNormalAttackSkillId, bOnlyClick = true}). Out of casting range, LC_Skill_ActionPreCheck
    /// CheckSkillPreSendToServerByTarget adds the LockTarget unit component, which walks after the target's transform and
    /// sends the cast (31102) on arrival. Nothing presses it again, so a mirrored rAthena mob that runs off after the
    /// first swing left the 3D player standing while rAthena's character chased it (0x0139). This presses it again while
    /// the selected unit is a living hybrid mob (uids in the server's HybridUid namespace) beyond the normal attack's
    /// casting range (LC_Skill_Function.GetSkillCastingRang plus the target's m_fModelDamageRadius, as the client measures)
    /// and the player is idle. A walk of the player's own (moving with no LockTarget component and no skill) or another
    /// selection ends it; a cast on the mob starts it again. (inferred: rAthena's continuous attack 0x0437 is the RO1 rule
    /// the 3D player follows)
    /// </summary>
    internal static class HybridChase
    {
        /// <summary>Must equal Ro3Emu.Server HybridUid.Base / NamespaceMask / KindMask (units only).</summary>
        private const long HybridBase = (1L << 50) | (1L << 49);
        private const long NamespaceMask = ~((1L << 40) - 1);
        private const long KindMask = 0xFFL << 32;
        private const float IntervalSeconds = 0.2f;
        /// <summary>Shortest gap between two presses. (inferred)</summary>
        private const float PressSeconds = 0.6f;
        /// <summary>Metres beyond the casting range before a press, so a target at the edge is not pressed on. (inferred)</summary>
        private const double Slack = 0.5;
        /// <summary>Presses in a row that started neither a chase nor a cast before giving up (out of chase range). (inferred)</summary>
        private const int MaxMisses = 3;

        private static float _next, _nextPress;
        private static long _selected, _armed;
        private static bool _pressed;
        private static int _misses, _warnings, _logs;

        /// <summary>From UiTweaks.Tick.</summary>
        public static void Tick()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + IntervalSeconds;
            try { Step(LuaPatches.Global); }
            catch (Exception e)
            {
                _armed = 0;
                if (_warnings++ < 3) Debug.LogWarning("[Ro3Emu.HybridChase] " + e.GetType().Name + ": " + e.Message);
            }
        }

        private static void Step(Obf_R.Obf_ff global)
        {
            if (global == null) return;
            var target = First(Call(global.Obf_RuA<Obf_R.Obf_ff>("LC_SelectorManager"), "GetSelectUnit")) as Obf_R.Obf_ff;
            long uid = target == null ? 0 : LuaPatches.ToLong(target.Obf_RuA<object>("m_kUUID"));
            if (!IsHybridUnit(uid)) { _selected = _armed = 0; return; }
            if (uid != _selected) (_selected, _armed, _misses, _pressed) = (uid, uid, 0, false); // a click on a mob is its attack
            var player = LocalPlayer(global);
            if (player == null || IsTrue(Call(player, "IsDead")) || IsTrue(Call(target, "IsDead"))) { _armed = 0; return; }
            bool casting = Equals(player.Obf_RuA<object>("m_kCurrentStateType"), global.Obf_LuA<object>("enum_State.Skill"));
            bool chasing = IsTrue(global.Obf_LuA<Obf_R.Obf_Ef>("LC_UnitCompHelper.HasUnitComponent")?.Obf_HuA(player,
                global.Obf_LuA<object>("enum_UnitComponent.LockTarget")));
            bool moving = IsTrue(Call(player.Obf_RuA<Obf_R.Obf_ff>("m_kMovement"), "IsMoveState"));
            if (casting || chasing) { (_armed, _misses, _pressed) = (uid, 0, false); return; }
            if (moving) { Disarm("the player walked off"); return; }
            if (_armed != uid || Time.unscaledTime < _nextPress) return;
            if (_pressed && ++_misses >= MaxMisses) { Disarm("the mob is out of chase range"); return; }
            long skill = NormalAttack(global);
            if (skill <= 0 || Distance(player, target) <= Reach(global, player, target, skill) + Slack) return;
            Press(global, skill);
        }

        private static void Press(Obf_R.Obf_ff global, long skill)
        {
            var args = NewTable(global);
            args.Obf_luA<string, object>("iSkillId", skill);
            args.Obf_luA<string, object>("bOnlyClick", true);
            var events = global.Obf_RuA<Obf_R.Obf_ff>("LC_Event");
            events?.Obf_RuA<Obf_R.Obf_Ef>("DispatchEvent")?.Obf_HuA(events, global.Obf_LuA<object>("LC_ModuleId.Battle"),
                global.Obf_LuA<object>("LC_NotifyId.Battle.RJ_onClickSkill"), args);
            (_pressed, _nextPress) = (true, Time.unscaledTime + PressSeconds);
            if (_logs++ < 5) Debug.Log("[Ro3Emu.HybridChase] mob " + _selected + " ran off: chasing it (normal attack " + skill + ")");
        }

        private static void Disarm(string why)
        {
            if (_armed != 0 && _logs++ < 10) Debug.Log("[Ro3Emu.HybridChase] chase of mob " + _armed + " ended: " + why);
            (_armed, _pressed, _misses) = (0, false, 0);
        }

        private static bool IsHybridUnit(long uid) => uid > 0 && (uid & NamespaceMask) == HybridBase && (uid & KindMask) == 0;

        private static Obf_R.Obf_ff LocalPlayer(Obf_R.Obf_ff global)
        {
            var cls = global.Obf_RuA<Obf_R.Obf_ff>("LC_UnitManager");
            return First(Call(First(Call(cls, "GetInstance")) as Obf_R.Obf_ff, "GetLocalPlayer")) as Obf_R.Obf_ff;
        }

        /// <summary>ServerLocation:GetServer("LC_AssetManager"):GetAssetData("CurrentNormalAttackSkillId"), as HandleColliderBase reads it.</summary>
        private static long NormalAttack(Obf_R.Obf_ff global)
        {
            var location = global.Obf_RuA<Obf_R.Obf_ff>("ServerLocation");
            var assets = First(location?.Obf_RuA<Obf_R.Obf_Ef>("GetServer")?.Obf_HuA(location, "LC_AssetManager")) as Obf_R.Obf_ff;
            return LuaPatches.ToLong(First(assets?.Obf_RuA<Obf_R.Obf_Ef>("GetAssetData")?.Obf_HuA(assets, "CurrentNormalAttackSkillId")));
        }

        /// <summary>GetSkillCastingRang(skill, nil, mount) + the target's m_fModelDamageRadius (CheckSkillPreSendToServerByTarget).</summary>
        private static double Reach(Obf_R.Obf_ff global, Obf_R.Obf_ff player, Obf_R.Obf_ff target, long skill)
        {
            var range = global.Obf_LuA<Obf_R.Obf_Ef>("package.loaded.lc_skill_function.GetSkillCastingRang");
            double cast = Number(First(range?.Obf_HuA(skill, null, player.Obf_RuA<object>("m_kMountID"))));
            double radius = Number(target.Obf_RuA<object>("m_fModelDamageRadius"));
            return (double.IsNaN(cast) ? 0 : cast) + (double.IsNaN(radius) ? 0 : radius);
        }

        private static double Distance(Obf_R.Obf_ff a, Obf_R.Obf_ff b)
        {
            if (!(a.Obf_RuA<object>("transform") is Transform ta) || !(b.Obf_RuA<object>("transform") is Transform tb)) return 0;
            var d = ta.position - tb.position;
            return Math.Sqrt(d.x * d.x + d.z * d.z);
        }

        /// <summary>A new Lua table: table.pack() without its count fields (n, and this client's __paramslen).</summary>
        private static Obf_R.Obf_ff NewTable(Obf_R.Obf_ff global)
        {
            var table = (Obf_R.Obf_ff)global.Obf_LuA<Obf_R.Obf_Ef>("table.pack").Obf_HuA()[0];
            var rawset = global.Obf_LuA<Obf_R.Obf_Ef>("rawset");
            rawset.Obf_HuA(table, "n", null);
            rawset.Obf_HuA(table, "__paramslen", null);
            return table;
        }

        private static object[] Call(Obf_R.Obf_ff self, string method) => self?.Obf_RuA<Obf_R.Obf_Ef>(method)?.Obf_HuA(self);

        private static object First(object[] results) => results != null && results.Length > 0 ? results[0] : null;

        private static bool IsTrue(object[] results) => First(results) is bool b && b;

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
