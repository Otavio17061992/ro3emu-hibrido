using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// The server's chat channel cooldowns (Ro3Emu:ChatCooldowns, #632). The client keeps its own per-channel cooldown,
    /// ChatChannelConfig._iCD read through Lua_CFG_ChatChannelConfig.GetCD(channel) by LC_ChatHelper.SendMsg and the
    /// voice senders; the server never sees it. When the server sends "chatcd 2=0,3=1" over message 77012 at login,
    /// GetCD answers those channels (ChatChannelConfig _iID, seconds) with the server's value and every other channel
    /// with the client's own. The wrapper sits on the config class, as LevelCapTip's does (BaseClass's __newindex writes
    /// the shared vtbl, so the Lua_DBManager proxy reaches it). A logout clears the overrides, so another server starts
    /// with the client's cooldowns.
    /// </summary>
    public static class ChatCooldown
    {
        /// <summary>A config method called as cfg:Method(id) -> number or nil.</summary>
        public delegate object IdLookup(object self, object id);

        // Kept alive here: Lua holds the pushed delegates only weakly through xLua's object pool.
        private static readonly IdLookup CooldownWrapper = Cooldown;

        private static readonly Dictionary<long, long> Overrides = new Dictionary<long, long>();
        private static Obf_R.Obf_Ef _getCd;

        /// <summary>From LuaPatches.Tick, once per LuaEnv, with the config class (require "lua_cfg_chatchannelconfig").</summary>
        internal static void Install(Obf_R.Obf_ff config, Obf_R.Obf_ff global = null)
        {
            _getCd = null;
            try
            {
                var getCd = config?.Obf_RuA<Obf_R.Obf_Ef>("GetCD");
                if (getCd == null)
                {
                    Debug.LogWarning("[Ro3Emu.ChatCooldown] Lua_CFG_ChatChannelConfig.GetCD not found; chat cooldowns stay the client's");
                    return;
                }
                _getCd = getCd;
                config.Obf_luA<string, IdLookup>("GetCD", CooldownWrapper);
                HybridNoChannelLevel(config, global);
                Debug.Log("[Ro3Emu.ChatCooldown] installed (" + Overrides.Count + " channel override(s))");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ro3Emu.ChatCooldown] not wrapped (" + e.GetType().Name + ": " + e.Message + ")");
            }
        }

        /// <summary>From Diagnostics (message 77012): "2=0,3=1" sets channel 2 to 0 s and channel 3 to 1 s; "" clears.</summary>
        internal static void Command(string value)
        {
            Overrides.Clear();
            foreach (var pair in (value ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = pair.Split('=');
                if (kv.Length == 2 && long.TryParse(kv[0].Trim(), out long channel) && long.TryParse(kv[1].Trim(), out long seconds)
                    && seconds >= 0)
                    Overrides[channel] = seconds;
            }
            Debug.Log("[Ro3Emu.ChatCooldown] " + Overrides.Count + " channel override(s) from the server");
        }

        /// <summary>On logout: another server starts with the client's own cooldowns.</summary>
        internal static void ResetSession() => Overrides.Clear();

        private static readonly string[] LevelGetters = { "GetLV", "GetLv", "GetLevel", "GetOpenLv", "GetOpenLV", "GetNeedLv", "GetLimitLv" };
        private static readonly string[] RowGetters = { "GetData", "GetRow", "GetConfig", "Get", "GetItem", "GetDataById", "GetById", "GetCfg" };
        private static readonly IdLookup NoLevelWrapper = (self, id) => 0L;

        /// <summary>
        /// Hybrid (RO1 rules): every chat channel from level 1 (World asked ChatChannelConfig._iLV 10). Level getters of
        /// the config class answer 0, and the rows themselves get _iLV 0 when a row getter hands them out. The class's
        /// keys are logged, to find the right names if neither exists.
        /// </summary>
        private static void HybridNoChannelLevel(Obf_R.Obf_ff config, Obf_R.Obf_ff global)
        {
            var keys = new List<string>();
            try { foreach (var k in config.Obf_PuA()) keys.Add(k?.ToString()); } catch (Exception e) { keys.Add("<" + e.GetType().Name + ">"); }
            Debug.Log("[Ro3Emu.ChatCooldown] config keys: " + string.Join(",", keys) + " | methods: " + string.Join(",", Methods(global, config)));
            foreach (var name in LevelGetters)
            {
                if (config.Obf_RuA<Obf_R.Obf_Ef>(name) == null) continue;
                config.Obf_luA<string, IdLookup>(name, NoLevelWrapper);
                Debug.Log("[Ro3Emu.ChatCooldown] channel level " + name + " -> 0");
            }
            int rows = 0;
            foreach (var name in RowGetters)
            {
                Obf_R.Obf_Ef getter;
                try { getter = config.Obf_RuA<Obf_R.Obf_Ef>(name); } catch { continue; }
                if (getter == null) continue;
                for (long id = 1; id <= 12; id++)
                {
                    try
                    {
                        var res = getter.Obf_HuA(config, id);
                        if (res != null && res.Length > 0 && res[0] is Obf_R.Obf_ff row && row.Obf_RuA<object>("_iLV") != null)
                        {
                            row.Obf_luA<string, object>("_iLV", 0L);
                            rows++;
                        }
                    }
                    catch { }
                }
                if (rows > 0) { Debug.Log("[Ro3Emu.ChatCooldown] " + rows + " channel row(s) via " + name + ": _iLV -> 0"); break; }
            }
            // The rows may also be plain entries of the class table, keyed by id.
            if (rows == 0)
                for (long id = 1; id <= 12; id++)
                {
                    try
                    {
                        if (config.Obf_ruA<long, Obf_R.Obf_ff>(id) is Obf_R.Obf_ff row && row.Obf_RuA<object>("_iLV") != null)
                        {
                            row.Obf_luA<string, object>("_iLV", 0L);
                            rows++;
                        }
                    }
                    catch { }
                }
            if (rows > 0) Debug.Log("[Ro3Emu.ChatCooldown] channel rows _iLV -> 0: " + rows);
            try
            {
                var helper = global?.Obf_RuA<Obf_R.Obf_ff>("LC_ChatHelper");
                _openInput = helper?.Obf_RuA<Obf_R.Obf_Ef>("CheckChannelOpenInputCondition");
                _speakLimit = helper?.Obf_RuA<Obf_R.Obf_Ef>("CheckChannelSpeakLimit");
                if (_openInput != null) helper.Obf_luA<string, Any3>("CheckChannelOpenInputCondition", OpenInputWrapper);
                if (_speakLimit != null) helper.Obf_luA<string, Any3>("CheckChannelSpeakLimit", SpeakLimitWrapper);
                Debug.Log("[Ro3Emu.ChatCooldown] hybrid chat gates: open input " + (_openInput != null) + ", speak limit " + (_speakLimit != null));
            }
            catch (Exception e) { Debug.LogWarning("[Ro3Emu.ChatCooldown] chat gates not wrapped: " + e.Message); }
            try
            {
                var chat = global?.Obf_RuA<Obf_R.Obf_ff>("LC_ChatHelper");
                var chatKeys = new List<string>();
                if (chat != null) chatKeys.AddRange(Methods(global, chat));
                Debug.Log("[Ro3Emu.ChatCooldown] LC_ChatHelper keys: " + string.Join(",", chatKeys));
            }
            catch (Exception e) { Debug.Log("[Ro3Emu.ChatCooldown] LC_ChatHelper keys: " + e.GetType().Name); }
        }

        /// <summary>Names a class answers through its metatables' __index tables (BaseClass vtbl, super), with next/getmetatable.</summary>
        internal static List<string> Methods(Obf_R.Obf_ff global, Obf_R.Obf_ff table)
        {
            var names = new List<string>();
            var next = global?.Obf_RuA<Obf_R.Obf_Ef>("next");
            var getMeta = global?.Obf_RuA<Obf_R.Obf_Ef>("getmetatable");
            if (next == null || getMeta == null) return names;
            var seen = new HashSet<Obf_R.Obf_ff>();
            var queue = new Queue<Obf_R.Obf_ff>();
            queue.Enqueue(table);
            while (queue.Count > 0 && seen.Count < 12)
            {
                var t = queue.Dequeue();
                if (t == null || !seen.Add(t)) continue;
                object key = null;
                for (int guard = 0; guard < 2000; guard++)
                {
                    var pair = next.Obf_HuA(t, key);
                    if (pair == null || pair.Length == 0 || pair[0] == null) break;
                    key = pair[0];
                    if (pair.Length > 1 && pair[1] is Obf_R.Obf_Ef && key is string name && !names.Contains(name)) names.Add(name);
                    if (pair.Length > 1 && pair[1] is Obf_R.Obf_ff sub && key is string sk && (sk == "super" || sk == "__index" || sk.Contains("vtbl"))) queue.Enqueue(sub);
                }
                var meta = getMeta.Obf_HuA(t);
                if (meta != null && meta.Length > 0 && meta[0] is Obf_R.Obf_ff mt)
                {
                    queue.Enqueue(mt);
                    if (mt.Obf_RuA<object>("__index") is Obf_R.Obf_ff index) queue.Enqueue(index);
                }
            }
            return names;
        }

        public delegate object Any3(object a, object b, object c);
        private static Obf_R.Obf_Ef _openInput, _speakLimit;
        private static readonly Any3 OpenInputWrapper = OpenInput, SpeakLimitWrapper = SpeakLimit;
        private static int _openLogged, _speakLogged;

        /// <summary>Hybrid (RO1 rules): every channel's input is open from level 1. The original's answer is logged a few
        /// times, to see what it checks.</summary>
        private static object OpenInput(object a, object b, object c)
        {
            if (_openLogged++ < 5)
            {
                try { Debug.Log("[Ro3Emu.ChatCooldown] CheckChannelOpenInputCondition(" + a + "," + b + "," + c + ") was " + Show(_openInput?.Obf_HuA(a, b, c))); }
                catch (Exception e) { Debug.Log("[Ro3Emu.ChatCooldown] CheckChannelOpenInputCondition original failed: " + e.Message); }
            }
            return true;
        }

        /// <summary>Passed through (its meaning is not known yet); the original's answer is logged.</summary>
        private static object SpeakLimit(object a, object b, object c)
        {
            var res = _speakLimit?.Obf_HuA(a, b, c);
            if (_speakLogged++ < 5) Debug.Log("[Ro3Emu.ChatCooldown] CheckChannelSpeakLimit(" + a + "," + b + "," + c + ") = " + Show(res));
            return res != null && res.Length > 0 ? res[0] : null;
        }

        private static string Show(object[] res) => res == null ? "null" : "[" + string.Join(",", res) + "]";

        private static object Cooldown(object self, object id)
        {
            if (Overrides.Count > 0 && Channel(id) is long channel && Overrides.TryGetValue(channel, out long seconds)) return seconds;
            var res = _getCd?.Obf_HuA(self, id);
            return res != null && res.Length > 0 ? res[0] : null;
        }

        private static long? Channel(object id)
        {
            switch (id)
            {
                case long l: return l;
                case int i: return i;
                case double d: return (long)d;
                default: return null;
            }
        }
    }
}
