using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using Ro3Emu.Server.Data;
using Ro3Emu.Server.Data.Config;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// Maps rAthena RO1 monster and NPC class IDs (from PACKETVER 20200401 unit packets 0x09FE/0x09FF/0x09FD)
/// to RO3 <see cref="NPCConfig"/> template IDs, filters hidden/warp RO1 sprites, and supports optional
/// operator overrides in &lt;DataDir&gt;/rathena/model_map.json.
/// </summary>
public sealed partial class HybridModelMap
{
    public const long DefaultFallbackMonsterId = 5000001L; // Poring
    public const long DefaultFallbackNpcId = 100026L; // Young Man

    private static readonly FrozenSet<int> DefaultHiddenNpcJobs = new[]
    {
        45,    // JT_WARPNPC (RO3 keeps WorldNpcKind.Portal visuals)
        111,   // JT_CLEAR_NPC (invisible click trigger)
        139,   // JT_HIDDEN_WARP_NPC (invisible OnTouch area)
        32767, // JT_INVISIBLE
    }.ToFrozenSet();

    /// <summary>Verified RO1 pre-renewal mob IDs mapped to RO3 NPCConfig._iID (_iNPCType == 1).</summary>
    private static readonly FrozenDictionary<int, long> DefaultMonsters = new Dictionary<int, long>
    {
        [1001] = 5000022L, // Scorpion
        [1002] = 5000001L, // Poring (prt_fild08)
        [1004] = 5000051L, // Hornet
        [1005] = 5000019L, // Familiar
        [1007] = 5000003L, // Fabre (prt_fild08)
        [1008] = 5000035L, // Pupa (prt_fild08)
        [1009] = 5000008L, // Condor
        [1010] = 5000007L, // Willow
        [1011] = 5000005L, // Chonchon
        [1012] = 5000011L, // Roda Frog
        [1013] = 5000095L, // Wolf
        [1014] = 5000014L, // Spore
        [1015] = 5000054L, // Zombie
        [1016] = 5000066L, // Archer Skeleton
        [1018] = 5000016L, // Creamy
        [1019] = 5000083L, // Peco Peco
        [1020] = 5000025L, // Mandragora
        [1023] = 5000098L, // Orc Warrior
        [1024] = 5000012L, // Worm Tail
        [1025] = 5000028L, // Boa
        [1026] = 5000119L, // Munak
        [1028] = 5000052L, // Soldier Skeleton
        [1029] = 5000078L, // Isis
        [1031] = 5000023L, // Poporing
        [1032] = 5000067L, // Verit
        [1033] = 5000087L, // Elder Willow
        [1034] = 5000096L, // Thara Frog
        [1035] = 5000125L, // Hunter Fly
        [1036] = 5000122L, // Ghoul
        [1037] = 5000134L, // Side Winder
        [1038] = 5020011L, // Osiris (MVP)
        [1039] = 5020013L, // Baphomet (MVP)
        [1040] = 5000124L, // Golem
        [1041] = 5000053L, // Mummy
        [1042] = 5000104L, // Steel Chonchon
        [1044] = 5000068L, // Obeaune
        [1045] = 5000113L, // Marc
        [1046] = 5020017L, // Doppelganger (MVP)
        [1047] = 5000033L, // Peco Peco Egg
        [1048] = 5000034L, // Thief Bug Egg
        [1049] = 5000004L, // Picky
        [1050] = 5000006L, // Super Picky (Eggshell)
        [1051] = 5000015L, // Thief Bug
        [1052] = 5000010L, // Rocker
        [1053] = 5000024L, // Thief Bug Female
        [1054] = 5000026L, // Thief Bug Male
        [1055] = 5000050L, // Muka
        [1056] = 5000027L, // Smokie
        [1057] = 5000021L, // Yoyo
        [1058] = 5000112L, // Metaller
        [1059] = 5020010L, // Mistress (MVP)
        [1060] = 5000031L, // Bigfoot
        [1061] = 5000133L, // Nightmare
        [1063] = 5000002L, // Lunatic (prt_fild08)
        [1064] = 5000101L, // Megalodon
        [1065] = 5000148L, // Strouf
        [1066] = 5000094L, // Vadon
        [1068] = 5000058L, // Hydra
        [1069] = 5000115L, // Swordfish
        [1070] = 5000091L, // Kukre
        [1071] = 5000064L, // Pirate Skeleton
        [1073] = 5000141L, // Crab
        [1074] = 5000144L, // Shellfish
        [1076] = 5000084L, // Skeleton
        [1077] = 5000029L, // Poison Spore
        [1078] = 5000025L, // Red Plant (approx: Mandragora)
        [1079] = 5000025L, // Blue Plant (approx: Mandragora)
        [1080] = 5000025L, // Green Plant (approx: Mandragora)
        [1081] = 5000025L, // Yellow Plant (approx: Mandragora)
        [1082] = 5000025L, // White Plant (approx: Mandragora)
        [1083] = 5000025L, // Shining Plant (approx: Mandragora)
        [1084] = 5000014L, // Black Mushroom (approx: Spore)
        [1085] = 5000014L, // Red Mushroom (approx: Spore)
        [1086] = 5020002L, // Golden Thief Bug (MVP)
        [1087] = 5020004L, // Orc Hero (MVP)
        [1088] = 5100000L, // Vocal (Mini)
        [1089] = 5100010L, // Toad (Mini)
        [1090] = 5100002L, // Mastering (Mini)
        [1091] = 5100003L, // Dragon Fly (Mini)
        [1092] = 5100006L, // Vagabond Wolf (Mini)
        [1093] = 5100001L, // Eclipse (Mini)
        [1094] = 5000013L, // Ambernite
        [1095] = 5000057L, // Andre
        [1096] = 5020001L, // Angeling
        [1097] = 5000085L, // Ant Egg
        [1098] = 5000163L, // Anubis
        [1099] = 5000138L, // Argiope
        [1100] = 5000103L, // Argos
        [1101] = 5000073L, // Baphomet Jr.
        [1103] = 5000082L, // Caramel
        [1104] = 5000032L, // Coco
        [1105] = 5000055L, // Deniro
        [1106] = 5000162L, // Desert Wolf
        [1107] = 5000020L, // Baby Desert Wolf
        [1108] = 5000121L, // Deviace
        [1109] = 5000159L, // Deviruchi
        [1110] = 5000132L, // Dokebi
        [1111] = 5000063L, // Drainliar
        [1112] = 5020008L, // Drake (MVP)
        [1113] = 5000017L, // Drops (prt_fild08)
        [1114] = 5000048L, // Dustiness
        [1115] = 5020009L, // Eddga (MVP)
        [1116] = 5000049L, // Eggyra
        [1118] = 5000076L, // Flora
        [1119] = 5000072L, // Frilldora
        [1120] = 5100005L, // Ghostring (Mini)
        [1121] = 5000061L, // Giearth
        [1122] = 5000105L, // Goblin (Dagger)
        [1123] = 5000093L, // Goblin (Flail)
        [1124] = 5000092L, // Goblin (Axe)
        [1125] = 5000117L, // Goblin (Hammer)
        [1126] = 5000114L, // Goblin (Mace)
        [1127] = 5000126L, // Hode
        [1128] = 5000030L, // Horn
        [1129] = 5000131L, // Horong
        [1130] = 5000149L, // Jakk
        [1132] = 4940047L, // Khalitzburg
        [1133] = 5000164L, // Axe Kobold
        [1134] = 5000161L, // Hammer Kobold
        [1135] = 5000160L, // Mace Kobold
        [1138] = 5000069L, // Magnolia
        [1139] = 5000128L, // Mantis
        [1140] = 5000151L, // Marduk
        [1141] = 5000090L, // Marina
        [1142] = 5000107L, // Marine Sphere
        [1143] = 5000158L, // Marionette
        [1144] = 5000102L, // Marse
        [1145] = 5000060L, // Martin
        [1146] = 5000074L, // Matyr
        [1147] = 5020005L, // Maya (MVP)
        [1149] = 5000075L, // Minorous
        [1150] = 5020014L, // Moonlight Flower (MVP)
        [1151] = 5000106L, // Myst
        [1152] = 5000116L, // Orc Skeleton
        [1153] = 5000118L, // Orc Zombie
        [1154] = 5000153L, // Pasana
        [1155] = 5000157L, // Petite
        [1156] = 5000152L, // Sky Petite
        [1157] = 5020016L, // Pharaoh (MVP)
        [1158] = 5000108L, // Phen
        [1159] = 5020012L, // Phreeoni (MVP)
        [1160] = 5000056L, // Piere
        [1161] = 5000089L, // Plankton
        [1163] = 4940040L, // Raydric
        [1164] = 5000136L, // Requiem
        [1165] = 5000123L, // Sandman
        [1166] = 5000077L, // Savage
        [1167] = 5000009L, // Savage Babe
        [1169] = 5000062L, // Skeleton Worker
        [1170] = 5000127L, // Sohee
        [1174] = 5000081L, // Ladybug
        [1175] = 5000018L, // Tarou
        [1176] = 5000059L, // Vitata
        [1177] = 5000109L, // Zenorc
        [1178] = 5000135L, // Zerom
        [1179] = 5000100L, // Whisper
        [1180] = 5000137L, // Nine Tail
        [1188] = 5000079L, // Bongun
        [1189] = 5000139L, // Orc Archer
        [1190] = 5020006L, // Orc Lord (MVP)
        [1191] = 5000071L, // Mimic
        [1192] = 5000047L, // Wraith
        [1198] = 5100007L, // Dark Priest (Mini)
        [1201] = 4940069L, // Rybio
        [1208] = 4940058L, // Wander Man
        [1209] = 5000155L, // Cramp
        [1214] = 5000065L, // Choco
        [1215] = 5000156L, // Stem Worm
        [1216] = 5000140L, // Penomena
        [1242] = 5000088L, // Marin
        [1243] = 5000080L, // Sasquatch
        [1254] = 5000143L, // Raggler
        [1257] = 4940062L, // Injustice
        [1258] = 5000111L, // Goblin Archer
        [1259] = 5100008L, // Gryphon (Mini)
        [1261] = 5000150L, // Wild Rose
        [1263] = 5000154L, // Wind Ghost
        [1264] = 5000120L, // Merman
        [1266] = 5000145L, // Aster
        [1271] = 5000147L, // Alligator
        [1273] = 5000099L, // Orc Lady
        [1276] = 4940044L, // Raydric Archer
        [1277] = 5000070L, // Greatest General
        [1280] = 5000130L, // Goblin Steamrider
        [1282] = 5000165L, // Kobold Archer
        [1283] = 4940022L, // Chimera
        [1289] = 5100004L, // Maya Purple (Mini)
        [1293] = 5000171L, // Creamy Fear
        [1294] = 5000173L, // Killer Mantis
        [1296] = 5100009L, // Kobold Leader (Mini)
        [1297] = 5000168L, // Ancient Mummy
        [1299] = 5020007L, // Goblin Leader (MVP)
        [1306] = 5000172L, // Leib Olmai
        [1307] = 5100011L, // Cat o' Nine-Tail (Mini)
        [1380] = 5000129L, // Driller
        [1389] = 5020015L, // Dracula (MVP)
        [1392] = 5000046L, // Rotar Zairo
        [1494] = 5000110L, // Beetle King
        [1582] = 5020003L, // Deviling
        [1686] = 5000097L, // Orc Baby
        [1687] = 5000146L, // Grove
        [2198] = 5000170L, // King Dramoh
        [2201] = 5000167L, // Sropho
        [2202] = 5020018L, // Kraken (MVP)
        [2203] = 5000169L, // Pot Dofle
        [2204] = 5000166L, // Squidgitte
    }.ToFrozenDictionary();

    /// <summary>Verified RO1 NPC sprite IDs mapped to RO3 NPCConfig._iID (_iNPCType == 2).</summary>
    private static readonly FrozenDictionary<int, long> DefaultNpcs = new Dictionary<int, long>
    {
        [46] = 100026L, [47] = 100026L, [48] = 100026L, [49] = 100026L, [50] = 100026L,
        [51] = 100026L, [52] = 100026L, [53] = 100034L, // Inn / Healer
        [54] = 100026L, [55] = 100026L, [56] = 100026L, [57] = 100026L, [58] = 100026L,
        [59] = 100026L, [60] = 100026L, [61] = 100026L, [62] = 100026L,
        [63] = 100091L, // Blacksmith
        [66] = 100027L, [67] = 100027L, [68] = 100027L, [69] = 100027L, [70] = 100027L,
        [71] = 100027L, [72] = 100027L, [73] = 100027L, [74] = 100027L, [75] = 100027L,
        [76] = 100027L, [77] = 100027L, [78] = 100027L,
        [79] = 100034L, // Priest / Healer
        [85] = 100019L, [86] = 100019L, [87] = 100019L, [89] = 100019L, // Merchants / Dealers
        [90] = 100027L, [91] = 100034L, // Inn / Nurse
        [92] = 100027L, [93] = 100027L, [94] = 100027L, [95] = 100027L, [96] = 100027L,
        [97] = 100026L, [98] = 100019L, [99] = 100026L, [100] = 100026L, [101] = 100027L,
        [102] = 100027L, [103] = 100027L, [104] = 100026L,
        [105] = 100182L, // Prontera Guard / Soldier
        [112] = 100001L, [113] = 100001L, [114] = 100001L, // Kafra Staff 1-3
        [115] = 100001L, [116] = 100001L, [117] = 100001L, // Kafra Staff 4-6
        [721] = 100034L, // Healer / Inn Attendant
        [726] = 100091L, // Refiner / Blacksmith
    }.ToFrozenDictionary();

    private readonly FrozenDictionary<int, long> _monsters;
    private readonly FrozenDictionary<int, long> _npcs;
    private readonly FrozenSet<int> _hiddenNpcs;

    public long FallbackMonsterId { get; }
    public long FallbackNpcId { get; }
    public IReadOnlyDictionary<int, long> Monsters => _monsters;
    public IReadOnlyDictionary<int, long> Npcs => _npcs;

    private HybridModelMap(
        FrozenDictionary<int, long> monsters,
        FrozenDictionary<int, long> npcs,
        FrozenSet<int> hiddenNpcs,
        long fallbackMonsterId,
        long fallbackNpcId)
    {
        _monsters = monsters;
        _npcs = npcs;
        _hiddenNpcs = hiddenNpcs;
        FallbackMonsterId = fallbackMonsterId;
        FallbackNpcId = fallbackNpcId;
    }

    public static HybridModelMap Default() =>
        new(DefaultMonsters, DefaultNpcs, DefaultHiddenNpcJobs, DefaultFallbackMonsterId, DefaultFallbackNpcId);

    /// <summary>Loads built-in defaults and merges optional &lt;dataDir&gt;/rathena/model_map.json overrides.</summary>
    public static HybridModelMap Load(string dataDir, ILogger? log = null)
    {
        string path = Path.Combine(dataDir, "rathena", "model_map.json");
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

    public bool IsHiddenNpc(int ro1Job) => ro1Job <= 0 || _hiddenNpcs.Contains(ro1Job);

    public long ResolveMonster(int ro1MobId, GameData? data = null) =>
        ResolveMonster(ro1MobId, out _, data);

    public long ResolveMonster(int ro1MobId, out bool isFallback, GameData? data = null) =>
        Resolve(_monsters, ro1MobId, FallbackMonsterId, out isFallback, data);

    public long ResolveNpc(int ro1NpcJob, GameData? data = null) =>
        ResolveNpc(ro1NpcJob, out _, data);

    public long ResolveNpc(int ro1NpcJob, out bool isFallback, GameData? data = null) =>
        Resolve(_npcs, ro1NpcJob, FallbackNpcId, out isFallback, data);

    /// <summary>Strips rAthena's hidden script tag suffix (e.g. "Kafra Employee#prt_01" -> "Kafra Employee").</summary>
    public static string CleanNpcName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        int hash = raw.IndexOf('#', StringComparison.Ordinal);
        return (hash >= 0 ? raw[..hash] : raw).Trim();
    }

    private static long Resolve(
        FrozenDictionary<int, long> table,
        int ro1Id,
        long fallbackId,
        out bool isFallback,
        GameData? data)
    {
        if (table.TryGetValue(ro1Id, out long mapped))
        {
            if (data is null || NPCConfig.Get(data, mapped).HasValue)
            {
                isFallback = false;
                return mapped;
            }
            if (NPCConfig.Get(data, fallbackId).HasValue)
            {
                isFallback = true;
                return fallbackId;
            }
            isFallback = false;
            return mapped;
        }
        isFallback = true;
        return fallbackId;
    }

    private static HybridModelMap MergeOverrides(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return Default();

        var monsters = new Dictionary<int, long>(DefaultMonsters);
        var npcs = new Dictionary<int, long>(DefaultNpcs);
        var hidden = new HashSet<int>(DefaultHiddenNpcJobs);
        long fallbackMonster = DefaultFallbackMonsterId;
        long fallbackNpc = DefaultFallbackNpcId;

        MergeMap(root, "monsters", monsters);
        MergeMap(root, "npcs", npcs);
        MergeHidden(root, hidden);
        if (TryPositiveLong(root, "fallbackMonster", out long fm)) fallbackMonster = fm;
        if (TryPositiveLong(root, "fallbackNpc", out long fn)) fallbackNpc = fn;

        return new(monsters.ToFrozenDictionary(), npcs.ToFrozenDictionary(), hidden.ToFrozenSet(), fallbackMonster, fallbackNpc);
    }

    private static void MergeMap(JsonElement root, string property, Dictionary<int, long> target)
    {
        if (!root.TryGetProperty(property, out var section) || section.ValueKind != JsonValueKind.Object) return;
        foreach (var entry in section.EnumerateObject())
        {
            if (int.TryParse(entry.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int key) &&
                key > 0 &&
                entry.Value.ValueKind == JsonValueKind.Number &&
                entry.Value.TryGetInt64(out long value) &&
                value > 0)
            {
                target[key] = value;
            }
        }
    }

    private static void MergeHidden(JsonElement root, HashSet<int> hidden)
    {
        if (!root.TryGetProperty("hiddenNpcs", out var section) || section.ValueKind != JsonValueKind.Array) return;
        foreach (var item in section.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out int id) && id > 0)
                hidden.Add(id);
        }
    }

    private static bool TryPositiveLong(JsonElement root, string property, out long value)
    {
        value = 0;
        return root.TryGetProperty(property, out var elem) &&
            elem.ValueKind == JsonValueKind.Number &&
            elem.TryGetInt64(out value) &&
            value > 0;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "HybridModelMap: ignoring invalid override file {Path}: {Error}")]
    private static partial void LogInvalidOverrideFile(ILogger log, string path, string error);
}
