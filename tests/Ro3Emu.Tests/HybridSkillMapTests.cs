using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Ro3Emu.Server;
using Ro3Emu.Server.Data;
using Ro3Emu.Server.Data.Config;
using Ro3Emu.Server.Rathena;
using Xunit;

namespace Ro3Emu.Tests;

public sealed class HybridSkillMapTests
{
    [Theory]
    [InlineData(1, 0, "Basic Skill", Ro1TargetHint.Passive, false, false)]
    [InlineData(142, 10003, "First Aid", Ro1TargetHint.Self, true, false)]
    [InlineData(5, 11001, "Bash", Ro1TargetHint.Enemy, false, false)]
    [InlineData(8, 11005, "Endure", Ro1TargetHint.Self, false, true)]
    [InlineData(56, 11120, "Pierce", Ro1TargetHint.Enemy, false, false)]
    [InlineData(253, 11411, "Holy Cross", Ro1TargetHint.Enemy, false, false)]
    [InlineData(19, 12004, "Fire Bolt", Ro1TargetHint.Enemy, false, false)]
    [InlineData(89, 12108, "Storm Gust", Ro1TargetHint.Ground, false, false)]
    [InlineData(46, 13003, "Double Strafe", Ro1TargetHint.Enemy, false, false)]
    [InlineData(122, 13107, "Claymore Trap", Ro1TargetHint.Ground, false, false)]
    [InlineData(28, 14007, "Heal", Ro1TargetHint.Support, true, false)]
    [InlineData(34, 14001, "Blessing", Ro1TargetHint.Support, false, true)]
    [InlineData(71, 14014, "Slow Poison", Ro1TargetHint.Support, false, false)]
    [InlineData(136, 15102, "Sonic Blow", Ro1TargetHint.Enemy, false, false)]
    [InlineData(378, 15211, "Enchant Deadly Poison", Ro1TargetHint.Self, false, true)]
    [InlineData(42, 16007, "Mammonite", Ro1TargetHint.Enemy, false, false)]
    [InlineData(110, 16104, "Hammerfall", Ro1TargetHint.Ground, false, false)]
    public void DefaultMapsClassicPreRenewalSkillsAcrossAllSevenClassLines(
        int ro1SkillId,
        int expectedGroup,
        string expectedName,
        Ro1TargetHint expectedHint,
        bool expectedHeal,
        bool expectedBuff)
    {
        var map = HybridSkillMap.Default();
        Assert.True(map.Skills.Count >= 140);
        Assert.True(map.TryGet(ro1SkillId, out Ro1SkillEntry? entry));
        Assert.NotNull(entry);
        Assert.Equal(expectedGroup, entry.Ro3Group);
        Assert.Equal(expectedName, entry.Name);
        Assert.Equal(expectedHint, entry.TargetHint);
        Assert.Equal(expectedHeal, entry.IsHeal);
        Assert.Equal(expectedBuff, entry.IsBuff);
    }

    [Fact]
    public void ResolveDisplayNamePrefersBuiltInThenPrettifiedInternalNameThenNumericFallback()
    {
        var map = HybridSkillMap.Default();
        Assert.Equal("Fire Bolt", map.ResolveDisplayName(19, "MG_FIREBOLT"));
        Assert.Equal("Dragon Breath", map.ResolveDisplayName(9991, "RK_DRAGON_BREATH"));
        Assert.Equal("Custom Spell", map.ResolveDisplayName(9992, "CUSTOM_SPELL"));
        Assert.Equal("Skill #9993", map.ResolveDisplayName(9993, null));
        Assert.Equal("Skill #9994", map.ResolveDisplayName(9994, "   "));
    }

    [Theory]
    [InlineData(Ro1TargetHint.Enemy)]
    [InlineData(Ro1TargetHint.Ground)]
    [InlineData(Ro1TargetHint.Self)]
    [InlineData(Ro1TargetHint.Support)]
    public void ResolveDistinctRo3GroupGuaranteesSixUniqueGroupsForUnmappedSkillsOfSameHint(Ro1TargetHint hint)
    {
        var map = HybridSkillMap.Default();
        var used = new HashSet<int>();
        var resolved = new List<int>(6);

        for (int i = 0; i < 6; i++)
        {
            int group = map.ResolveDistinctRo3Group(90000 + i, hint, used);
            Assert.True(group > 0);
            resolved.Add(group);
        }

        Assert.Equal(6, used.Count);
        Assert.Equal(6, resolved.Distinct().Count());
    }

    [Fact]
    public void ResolveDistinctRo3GroupSeparatesDuplicatePrimaryGroupsAcrossSixSlots()
    {
        var map = HybridSkillMap.Default();
        var used = new HashSet<int>();
        int[] overlapping = [35, 71, 72, 115, 116, 138]; // Cure/SlowPoison/StatusRecovery share 14014; traps share 13106

        foreach (int skillId in overlapping)
        {
            Assert.True(map.TryGet(skillId, out Ro1SkillEntry? entry));
            Assert.NotNull(entry);
            int group = map.ResolveDistinctRo3Group(skillId, entry.TargetHint, used);
            Assert.True(group > 0);
        }

        Assert.Equal(6, used.Count);
    }

    [Theory]
    [InlineData(0x7e, 1200003)]
    [InlineData(0x7f, 1200004)]
    [InlineData(0x85, 1200020)]
    [InlineData(0x86, 1200001)]
    [InlineData(0x87, 1200002)]
    [InlineData(0x89, 1200005)]
    public void ResolveGroundUnitNpcReturnsVerifiedTemplatesAndNullForUnmapped(int unitId, int expectedNpcId)
    {
        var map = HybridSkillMap.Default();
        Assert.Equal(expectedNpcId, map.ResolveGroundUnitNpc(unitId));
        Assert.Null(map.ResolveGroundUnitNpc(0x1FFF));
    }

    [Fact]
    public void LoadMergesSkillAndGroundUnitJsonOverridesAndFallsBackWhenMissingOrMalformed()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "ro3emu-skillmap-" + Guid.NewGuid().ToString("N"));
        try
        {
            var missing = HybridSkillMap.Load(tempDir, NullLogger<HybridSkillMap>.Instance);
            Assert.Equal("Bash", missing.ResolveDisplayName(5));
            Assert.Equal(1200001, missing.ResolveGroundUnitNpc(0x86));

            string rathenaDir = Path.Combine(tempDir, "rathena");
            Directory.CreateDirectory(rathenaDir);
            File.WriteAllText(Path.Combine(rathenaDir, "skill_map.json"), """
                {
                  "skills": {
                    "5": { "ro3Group": 11002, "name": "Super Bash", "targetHint": "Enemy" },
                    "9001": { "ro3Group": 12006, "ro3MaxLevel": 5, "name": "Ice Lance", "targetHint": "Enemy", "isHeal": false, "isBuff": false },
                    "9002": 14007,
                    "bad": 11001,
                    "-1": 11001
                  },
                  "groundUnits": {
                    "0x86": 1200014,
                    "200": 1200010,
                    "bad": 1200001,
                    "201": -5
                  }
                }
                """);

            var merged = HybridSkillMap.Load(tempDir, NullLogger<HybridSkillMap>.Instance);
            Assert.True(merged.TryGet(5, out Ro1SkillEntry? bash));
            Assert.NotNull(bash);
            Assert.Equal(11002, bash.Ro3Group);
            Assert.Equal("Super Bash", bash.Name);
            Assert.Equal(10, bash.Ro3MaxLevel); // preserved from default

            Assert.True(merged.TryGet(9001, out Ro1SkillEntry? iceLance));
            Assert.NotNull(iceLance);
            Assert.Equal(12006, iceLance.Ro3Group);
            Assert.Equal(5, iceLance.Ro3MaxLevel);
            Assert.Equal("Ice Lance", iceLance.Name);

            Assert.True(merged.TryGet(9002, out Ro1SkillEntry? numeric));
            Assert.NotNull(numeric);
            Assert.Equal(14007, numeric.Ro3Group);

            Assert.Equal(1200014, merged.ResolveGroundUnitNpc(0x86));
            Assert.Equal(1200010, merged.ResolveGroundUnitNpc(200));
            Assert.Null(merged.ResolveGroundUnitNpc(201));

            // Malformed JSON falls back cleanly
            File.WriteAllText(Path.Combine(rathenaDir, "skill_map.json"), "{ invalid json");
            var malformed = HybridSkillMap.Load(tempDir, NullLogger<HybridSkillMap>.Instance);
            Assert.True(malformed.TryGet(5, out Ro1SkillEntry? defaultBash));
            Assert.NotNull(defaultBash);
            Assert.Equal(11001, defaultBash.Ro3Group);
            Assert.Equal(1200001, malformed.ResolveGroundUnitNpc(0x86));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [ClientDataFact]
    public void AllNonZeroSkillGroupsFallbackPoolsAndGroundUnitsExistInExportedClientConfig()
    {
        string dataDir = Path.Combine(ClientData.RepoRoot, "data");
        var opts = Options.Create(new ServerOptions { DataDir = dataDir, GameDataDir = dataDir });
        var data = new GameData(opts, NullLogger<GameData>.Instance);
        var map = HybridSkillMap.Default();

        var skillRowsByGroup = data.Table("SkillConfig").Values
            .Where(r => GameData.Int(r, "_iMode") == 0 && GameData.Int(r, "_iLevel") == 1)
            .GroupBy(r => (int)GameData.Int(r, "_iSkillID"))
            .ToDictionary(g => g.Key, g => g.First());

        foreach ((int ro1Id, Ro1SkillEntry entry) in map.Skills)
        {
            if (entry.Ro3Group == 0) continue;
            Assert.True(skillRowsByGroup.TryGetValue(entry.Ro3Group, out var row),
                string.Create(CultureInfo.InvariantCulture, $"RO1 skill {ro1Id} ({entry.Name}) -> RO3 group {entry.Ro3Group} missing in SkillConfig"));
            Assert.True(GameData.Int(row, "_iRelease") != 0,
                string.Create(CultureInfo.InvariantCulture, $"RO1 skill {ro1Id} ({entry.Name}) -> RO3 group {entry.Ro3Group} has _iRelease == 0"));
            int maxLv = (int)GameData.Int(row, "_iMaxLevel");
            Assert.True(entry.Ro3MaxLevel <= maxLv,
                string.Create(CultureInfo.InvariantCulture, $"RO1 skill {ro1Id} ({entry.Name}) Ro3MaxLevel {entry.Ro3MaxLevel} exceeds SkillConfig _iMaxLevel {maxLv}"));
        }

        var allPoolGroups = new HashSet<int>();
        IReadOnlyList<int>[] pools =
        [
            HybridSkillMap.FallbackEnemyGroups,
            HybridSkillMap.FallbackGroundGroups,
            HybridSkillMap.FallbackSelfGroups,
            HybridSkillMap.FallbackSupportGroups,
        ];
        foreach (IReadOnlyList<int> pool in pools)
        {
            Assert.Equal(6, pool.Count);
            foreach (int group in pool)
            {
                Assert.True(allPoolGroups.Add(group),
                    string.Create(CultureInfo.InvariantCulture, $"Duplicate fallback group {group} across pools"));
                Assert.True(skillRowsByGroup.TryGetValue(group, out var row),
                    string.Create(CultureInfo.InvariantCulture, $"Fallback group {group} missing in SkillConfig"));
                Assert.True(GameData.Int(row, "_iRelease") != 0,
                    string.Create(CultureInfo.InvariantCulture, $"Fallback group {group} has _iRelease == 0"));
            }
        }

        foreach ((int unitId, int npcId) in map.GroundUnits)
        {
            Assert.True(NPCConfig.Get(data, npcId).HasValue,
                string.Create(CultureInfo.InvariantCulture, $"Ground unit 0x{unitId:X} -> NPCConfig {npcId} missing"));
        }
    }
}
