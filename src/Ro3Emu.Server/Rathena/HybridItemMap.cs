using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using Ro3Emu.Server.Data;
using Ro3Emu.Server.Data.Config;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// Maps rAthena RO1 item IDs (from PACKETVER 20200401 floor drops 0x0ADD, inventory lists 0x0B09/0x0B0A,
/// and pickup acks 0x0A37) to RO3 <see cref="ItemConfig"/> IDs with per-type safe fallbacks and optional
/// operator overrides in &lt;DataDir&gt;/rathena/item_map.json.
/// </summary>
public sealed partial class HybridItemMap
{
    public const int DefaultFallbackConsumableId = 1000000; // Beginner Potion (type=2, use=1, lv=1)
    public const int DefaultFallbackEtcId = 1251015;        // Jellopy (type=9, stack=9999)
    public const int DefaultFallbackCardId = 1420300;       // Card: Poring (type=4, sub=400)
    public const int DefaultFallbackWeaponId = 2010121;     // Novice Dagger (type=5, lv=1)
    public const int DefaultFallbackArmorId = 2550120;      // Cotton Shirt (type=5, lv=1)
    public const long DefaultDropNpcTemplateId = 400220L;   // unit 100144 (the fx_collectlight_01 ground glow of 400039), zero-cond interact 40022001 "Pick up"

    // rAthena mmo.hpp enum item_types
    public const byte Ro1TypeHealing = 0;
    public const byte Ro1TypeUsable = 2;
    public const byte Ro1TypeEtc = 3;
    public const byte Ro1TypeArmor = 4;
    public const byte Ro1TypeWeapon = 5;
    public const byte Ro1TypeCard = 6;
    public const byte Ro1TypeAmmo = 10;
    public const byte Ro1TypeDelayConsume = 11;
    public const byte Ro1TypeCash = 18;

    /// <summary>
    /// Verified RO1 pre-renewal item IDs mapped to RO3 ItemConfig._iID. Every usable/healing item maps to a
    /// Lv.1 RO3 consumable (_iType=2, _iIsUse=1, _iLevelNeed&lt;=1) so low-level characters can drink/use it.
    /// </summary>
    private static readonly FrozenDictionary<int, int> DefaultItems = new Dictionary<int, int>
    {
        // Healing potions & foods (all Lv.1 _iIsUse=1 consumables)
        [501] = 1000000,   // Red Potion -> Beginner Potion (RO3 Red Potion 1001102 requires Lv.40)
        [502] = 1000001,   // Orange Potion
        [503] = 1000002,   // Yellow Potion
        [504] = 1000003,   // White Potion
        [505] = 1001000,   // Blue Potion
        [506] = 1001301,   // Green Potion -> Panacea (Lv.1 usable)
        [512] = 1000000,   // Apple
        [513] = 1000000,   // Banana
        [514] = 1001000,   // Grape (SP recovery)
        [515] = 1000000,   // Carrot
        [516] = 1000000,   // Sweet Potato
        [517] = 1000001,   // Meat
        [518] = 1001500,   // Honey (HP+SP recovery)
        [519] = 1000000,   // Milk
        [525] = 1001301,   // Panacea
        [526] = 1001301,   // Royal Jelly
        [528] = 1000000,   // Monster's Feed
        [569] = 1000000,   // Novice Potion
        [578] = 1001000,   // Strawberry (SP recovery)

        // Usables & wings (all Lv.1 _iIsUse=1)
        [601] = 1002001,   // Fly Wing
        [602] = 1002000,   // Butterfly Wing
        [604] = 1002002,   // Dead Branch
        [645] = 1000100,   // Concentration Potion
        [656] = 1000100,   // Awakening Potion
        [657] = 1000100,   // Berserk Potion
        [12103] = 1002003, // Bloody Branch

        // prt_fild08 & early-game monster drops, gems & ores (_iType=9)
        [705] = 1251016,   // Clover -> Three-Leaf Clover
        [706] = 1253002,   // Four Leaf Clover
        [713] = 1251007,   // Empty Bottle
        [730] = 1251000,   // 1carat Diamond
        [731] = 1251000,   // 2carat Diamond
        [732] = 1251022,   // 3carat Diamond -> Cracked Diamond
        [909] = 1251015,   // Jellopy (Poring / Drops)
        [910] = 1251009,   // Garlet
        [911] = 1251024,   // Scell
        [912] = 1251013,   // Zargon
        [914] = 1252008,   // Fluff (Fabre / Lunatic) -> Soft Feather
        [915] = 1251012,   // Chrysalis (Pupa) -> Solid Shell
        [919] = 1251018,   // Animal Skin
        [932] = 1251011,   // Skel-Bone -> Skeleton Bone
        [935] = 1251012,   // Shell (Chonchon / Pupa) -> Solid Shell
        [938] = 1251019,   // Sticky Mucus (Poring / Poporing)
        [949] = 1251017,   // Feather (Lunatic / Picky / Condor)
        [955] = 1251010,   // Worm Peeling
        [984] = 1200000,   // Oridecon
        [985] = 1200002,   // Elunium
        [998] = 1292010,   // Iron -> Iron Ingot
        [999] = 1243007,   // Steel
        [1002] = 1291010,  // Iron Ore
        [1003] = 1291020,  // Coal -> Coal Ore
        [1019] = 1251006,  // Trunk
        [7053] = 1251008,  // Cyfar
        [7054] = 1251002,  // Brigan

        // Ammo
        [1750] = 1242001,  // Arrow (stackable 9999)

        // Early-game cards (_iType=4, _iSubType=400)
        [4001] = 1420300,  // Poring Card
        [4002] = 1420102,  // Fabre Card
        [4003] = 1420303,  // Pupa Card
        [4004] = 1420103,  // Drops Card
        [4006] = 1420100,  // Lunatic Card
        [4007] = 1420301,  // Picky Card
        [4008] = 1420500,  // Chonchon Card
        [4010] = 1420700,  // Willow Card
        [4012] = 1420305,  // Roda Frog Card
        [4013] = 1420400,  // Condor Card
        [4014] = 1420306,  // Thief Bug Card
        [4016] = 1420304,  // Rocker Card
        [4019] = 1420601,  // Spore Card
        [4022] = 1420108,  // Hornet Card
        [4025] = 1420604,  // Poporing Card
        [4029] = 1430107,  // Wolf Card

        // Beginner & early-game weapons (_iType=5)
        [1101] = 2020120,  // Sword
        [1107] = 2020220,  // Blade
        [1201] = 2010121,  // Knife -> Novice Dagger
        [1204] = 2010220,  // Cutter
        [1207] = 2010120,  // Main Gauche -> Dagger
        [1501] = 2080130,  // Club
        [1504] = 2080230,  // Mace
        [1601] = 2090120,  // Rod
        [1701] = 2110120,  // Bow
        [1704] = 2110220,  // Composite Bow
        [13041] = 2010121, // Novice Main-Gauche -> Novice Dagger

        // Beginner & early-game armor/shields/shoes (_iType=5)
        [2101] = 2500120,  // Guard
        [2103] = 2500220,  // Buckler
        [2301] = 2550120,  // Cotton Shirt
        [2305] = 2550430,  // Adventurer's Suit
        [2309] = 2550330,  // Coat
        [2393] = 2550120,  // Novice Adventurer's Suit -> Cotton Shirt
        [2401] = 2650120,  // Sandals
        [2403] = 2650220,  // Shoes
    }.ToFrozenDictionary();

    private readonly FrozenDictionary<int, int> _items;

    public int FallbackConsumableId { get; }
    public int FallbackEtcId { get; }
    public int FallbackCardId { get; }
    public int FallbackWeaponId { get; }
    public int FallbackArmorId { get; }
    public long DropNpcTemplateId { get; }
    public IReadOnlyDictionary<int, int> Items => _items;

    private HybridItemMap(
        FrozenDictionary<int, int> items,
        int fallbackConsumableId,
        int fallbackEtcId,
        int fallbackCardId,
        int fallbackWeaponId,
        int fallbackArmorId,
        long dropNpcTemplateId)
    {
        _items = items;
        FallbackConsumableId = fallbackConsumableId;
        FallbackEtcId = fallbackEtcId;
        FallbackCardId = fallbackCardId;
        FallbackWeaponId = fallbackWeaponId;
        FallbackArmorId = fallbackArmorId;
        DropNpcTemplateId = dropNpcTemplateId;
    }

    public static HybridItemMap Default() => new(
        DefaultItems,
        DefaultFallbackConsumableId,
        DefaultFallbackEtcId,
        DefaultFallbackCardId,
        DefaultFallbackWeaponId,
        DefaultFallbackArmorId,
        DefaultDropNpcTemplateId);

    /// <summary>Loads built-in defaults and merges optional &lt;dataDir&gt;/rathena/item_map.json overrides.</summary>
    public static HybridItemMap Load(string dataDir, ILogger? log = null)
    {
        string path = Path.Combine(dataDir, "rathena", "item_map.json");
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

    /// <summary>Whether an RO1 item type byte is a consumable/usable item forwarded via CZ_USE_ITEM2 (0x0439).</summary>
    public static bool IsUsableRo1Type(byte ro1ItemType) =>
        ro1ItemType is Ro1TypeHealing or Ro1TypeUsable or Ro1TypeDelayConsume or Ro1TypeCash;

    public int FallbackForType(byte ro1ItemType) => ro1ItemType switch
    {
        Ro1TypeHealing or Ro1TypeUsable or Ro1TypeDelayConsume or Ro1TypeCash => FallbackConsumableId,
        Ro1TypeCard => FallbackCardId,
        Ro1TypeWeapon => FallbackWeaponId,
        Ro1TypeArmor => FallbackArmorId,
        _ => FallbackEtcId,
    };

    public int Resolve(int ro1ItemId, byte ro1ItemType, GameData? data = null) =>
        Resolve(ro1ItemId, ro1ItemType, out _, data);

    public int Resolve(int ro1ItemId, byte ro1ItemType, out bool isFallback, GameData? data = null)
    {
        int fallbackId = FallbackForType(ro1ItemType);
        if (_items.TryGetValue(ro1ItemId, out int mapped))
        {
            if (data is null || ItemConfig.Get(data, mapped).HasValue)
            {
                isFallback = false;
                return mapped;
            }
            if (ItemConfig.Get(data, fallbackId).HasValue)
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

    private static HybridItemMap MergeOverrides(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return Default();

        var items = new Dictionary<int, int>(DefaultItems);
        int fallbackConsumable = DefaultFallbackConsumableId;
        int fallbackEtc = DefaultFallbackEtcId;
        int fallbackCard = DefaultFallbackCardId;
        int fallbackWeapon = DefaultFallbackWeaponId;
        int fallbackArmor = DefaultFallbackArmorId;
        long dropNpc = DefaultDropNpcTemplateId;

        MergeMap(root, "items", items);
        if (TryPositiveInt(root, "fallbackConsumable", out int fc)) fallbackConsumable = fc;
        if (TryPositiveInt(root, "fallbackEtc", out int fe)) fallbackEtc = fe;
        if (TryPositiveInt(root, "fallbackCard", out int fcd)) fallbackCard = fcd;
        if (TryPositiveInt(root, "fallbackWeapon", out int fw)) fallbackWeapon = fw;
        if (TryPositiveInt(root, "fallbackArmor", out int fa)) fallbackArmor = fa;
        if (TryPositiveLong(root, "dropNpcTemplateId", out long dn)) dropNpc = dn;

        return new(items.ToFrozenDictionary(), fallbackConsumable, fallbackEtc, fallbackCard, fallbackWeapon, fallbackArmor, dropNpc);
    }

    private static void MergeMap(JsonElement root, string property, Dictionary<int, int> target)
    {
        if (!root.TryGetProperty(property, out var section) || section.ValueKind != JsonValueKind.Object) return;
        foreach (var entry in section.EnumerateObject())
        {
            if (int.TryParse(entry.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int key) &&
                key > 0 &&
                entry.Value.ValueKind == JsonValueKind.Number &&
                entry.Value.TryGetInt32(out int value) &&
                value > 0)
            {
                target[key] = value;
            }
        }
    }

    private static bool TryPositiveInt(JsonElement root, string property, out int value)
    {
        value = 0;
        return root.TryGetProperty(property, out var elem) &&
            elem.ValueKind == JsonValueKind.Number &&
            elem.TryGetInt32(out value) &&
            value > 0;
    }

    private static bool TryPositiveLong(JsonElement root, string property, out long value)
    {
        value = 0;
        return root.TryGetProperty(property, out var elem) &&
            elem.ValueKind == JsonValueKind.Number &&
            elem.TryGetInt64(out value) &&
            value > 0;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "HybridItemMap: ignoring invalid override file {Path}: {Error}")]
    private static partial void LogInvalidOverrideFile(ILogger log, string path, string error);
}
