using Romsg;
using Ro3Emu.Server.Game;
using Ro3Emu.Server.Rathena;
using Ro3Emu.Tests.Fixtures;
using Xunit;

namespace Ro3Emu.Tests;

/// <summary>The rAthena login kept across restarts, and the walk toward a locked mob ahead of its attack.</summary>
public sealed class HybridLinkTests
{
    [Fact]
    public void CredentialStoreRoundTripsAndIgnoresDamage()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"ro3emu-cred-{Guid.NewGuid():N}");
        try
        {
            var store = new RathenaCredentialStore(dir);
            Assert.Empty(store.Load());
            Assert.True(store.Save([new("Admin", ("admin", "s3cr3t")), new("other", ("bob", "pw"))]));

            var loaded = new RathenaCredentialStore(dir).Load();
            Assert.Equal(("admin", "s3cr3t"), loaded["admin"]); // account names ignore case
            Assert.Equal(("bob", "pw"), loaded["OTHER"]);
            Assert.False(System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(dir, "credentials.bin"))).Contains("s3cr3t", StringComparison.Ordinal));

            var bin = File.ReadAllBytes(Path.Combine(dir, "credentials.bin"));
            bin[^1] ^= 0xFF; // tampered: authentication fails, nothing is trusted
            File.WriteAllBytes(Path.Combine(dir, "credentials.bin"), bin);
            Assert.Empty(new RathenaCredentialStore(dir).Load());
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task LockingAFarMobWalksTheRathenaCharacterAheadAndHoldsRo3Reports()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"ro3emu-approach-{Guid.NewGuid():N}");
        FakeRathenaServer.CreateHybridDataDir(dir);
        try
        {
            const uint lunaticAid = 110090001, poringAid = 110090002;
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prt_fild08.gat",
                StartX = 20,
                StartY = 20,
                OnLoadEndAck = async s =>
                {
                    await s.SendAttackRangeAsync(1);
                    await s.SendIdleUnitAsync(lunaticAid, RathenaUnitKind.Mob, 1063, 26, 20, 4, "Lunatic", hp: -1, maxHp: -1);
                    await s.SendIdleUnitAsync(poringAid, RathenaUnitKind.Mob, 1002, 21, 20, 4, "Poring", hp: -1, maxHp: -1);
                },
            };
            await using var server = await TestServer.StartSyntheticAsync(clock: TestServer.CreateFakeClock(), dataDir: dir,
                args: ["--Rathena:Enabled=true", "--Rathena:Host=127.0.0.1", $"--Rathena:LoginPort={fake.LoginPort}"]);
            await using var bot = await server.InWorldAsync("ApproachHero", account: "approachuser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            while (fake.TryReadWalk(out _)) { }

            // the lock alone walks rAthena's character to the far mob, with no attack
            await bot.SendGameAsync(CombatService.LockEnemy, new LockEnemyReq { EnemyId = HybridUid.FromAid(lunaticAid) });
            Assert.Equal((26, 20), await fake.WaitForWalkAsync(TestServer.DefaultWait));

            // RO3's trailing reports near the target do not pull it back
            await bot.WalkAsync(23.5f, 0f, 20.5f, stop: false);
            await bot.HeartbeatAsync();
            Assert.False(fake.TryReadWalk(out _), "a report near the locked mob must not cancel the approach");

            // an adjacent mob needs no approach
            await bot.SendGameAsync(CombatService.LockEnemy, new LockEnemyReq { EnemyId = HybridUid.FromAid(poringAid) });
            await bot.HeartbeatAsync();
            Assert.False(fake.TryReadWalk(out _), "a mob within range is not walked to");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
