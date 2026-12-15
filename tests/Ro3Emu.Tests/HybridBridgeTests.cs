using Romsg;
using Ro3Emu.Server.Game;
using Ro3Emu.Server.Maps;
using Ro3Emu.Server.Rathena;
using Ro3Emu.Tests.Fixtures;
using Xunit;

namespace Ro3Emu.Tests;

public sealed class HybridBridgeTests
{
    private static string NewTempDir(string tag)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"ro3emu-hybrid-{tag}-{Guid.NewGuid():N}");
        FakeRathenaServer.CreateHybridDataDir(dir);
        return dir;
    }

    private static string[] HybridArgs(FakeRathenaServer fake) =>
        ["--Rathena:Enabled=true", "--Rathena:Host=127.0.0.1", $"--Rathena:LoginPort={fake.LoginPort}"];

    [Fact]
    public async Task HybridLoginMirrorsBufferedUnitsMovesStopsVanishesAndReplaysOnResync()
    {
        string dir = NewTempDir("mirror");
        try
        {
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prontera.gat",
                StartX = 150,
                StartY = 186,
                OnLoadEndAck = async s =>
                {
                    // Push a Poring and a hidden warp NPC BEFORE the RO3 client sends 30005 SceneLoaded
                    await s.SendIdleUnitAsync(110001001, RathenaUnitKind.Mob, 1002, 152, 188, 4, "Poring", speed: 200, level: 1, hp: -1, maxHp: -1);
                    await s.SendIdleUnitAsync(110001002, RathenaUnitKind.Npc, 45, 155, 190, 0, "Warp#prt_s");
                },
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            Assert.True(server.Service<RathenaLink>().Enabled);
            Assert.True(server.Service<FunctionService>().HybridMode);

            await using var bot = server.NewBot();
            await bot.LoginAsync("hybriduser", "pw");
            await bot.EnterGateAsync();
            long roleId = (await bot.CreateRoleAsync("HybridHero")).RoleBaseInfo.Id;

            // Select role and wait for 70010, then tick GameLoop BEFORE 30005 so units are buffered during SceneLoading
            using var selectExpected = bot.Inbox.Expect(e => e.IsGame(MsgId.LoginRoleSelect));
            using var switchExpected = bot.Inbox.Expect(e => e.IsGame(MsgId.SwitchSceneLine));
            await bot.SendGameAsync(MsgId.LoginRoleSelect, new AccountLoginSelectRoleReq
            {
                Token = bot.EngineSign,
                Account = bot.Account,
                AreaId = 1,
                Id = roleId,
            });
            await selectExpected.WaitAsync(TestServer.DefaultWait);
            var sw = SwitchSceneLineResp.Parser.ParseFrom((await switchExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(SyntheticData.Town, sw.SceneEntry);

            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(150));

            // Now send 30005 SceneLoaded: buffered Poring must flush in 31037, hidden job-45 NPC must be skipped
            using var aoiExpected = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.SyncAoiView));
            await bot.SendGameAsync(MsgId.SceneLoaded, new SceneLoadedReq { SceneId = sw.SceneEntry });
            var initialView = AoIViewChangeData.Parser.ParseFrom((await aoiExpected.WaitAsync(TestServer.DefaultWait)).Body);

            long poringUid = HybridUid.FromAid(110001001);
            long warpUid = HybridUid.FromAid(110001002);
            var poring = Assert.Single(initialView.Bases, b => b.Uuid == (ulong)poringUid);
            Assert.Equal(1, poring.EntityType);
            Assert.Equal(5000001UL, poring.EntityTemplateID);
            Assert.True(HybridUid.IsHybrid((long)poring.Uuid));
            Assert.True((long)poring.Uuid < (1L << 53));
            Assert.DoesNotContain(initialView.Bases, b => b.Uuid == (ulong)warpUid);

            // Live walk (0x0086) -> 31081 MoveTypeWalk
            using var walkExpected = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.MovementChange)
                && MovementChangeNtf.Parser.ParseFrom(e.Body).Uid == poringUid);
            await fake.SendUnitMoveAsync(110001001, 152, 188, 156, 188);
            await server.UntilAsync(() => server.Service<RathenaLink>().Player(bot.Account!)?.Units.TryGetValue(110001001, out var u) == true && u.ToX == 156,
                "rAthena reader should receive 0x0086 move");
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            var walkNtf = MovementChangeNtf.Parser.ParseFrom((await walkExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(MovementType.MoveTypeWalk, walkNtf.MovementInfo.MoveType);

            // Live stop (0x0088) -> 31081 MoveTypeNone
            using var stopExpected = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.MovementChange)
                && MovementChangeNtf.Parser.ParseFrom(e.Body).Uid == poringUid);
            await fake.SendStopMoveAsync(110001001, 154, 188);
            await server.UntilAsync(() => server.Service<RathenaLink>().Player(bot.Account!)?.Units.TryGetValue(110001001, out var u) == true && !u.IsWalking,
                "rAthena reader should receive 0x0088 stop");
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            var stopNtf = MovementChangeNtf.Parser.ParseFrom((await stopExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(MovementType.MoveTypeNone, stopNtf.MovementInfo.MoveType);

            // Reconnect resync replays the mirrored Poring in 31037
            using var resyncExpected = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.SyncAoiView)
                && AoIViewChangeData.Parser.ParseFrom(e.Body).Bases.Any(b => b.Uuid == (ulong)poringUid));
            var session = server.Session(bot);
            session.Profile.GmAllFunctionsOpen = true;
            Assert.False(server.Service<FunctionService>().IsOpen(session, FunctionService.NoviceGuideFunction)); // no RO3 Bobo guide
            session.Profile.GmAllFunctionsOpen = false;
            await server.OnLoopAsync(() => server.Service<SceneService>().ResyncAsync(session, () => true));
            var resyncView = AoIViewChangeData.Parser.ParseFrom((await resyncExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Contains(resyncView.Bases, b => b.Uuid == (ulong)poringUid);

            // Live vanish (0x0080) -> 31037 LeaveAoi
            using var leaveExpected = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.SyncAoiView)
                && AoIViewChangeData.Parser.ParseFrom(e.Body).LeaveAoi.Contains((ulong)poringUid));
            await fake.SendUnitVanishAsync(110001001, vanishType: 0);
            await server.UntilAsync(() => server.Service<RathenaLink>().Player(bot.Account!)?.Units.ContainsKey(110001001) == false,
                "rAthena reader should receive 0x0080 vanish");
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            var leaveView = AoIViewChangeData.Parser.ParseFrom((await leaveExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Contains((ulong)poringUid, leaveView.LeaveAoi);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task WalkForwardsToRathenaWarpSuppressesNativeMonstersAndBlocksUnbridgedTravel()
    {
        string dir = NewTempDir("warp");
        try
        {
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prontera.gat",
                StartX = 150,
                StartY = 186,
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = await server.InWorldAsync("WarpHero", account: "warpuser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);

            // Walk in RO3 -> forwarded to rAthena as 0x035F using authoritative Character.Map
            await bot.WalkAsync(153.5f, 0f, 189.5f, stop: true);
            var (wx, wy) = await fake.WaitForWalkAsync(TestServer.DefaultWait);
            Assert.Equal((153, 189), (wx, wy));

            // Unbridged RO3 travel paths are refused in hybrid mode (30012, 30131, 30016)
            using var tpExpected = bot.Inbox.Expect(e => e.IsGame(SceneService.SceneTeleport));
            await bot.SendGameAsync(SceneService.SceneTeleport, new SceneTeleportReq { TargetMapId = 10112 });
            var tpRsp = SceneTeleportRsp.Parser.ParseFrom((await tpExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(ErrorCodes.FeatureUnavailable, tpRsp.Result);

            using var jumpExpected = bot.Inbox.Expect(e => e.IsGame(SceneService.CustomJumpMap));
            await bot.SendGameAsync(SceneService.CustomJumpMap, new ClientCustomJumpMapReq { SceneId = 10112, PointId = 1 });
            var jumpRsp = ClientCustomJumpMapResp.Parser.ParseFrom((await jumpExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(ErrorCodes.FeatureUnavailable, jumpRsp.Result);

            var session = server.Session(bot);
            bool taskTrackAllowed = await server.OnLoopAsync(() => server.Service<SceneService>().TaskTrackTeleportAsync(session, 10112, 1));
            Assert.False(taskTrackAllowed);

            // rAthena warp 0x0091 to prt_fild08 (scene 10112) moves RO3 player and suppresses native 10112 monsters
            using var switchExpected = bot.Inbox.Expect(e => e.IsGame(MsgId.SwitchSceneLine));
            await fake.SendWarpAsync("prt_fild08", 20, 30);
            await fake.WaitForLoadEndAckAsync(TestServer.DefaultWait);
            // Immediately push a destination-map Fabre BEFORE RO3 finishes switching scenes
            await fake.SendIdleUnitAsync(110002001, RathenaUnitKind.Mob, 1007, 22, 32, 0, "Fabre");
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(150));

            var sw = SwitchSceneLineResp.Parser.ParseFrom((await switchExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(10112L, sw.SceneEntry);

            // Confirm zero native RO3 MonsterUnit spawned on calibrated hybrid scene 10112
            int nativeMonsters = await server.OnLoopAsync(() =>
                Task.FromResult(server.Service<World>().UnitsIn(10112L).OfType<MonsterUnit>().Count()));
            Assert.Equal(0, nativeMonsters);

            // Send 30005 for 10112 and confirm the post-warp buffered Fabre appears!
            long fabreUid = HybridUid.FromAid(110002001);
            using var fieldAoiExpected = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.SyncAoiView)
                && AoIViewChangeData.Parser.ParseFrom(e.Body).Bases.Any(b => b.Uuid == (ulong)fabreUid));
            await bot.SendGameAsync(MsgId.SceneLoaded, new SceneLoadedReq { SceneId = 10112L });
            var fieldView = AoIViewChangeData.Parser.ParseFrom((await fieldAoiExpected.WaitAsync(TestServer.DefaultWait)).Body);
            var fabre = Assert.Single(fieldView.Bases, b => b.Uuid == (ulong)fabreUid);
            Assert.Equal(5000003UL, fabre.EntityTemplateID);

            // Dropping rAthena TCP socket cleanly marks RathenaPlayer.Alive == false without hanging
            var player = server.Service<RathenaLink>().Player(bot.Account!);
            Assert.NotNull(player);
            fake.DropMapConnection();
            await server.UntilAsync(() => !player.Alive, "RathenaPlayer should terminate cleanly on EOF");
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task TouchingAnRo3PortalWalksTheRathenaCharacterOntoTheNearestRo1Warp()
    {
        string dir = NewTempDir("portal");
        try
        {
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prontera.gat",
                StartX = 156,
                StartY = 200,
                OnLoadEndAck = async s =>
                {
                    // A far warp, the near one (JT_WARPNPC 45) and a near non-warp NPC
                    await s.SendIdleUnitAsync(110003001, RathenaUnitKind.Npc, RathenaPlayer.WarpNpcJob, 120, 120, 0, "Warp#far");
                    await s.SendIdleUnitAsync(110003002, RathenaUnitKind.Npc, RathenaPlayer.WarpNpcJob, 156, 190, 0, "Warp#prt_s");
                    await s.SendIdleUnitAsync(110003003, RathenaUnitKind.Npc, 105, 157, 194, 0, "Guard");
                },
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            Assert.NotNull(server.Service<SceneService>().HybridPortalTouched);
            await using var bot = await server.InWorldAsync("PortalHero", account: "portaluser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            var link = server.Service<RathenaLink>();
            await server.UntilAsync(() => link.Player(bot.Account!)?.Units.Count == 3, "rAthena reader should receive the three NPCs");

            // Arrived (login or warp) and not walked away yet: RO3 portal triggers sit on RO1 arrival spots, so a touch
            // there must not send the character straight back
            Assert.False(link.Ro3TouchedPortal(bot.Account!, 10111, 156.5f, 200.5f));
            link.Ro3Walked(bot.Account!, 10111, 156.5f, 195.5f, stop: true);
            Assert.Equal((156, 195), await fake.WaitForWalkAsync(TestServer.DefaultWait));

            // prontera is calibrated to scene 10111 with no offset: RO3 metres are RO1 cells
            Assert.False(link.Ro3TouchedPortal(bot.Account!, 10112, 156.5f, 195.5f)); // not the character's map
            Assert.False(link.Ro3TouchedPortal(bot.Account!, 10111, 140.5f, 150.5f)); // no warp within reach
            Assert.True(link.Ro3TouchedPortal(bot.Account!, 10111, 156.5f, 195.5f));
            Assert.Equal((156, 190), await fake.WaitForWalkAsync(TestServer.DefaultWait));

            // The RO3 player's own reports next to the portal do not cancel that walk; walking away does
            link.Ro3Walked(bot.Account!, 10111, 156.5f, 194.5f, stop: true);
            link.Ro3Walked(bot.Account!, 10111, 150.5f, 205.5f, stop: true);
            Assert.Equal((150, 205), await fake.WaitForWalkAsync(TestServer.DefaultWait));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task SameMapWarpDuringSceneLoadingIsQueuedAndAppliedOnSceneLoaded()
    {
        string dir = NewTempDir("samewarp");
        try
        {
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prontera.gat",
                StartX = 150,
                StartY = 186,
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = server.NewBot();
            await bot.LoginAsync("samewarpuser", "pw");
            await bot.EnterGateAsync();
            long roleId = (await bot.CreateRoleAsync("SameWarpHero")).RoleBaseInfo.Id;

            using var switchExpected = bot.Inbox.Expect(e => e.IsGame(MsgId.SwitchSceneLine));
            await bot.SendGameAsync(MsgId.LoginRoleSelect, new AccountLoginSelectRoleReq
            {
                Token = bot.EngineSign,
                Account = bot.Account,
                AreaId = 1,
                Id = roleId,
            });
            var sw = SwitchSceneLineResp.Parser.ParseFrom((await switchExpected.WaitAsync(TestServer.DefaultWait)).Body);
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);

            // Trigger a same-map warp while session.SceneLoading is still true (before 30005)
            await fake.SendWarpAsync("prontera", 170, 200);
            await fake.WaitForLoadEndAckAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(150));

            // Now complete SceneLoaded: queued same-map warp must fire ForceTeleport (31081)
            using var tpExpected = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.MovementChange)
                && MovementChangeNtf.Parser.ParseFrom(e.Body).TransType == MovementTransitionType.MoveTransForceTeleport);
            await bot.SendGameAsync(MsgId.SceneLoaded, new SceneLoadedReq { SceneId = sw.SceneEntry });
            var tp = MovementChangeNtf.Parser.ParseFrom((await tpExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(170.5f, tp.MovementInfo.Pos.X, 1);
            Assert.Equal(200.5f, tp.MovementInfo.Pos.Z, 1);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task NonHybridServerKeepsHybridModeOffAndSpawnsNativeFieldMonsters()
    {
        await using var server = await TestServer.StartSyntheticAsync(clock: TestServer.CreateFakeClock());
        Assert.False(server.Service<RathenaLink>().Enabled);
        Assert.False(server.Service<FunctionService>().HybridMode);

        await using var bot = await server.InWorldAsync("NativeHero", account: "nativeuser");
        var session = server.Session(bot);
        bool entered = await server.OnLoopAsync(() => server.Service<SceneService>().EnterSceneAsync(session, 10112L));
        Assert.True(entered);

        int nativeMonsters = await server.OnLoopAsync(() =>
            Task.FromResult(server.Service<World>().UnitsIn(10112L).OfType<MonsterUnit>().Count()));
        Assert.True(nativeMonsters > 0, "Non-hybrid server should spawn native field monsters on 10112");
    }
}
