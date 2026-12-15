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

    /// <summary>
    /// Authentic RO1 pre-renewal display names for built-in mapped items plus common Prontera shop wares so NPC
    /// buy/sell and Kafra storage windows show real RO1 names (e.g. "Red Potion", not "Beginner Potion").
    /// </summary>
    private static readonly FrozenDictionary<int, string> DefaultNames = new Dictionary<int, string>
    {
        // Potions, herbs & consumables
        [501] = "Red Potion", [502] = "Orange Potion", [503] = "Yellow Potion", [504] = "White Potion", [505] = "Blue Potion",
        [506] = "Green Potion", [507] = "Red Herb", [508] = "Yellow Herb", [509] = "White Herb", [510] = "Blue Herb",
        [511] = "Green Herb", [512] = "Apple", [513] = "Banana", [514] = "Grape", [515] = "Carrot", [516] = "Sweet Potato",
        [517] = "Meat", [518] = "Honey", [519] = "Milk", [522] = "Mastela Fruit", [525] = "Panacea", [526] = "Royal Jelly",
        [528] = "Monster's Feed", [537] = "Pet Food", [569] = "Novice Potion", [578] = "Strawberry",
        [601] = "Fly Wing", [602] = "Butterfly Wing", [603] = "Old Blue Box", [604] = "Dead Branch", [610] = "Yggdrasil Leaf",
        [611] = "Magnifier", [645] = "Concentration Potion", [656] = "Awakening Potion", [657] = "Berserk Potion",
        [12103] = "Bloody Branch",

        // Monster drops, gems & ores
        [705] = "Clover", [706] = "Four Leaf Clover", [713] = "Empty Bottle", [730] = "1carat Diamond", [731] = "2carat Diamond",
        [732] = "3carat Diamond", [909] = "Jellopy", [910] = "Garlet", [911] = "Scell", [912] = "Zargon", [914] = "Fluff",
        [915] = "Chrysalis", [919] = "Animal Skin", [932] = "Skel-Bone", [935] = "Shell", [938] = "Sticky Mucus",
        [949] = "Feather", [955] = "Worm Peeling", [984] = "Oridecon", [985] = "Elunium", [998] = "Iron", [999] = "Steel",
        [1002] = "Iron Ore", [1003] = "Coal", [1019] = "Trunk", [7053] = "Cyfar", [7054] = "Brigan",

        // Ammo
        [1750] = "Arrow", [1751] = "Silver Arrow", [1752] = "Fire Arrow", [1753] = "Steel Arrow",

        // Early-game cards
        [4001] = "Poring Card", [4002] = "Fabre Card", [4003] = "Pupa Card", [4004] = "Drops Card", [4006] = "Lunatic Card",
        [4007] = "Picky Card", [4008] = "Chonchon Card", [4010] = "Willow Card", [4012] = "Roda Frog Card", [4013] = "Condor Card",
        [4014] = "Thief Bug Card", [4016] = "Rocker Card", [4019] = "Spore Card", [4022] = "Hornet Card", [4025] = "Poporing Card",
        [4029] = "Wolf Card",

        // Weapons (beginner & Prontera dealers)
        [1101] = "Sword", [1104] = "Falchion", [1107] = "Blade", [1110] = "Broad Sword", [1113] = "Scimiter", [1116] = "Katana",
        [1119] = "Tsurugi", [1122] = "Ring Pommel Saber", [1123] = "Haedonggum", [1126] = "Saber", [1129] = "Flamberge",
        [1201] = "Knife", [1204] = "Cutter", [1207] = "Main Gauche", [1210] = "Dirk", [1213] = "Dagger", [1216] = "Stiletto",
        [1219] = "Gladius", [1222] = "Damascus", [1301] = "Axe", [1304] = "Orcish Axe", [1351] = "Battle Axe", [1354] = "Hammer",
        [1401] = "Javelin", [1404] = "Spear", [1407] = "Pike", [1410] = "Lance",
        [1501] = "Club", [1504] = "Mace", [1507] = "Smasher", [1510] = "Flail", [1513] = "Morning Star", [1516] = "Sword Mace",
        [1519] = "Chain", [1520] = "Stunner",
        [1601] = "Rod", [1604] = "Wand", [1607] = "Staff", [1610] = "Arc Wand", [1613] = "Mighty Staff",
        [1701] = "Bow", [1704] = "Composite Bow", [1707] = "Great Bow", [1710] = "Crossbow", [1713] = "Arbalest",
        [1714] = "Gakkung Bow", [1718] = "Hunter Bow", [13041] = "Novice Main-Gauche",

        // Armor, shields, headgear, garments, shoes & accessories
        [2101] = "Guard", [2103] = "Buckler", [2105] = "Shield",
        [2201] = "Sunglasses", [2203] = "Glasses", [2208] = "Ribbon", [2211] = "Bandana", [2212] = "Eye Patch",
        [2216] = "Biretta", [2218] = "Flu Mask", [2220] = "Hat", [2222] = "Turban", [2224] = "Goggles", [2226] = "Cap", [2228] = "Helm",
        [2301] = "Cotton Shirt", [2303] = "Jacket", [2305] = "Adventurer's Suit", [2307] = "Mantle", [2309] = "Coat",
        [2312] = "Padded Armor", [2314] = "Chain Mail", [2316] = "Full Plate", [2321] = "Silk Robe", [2325] = "Saint's Robe",
        [2328] = "Wooden Mail", [2330] = "Tights", [2335] = "Thief Clothes", [2393] = "Novice Adventurer's Suit",
        [2401] = "Sandals", [2403] = "Shoes", [2405] = "Boots", [2408] = "Shackles", [2411] = "Greaves",
        [2501] = "Hood", [2503] = "Muffler", [2505] = "Manteau",
        [2601] = "Ring", [2602] = "Earring", [2603] = "Necklace", [2604] = "Glove", [2605] = "Brooch", [2607] = "Clip",
        [2608] = "Rosary", [2610] = "Gold Ring", [2611] = "Silver Ring", [2612] = "Flower Ring", [2613] = "Diamond Ring",
    }.ToFrozenDictionary();

    private readonly FrozenDictionary<int, int> _items;
    private readonly FrozenDictionary<int, string> _names;

    public int FallbackConsumableId { get; }
    public int FallbackEtcId { get; }
    public int FallbackCardId { get; }
    public int FallbackWeaponId { get; }
    public int FallbackArmorId { get; }
    public long DropNpcTemplateId { get; }
    public IReadOnlyDictionary<int, int> Items => _items;
    public IReadOnlyDictionary<int, string> Names => _names;

    private HybridItemMap(
        FrozenDictionary<int, int> items,
        FrozenDictionary<int, string> names,
        int fallbackConsumableId,
        int fallbackEtcId,
        int fallbackCardId,
        int fallbackWeaponId,
        int fallbackArmorId,
        long dropNpcTemplateId)
    {
        _items = items;
        _names = names;
        FallbackConsumableId = fallbackConsumableId;
        FallbackEtcId = fallbackEtcId;
        FallbackCardId = fallbackCardId;
        FallbackWeaponId = fallbackWeaponId;
        FallbackArmorId = fallbackArmorId;
        DropNpcTemplateId = dropNpcTemplateId;
    }

    public static HybridItemMap Default() => new(
        DefaultItems,
        DefaultNames,
        DefaultFallbackConsumableId,
        DefaultFallbackEtcId,
        DefaultFallbackCardId,
        DefaultFallbackWeaponId,
        DefaultFallbackArmorId,
        DefaultDropNpcTemplateId);

    /// <summary>Loads built-in defaults and merges optional &lt;dataDir&gt;/rathena/item_map.json and item_names.json overrides.</summary>
    public static HybridItemMap Load(string dataDir, ILogger? log = null)
    {
        FrozenDictionary<int, string> names = LoadNameOverrides(Path.Combine(dataDir, "rathena", "item_names.json"), log);
        string path = Path.Combine(dataDir, "rathena", "item_map.json");
        if (!File.Exists(path)) return WithNames(Default(), names);

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            return MergeOverrides(doc.RootElement, names);
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            if (log is not null) LogInvalidOverrideFile(log, path, e.Message);
            return WithNames(Default(), names);
        }
    }

    /// <summary>Resolves an authentic RO1 display name for NPC shop and storage UIs without falling back to unrelated RO3 fallback names.</summary>
    public string ResolveName(int ro1ItemId, GameData? data = null)
    {
        if (_names.TryGetValue(ro1ItemId, out string? name)) return name;
        if (_items.TryGetValue(ro1ItemId, out int mapped) && data is not null)
        {
            string ro3Name = data.ItemName(mapped);
            if (!string.IsNullOrWhiteSpace(ro3Name)) return ro3Name;
        }
        return string.Create(CultureInfo.InvariantCulture, $"Item #{ro1ItemId}");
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

    private static HybridItemMap WithNames(HybridItemMap source, FrozenDictionary<int, string> names) =>
        ReferenceEquals(source._names, names)
            ? source
            : new(source._items, names, source.FallbackConsumableId, source.FallbackEtcId, source.FallbackCardId,
                source.FallbackWeaponId, source.FallbackArmorId, source.DropNpcTemplateId);

    private static FrozenDictionary<int, string> LoadNameOverrides(string path, ILogger? log)
    {
        if (!File.Exists(path)) return DefaultNames;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return DefaultNames;
            var names = new Dictionary<int, string>(DefaultNames);
            foreach (var entry in doc.RootElement.EnumerateObject())
            {
                if (int.TryParse(entry.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int key) &&
                    key > 0 &&
                    entry.Value.ValueKind == JsonValueKind.String &&
                    entry.Value.GetString() is { } text &&
                    !string.IsNullOrWhiteSpace(text))
                {
                    names[key] = text.Trim();
                }
            }
            return names.ToFrozenDictionary();
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            if (log is not null) LogInvalidOverrideFile(log, path, e.Message);
            return DefaultNames;
        }
    }

    private static HybridItemMap MergeOverrides(JsonElement root, FrozenDictionary<int, string> names)
    {
        if (root.ValueKind != JsonValueKind.Object) return WithNames(Default(), names);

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

        return new(items.ToFrozenDictionary(), names, fallbackConsumable, fallbackEtc, fallbackCard, fallbackWeapon, fallbackArmor, dropNpc);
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
