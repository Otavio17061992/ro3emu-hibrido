using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// The character select screen (LC_SelectRoleManager, scene objects under "SelectRoleRoot") draws the roles from the
    /// login role list, before any game connection, so no 77022 reaches it. The local player's dyes are remembered per
    /// role id in a file of the client's persistent data whenever 77022 names them in game, and the select screen's role
    /// models wear them.
    /// <list type="bullet">
    /// <item>role list: Lua_AssetManager:GetInstance().m_kPlayer:GetRoleList(), entries romsg.RoleBaseInfo ("id");</item>
    /// <item>role model: the nodes under SelectRoleRoot/SelectRoleNode (RoleNode1..) that hold a Model_Hair_* / Model_Body_*
    /// renderer, in order, are the roles in list order (inferred: the model is parented there, SetSceneRoleModelParent; the
    /// screen has more nodes than roles). With one role and no such node, every role model under SelectRoleRoot is its.</item>
    /// </list>
    /// What was found is logged once, to check the guesses.
    /// </summary>
    internal static partial class ColorTint
    {
        private const string CacheFile = "ro3emu-dyes.txt";
        private static Dictionary<long, (byte Hair, byte Clothes)> _roleDyes;
        private static float _nextSelect;
        private static string _selectLogged;

        private static Dictionary<long, (byte Hair, byte Clothes)> RoleDyes => _roleDyes ??= LoadDyes();

        private static string CachePath => Path.Combine(Application.persistentDataPath, CacheFile);

        /// <summary>In game: keep the local player's dyes for the select screen.</summary>
        private static void RememberLocal(long me)
        {
            bool dyed = Wanted.TryGetValue(me, out var e) && (e.HairColor > 1 || e.ClothesColor > 1);
            bool known = RoleDyes.TryGetValue(me, out var old);
            if (dyed && known && old.Hair == e.HairColor && old.Clothes == e.ClothesColor) return;
            if (!dyed && !known) return;
            if (dyed) RoleDyes[me] = (e.HairColor, e.ClothesColor); else RoleDyes.Remove(me);
            SaveDyes();
        }

        private static Dictionary<long, (byte, byte)> LoadDyes()
        {
            var dyes = new Dictionary<long, (byte, byte)>();
            try
            {
                if (!File.Exists(CachePath)) return dyes;
                foreach (var line in File.ReadAllLines(CachePath))
                {
                    var parts = line.Split(' ');
                    if (parts.Length == 3 && long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long id)
                        && byte.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out byte hair)
                        && byte.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out byte clothes))
                        dyes[id] = (hair, clothes);
                }
            }
            catch (IOException e) { Debug.LogWarning("[Ro3Emu.Tint] dyes not read: " + e.Message); }
            return dyes;
        }

        private static void SaveDyes()
        {
            var lines = new List<string>();
            foreach (var kv in RoleDyes)
                lines.Add(kv.Key.ToString(CultureInfo.InvariantCulture) + " " + kv.Value.Hair.ToString(CultureInfo.InvariantCulture) + " "
                    + kv.Value.Clothes.ToString(CultureInfo.InvariantCulture));
            try { File.WriteAllLines(CachePath, lines); }
            catch (IOException e) { Debug.LogWarning("[Ro3Emu.Tint] dyes not saved: " + e.Message); }
        }

        /// <summary>Once a second while the select screen is up.</summary>
        private static void PaintSelectScreen()
        {
            if (Time.unscaledTime < _nextSelect) return;
            _nextSelect = Time.unscaledTime + PreviewIntervalSeconds;
            var root = GameObject.Find("SelectRoleRoot");
            if (root == null || RoleDyes.Count == 0) return;
            var nodes = root.transform.Find("SelectRoleNode");
            var roles = RoleList();
            if (nodes == null || roles == null) { LogSelect("no SelectRoleNode or role list"); return; }
            // the nodes that hold a role model, in order: the n-th role's model (the select screen has more nodes than roles)
            var held = new List<Transform>();
            for (int n = 0; n < nodes.childCount; n++)
                if (HasRoleModel(nodes.GetChild(n))) held.Add(nodes.GetChild(n));
            int count = roles.Obf_b;
            var found = new List<string>();
            for (int i = 1; i <= count; i++)
            {
                long id = LuaPatches.ToLong(roles.Obf_ruA<long, Obf_R.Obf_ff>(i)?.Obf_RuA<object>("id"));
                Transform model = held.Count == count ? held[i - 1] : count == 1 ? root.transform : null;
                found.Add(id + "->" + (model == null ? "?" : model.name));
                if (model == null || !RoleDyes.TryGetValue(id, out var dye)) continue;
                var hair = Pick(HairColors, dye.Hair);
                var clothes = Pick(ClothesColors, dye.Clothes);
                foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    int part = PartOf(renderer);
                    if (part != 0) PaintRenderer(OwnMaterials(renderer), part, hair, clothes);
                }
            }
            LogSelect("roles " + string.Join(", ", found) + ", " + held.Count + " of " + nodes.childCount + " node(s) hold a model");
        }

        private static bool HasRoleModel(Transform node)
        {
            foreach (var renderer in node.GetComponentsInChildren<Renderer>(false))
                if (PartOf(renderer) != 0) return true;
            return false;
        }
        private static Obf_R.Obf_ff RoleList()
        {
            var cls = LuaPatches.Global?.Obf_RuA<Obf_R.Obf_ff>("Lua_AssetManager");
            var res = cls?.Obf_RuA<Obf_R.Obf_Ef>("GetInstance")?.Obf_HuA(cls);
            var player = (res != null && res.Length > 0 ? res[0] as Obf_R.Obf_ff : null)?.Obf_RuA<Obf_R.Obf_ff>("m_kPlayer");
            var list = player?.Obf_RuA<Obf_R.Obf_Ef>("GetRoleList")?.Obf_HuA(player);
            return list != null && list.Length > 0 ? list[0] as Obf_R.Obf_ff : null;
        }

        private static void LogSelect(string what)
        {
            if (_selectLogged == what) return;
            _selectLogged = what;
            Debug.Log("[Ro3Emu.Tint] select screen: " + what);
        }
    }
}
