using Romsg;
using Ro3Emu.Server.Game;
using Ro3Emu.Server.Rathena;
using Ro3Emu.Tests.Fixtures;
using Xunit;

namespace Ro3Emu.Tests;

public sealed class HybridProgressionTests
{
    private static string NewTempDir(string tag)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"ro3emu-prog-{tag}-{Guid.NewGuid():N}");
        FakeRathenaServer.CreateHybridDataDir(dir);
        return dir;
    }

    private static string[] HybridArgs(FakeRathenaServer fake) =>
        ["--Rathena:Enabled=true", "--Rathena:Host=127.0.0.1", $"--Rathena:LoginPort={fake.LoginPort}"];

    private static string CopySyntheticGameDataWithBasePointConfig(string destDir)
    {
        CopyDirectory(SyntheticData.Dir, destDir);
        // Invented synthetic BasePointConfig (flat 2 for 2..10, 3 for 11..20, 4 for 21..40) to verify RO3 vs RO1 pricing in 5067
        var rows = new List<string> { """{"_iID":1,"_iStatusPoint":0}""" };
        for (int v = 2; v <= 40; v++)
        {
            int cost = v <= 10 ? 2 : v <= 20 ? 3 : 4;
            rows.Add($$"""{"_iID":{{v}},"_iStatusPoint":{{cost}}}""");
        }
        File.WriteAllText(Path.Combine(destDir, "config", "BasePointConfig.json"), "[" + string.Join(',', rows) + "]");
        return destDir;
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.EnumerateFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        foreach (string dir in Directory.EnumerateDirectories(source))
            CopyDirectory(dir, Path.Combine(destination, Path.GetFileName(dir)));
    }

    [Fact]
    public async Task LoginSnapshotKillExpFloatAndLevelUpMirrorRathenaWithoutMutatingSqlite()
    {
        string dir = NewTempDir("prog01");
        try
        {
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prt_fild08.gat",
                StartX = 20,
                StartY = 20,
                CharBaseLevel = 2,
                CharJobLevel = 2,
                OnLoadEndAck = async s =>
                {
                    await s.SendCoupleStatusAsync(RathenaEvents.SpStr, 12, 3);
                    await s.SendCoupleStatusAsync(RathenaEvents.SpAgi, 10, 1);
                    await s.SendCoupleStatusAsync(RathenaEvents.SpVit, 5, 0);
                    await s.SendCoupleStatusAsync(RathenaEvents.SpInt, 4, 0);
                    await s.SendCoupleStatusAsync(RathenaEvents.SpDex, 8, 2);
                    await s.SendCoupleStatusAsync(RathenaEvents.SpLuk, 2, 0);
                    await s.SendFullStatusAsync(
                        statusPoints: 15,
                        str: 12, neededStr: 3, agi: 10, neededAgi: 2, vit: 5, neededVit: 2,
                        @int: 4, neededInt: 2, dex: 8, neededDex: 2, luk: 2, neededLuk: 2,
                        atk1: 22, atk2: 10, matk1: 18, matk2: 12, def1: 5, def2: 8,
                        mdef1: 3, mdef2: 6, hit: 14, flee1: 16, flee2: 2, crit: 4, aspd: 647);
                    await s.SendLongLongParChangeAsync(RathenaEvents.SpNextBaseExp, 100);
                    await s.SendLongLongParChangeAsync(RathenaEvents.SpBaseExp, 50);
                    await s.SendLongLongParChangeAsync(RathenaEvents.SpNextJobExp, 100);
                    await s.SendLongLongParChangeAsync(RathenaEvents.SpJobExp, 20);
                    await s.SendParChangeAsync(RathenaEvents.SpMaxHp, 450);
                    await s.SendParChangeAsync(RathenaEvents.SpHp, 380);
                    await s.SendParChangeAsync(RathenaEvents.SpMaxSp, 90);
                    await s.SendParChangeAsync(RathenaEvents.SpSp, 75);
                },
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = await server.InWorldAsync("ProgHero", account: "proguser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var session = server.Session(bot);
            var character = server.Service<CharacterService>();

            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.RoleBaseInfoSync) is RoleBaseInfo { Level: 2, JobLevel: 2, Exp: 7 }
                && character.Stats(session)[AttributeId.Atk] == 32
                && character.Stats(session)[AttributeId.MaxHp] == 450,
                "login progression snapshot mirrored");

            var stats = await server.OnLoopAsync(() => Task.FromResult(character.Stats(session)));
            Assert.Equal(15, stats[Ro1StatRules.AttrStr]);
            Assert.Equal(12, stats.Base[Ro1StatRules.AttrStr]);
            Assert.Equal(11, stats[Ro1StatRules.AttrAgi]);
            Assert.Equal(10, stats.Base[Ro1StatRules.AttrAgi]);
            Assert.Equal(10, stats[Ro1StatRules.AttrDex]);
            Assert.Equal(8, stats.Base[Ro1StatRules.AttrDex]);
            Assert.Equal(32, stats[AttributeId.Atk]);
            Assert.Equal(22, stats.Base[AttributeId.Atk]);
            Assert.Equal(18, stats[AttributeId.Matk]);
            Assert.Equal(12, stats.Base[AttributeId.Matk]);
            Assert.Equal(13, stats[AttributeId.Def]);
            Assert.Equal(9, stats[AttributeId.Mdef]);
            Assert.Equal(14, stats[AttributeId.Hit]);
            Assert.Equal(16, stats[AttributeId.Flee]);
            Assert.Equal(4, stats[AttributeId.Cri]);
            Assert.Equal(135, stats[AttributeId.BaseAspd]);
            Assert.Equal(RoleSessionService.DefaultSpeed, stats[AttributeId.Speed]);
            Assert.Equal(2, stats[AttributeId.Level]);
            // Phase 2 vitals coexistence
            Assert.Equal(450, stats[AttributeId.MaxHp]);
            Assert.Equal(380, stats[AttributeId.Hp]);
            Assert.Equal(90, stats[AttributeId.MaxSp]);
            Assert.Equal(75, stats[AttributeId.Sp]);

            // Login baseline must NOT emit a fake 31322 +EXP toast
            Assert.DoesNotContain(bot.Inbox.Snapshot(), e => e.IsGame(CharacterService.GetRewardNotify));

            var attrSnapshot = await server.OnLoopAsync(() =>
                Task.FromResult(Assert.IsType<BaseAttrInfo>(session.Synced[CharacterService.BaseAttrSync])));
            Assert.Equal(15, attrSnapshot.AllPlanBaseProperty[0].AttrPoints);
            Assert.Equal(12, attrSnapshot.AllPlanBaseProperty[0].BaseProperty[Ro1StatRules.AttrStr]);
            Assert.Equal(15 + attrSnapshot.AllPlanBaseProperty[0].UsedAttrPoints, attrSnapshot.AllAttrPoints);

            // Kill EXP gain -> unscaled 31322 float (+25 Base, +15 Job) + scaled 5066 bar (75/100 of 14 = 10)
            await fake.SendRawAsync([
                .. FakeRathenaServer.BuildLongLongParChange(RathenaEvents.SpBaseExp, 75),
                .. FakeRathenaServer.BuildLongLongParChange(RathenaEvents.SpJobExp, 35),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            await server.UntilAsync(() =>
            {
                var rewards = bot.Inbox.Snapshot()
                    .Where(e => e.IsGame(CharacterService.GetRewardNotify))
                    .Select(e => GetRewardNotify.Parser.ParseFrom(e.Body))
                    .Where(n => n.RewardType.Contains(1))
                    .SelectMany(n => n.Rewards)
                    .ToList();
                return rewards.Any(r => r.ItemEntry == ItemId.BaseExp && r.Stack == 25)
                    && rewards.Any(r => r.ItemEntry == ItemId.JobExp && r.Stack == 15)
                    && session.Synced.GetValueOrDefault(CharacterService.RoleBaseInfoSync) is RoleBaseInfo { Exp: 10 };
            }, "kill EXP 31322 float and 5066 scaled exp updated");

            // EXP decrease (death penalty) updates 5066 silently with no 31322 float
            int rewardsBeforePenalty = bot.Inbox.Snapshot().Count(e => e.IsGame(CharacterService.GetRewardNotify));
            await fake.SendLongLongParChangeAsync(RathenaEvents.SpBaseExp, 65);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.RoleBaseInfoSync) is RoleBaseInfo { Exp: 9 },
                "5066 exp penalty reflected");
            Assert.Equal(rewardsBeforePenalty, bot.Inbox.Snapshot().Count(e => e.IsGame(CharacterService.GetRewardNotify)));

            // Base & Job level-up burst -> wraparound 31322 ((100-65)+10 = 45), 5066 Lv 3/3, 5067 18 pts, 31008/31048 MaxHp 520
            using var levelUpRewardExpected = bot.Inbox.Expect(e =>
                e.IsGame(CharacterService.GetRewardNotify)
                && GetRewardNotify.Parser.ParseFrom(e.Body).Rewards.Any(r => r.ItemEntry == ItemId.BaseExp && r.Stack == 45));
            using var levelUpPropExpected = bot.Inbox.Expect(e =>
                e.IsGame(CharacterService.OnePropertyChange)
                && OnePropertyChange.Parser.ParseFrom(e.Body).Property.Propertys.Any(p => p.PropertyId == AttributeId.Level && p.Data == 3));
            using var levelUpAoiExpected = bot.Inbox.Expect(e =>
                e.IsGame(CharacterService.AoiAttrChange)
                && AOIAttrChange.Parser.ParseFrom(e.Body).Property.Any(p => p.Idx == AttributeId.Level && p.Data == 3));

            await fake.SendRawAsync([
                .. FakeRathenaServer.BuildParChange(RathenaEvents.SpBaseLevel, 3),
                .. FakeRathenaServer.BuildParChange(RathenaEvents.SpJobLevel, 3),
                .. FakeRathenaServer.BuildParChange(RathenaEvents.SpStatusPoint, 18),
                .. FakeRathenaServer.BuildParChange(RathenaEvents.SpMaxHp, 520),
                .. FakeRathenaServer.BuildParChange(RathenaEvents.SpHp, 520),
                .. FakeRathenaServer.BuildLongLongParChange(RathenaEvents.SpBaseExp, 10),
                .. FakeRathenaServer.BuildLongLongParChange(RathenaEvents.SpNextBaseExp, 200),
                .. FakeRathenaServer.BuildUnitEffect(fake.AccountId, RathenaEvents.EffectBaseLevelUp),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            await levelUpRewardExpected.WaitAsync(TestServer.DefaultWait);
            await levelUpPropExpected.WaitAsync(TestServer.DefaultWait);
            await levelUpAoiExpected.WaitAsync(TestServer.DefaultWait);

            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.RoleBaseInfoSync) is RoleBaseInfo { Level: 3, JobLevel: 3, Exp: 1 }
                && session.Synced.GetValueOrDefault(CharacterService.BaseAttrSync) is BaseAttrInfo attr && attr.AllPlanBaseProperty[0].AttrPoints == 18
                && character.Stats(session)[AttributeId.MaxHp] == 520,
                "level-up burst applied to 5066/5067/stats");

            // SQLite RoleProgress must remain untouched
            var progress = await server.OnLoopAsync(() => Task.FromResult((session.Progress!.Level, session.Progress.Stats[0])));
            Assert.Equal((1, 1), progress);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task StatAllocationEnforcesRo1CostsAndCap99Forwards00BBAndRefusesResetAndPlanSwitch()
    {
        string dir = NewTempDir("prog02");
        string customGameData = Path.Combine(Path.GetTempPath(), $"ro3emu-gamedata-prog02-{Guid.NewGuid():N}");
        CopySyntheticGameDataWithBasePointConfig(customGameData);
        try
        {
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prt_fild08.gat",
                StartX = 20,
                StartY = 20,
                OnLoadEndAck = async s =>
                {
                    await s.SendFullStatusAsync(
                        statusPoints: 20,
                        str: 30, neededStr: 4, agi: 10, neededAgi: 2, vit: 1, neededVit: 2,
                        @int: 1, neededInt: 2, dex: 1, neededDex: 2, luk: 1, neededLuk: 2);
                    await s.SendCoupleStatusAsync(RathenaEvents.SpStr, 30, 0);
                    await s.SendCoupleStatusAsync(RathenaEvents.SpAgi, 10, 0);
                    await s.SendCoupleStatusAsync(RathenaEvents.SpVit, 1, 0);
                    await s.SendCoupleStatusAsync(RathenaEvents.SpInt, 1, 0);
                    await s.SendCoupleStatusAsync(RathenaEvents.SpDex, 1, 0);
                    await s.SendCoupleStatusAsync(RathenaEvents.SpLuk, 1, 0);
                    await s.SendParChangeAsync(RathenaEvents.SpMaxHp, 400);
                    await s.SendParChangeAsync(RathenaEvents.SpHp, 400);
                },
            };

            await using var server = await TestServer.StartSyntheticAsync(
                configure: o => o.GameDataDir = customGameData,
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = await server.InWorldAsync("StatHero", account: "statuser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var session = server.Session(bot);
            var character = server.Service<CharacterService>();

            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.BaseAttrSync) is BaseAttrInfo attr
                && attr.AllPlanBaseProperty[0].AttrPoints == 20
                && attr.AllPlanBaseProperty[0].BaseProperty[Ro1StatRules.AttrStr] == 30,
                "initial 0x00BD stat snapshot synced");

            // 5bb885f live fix: 5067 UsedAttrPoints uses RO3 StatCost and AllAttrPoints = StatusPoints + UsedAttrPoints
            var initialAttr = await server.OnLoopAsync(() =>
                Task.FromResult(Assert.IsType<BaseAttrInfo>(session.Synced[CharacterService.BaseAttrSync])));
            int expectedRo3Used = character.StatCost(30) + character.StatCost(10);
            Assert.True(expectedRo3Used > 0);
            Assert.Equal(expectedRo3Used, initialAttr.AllPlanBaseProperty[0].UsedAttrPoints);
            Assert.Equal(20 + expectedRo3Used, initialAttr.AllAttrPoints);
            Assert.Equal(20, initialAttr.AllAttrPoints - initialAttr.AllPlanBaseProperty[0].UsedAttrPoints);

            // RO1 cost vs RO3 flat-4: STR 30 -> 35 costs 20 in RO3, 24 in RO1 -> refused with StatPointsShort, zero 0x00BB
            using var shortRspExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.AllocateAttrPoints));
            using var resyncAfterShort = bot.Inbox.Expect(e => e.IsGame(CharacterService.BaseAttrSync));
            await bot.SendGameAsync(CharacterService.AllocateAttrPoints, new AllocateAttrPointReq
            {
                PlanIndex = 0,
                Points = { [Ro1StatRules.AttrStr] = 35 },
            });
            var shortRsp = AllocateAttrPointRsp.Parser.ParseFrom((await shortRspExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(ErrorCodes.StatPointsShort, shortRsp.Result);
            Assert.Equal(30, shortRsp.PlanBaseProperty.BaseProperty[Ro1StatRules.AttrStr]);
            Assert.Equal(20, shortRsp.PlanBaseProperty.AttrPoints);
            await resyncAfterShort.WaitAsync(TestServer.DefaultWait);
            Assert.False(fake.TryReadStatusUp(out _), "No 0x00BB may be sent when RO1 cost exceeds status points");

            // Cap > 99 and decrease refusals -> ErrorCodes.Parameter, zero 0x00BB
            using var capRspExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.AllocateAttrPoints));
            await bot.SendGameAsync(CharacterService.AllocateAttrPoints, new AllocateAttrPointReq
            {
                PlanIndex = 0,
                Points = { [Ro1StatRules.AttrStr] = 100 },
            });
            Assert.Equal(ErrorCodes.Parameter, AllocateAttrPointRsp.Parser.ParseFrom((await capRspExpected.WaitAsync(TestServer.DefaultWait)).Body).Result);

            using var decRspExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.AllocateAttrPoints));
            await bot.SendGameAsync(CharacterService.AllocateAttrPoints, new AllocateAttrPointReq
            {
                PlanIndex = 0,
                Points = { [Ro1StatRules.AttrStr] = 29 },
            });
            Assert.Equal(ErrorCodes.Parameter, AllocateAttrPointRsp.Parser.ParseFrom((await decRspExpected.WaitAsync(TestServer.DefaultWait)).Body).Result);
            Assert.False(fake.TryReadStatusUp(out _));

            // Valid multi-point batch: AGI 10 -> 12 (RO1 cost 2 + 3 = 5 <= 20) sends ONE 0x00BB (SpAgi, amount=2)
            using var okRspExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.AllocateAttrPoints));
            await bot.SendGameAsync(CharacterService.AllocateAttrPoints, new AllocateAttrPointReq
            {
                PlanIndex = 0,
                Points = { [Ro1StatRules.AttrAgi] = 12 },
            });
            var okRsp = AllocateAttrPointRsp.Parser.ParseFrom((await okRspExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(0, okRsp.Result);
            Assert.Equal(12, okRsp.PlanBaseProperty.BaseProperty[Ro1StatRules.AttrAgi]);
            Assert.Equal(15, okRsp.PlanBaseProperty.AttrPoints);

            var (statusType, amount) = await fake.WaitForStatusUpAsync(TestServer.DefaultWait);
            Assert.Equal(RathenaEvents.SpAgi, statusType);
            Assert.Equal((byte)2, amount);
            Assert.False(fake.TryReadStatusUp(out _));

            // rAthena confirms 0x00BC + 0x00B0 + 0x0141 + 0x00BE -> 5067 and 31008 reconcile cleanly, SQLite untouched
            using var propUpdated = bot.Inbox.Expect(e =>
                e.IsGame(CharacterService.OnePropertyChange)
                && OnePropertyChange.Parser.ParseFrom(e.Body).Property.Propertys.Any(p => p.PropertyId == Ro1StatRules.AttrAgi && p.Data == 12));
            await fake.SendStatusChangeAckAsync(RathenaEvents.SpAgi, true, 12);
            await fake.SendParChangeAsync(RathenaEvents.SpStatusPoint, 15);
            await fake.SendCoupleStatusAsync(RathenaEvents.SpAgi, 12, 0);
            await fake.SendStatusUpgradeCostAsync(RathenaEvents.SpUAgi, 3);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await propUpdated.WaitAsync(TestServer.DefaultWait);

            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.BaseAttrSync) is BaseAttrInfo attr
                && attr.AllPlanBaseProperty[0].AttrPoints == 15
                && attr.AllPlanBaseProperty[0].BaseProperty[Ro1StatRules.AttrAgi] == 12,
                "5067 reconciled after 0x00BC/0x00B0/0x0141");
            Assert.Equal(1, await server.OnLoopAsync(() => Task.FromResult(session.Progress!.Stats[1])));

            // a86d81b live fix: a stat already > 99 does not block raising another stat, while raising that >99 stat is refused
            await fake.SendCoupleStatusAsync(RathenaEvents.SpStr, 105, 0);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.BaseAttrSync) is BaseAttrInfo attr
                && attr.AllPlanBaseProperty[0].BaseProperty[Ro1StatRules.AttrStr] == 105,
                "STR 105 mirrored");

            using var raiseOtherExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.AllocateAttrPoints));
            await bot.SendGameAsync(CharacterService.AllocateAttrPoints, new AllocateAttrPointReq
            {
                PlanIndex = 0,
                Points = { [Ro1StatRules.AttrStr] = 105, [Ro1StatRules.AttrVit] = 2 },
            });
            Assert.Equal(0, AllocateAttrPointRsp.Parser.ParseFrom((await raiseOtherExpected.WaitAsync(TestServer.DefaultWait)).Body).Result);
            var (vitType, vitAmount) = await fake.WaitForStatusUpAsync(TestServer.DefaultWait);
            Assert.Equal((RathenaEvents.SpVit, (byte)1), (vitType, vitAmount));

            using var raiseOverCapExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.AllocateAttrPoints));
            await bot.SendGameAsync(CharacterService.AllocateAttrPoints, new AllocateAttrPointReq
            {
                PlanIndex = 0,
                Points = { [Ro1StatRules.AttrStr] = 106 },
            });
            Assert.Equal(ErrorCodes.Parameter, AllocateAttrPointRsp.Parser.ParseFrom((await raiseOverCapExpected.WaitAsync(TestServer.DefaultWait)).Body).Result);
            Assert.False(fake.TryReadStatusUp(out _));

            // 0x00BC ok=0 failure forces a 5067 resync back to rAthena's authoritative snapshot
            using var forcedResync = bot.Inbox.Expect(e => e.IsGame(CharacterService.BaseAttrSync));
            await fake.SendStatusChangeAckAsync(RathenaEvents.SpStr, false, 105);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            var resyncMsg = BaseAttrInfoIncrement.Parser.ParseFrom((await forcedResync.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.True(resyncMsg.SyncAllMark);

            // 31501 ResetAttrPoints & 31504 ChangeStatPlan refused with FeatureUnavailable (31504 echoes DestPlanIndex=0, Flag=1)
            using var resetExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.ResetAttrPoints));
            await bot.SendGameAsync(CharacterService.ResetAttrPoints, new ResetAttrPointReq { PlanIndex = 0 });
            Assert.Equal(ErrorCodes.FeatureUnavailable, ResetAttrPointResp.Parser.ParseFrom((await resetExpected.WaitAsync(TestServer.DefaultWait)).Body).Result);

            using var switchExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.ChangeStatPlan));
            await bot.SendGameAsync(CharacterService.ChangeStatPlan, new PlanAttrPointChangeReq { DestPlanIndex = 1 });
            var switchRsp = PlanAttrPointChangeResq.Parser.ParseFrom((await switchExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(ErrorCodes.FeatureUnavailable, switchRsp.Result);
            Assert.Equal(0, switchRsp.DestPlanIndex);
            Assert.Equal(1, switchRsp.Flag);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            if (Directory.Exists(customGameData)) Directory.Delete(customGameData, recursive: true);
        }
    }

    [Fact]
    public async Task AtCommandForwards00F3RelaysRepliesAndWeakCalibrationFollowsMapWithoutSuppressingSpawns()
    {
        string dir = NewTempDir("livefixes");
        File.WriteAllText(Path.Combine(dir, "rathena", "map_calibration.json"), """
            {
              "maps": {
                "prontera": { "sceneEntry": 10111, "offsetX": 0, "offsetZ": 0, "ok": true },
                "izlude": { "sceneEntry": 10112, "offsetX": 0, "offsetZ": 0, "ok": false }
              }
            }
            """);
        try
        {
            await using var fake = new FakeRathenaServer
            {
                CharName = "CmdHero",
                StartMap = "prontera.gat",
                StartX = 20,
                StartY = 20,
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            var link = server.Service<RathenaLink>();
            // Weak calibration (ok: false, sceneEntry: 10112): followed by ToRo3, NOT calibrated for native spawn suppression
            Assert.True(link.IsCalibratedScene(10111));
            Assert.False(link.IsCalibratedScene(10112));
            Assert.Equal((10112L, 10.5f, 12.5f), link.ToRo3("izlude", 10, 12));

            await using var bot = await server.InWorldAsync("CmdHero", account: "cmduser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            // 17bfe7f live fix: @command in RO3 chat goes as CZ_REQUEST_CHAT 0x00F3 with exact rAthena char name
            await bot.SendChatAsync("4_10111", 2, "@blvl 5");
            string forwarded = await fake.WaitForChatAsync(TestServer.DefaultWait);
            Assert.Equal("CmdHero : @blvl 5", forwarded);

            // rAthena 0x008E and 0x02C1 replies return to RO3 as BroadCastNotify (GmCommands.ReplyAsync)
            using var plainReplyExpected = bot.Inbox.Expect(e =>
                e.IsGame(GmCommands.BroadcastNotify)
                && BroadCastNotify.Parser.ParseFrom(e.Body).Content == "Base level raised.");
            await fake.SendChatReplyAsync("Base level raised.");
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(50));
            await plainReplyExpected.WaitAsync(TestServer.DefaultWait);

            using var coloredReplyExpected = bot.Inbox.Expect(e =>
                e.IsGame(GmCommands.BroadcastNotify)
                && BroadCastNotify.Parser.ParseFrom(e.Body).Content == "Stats reset.");
            await fake.SendColoredChatReplyAsync("Stats reset.");
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(50));
            await coloredReplyExpected.WaitAsync(TestServer.DefaultWait);

            // 6ca6239 live fix: warping to a weak-calibrated map (izlude, ok: false) still moves the RO3 session to scene 10112
            var session = server.Session(bot);
            await fake.SendWarpAsync("izlude.gat", 15, 18);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await server.UntilAsync(() => session.SceneEntry == 10112, "player followed rAthena to weak-calibrated izlude");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task NonHybridServerLeavesProgressionHookUnwiredAndNativeAllocationWorks()
    {
        await using var server = await TestServer.StartSyntheticAsync(clock: TestServer.CreateFakeClock());

        Assert.False(server.Service<RathenaLink>().Enabled);
        Assert.Null(server.Service<CharacterService>().Hybrid);
        Assert.Null(server.Service<ChatService>().HybridCommand);

        await using var bot = await server.InWorldAsync("NativeHero", account: "nativeuser");
        var session = server.Session(bot);

        using var rspExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.AllocateAttrPoints));
        await bot.SendGameAsync(CharacterService.AllocateAttrPoints, new AllocateAttrPointReq
        {
            PlanIndex = 0,
            Points = { [Ro1StatRules.AttrStr] = 5 },
        });
        var rsp = AllocateAttrPointRsp.Parser.ParseFrom((await rspExpected.WaitAsync(TestServer.DefaultWait)).Body);
        Assert.Equal(0, rsp.Result);
        Assert.Equal(5, rsp.PlanBaseProperty.BaseProperty[Ro1StatRules.AttrStr]);
        Assert.Equal(5, await server.OnLoopAsync(() => Task.FromResult(session.Progress!.Stats[0])));
    }
}
