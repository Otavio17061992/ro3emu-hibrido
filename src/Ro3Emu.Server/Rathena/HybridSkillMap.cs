using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Ro3Emu.Server.Rathena;

/// <summary>Target classification for RO1 skills, matching HybridSkillProtocol.Target* wire values.</summary>
public enum Ro1TargetHint : byte
{
    Passive = 0,
    Enemy = 1,
    Ground = 2,
    Self = 3,
    Support = 4,
}

/// <summary>RO1 skill metadata and primary RO3 SkillConfig group mapping.</summary>
public sealed record Ro1SkillEntry(
    int Ro3Group,
    int Ro3MaxLevel,
    string Name,
    Ro1TargetHint TargetHint,
    bool IsHeal = false,
    bool IsBuff = false);

/// <summary>
/// Maps classic pre-renewal RO1 skills to verified RO3 SkillConfig groups, maps 0x09CA ground skill units to RO3
/// NPCConfig templates (1200001..1200020), supplies collision-free 6-slot fallback pools for bijective hotbar IDs,
/// and merges optional operator overrides from &lt;DataDir&gt;/rathena/skill_map.json.
/// </summary>
public sealed partial class HybridSkillMap
{
    private static readonly int[] EnemyPool = [10002, 11001, 12004, 13003, 14011, 15005];
    private static readonly int[] GroundPool = [12013, 13004, 15106, 16104, 12108, 12106];
    private static readonly int[] SelfPool = [10003, 11005, 12002, 14005, 15003, 16008];
    private static readonly int[] SupportPool = [14007, 14001, 14010, 14014, 14117, 14119];

    private static readonly int[][] AllPools = [EnemyPool, GroundPool, SelfPool, SupportPool];

    public static IReadOnlyList<int> FallbackEnemyGroups => EnemyPool;
    public static IReadOnlyList<int> FallbackGroundGroups => GroundPool;
    public static IReadOnlyList<int> FallbackSelfGroups => SelfPool;
    public static IReadOnlyList<int> FallbackSupportGroups => SupportPool;

    /// <summary>
    /// Built-in classic pre-renewal RO1 skill mappings verified against exported RO3 SkillConfig.json.
    /// Entries with Ro3Group = 0 resolve dynamically from the matching collision-free fallback pool when bound.
    /// </summary>
    private static readonly FrozenDictionary<int, Ro1SkillEntry> DefaultSkills = new Dictionary<int, Ro1SkillEntry>
    {
        // Novice
        [1] = new(0, 9, "Basic Skill", Ro1TargetHint.Passive),
        [142] = new(10003, 1, "First Aid", Ro1TargetHint.Self, IsHeal: true),
        [143] = new(0, 1, "Play Dead", Ro1TargetHint.Self),

        // Swordman
        [2] = new(0, 10, "Sword Mastery", Ro1TargetHint.Passive),
        [3] = new(0, 10, "Two-Handed Sword Mastery", Ro1TargetHint.Passive),
        [4] = new(0, 10, "Increase HP Recovery", Ro1TargetHint.Passive),
        [5] = new(11001, 10, "Bash", Ro1TargetHint.Enemy),
        [6] = new(11004, 10, "Provoke", Ro1TargetHint.Enemy),
        [7] = new(11002, 10, "Magnum Break", Ro1TargetHint.Self),
        [8] = new(11005, 10, "Endure", Ro1TargetHint.Self, IsBuff: true),
        [144] = new(0, 1, "Moving HP Recovery", Ro1TargetHint.Passive),
        [145] = new(0, 1, "Fatal Blow", Ro1TargetHint.Passive),
        [146] = new(0, 1, "Auto Berserk", Ro1TargetHint.Self, IsBuff: true),

        // Knight / Crusader
        [55] = new(0, 10, "Spear Mastery", Ro1TargetHint.Passive),
        [56] = new(11120, 10, "Pierce", Ro1TargetHint.Enemy),
        [57] = new(11108, 10, "Brandish Spear", Ro1TargetHint.Enemy),
        [58] = new(11109, 10, "Spear Stab", Ro1TargetHint.Enemy),
        [59] = new(11110, 5, "Spear Boomerang", Ro1TargetHint.Enemy),
        [60] = new(0, 10, "Two-Hand Quicken", Ro1TargetHint.Self, IsBuff: true),
        [61] = new(11105, 5, "Auto Counter", Ro1TargetHint.Self, IsBuff: true),
        [62] = new(11104, 10, "Bowling Bash", Ro1TargetHint.Enemy),
        [63] = new(0, 1, "Peco Peco Ride", Ro1TargetHint.Passive),
        [64] = new(0, 5, "Cavalier Mastery", Ro1TargetHint.Passive),
        [1001] = new(11108, 1, "Charge Attack", Ro1TargetHint.Enemy),
        [248] = new(0, 10, "Faith", Ro1TargetHint.Passive),
        [249] = new(11408, 10, "Auto Guard", Ro1TargetHint.Self, IsBuff: true),
        [250] = new(11409, 5, "Shield Charge", Ro1TargetHint.Enemy),
        [251] = new(11418, 5, "Shield Boomerang", Ro1TargetHint.Enemy),
        [252] = new(11410, 10, "Reflect Shield", Ro1TargetHint.Self, IsBuff: true),
        [253] = new(11411, 10, "Holy Cross", Ro1TargetHint.Enemy),
        [254] = new(11412, 10, "Grand Cross", Ro1TargetHint.Self),
        [255] = new(11413, 5, "Devotion", Ro1TargetHint.Support, IsBuff: true),
        [256] = new(0, 5, "Providence", Ro1TargetHint.Support, IsBuff: true),
        [257] = new(11415, 5, "Defender", Ro1TargetHint.Self, IsBuff: true),
        [258] = new(11414, 5, "Spear Quicken", Ro1TargetHint.Self, IsBuff: true),

        // Mage / Wizard
        [9] = new(0, 10, "Increase SP Recovery", Ro1TargetHint.Passive),
        [10] = new(12002, 1, "Sight", Ro1TargetHint.Self, IsBuff: true),
        [11] = new(12016, 10, "Napalm Beat", Ro1TargetHint.Enemy),
        [12] = new(12011, 5, "Safety Wall", Ro1TargetHint.Ground),
        [13] = new(12008, 10, "Soul Strike", Ro1TargetHint.Enemy),
        [14] = new(12006, 10, "Cold Bolt", Ro1TargetHint.Enemy),
        [15] = new(12014, 10, "Frost Diver", Ro1TargetHint.Enemy),
        [16] = new(12015, 10, "Stone Curse", Ro1TargetHint.Enemy),
        [17] = new(12012, 10, "Fire Ball", Ro1TargetHint.Enemy),
        [18] = new(12010, 10, "Fire Wall", Ro1TargetHint.Ground),
        [19] = new(12004, 10, "Fire Bolt", Ro1TargetHint.Enemy),
        [20] = new(12005, 10, "Lightning Bolt", Ro1TargetHint.Enemy),
        [21] = new(12013, 10, "Thunderstorm", Ro1TargetHint.Ground),
        [157] = new(0, 1, "Energy Coat", Ro1TargetHint.Self, IsBuff: true),
        [80] = new(12105, 10, "Fire Pillar", Ro1TargetHint.Ground),
        [81] = new(12101, 10, "Sightrasher", Ro1TargetHint.Self),
        [83] = new(12106, 10, "Meteor Storm", Ro1TargetHint.Ground),
        [84] = new(12102, 10, "Jupitel Thunder", Ro1TargetHint.Enemy),
        [85] = new(12107, 10, "Lord of Vermilion", Ro1TargetHint.Ground),
        [86] = new(0, 5, "Water Ball", Ro1TargetHint.Enemy),
        [87] = new(12010, 10, "Ice Wall", Ro1TargetHint.Ground),
        [88] = new(12103, 10, "Frost Nova", Ro1TargetHint.Self),
        [89] = new(12108, 10, "Storm Gust", Ro1TargetHint.Ground),
        [90] = new(12100, 5, "Earth Spike", Ro1TargetHint.Enemy),
        [91] = new(12109, 5, "Heaven's Drive", Ro1TargetHint.Ground),
        [92] = new(12104, 5, "Quagmire", Ro1TargetHint.Ground),
        [93] = new(0, 1, "Sense", Ro1TargetHint.Enemy),

        // Archer / Hunter
        [43] = new(0, 10, "Owl's Eye", Ro1TargetHint.Passive),
        [44] = new(0, 10, "Vulture's Eye", Ro1TargetHint.Passive),
        [45] = new(13006, 10, "Improve Concentration", Ro1TargetHint.Self, IsBuff: true),
        [46] = new(13003, 10, "Double Strafe", Ro1TargetHint.Enemy),
        [47] = new(13004, 10, "Arrow Shower", Ro1TargetHint.Ground),
        [147] = new(0, 1, "Arrow Crafting", Ro1TargetHint.Self),
        [148] = new(13005, 1, "Arrow Repel", Ro1TargetHint.Enemy),
        [115] = new(13106, 5, "Land Mine", Ro1TargetHint.Ground),
        [116] = new(13106, 5, "Ankle Snare", Ro1TargetHint.Ground),
        [117] = new(13109, 5, "Shockwave Trap", Ro1TargetHint.Ground),
        [118] = new(13108, 5, "Freezing Trap", Ro1TargetHint.Ground),
        [121] = new(13109, 5, "Blast Mine", Ro1TargetHint.Ground),
        [122] = new(13107, 5, "Claymore Trap", Ro1TargetHint.Ground),
        [123] = new(0, 1, "Remove Trap", Ro1TargetHint.Ground),
        [129] = new(13102, 5, "Blitz Beat", Ro1TargetHint.Enemy),
        [130] = new(13103, 4, "Detect", Ro1TargetHint.Ground),
        [131] = new(0, 5, "Spring Trap", Ro1TargetHint.Ground),
        [132] = new(0, 10, "Steel Crow", Ro1TargetHint.Passive),

        // Acolyte / Priest
        [22] = new(0, 10, "Divine Protection", Ro1TargetHint.Passive),
        [23] = new(0, 10, "Demon Bane", Ro1TargetHint.Passive),
        [24] = new(14005, 1, "Ruwach", Ro1TargetHint.Self, IsBuff: true),
        [25] = new(14017, 1, "Pneuma", Ro1TargetHint.Ground),
        [26] = new(0, 2, "Teleport", Ro1TargetHint.Self),
        [27] = new(0, 4, "Warp Portal", Ro1TargetHint.Ground),
        [28] = new(14007, 10, "Heal", Ro1TargetHint.Support, IsHeal: true),
        [29] = new(14010, 10, "Increase AGI", Ro1TargetHint.Support, IsBuff: true),
        [30] = new(14016, 1, "Decrease AGI", Ro1TargetHint.Enemy),
        [31] = new(0, 1, "Aqua Benedicta", Ro1TargetHint.Self),
        [32] = new(0, 10, "Signum Crucis", Ro1TargetHint.Self),
        [33] = new(14015, 5, "Angelus", Ro1TargetHint.Self, IsBuff: true),
        [34] = new(14001, 10, "Blessing", Ro1TargetHint.Support, IsBuff: true),
        [35] = new(14014, 1, "Cure", Ro1TargetHint.Support),
        [156] = new(14011, 1, "Holy Light", Ro1TargetHint.Enemy),
        [54] = new(14112, 4, "Resurrection", Ro1TargetHint.Support),
        [65] = new(0, 10, "Mace Mastery", Ro1TargetHint.Passive),
        [66] = new(14119, 5, "Impositio Manus", Ro1TargetHint.Support, IsBuff: true),
        [67] = new(14123, 3, "Suffragium", Ro1TargetHint.Support, IsBuff: true),
        [68] = new(14113, 1, "Aspersio", Ro1TargetHint.Support, IsBuff: true),
        [69] = new(0, 5, "B.S. Sacramenti", Ro1TargetHint.Ground),
        [70] = new(14115, 10, "Sanctuary", Ro1TargetHint.Ground, IsHeal: true),
        [71] = new(14014, 1, "Slow Poison", Ro1TargetHint.Support),
        [72] = new(14014, 1, "Status Recovery", Ro1TargetHint.Support),
        [73] = new(14117, 5, "Kyrie Eleison", Ro1TargetHint.Support, IsBuff: true),
        [74] = new(14105, 5, "Magnificat", Ro1TargetHint.Self, IsBuff: true),
        [75] = new(14106, 5, "Gloria", Ro1TargetHint.Self, IsBuff: true),
        [76] = new(14121, 5, "Lex Divina", Ro1TargetHint.Enemy),
        [77] = new(14118, 10, "Turn Undead", Ro1TargetHint.Enemy),
        [78] = new(14102, 1, "Lex Aeterna", Ro1TargetHint.Enemy),
        [79] = new(14109, 10, "Magnus Exorcismus", Ro1TargetHint.Ground),

        // Thief / Assassin / Assassin Cross
        [48] = new(0, 10, "Double Attack", Ro1TargetHint.Passive),
        [49] = new(0, 10, "Improve Dodge", Ro1TargetHint.Passive),
        [50] = new(0, 10, "Steal", Ro1TargetHint.Enemy),
        [51] = new(15003, 5, "Hiding", Ro1TargetHint.Self, IsBuff: true),
        [52] = new(15005, 10, "Envenom", Ro1TargetHint.Enemy),
        [53] = new(15007, 1, "Detoxify", Ro1TargetHint.Support),
        [149] = new(15006, 1, "Sand Attack", Ro1TargetHint.Enemy),
        [150] = new(15104, 1, "Back Slide", Ro1TargetHint.Self),
        [151] = new(0, 1, "Find Stone", Ro1TargetHint.Self),
        [152] = new(15006, 1, "Throw Stone", Ro1TargetHint.Enemy),
        [134] = new(0, 10, "Katar Mastery", Ro1TargetHint.Passive),
        [135] = new(15112, 5, "Cloaking", Ro1TargetHint.Self, IsBuff: true),
        [136] = new(15102, 10, "Sonic Blow", Ro1TargetHint.Enemy),
        [137] = new(15109, 5, "Grimtooth", Ro1TargetHint.Enemy),
        [138] = new(15111, 10, "Enchant Poison", Ro1TargetHint.Self, IsBuff: true),
        [139] = new(15111, 10, "Poison React", Ro1TargetHint.Self, IsBuff: true),
        [140] = new(15106, 10, "Venom Dust", Ro1TargetHint.Ground),
        [141] = new(15110, 10, "Venom Splasher", Ro1TargetHint.Enemy),
        [378] = new(15211, 5, "Enchant Deadly Poison", Ro1TargetHint.Self, IsBuff: true),
        [379] = new(15210, 10, "Soul Destroyer", Ro1TargetHint.Enemy),
        [406] = new(15229, 10, "Meteor Assault", Ro1TargetHint.Self),

        // Merchant / Blacksmith
        [36] = new(0, 10, "Enlarge Weight Limit", Ro1TargetHint.Passive),
        [37] = new(0, 10, "Discount", Ro1TargetHint.Passive),
        [38] = new(0, 10, "Overcharge", Ro1TargetHint.Passive),
        [39] = new(0, 10, "Pushcart", Ro1TargetHint.Passive),
        [40] = new(0, 1, "Item Appraisal", Ro1TargetHint.Self),
        [41] = new(0, 10, "Vending", Ro1TargetHint.Self),
        [42] = new(16007, 5, "Mammonite", Ro1TargetHint.Enemy),
        [153] = new(16006, 1, "Cart Revolution", Ro1TargetHint.Enemy),
        [154] = new(0, 1, "Change Cart", Ro1TargetHint.Self),
        [155] = new(16008, 1, "Crazy Uproar", Ro1TargetHint.Self, IsBuff: true),
        [110] = new(16104, 5, "Hammerfall", Ro1TargetHint.Ground),
        [111] = new(16105, 5, "Adrenaline Rush", Ro1TargetHint.Self, IsBuff: true),
        [112] = new(16105, 5, "Weapon Perfection", Ro1TargetHint.Self, IsBuff: true),
        [113] = new(16106, 5, "Power Thrust", Ro1TargetHint.Self, IsBuff: true),
        [114] = new(16107, 5, "Maximize Power", Ro1TargetHint.Self, IsBuff: true),
    }.ToFrozenDictionary();

    /// <summary>
    /// 0x09CA e_skill_unit_id mappings to RO3 NPCConfig ground-unit templates (1200001..1200020).
    /// Plan 06-02 A3 verifies every numeric UNT_* enum against C:\Ragnarok\2_Server\src\map\skill.hpp.
    /// </summary>
    private static readonly FrozenDictionary<int, int> DefaultGroundUnits = new Dictionary<int, int>
    {
        [0x7e] = 1200003, // UNT_SAFETYWALL
        [0x7f] = 1200004, // UNT_FIREWALL
        [0x85] = 1200020, // UNT_PNEUMA
        [0x86] = 1200001, // UNT_STORMGUST
        [0x87] = 1200002, // UNT_VERMILION
        [0x89] = 1200005, // UNT_METEOR / UNT_QUAGMIRE placeholder (verified in Plan 06-02 A3)
    }.ToFrozenDictionary();

    private readonly FrozenDictionary<int, Ro1SkillEntry> _skills;
    private readonly FrozenDictionary<int, int> _groundUnits;

    private HybridSkillMap(FrozenDictionary<int, Ro1SkillEntry> skills, FrozenDictionary<int, int> groundUnits)
    {
        _skills = skills;
        _groundUnits = groundUnits;
    }

    public FrozenDictionary<int, Ro1SkillEntry> Skills => _skills;
    public FrozenDictionary<int, int> GroundUnits => _groundUnits;

    public static HybridSkillMap Default() => new(DefaultSkills, DefaultGroundUnits);

    /// <summary>
    /// Loads built-in defaults and merges optional overrides from &lt;DataDir&gt;/rathena/skill_map.json.
    /// Missing or malformed JSON files fall back cleanly to built-in defaults.
    /// </summary>
    public static HybridSkillMap Load(string dataDir, ILogger<HybridSkillMap>? log = null)
    {
        string path = Path.Combine(dataDir, "rathena", "skill_map.json");
        if (!File.Exists(path)) return Default();
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            return MergeOverrides(doc.RootElement);
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            if (log is not null) LogInvalidOverrideFile(log, path, e.Message);
            return Default();
        }
    }

    public bool TryGet(int ro1SkillId, out Ro1SkillEntry? entry) => _skills.TryGetValue(ro1SkillId, out entry);

    public string ResolveDisplayName(int ro1SkillId, string? internalName = null)
    {
        if (_skills.TryGetValue(ro1SkillId, out Ro1SkillEntry? entry) && !string.IsNullOrWhiteSpace(entry.Name))
        {
            return entry.Name;
        }

        if (!string.IsNullOrWhiteSpace(internalName))
        {
            string formatted = PrettifyInternalName(internalName);
            if (formatted.Length > 0) return formatted;
        }

        return string.Create(CultureInfo.InvariantCulture, $"Skill #{ro1SkillId}");
    }

    public int? ResolveGroundUnitNpc(int skillUnitId) =>
        _groundUnits.TryGetValue(skillUnitId, out int npcTemplateId) ? npcTemplateId : null;

    /// <summary>
    /// Resolves a unique RO3 SkillConfig group for a bound hotbar slot, adding the chosen group to
    /// <paramref name="usedGroups"/> so all 6 WhellSkills slots remain bijective even for duplicate or unmapped skills.
    /// </summary>
    public int ResolveDistinctRo3Group(int ro1SkillId, Ro1TargetHint targetHint, ISet<int> usedGroups)
    {
        ArgumentNullException.ThrowIfNull(usedGroups);

        Ro1TargetHint effectiveHint = targetHint;
        if (_skills.TryGetValue(ro1SkillId, out Ro1SkillEntry? entry))
        {
            if (entry.Ro3Group > 0 && usedGroups.Add(entry.Ro3Group))
            {
                return entry.Ro3Group;
            }

            if (effectiveHint == Ro1TargetHint.Passive && entry.TargetHint != Ro1TargetHint.Passive)
            {
                effectiveHint = entry.TargetHint;
            }
        }

        int[] preferred = PoolForHint(effectiveHint);
        foreach (int candidate in preferred)
        {
            if (usedGroups.Add(candidate)) return candidate;
        }

        foreach (int[] pool in AllPools)
        {
            if (ReferenceEquals(pool, preferred)) continue;
            foreach (int candidate in pool)
            {
                if (usedGroups.Add(candidate)) return candidate;
            }
        }

        return EnemyPool[0];
    }

    private static int[] PoolForHint(Ro1TargetHint hint) => hint switch
    {
        Ro1TargetHint.Ground => GroundPool,
        Ro1TargetHint.Self => SelfPool,
        Ro1TargetHint.Support => SupportPool,
        _ => EnemyPool,
    };

    private static string PrettifyInternalName(string raw)
    {
        string trimmed = raw.Trim();
        int sep = trimmed.IndexOf('_');
        if (sep is >= 2 and <= 4 && sep + 1 < trimmed.Length && IsAsciiLetters(trimmed, 0, sep))
        {
            trimmed = trimmed[(sep + 1)..];
        }

        var sb = new StringBuilder(trimmed.Length);
        bool nextUpper = true;
        foreach (char c in trimmed)
        {
            if (c is '_' or '-')
            {
                if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
                nextUpper = true;
                continue;
            }

            sb.Append(nextUpper ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c));
            nextUpper = char.IsWhiteSpace(c);
        }

        return sb.ToString().Trim();
    }

    private static bool IsAsciiLetters(string value, int start, int length)
    {
        for (int i = 0; i < length; i++)
        {
            if (!char.IsAsciiLetter(value[start + i])) return false;
        }
        return true;
    }

    private static HybridSkillMap MergeOverrides(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return Default();

        var skills = new Dictionary<int, Ro1SkillEntry>(DefaultSkills);
        var groundUnits = new Dictionary<int, int>(DefaultGroundUnits);

        MergeSkillOverrides(root, skills);
        MergeGroundUnitOverrides(root, groundUnits);

        return new(skills.ToFrozenDictionary(), groundUnits.ToFrozenDictionary());
    }

    private static void MergeSkillOverrides(JsonElement root, Dictionary<int, Ro1SkillEntry> skills)
    {
        if (!root.TryGetProperty("skills", out JsonElement section) || section.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (JsonProperty entry in section.EnumerateObject())
        {
            if (!TryParsePositiveKey(entry.Name, out int skillId)) continue;
            skills.TryGetValue(skillId, out Ro1SkillEntry? existing);
            Ro1SkillEntry? parsed = ParseSkillEntry(skillId, entry.Value, existing);
            if (parsed is not null) skills[skillId] = parsed;
        }
    }

    private static Ro1SkillEntry? ParseSkillEntry(int skillId, JsonElement elem, Ro1SkillEntry? existing)
    {
        if (elem.ValueKind == JsonValueKind.Number && elem.TryGetInt32(out int group) && group >= 0)
        {
            return existing is not null
                ? existing with { Ro3Group = group }
                : new(group, 10, string.Create(CultureInfo.InvariantCulture, $"Skill #{skillId}"), Ro1TargetHint.Enemy);
        }

        if (elem.ValueKind != JsonValueKind.Object) return null;

        int ro3Group = existing?.Ro3Group ?? 0;
        if (elem.TryGetProperty("ro3Group", out JsonElement g) && g.ValueKind == JsonValueKind.Number && g.TryGetInt32(out int gv) && gv >= 0)
            ro3Group = gv;

        int maxLevel = existing?.Ro3MaxLevel ?? 10;
        if (elem.TryGetProperty("ro3MaxLevel", out JsonElement ml) && ml.ValueKind == JsonValueKind.Number && ml.TryGetInt32(out int mlv) && mlv > 0)
            maxLevel = mlv;

        string name = existing?.Name ?? string.Create(CultureInfo.InvariantCulture, $"Skill #{skillId}");
        if (elem.TryGetProperty("name", out JsonElement nm) && nm.ValueKind == JsonValueKind.String && nm.GetString() is { } nms && !string.IsNullOrWhiteSpace(nms))
            name = nms.Trim();

        Ro1TargetHint hint = existing?.TargetHint ?? Ro1TargetHint.Enemy;
        if (elem.TryGetProperty("targetHint", out JsonElement th) && TryParseTargetHint(th, out Ro1TargetHint parsedHint))
            hint = parsedHint;

        bool isHeal = existing?.IsHeal ?? false;
        if (elem.TryGetProperty("isHeal", out JsonElement ih) && ih.ValueKind is JsonValueKind.True or JsonValueKind.False)
            isHeal = ih.GetBoolean();

        bool isBuff = existing?.IsBuff ?? false;
        if (elem.TryGetProperty("isBuff", out JsonElement ib) && ib.ValueKind is JsonValueKind.True or JsonValueKind.False)
            isBuff = ib.GetBoolean();

        return new(ro3Group, maxLevel, name, hint, isHeal, isBuff);
    }

    private static bool TryParseTargetHint(JsonElement elem, out Ro1TargetHint hint)
    {
        hint = Ro1TargetHint.Enemy;
        if (elem.ValueKind == JsonValueKind.String && elem.GetString() is { } text && Enum.TryParse(text, ignoreCase: true, out Ro1TargetHint named))
        {
            hint = named;
            return true;
        }

        if (elem.ValueKind == JsonValueKind.Number && elem.TryGetByte(out byte raw) && raw <= (byte)Ro1TargetHint.Support)
        {
            hint = (Ro1TargetHint)raw;
            return true;
        }

        return false;
    }

    private static void MergeGroundUnitOverrides(JsonElement root, Dictionary<int, int> groundUnits)
    {
        if (!root.TryGetProperty("groundUnits", out JsonElement section) || section.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (JsonProperty entry in section.EnumerateObject())
        {
            if (TryParsePositiveKey(entry.Name, out int unitId)
                && entry.Value.ValueKind == JsonValueKind.Number
                && entry.Value.TryGetInt32(out int npcTemplateId)
                && npcTemplateId > 0)
            {
                groundUnits[unitId] = npcTemplateId;
            }
        }
    }

    private static bool TryParsePositiveKey(string raw, out int value)
    {
        if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return int.TryParse(raw.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value) && value > 0;
        }

        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value > 0;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "HybridSkillMap: ignoring invalid override file {Path}: {Error}")]
    private static partial void LogInvalidOverrideFile(ILogger log, string path, string error);
}
