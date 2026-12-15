using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Ro3Emu.Server;
using Ro3Emu.Server.Data;
using Ro3Emu.Server.Data.Config;
using Ro3Emu.Server.Rathena;
using Xunit;

namespace Ro3Emu.Tests;

public sealed class HybridItemMapTests
{
    [Theory]
    [InlineData(501, HybridItemMap.Ro1TypeHealing, 1000000)]   // Red Potion -> Beginner Potion (Lv.1 usable)
    [InlineData(505, HybridItemMap.Ro1TypeHealing, 1001000)]   // Blue Potion
    [InlineData(569, HybridItemMap.Ro1TypeHealing, 1000000)]   // Novice Potion
    [InlineData(601, HybridItemMap.Ro1TypeUsable, 1002001)]    // Fly Wing
    [InlineData(909, HybridItemMap.Ro1TypeEtc, 1251015)]       // Jellopy
    [InlineData(938, HybridItemMap.Ro1TypeEtc, 1251019)]       // Sticky Mucus
    [InlineData(713, HybridItemMap.Ro1TypeEtc, 1251007)]       // Empty Bottle
    [InlineData(4001, HybridItemMap.Ro1TypeCard, 1420300)]     // Poring Card
    [InlineData(1201, HybridItemMap.Ro1TypeWeapon, 2010121)]   // Knife -> Novice Dagger
    [InlineData(2301, HybridItemMap.Ro1TypeArmor, 2550120)]    // Cotton Shirt
    public void DefaultResolvesKnownPotionsDropsCardsAndGear(int ro1Id, byte ro1Type, int expectedRo3Id)
    {
        var map = HybridItemMap.Default();
        int resolved = map.Resolve(ro1Id, ro1Type, out bool isFallback);
        Assert.Equal(expectedRo3Id, resolved);
        Assert.False(isFallback);
    }

    [Theory]
    [InlineData(HybridItemMap.Ro1TypeHealing, HybridItemMap.DefaultFallbackConsumableId)]
    [InlineData(HybridItemMap.Ro1TypeUsable, HybridItemMap.DefaultFallbackConsumableId)]
    [InlineData(HybridItemMap.Ro1TypeDelayConsume, HybridItemMap.DefaultFallbackConsumableId)]
    [InlineData(HybridItemMap.Ro1TypeCash, HybridItemMap.DefaultFallbackConsumableId)]
    [InlineData(HybridItemMap.Ro1TypeEtc, HybridItemMap.DefaultFallbackEtcId)]
    [InlineData(HybridItemMap.Ro1TypeCard, HybridItemMap.DefaultFallbackCardId)]
    [InlineData(HybridItemMap.Ro1TypeWeapon, HybridItemMap.DefaultFallbackWeaponId)]
    [InlineData(HybridItemMap.Ro1TypeArmor, HybridItemMap.DefaultFallbackArmorId)]
    [InlineData(HybridItemMap.Ro1TypeAmmo, HybridItemMap.DefaultFallbackEtcId)]
    public void UnmappedItemSelectsPerTypeFallback(byte ro1Type, int expectedFallback)
    {
        var map = HybridItemMap.Default();
        int resolved = map.Resolve(999999, ro1Type, out bool isFallback);
        Assert.Equal(expectedFallback, resolved);
        Assert.True(isFallback);
    }

    [Theory]
    [InlineData(HybridItemMap.Ro1TypeHealing, true)]
    [InlineData(HybridItemMap.Ro1TypeUsable, true)]
    [InlineData(HybridItemMap.Ro1TypeDelayConsume, true)]
    [InlineData(HybridItemMap.Ro1TypeCash, true)]
    [InlineData(HybridItemMap.Ro1TypeEtc, false)]
    [InlineData(HybridItemMap.Ro1TypeArmor, false)]
    [InlineData(HybridItemMap.Ro1TypeWeapon, false)]
    [InlineData(HybridItemMap.Ro1TypeCard, false)]
    [InlineData(HybridItemMap.Ro1TypeAmmo, false)]
    public void IsUsableRo1TypeClassifiesConsumableTypes(byte ro1Type, bool expected) =>
        Assert.Equal(expected, HybridItemMap.IsUsableRo1Type(ro1Type));

    [Fact]
    public void LoadMergesJsonOverridesAndIgnoresInvalidValues()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "ro3emu-itemmap-" + Guid.NewGuid().ToString("N"));
        try
        {
            string rathenaDir = Path.Combine(tempDir, "rathena");
            Directory.CreateDirectory(rathenaDir);
            File.WriteAllText(Path.Combine(rathenaDir, "item_map.json"), """
                {
                  "items": { "501": 1000003, "77777": 1251007, "bad": 1000000, "909": -2 },
                  "fallbackConsumable": 1000001,
                  "fallbackEtc": 1251019,
                  "fallbackCard": 1420100,
                  "fallbackWeapon": 2020120,
                  "fallbackArmor": 2500120,
                  "dropNpcTemplateId": 400044
                }
                """);

            var map = HybridItemMap.Load(tempDir, NullLogger.Instance);

            Assert.Equal(1000003, map.Resolve(501, HybridItemMap.Ro1TypeHealing, out bool f1));
            Assert.False(f1);
            Assert.Equal(1251007, map.Resolve(77777, HybridItemMap.Ro1TypeEtc, out bool f2));
            Assert.False(f2);
            Assert.Equal(1251015, map.Resolve(909, HybridItemMap.Ro1TypeEtc)); // negative override ignored

            Assert.Equal(1000001, map.Resolve(88888, HybridItemMap.Ro1TypeHealing, out bool f3));
            Assert.True(f3);
            Assert.Equal(1251019, map.Resolve(88888, HybridItemMap.Ro1TypeEtc, out bool f4));
            Assert.True(f4);
            Assert.Equal(1420100, map.Resolve(88888, HybridItemMap.Ro1TypeCard, out bool f5));
            Assert.True(f5);
            Assert.Equal(2020120, map.Resolve(88888, HybridItemMap.Ro1TypeWeapon, out bool f6));
            Assert.True(f6);
            Assert.Equal(2500120, map.Resolve(88888, HybridItemMap.Ro1TypeArmor, out bool f7));
            Assert.True(f7);
            Assert.Equal(400044L, map.DropNpcTemplateId);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void LoadFallsBackToDefaultsWhenMissingOrMalformed()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "ro3emu-itemmap-bad-" + Guid.NewGuid().ToString("N"));
        try
        {
            var missing = HybridItemMap.Load(tempDir, NullLogger.Instance);
            Assert.Equal(1000000, missing.Resolve(501, HybridItemMap.Ro1TypeHealing));
            Assert.Equal(HybridItemMap.DefaultDropNpcTemplateId, missing.DropNpcTemplateId);

            string rathenaDir = Path.Combine(tempDir, "rathena");
            Directory.CreateDirectory(rathenaDir);
            File.WriteAllText(Path.Combine(rathenaDir, "item_map.json"), "{ invalid json");

            var malformed = HybridItemMap.Load(tempDir, NullLogger.Instance);
            Assert.Equal(1000000, malformed.Resolve(501, HybridItemMap.Ro1TypeHealing));
            Assert.Equal(HybridItemMap.DefaultFallbackEtcId, malformed.FallbackEtcId);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void ResolveFallsBackWhenMappedItemMissingInGameData()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "ro3emu-itemmap-data-" + Guid.NewGuid().ToString("N"));
        try
        {
            string cfgDir = Path.Combine(tempDir, "config");
            Directory.CreateDirectory(cfgDir);
            File.WriteAllText(Path.Combine(cfgDir, "ItemConfig.json"), """
                {
                  "1000000": { "_iID": 1000000, "_iType": 2, "_iSubType": 202, "_iIsUse": 1, "_iLevelNeed": 1, "_iStackLimit": 999 }
                }
                """);
            var opts = Options.Create(new ServerOptions { DataDir = tempDir, GameDataDir = tempDir });
            var data = new GameData(opts, NullLogger<GameData>.Instance);
            var map = HybridItemMap.Default();

            // 505 (Blue Potion -> 1001000) is absent in synthetic ItemConfig; falls back to 1000000 which is present.
            int resolved = map.Resolve(505, HybridItemMap.Ro1TypeHealing, out bool isFallback, data);
            Assert.Equal(HybridItemMap.DefaultFallbackConsumableId, resolved);
            Assert.True(isFallback);

            // 501 (Red Potion -> 1000000) is present; does not fall back.
            int direct = map.Resolve(501, HybridItemMap.Ro1TypeHealing, out bool directFallback, data);
            Assert.Equal(1000000, direct);
            Assert.False(directFallback);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [ClientDataFact]
    public void AllDefaultIdsExistInExportedItemConfigAndHonorUsableLevelCap()
    {
        string dataDir = Path.Combine(ClientData.RepoRoot, "data");
        var opts = Options.Create(new ServerOptions { DataDir = dataDir, GameDataDir = dataDir });
        var data = new GameData(opts, NullLogger<GameData>.Instance);
        var map = HybridItemMap.Default();

        foreach (int fallbackId in new[]
                 {
                     map.FallbackConsumableId, map.FallbackEtcId, map.FallbackCardId,
                     map.FallbackWeaponId, map.FallbackArmorId,
                 })
        {
            Assert.True(ItemConfig.Get(data, fallbackId).HasValue, $"Fallback RO3 item {fallbackId} missing in ItemConfig");
        }

        var consumableFallback = ItemConfig.Get(data, map.FallbackConsumableId)!.Value;
        Assert.Equal(2L, consumableFallback.Type);
        Assert.Equal(1L, consumableFallback.IsUse);
        Assert.True(consumableFallback.LevelNeed <= 1L);

        foreach (var (ro1Id, ro3Id) in map.Items)
        {
            var cfg = ItemConfig.Get(data, ro3Id);
            Assert.True(cfg.HasValue, $"Item RO1 {ro1Id} -> RO3 {ro3Id} missing in ItemConfig");
            if (ro1Id is (>= 501 and <= 699) or 12103)
            {
                Assert.Equal(2L, cfg.Value.Type);
                Assert.Equal(1L, cfg.Value.IsUse);
                Assert.True(cfg.Value.LevelNeed <= 1L, $"Usable RO1 {ro1Id} -> RO3 {ro3Id} has LevelNeed {cfg.Value.LevelNeed} > 1");
            }
            else if (ro1Id is >= 4001 and <= 4999)
            {
                Assert.Equal(4L, cfg.Value.Type);
                Assert.Equal(400L, cfg.Value.SubType);
            }
            else if (ro1Id is (>= 1101 and <= 1704) or (>= 2101 and <= 2699) or 13041)
            {
                Assert.Equal(5L, cfg.Value.Type);
            }
        }

        var dropNpc = NPCConfig.Get(data, map.DropNpcTemplateId);
        Assert.True(dropNpc.HasValue, $"Drop NPC template {map.DropNpcTemplateId} missing in NPCConfig");
        Assert.Equal(2L, dropNpc.Value.NPCType);
    }

    [Theory]
    [InlineData(501, "Red Potion")]
    [InlineData(569, "Novice Potion")]
    [InlineData(611, "Magnifier")]
    [InlineData(909, "Jellopy")]
    [InlineData(1101, "Sword")]
    [InlineData(1207, "Main Gauche")]
    [InlineData(2301, "Cotton Shirt")]
    [InlineData(2607, "Clip")]
    public void ResolveNameReturnsAuthenticRo1DisplayNamesForBuiltInsAndPronteraWares(int ro1Id, string expectedName)
    {
        var map = HybridItemMap.Default();
        Assert.Equal(expectedName, map.ResolveName(ro1Id));
    }

    [Fact]
    public void LoadMergesItemNamesJsonIndependentlyAndFallsBackSafelyForUnknownIds()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "ro3emu-itemnames-" + Guid.NewGuid().ToString("N"));
        try
        {
            string rathenaDir = Path.Combine(tempDir, "rathena");
            Directory.CreateDirectory(rathenaDir);
            File.WriteAllText(Path.Combine(rathenaDir, "item_names.json"), """
                {
                  "501": "  Poção Vermelha  ",
                  "88888": "Custom Relic",
                  "909": "   ",
                  "bad": "Ignored",
                  "-5": "Ignored"
                }
                """);

            // Loads item_names.json even when item_map.json is absent
            var map = HybridItemMap.Load(tempDir, NullLogger.Instance);
            Assert.Equal("Poção Vermelha", map.ResolveName(501));
            Assert.Equal("Custom Relic", map.ResolveName(88888));
            Assert.Equal("Jellopy", map.ResolveName(909)); // blank override ignored

            // Unmapped RO1 IDs fall back to "Item #<id>", never a misleading RO3 fallback name even with GameData
            var opts = Options.Create(new ServerOptions { DataDir = SyntheticData.Dir, GameDataDir = SyntheticData.Dir });
            var data = new GameData(opts, NullLogger<GameData>.Instance);
            Assert.Equal("Item #999123", map.ResolveName(999123, data));

            // Malformed item_names.json falls back cleanly to DefaultNames without breaking item_map.json
            File.WriteAllText(Path.Combine(rathenaDir, "item_map.json"), """{ "items": { "77777": 1251007 } }""");
            File.WriteAllText(Path.Combine(rathenaDir, "item_names.json"), "{ invalid json");
            var malformed = HybridItemMap.Load(tempDir, NullLogger.Instance);
            Assert.Equal("Red Potion", malformed.ResolveName(501));
            Assert.Equal(1251007, malformed.Resolve(77777, HybridItemMap.Ro1TypeEtc));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }
}
