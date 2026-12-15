using System;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// Backstop for the hybrid server's NPCs (mirrored rAthena NPCs, uids in the HybridUid namespace): their templates
    /// keep the RO3 NPCInteractConfig actions (ActionConfig 53 NPCInteractDialogue, 39 CapraTeleport, 9 NPCDialogue),
    /// which would open RO3's own dialogue or Kafra panel on top of Ro1NpcUi. The server already answers 32700 with a
    /// non-zero silent code so the client should not run them; if it still does, the LC_InteractActions entry returns
    /// without acting when one of its arguments is a hybrid uid. The argument layout is not known (no Lua source here):
    /// the first calls are logged, and any number or table field that looks like a uid is checked (inferred).
    /// </summary>
    internal static class HybridNpcGuard
    {
        /// <summary>Must equal Ro3Emu.Server HybridUid.Base / NamespaceMask / KindMask (units only: floor items keep their actions).</summary>
        private const long HybridBase = (1L << 50) | (1L << 49);
        private const long NamespaceMask = ~((1L << 40) - 1);
        private const long KindMask = 0xFFL << 32;

        private static readonly string[] Actions = { "NPCInteractDialogue", "CapraTeleport", "NPCDialogue" };
        private static readonly string[] UidFields = { "npcUid", "NpcUid", "uid", "Uid", "m_lUid", "m_iUid", "unitUid", "targetUid", "m_kUid" };

        public delegate object Any6(object a, object b, object c, object d, object e, object f);

        // Kept alive here: Lua holds pushed delegates only weakly. One wrapper per action name.
        private static readonly Any6[] Wrappers = { (a, b, c, d, e, f) => Call(0, a, b, c, d, e, f),
            (a, b, c, d, e, f) => Call(1, a, b, c, d, e, f), (a, b, c, d, e, f) => Call(2, a, b, c, d, e, f) };
        private static readonly Obf_R.Obf_Ef[] Originals = new Obf_R.Obf_Ef[3];
        private static int _logged;

        /// <summary>From LuaPatches.Tick, once per LuaEnv.</summary>
        public static void Install(LA_LuaManager manager, Obf_R.Obf_ff global)
        {
            Array.Clear(Originals, 0, Originals.Length);
            Obf_R.Obf_ff actions = null;
            try { actions = global.Obf_RuA<Obf_R.Obf_ff>("LC_InteractActions") ?? LuaPatches.Module(manager, global, "lc_interactactions"); }
            catch (Exception ex) { Debug.Log("[Ro3Emu.HybridNpc] lc_interactactions: " + ex.Message); }
            if (actions == null) { Debug.Log("[Ro3Emu.HybridNpc] LC_InteractActions not found: guard not installed"); return; }
            int wrapped = 0;
            for (int i = 0; i < Actions.Length; i++)
            {
                var original = actions.Obf_RuA<Obf_R.Obf_Ef>(Actions[i]);
                if (original == null) continue;
                Originals[i] = original;
                actions.Obf_luA<string, Any6>(Actions[i], Wrappers[i]);
                wrapped++;
            }
            Debug.Log("[Ro3Emu.HybridNpc] LC_InteractActions: " + wrapped + " action(s) guarded");
        }

        private static object Call(int which, object a, object b, object c, object d, object e, object f)
        {
            var args = new[] { a, b, c, d, e, f };
            bool hybrid = false;
            try
            {
                foreach (var arg in args) hybrid |= IsHybrid(arg);
                if (_logged++ < 5) Debug.Log("[Ro3Emu.HybridNpc] " + Actions[which] + "(" + Describe(args) + ") hybrid=" + hybrid);
            }
            catch (Exception ex) { Debug.LogWarning("[Ro3Emu.HybridNpc] guard: " + ex.Message); }
            if (hybrid) return null;
            var res = Originals[which]?.Obf_HuA(a, b, c, d, e, f);
            return res != null && res.Length > 0 ? res[0] : null;
        }

        private static bool IsHybrid(object arg)
        {
            if (IsHybridUid(arg)) return true;
            if (!(arg is Obf_R.Obf_ff table)) return false;
            foreach (var field in UidFields)
                if (IsHybridUid(table.Obf_RuA<object>(field))) return true;
            return false;
        }

        internal static bool IsHybridUid(object value)
        {
            long uid;
            switch (value)
            {
                case long l: uid = l; break;
                case double d when d >= 0 && d < 9.0e15: uid = (long)d; break;
                case ulong u when u < long.MaxValue: uid = (long)u; break;
                default: return false;
            }
            return (uid & NamespaceMask) == HybridBase && (uid & KindMask) == 0;
        }

        private static string Describe(object[] args)
        {
            var parts = new string[args.Length];
            for (int i = 0; i < args.Length; i++) parts[i] = args[i] == null ? "nil" : args[i].GetType().Name + ":" + args[i];
            return string.Join(", ", parts);
        }
    }
}
