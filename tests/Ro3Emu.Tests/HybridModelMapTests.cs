using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Ro3Emu.Server;
using Ro3Emu.Server.Data;
using Ro3Emu.Server.Data.Config;
using Ro3Emu.Server.Rathena;
using Xunit;

namespace Ro3Emu.Tests;

public sealed class HybridModelMapTests
{
    [Theory]
    [InlineData(1002, 5000001L)] // Poring
    [InlineData(1063, 5000002L)] // Lunatic
    [InlineData(1007, 5000003L)] // Fabre
    [InlineData(1008, 5000035L)] // Pupa
    [InlineData(1113, 5000017L)] // Drops
    public void PrtFild08MonstersResolveToExpectedRo3Ids(int ro1Id, long expectedRo3Id)
    {
        var map = HybridModelMap.Default();
        long resolved = map.ResolveMonster(ro1Id, out bool isFallback);
        Assert.Equal(expectedRo3Id, resolved);
        Assert.False(isFallback);
    }

    [Fact]
    public void DefaultTableCoversOver100Monsters()
    {
        var map = HybridModelMap.Default();
        Assert.True(map.Monsters.Count >= 100, $"Expected 100+ default monster mappings, got {map.Monsters.Count}");
    }

    [Theory]
    [InlineData(112, 100001L)] // Kafra 1
    [InlineData(113, 100001L)] // Kafra 2
    [InlineData(114, 100001L)] // Kafra 3
    [InlineData(115, 100001L)] // Kafra 4
    [InlineData(116, 100001L)] // Kafra 5
    [InlineData(117, 100001L)] // Kafra 6
    [InlineData(105, 100182L)] // Prontera Guard
    [InlineData(85, 100019L)]  // Item Merchant
    [InlineData(63, 100091L)]  // Blacksmith
    [InlineData(53, 100034L)]  // Inn Attendant / Healer
    public void PronteraNpcsResolveToExpectedRo3Ids(int ro1Job, long expectedRo3Id)
    {
        var map = HybridModelMap.Default();
        long resolved = map.ResolveNpc(ro1Job, out bool isFallback);
        Assert.Equal(expectedRo3Id, resolved);
        Assert.False(isFallback);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(-1, true)]
    [InlineData(45, true)]
    [InlineData(111, true)]
    [InlineData(139, true)]
    [InlineData(32767, true)]
    [InlineData(112, false)]
    [InlineData(105, false)]
    public void HiddenNpcFilterClassifiesWarpAndInvisibleSprites(int ro1Job, bool expectedHidden)
    {
        var map = HybridModelMap.Default();
        Assert.Equal(expectedHidden, map.IsHiddenNpc(ro1Job));
    }

    [Fact]
    public void UnmappedIdsUseSafeFallbacks()
    {
        var map = HybridModelMap.Default();

        long mob = map.ResolveMonster(99999, out bool mobFallback);
        Assert.Equal(HybridModelMap.DefaultFallbackMonsterId, mob);
        Assert.True(mobFallback);

        long npc = map.ResolveNpc(9999, out bool npcFallback);
        Assert.Equal(HybridModelMap.DefaultFallbackNpcId, npc);
        Assert.True(npcFallback);
    }

    [Theory]
    [InlineData("Kafra Employee#prt_01", "Kafra Employee")]
    [InlineData("  Tool Dealer#izlude  ", "Tool Dealer")]
    [InlineData("Poring", "Poring")]
    [InlineData("#only_tag", "")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void CleanNpcNameStripsHiddenScriptSuffix(string? raw, string expected) =>
        Assert.Equal(expected, HybridModelMap.CleanNpcName(raw));

    [Fact]
    public void LoadMergesJsonOverridesAndIgnoresInvalidValues()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "ro3emu-modelmap-" + Guid.NewGuid().ToString("N"));
        try
        {
            string rathenaDir = Path.Combine(tempDir, "rathena");
            Directory.CreateDirectory(rathenaDir);
            File.WriteAllText(Path.Combine(rathenaDir, "model_map.json"), """
                {
                  "monsters": { "1002": 5000017, "9001": 5000008, "bad": 5000001, "1007": -5 },
                  "npcs": { "105": 100030, "800": 100027 },
                  "hiddenNpcs": [722, -3],
                  "fallbackMonster": 5000002,
                  "fallbackNpc": 100027
                }
                """);

            var map = HybridModelMap.Load(tempDir, NullLogger.Instance);

            Assert.Equal(5000017L, map.ResolveMonster(1002, out bool f1));
            Assert.False(f1);
            Assert.Equal(5000008L, map.ResolveMonster(9001, out bool f2));
            Assert.False(f2);
            Assert.Equal(5000003L, map.ResolveMonster(1007)); // negative override ignored
            Assert.Equal(5000002L, map.ResolveMonster(88888, out bool f3));
            Assert.True(f3);

            Assert.Equal(100030L, map.ResolveNpc(105));
            Assert.Equal(100027L, map.ResolveNpc(800));
            Assert.Equal(100027L, map.ResolveNpc(88888, out bool f4));
            Assert.True(f4);

            Assert.True(map.IsHiddenNpc(722));
            Assert.True(map.IsHiddenNpc(45));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void LoadFallsBackToDefaultsWhenMissingOrMalformed()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "ro3emu-modelmap-bad-" + Guid.NewGuid().ToString("N"));
        try
        {
            var missing = HybridModelMap.Load(tempDir, NullLogger.Instance);
            Assert.Equal(5000001L, missing.ResolveMonster(1002));

            string rathenaDir = Path.Combine(tempDir, "rathena");
            Directory.CreateDirectory(rathenaDir);
            File.WriteAllText(Path.Combine(rathenaDir, "model_map.json"), "{ invalid json");

            var malformed = HybridModelMap.Load(tempDir, NullLogger.Instance);
            Assert.Equal(5000001L, malformed.ResolveMonster(1002));
            Assert.Equal(HybridModelMap.DefaultFallbackMonsterId, malformed.FallbackMonsterId);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void ResolveWithSyntheticGameDataReturnsDeterministicIds()
    {
        var opts = Options.Create(new ServerOptions { DataDir = SyntheticData.Dir, GameDataDir = SyntheticData.Dir });
        var data = new GameData(opts, NullLogger<GameData>.Instance);
        var map = HybridModelMap.Default();

        Assert.Equal(5000001L, map.ResolveMonster(1002, out bool mobFallback, data));
        Assert.False(mobFallback);
        Assert.Equal(100001L, map.ResolveNpc(112, out bool npcFallback, data));
        Assert.False(npcFallback);
    }

    [ClientDataFact]
    public void AllDefaultIdsExistInExportedNpcConfigWithExpectedType()
    {
        string dataDir = Path.Combine(ClientData.RepoRoot, "data");
        var opts = Options.Create(new ServerOptions { DataDir = dataDir, GameDataDir = dataDir });
        var data = new GameData(opts, NullLogger<GameData>.Instance);
        var map = HybridModelMap.Default();

        foreach (var (ro1Id, ro3Id) in map.Monsters)
        {
            var cfg = NPCConfig.Get(data, ro3Id);
            Assert.True(cfg.HasValue, $"Monster RO1 {ro1Id} -> RO3 {ro3Id} missing in NPCConfig");
            Assert.Equal(1L, cfg.Value.NPCType);
        }

        foreach (var (ro1Job, ro3Id) in map.Npcs)
        {
            var cfg = NPCConfig.Get(data, ro3Id);
            Assert.True(cfg.HasValue, $"NPC RO1 {ro1Job} -> RO3 {ro3Id} missing in NPCConfig");
            Assert.Equal(2L, cfg.Value.NPCType);
        }
    }
}
