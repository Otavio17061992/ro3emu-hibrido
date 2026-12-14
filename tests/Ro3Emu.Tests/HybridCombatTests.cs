using Romsg;
using Ro3Emu.Server.Game;
using Ro3Emu.Server.Maps;
using Ro3Emu.Server.Rathena;
using Ro3Emu.Tests.Fixtures;
using Xunit;

namespace Ro3Emu.Tests;

public sealed class HybridCombatTests
{
    private static string NewTempDir(string tag)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"ro3emu-combat-{tag}-{Guid.NewGuid():N}");
        FakeRathenaServer.CreateHybridDataDir(dir);
        return dir;
    }

    private static string[] HybridArgs(FakeRathenaServer fake) =>
        ["--Rathena:Enabled=true", "--Rathena:Host=127.0.0.1", $"--Rathena:LoginPort={fake.LoginPort}"];

    [Fact]
    public async Task NormalAttackSends0437SuppressesNativeLoopHoldsArrivalStopHandlesInterruptAnd0139Chase()
    {
        string dir = NewTempDir("comb01");
        try
        {
            const uint poringAid = 110010001;
            const uint lunaticAid = 110010002;
            const uint npcAid = 110010003;

            await using var fake = new FakeRathenaServer
            {
                StartMap = "prt_fild08.gat",
                StartX = 20,
                StartY = 20,
                OnLoadEndAck = async s =>
                {
                    await s.SendAttackRangeAsync(1);
                    // Adjacent Poring (distance 1 <= range 1) + farther Lunatic + visible NPC
                    await s.SendIdleUnitAsync(poringAid, RathenaUnitKind.Mob, 1002, 21, 20, 4, "Poring", hp: -1, maxHp: -1);
                    await s.SendIdleUnitAsync(lunaticAid, RathenaUnitKind.Mob, 1063, 25, 20, 4, "Lunatic", hp: -1, maxHp: -1);
                    await s.SendIdleUnitAsync(npcAid, RathenaUnitKind.Npc, 112, 22, 22, 4, "Kafra#fild");
                },
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            long poringUid = HybridUid.FromAid(poringAid);
            long lunaticUid = HybridUid.FromAid(lunaticAid);
            long npcUid = HybridUid.FromAid(npcAid);

            await using var bot = await server.InWorldAsync("CombHero", account: "combuser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var session = server.Session(bot);
            int normalSkill = await server.OnLoopAsync(() => Task.FromResult(server.Service<SkillService>().CurrentAttack(session)));

            // Lock + cast normal attack on adjacent Poring -> Result 0 (NOT 3022), 0x0437 repeat, no native AttackLoop
            using var castRspExpected = bot.Inbox.Expect(e => e.IsGame(CombatService.UseSkill));
            await bot.SendGameAsync(CombatService.LockEnemy, new LockEnemyReq { EnemyId = poringUid });
            await bot.SendGameAsync(CombatService.UseSkill, new CastSkillReq { SkillId = normalSkill, TargetId = poringUid });
            var castRsp = CastSkillRsp.Parser.ParseFrom((await castRspExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(0, castRsp.Result);

            var (attackTarget, action) = await fake.WaitForAttackAsync(TestServer.DefaultWait);
            Assert.Equal(poringAid, attackTarget);
            Assert.Equal(RathenaEvents.ActAttackRepeat, action);
            Assert.Null(await server.OnLoopAsync(() => Task.FromResult(session.Attack)));

            // Arrival WalkReq { BStop = true } and nearby step must NOT emit 0x035F to cancel rAthena's attack
            await bot.WalkAsync(20.5f, 0f, 20.5f, stop: true);
            await bot.WalkAsync(22.5f, 0f, 20.5f, stop: false);
            await bot.HeartbeatAsync();
            Assert.False(fake.TryReadWalk(out _), "Arrival stop / nearby walk must not cancel rAthena attack");

            // 0x0139 out-of-reach triggers ChaseTarget -> 0x035F (target cell) + 0x0437 repeat
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(400));
            await fake.SendAttackRangeFailAsync(poringAid, tx: 23, ty: 20, px: 20, py: 20, range: 1);
            var (chaseX, chaseY) = await fake.WaitForWalkAsync(TestServer.DefaultWait);
            Assert.Equal((23, 20), (chaseX, chaseY));
            var (retryTarget, retryAction) = await fake.WaitForAttackAsync(TestServer.DefaultWait);
            Assert.Equal(poringAid, retryTarget);
            Assert.Equal(RathenaEvents.ActAttackRepeat, retryAction);

            // Deliberate walk far away cancels attack hold and forwards 0x035F
            await bot.WalkAsync(40.5f, 0f, 40.5f, stop: false);
            var (awayX, awayY) = await fake.WaitForWalkAsync(TestServer.DefaultWait);
            Assert.Equal((40, 40), (awayX, awayY));

            // Refusals: non-normal skill -> FeatureUnavailable; mirrored NPC -> SkillTargetInvalid
            using var skillRefused = bot.Inbox.Expect(e => e.IsGame(CombatService.UseSkill));
            await bot.SendGameAsync(CombatService.UseSkill, new CastSkillReq { SkillId = normalSkill + 999, TargetId = poringUid });
            Assert.Equal(ErrorCodes.FeatureUnavailable, CastSkillRsp.Parser.ParseFrom((await skillRefused.WaitAsync(TestServer.DefaultWait)).Body).Result);

            using var npcRefused = bot.Inbox.Expect(e => e.IsGame(CombatService.UseSkill));
            await bot.SendGameAsync(CombatService.UseSkill, new CastSkillReq { SkillId = normalSkill, TargetId = npcUid });
            Assert.Equal(ErrorCodes.SkillTargetInvalid, CastSkillRsp.Parser.ParseFrom((await npcRefused.WaitAsync(TestServer.DefaultWait)).Body).Result);

            // 31124 SkillInterruptReq replies SkillInterruptResp and forwards NxtSkill to switch targets
            using var intExpected = bot.Inbox.Expect(e => e.IsGame(CombatService.SkillInterrupt));
            using var nextCastExpected = bot.Inbox.Expect(e => e.IsGame(CombatService.UseSkill));
            await bot.SendGameAsync(CombatService.SkillInterrupt, new SkillInterruptReq
            {
                NxtSkill = new CastSkillReq { SkillId = normalSkill, TargetId = lunaticUid },
            });
            var intRsp = SkillInterruptResp.Parser.ParseFrom((await intExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.False(intRsp.IsInterruptSucc);
            Assert.Equal(0, CastSkillRsp.Parser.ParseFrom((await nextCastExpected.WaitAsync(TestServer.DefaultWait)).Body).Result);
            var (switchedTarget, _) = await fake.WaitForAttackAsync(TestServer.DefaultWait);
            Assert.Equal(lunaticAid, switchedTarget);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task CombatActionsMobHpAndCorpseDeathMirrorToRo3Visuals()
    {
        string dir = NewTempDir("comb02");
        try
        {
            const uint poringAid = 110020001;
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prt_fild08.gat",
                StartX = 20,
                StartY = 20,
                OnLoadEndAck = async s =>
                {
                    await s.SendIdleUnitAsync(poringAid, RathenaUnitKind.Mob, 1002, 21, 20, 4, "Poring", hp: -1, maxHp: -1);
                },
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            long poringUid = HybridUid.FromAid(poringAid);
            await using var bot = await server.InWorldAsync("VisualHero", account: "visuser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var session = server.Session(bot);
            int normalSkill = await server.OnLoopAsync(() => Task.FromResult(server.Service<SkillService>().CurrentAttack(session)));

            // Non-combat 0x08C8 (sit/stand/pickup types 1, 2, 3) emit nothing; followed by normal hit -> 31100 + 31101
            using var use1 = bot.Inbox.Expect(e => e.IsGame(CombatService.UseInSkill));
            using var hit1 = bot.Inbox.Expect(e => e.IsGame(CombatService.SkillHit));
            await fake.SendCombatActionAsync(fake.AccountId, poringAid, damage: 99, actionType: 1);
            await fake.SendCombatActionAsync(fake.AccountId, poringAid, damage: 99, actionType: 2);
            await fake.SendCombatActionAsync(fake.AccountId, poringAid, damage: 99, actionType: 3);
            await fake.SendCombatActionAsync(fake.AccountId, poringAid, damage: 35, actionType: 0);
            var u1 = UseInSkillInfo.Parser.ParseFrom((await use1.WaitAsync(TestServer.DefaultWait)).Body);
            var h1 = SkillHitInfo.Parser.ParseFrom((await hit1.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(u1.SessionId, h1.SessionId);
            Assert.Equal(35, h1.Dsts[0].Damage);
            Assert.Equal(DamageHitResult.Normal, h1.Dsts[0].HitResult);

            // Critical hit (type 10), Miss (damage 0), Lucky Dodge (type 11), Dual-Wield (40 + 25 -> 65, Split = 2)
            using var hitCrit = bot.Inbox.Expect(e => e.IsGame(CombatService.SkillHit)
                && SkillHitInfo.Parser.ParseFrom(e.Body).Dsts[0].HitResult == DamageHitResult.Critical);
            await fake.SendCombatActionAsync(fake.AccountId, poringAid, damage: 80, actionType: RathenaEvents.DmgCritical);
            var hc = SkillHitInfo.Parser.ParseFrom((await hitCrit.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(80, hc.Dsts[0].Damage);

            using var hitMiss = bot.Inbox.Expect(e => e.IsGame(CombatService.SkillHit)
                && SkillHitInfo.Parser.ParseFrom(e.Body).Dsts[0].HitResult == DamageHitResult.Miss);
            await fake.SendCombatActionAsync(fake.AccountId, poringAid, damage: 0, actionType: 0);
            var hm = SkillHitInfo.Parser.ParseFrom((await hitMiss.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(0, hm.Dsts[0].Damage);

            using var hitLucky = bot.Inbox.Expect(e => e.IsGame(CombatService.SkillHit)
                && SkillHitInfo.Parser.ParseFrom(e.Body).Dsts[0].HitResult == DamageHitResult.Miss);
            await fake.SendCombatActionAsync(fake.AccountId, poringAid, damage: 12, actionType: RathenaEvents.DmgLuckyDodge);
            var hl = SkillHitInfo.Parser.ParseFrom((await hitLucky.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(0, hl.Dsts[0].Damage);

            using var hitDual = bot.Inbox.Expect(e => e.IsGame(CombatService.SkillHit)
                && SkillHitInfo.Parser.ParseFrom(e.Body).Split == 2);
            await fake.SendCombatActionAsync(fake.AccountId, poringAid, damage: 40, actionType: 0, div: 1, damage2: 25);
            var hd = SkillHitInfo.Parser.ParseFrom((await hitDual.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(65, hd.Dsts[0].Damage);
            Assert.Equal(2, hd.Split);

            // 0x0977 Mob HP bar -> 31048 carrying BOTH Idx=101 (MaxHp=50) and Idx=2000 (Hp=35)
            using var hpBarExpected = bot.Inbox.Expect(e => e.IsGame(CombatService.AoiAttrChange)
                && AOIAttrChange.Parser.ParseFrom(e.Body).EntityUuid == (ulong)poringUid);
            await fake.SendMonsterHpAsync(poringAid, hp: 35, maxHp: 50);
            var hpBar = AOIAttrChange.Parser.ParseFrom((await hpBarExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Contains(hpBar.Property, p => p.Idx == AttributeId.MaxHp && p.Data == 50);
            Assert.Contains(hpBar.Property, p => p.Idx == CharacterService.Hp && p.Data == 35);

            // 0x0080 vanishType=1 -> immediate 31048 (Hp=0) + 31049 (Dead), corpse refused on cast, delayed 31037 LeaveAoi
            using var deadAttrExpected = bot.Inbox.Expect(e => e.IsGame(CombatService.AoiAttrChange)
                && AOIAttrChange.Parser.ParseFrom(e.Body).EntityUuid == (ulong)poringUid);
            using var deadStateExpected = bot.Inbox.Expect(e => e.IsGame(CombatService.EntityBaseChange)
                && EntityBase.Parser.ParseFrom(e.Body).Uuid == (ulong)poringUid);
            using var corpseLeaveExpected = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.SyncAoiView)
                && AoIViewChangeData.Parser.ParseFrom(e.Body).LeaveAoi.Contains((ulong)poringUid));
            await fake.SendUnitVanishAsync(poringAid, vanishType: 1);

            var deadAttr = AOIAttrChange.Parser.ParseFrom((await deadAttrExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Contains(deadAttr.Property, p => p.Idx == CharacterService.Hp && p.Data == 0);
            var deadState = EntityBase.Parser.ParseFrom((await deadStateExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(EntityState.Dead, deadState.State);

            // Attacking the dead corpse before it despawns returns SkillTargetInvalid
            using var corpseCastRefused = bot.Inbox.Expect(e => e.IsGame(CombatService.UseSkill));
            await bot.SendGameAsync(CombatService.UseSkill, new CastSkillReq { SkillId = normalSkill, TargetId = poringUid });
            Assert.Equal(ErrorCodes.SkillTargetInvalid, CastSkillRsp.Parser.ParseFrom((await corpseCastRefused.WaitAsync(TestServer.DefaultWait)).Body).Result);

            // Advance FakeTimeProvider past corpse delay (default 2 s) -> 31037 LeaveAoi arrives
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(2500));
            var leaveView = AoIViewChangeData.Parser.ParseFrom((await corpseLeaveExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Contains((ulong)poringUid, leaveView.LeaveAoi);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task PlayerVitalsDeathAndRespawnStayAuthoritativeFromRathena()
    {
        string dir = NewTempDir("comb03");
        try
        {
            const uint poringAid = 110030001;
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prt_fild08.gat",
                StartX = 20,
                StartY = 20,
                OnLoadEndAck = async s =>
                {
                    await s.SendIdleUnitAsync(poringAid, RathenaUnitKind.Mob, 1002, 21, 20, 4, "Poring");
                },
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = await server.InWorldAsync("VitalHero", account: "vitaluser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var session = server.Session(bot);

            // 0x00B0 sets rAthena vitals without RO3 Lv1 Novice clamping, and native RegenAsync does not heal
            await fake.SendParChangeAsync(RathenaEvents.SpMaxHp, 2500);
            await fake.SendParChangeAsync(RathenaEvents.SpHp, 1800);
            await fake.SendParChangeAsync(RathenaEvents.SpMaxSp, 400);
            await fake.SendParChangeAsync(RathenaEvents.SpSp, 250);
            await server.UntilAsync(() => session.CurrentHp == 1800 && session.CurrentSp == 250
                && server.Service<CharacterService>().Stats(session)[AttributeId.MaxHp] == 2500,
                "RO3 vitals should mirror rAthena without Lv1 clamping");

            await server.AdvanceAsync(TimeSpan.FromSeconds(6));
            Assert.Equal(1800, await server.OnLoopAsync(() => Task.FromResult(session.CurrentHp)));

            // Mob hit + 0x00B0 SpHp=0 enters dead state (31024 Dead + 31049 Dead + 30112 BDead=true)
            using var lifeDeadExpected = bot.Inbox.Expect(e => e.IsGame(WorldCoreService.LifeStatus)
                && PlayerLifeStatusNotify.Parser.ParseFrom(e.Body).PlayerLifeStatus == EPlayerLifeStatus.Dead);
            using var baseDeadExpected = bot.Inbox.Expect(e => e.IsGame(CombatService.EntityBaseChange)
                && EntityBase.Parser.ParseFrom(e.Body).State == EntityState.Dead);
            using var revivePanelDead = bot.Inbox.Expect(e => e.IsGame(CombatService.ReviveInfo)
                && SyncClientPlayerReviveInfoNtf.Parser.ParseFrom(e.Body).BDead);
            await fake.SendCombatActionAsync(poringAid, fake.AccountId, damage: 1800, actionType: 0);
            await fake.SendParChangeAsync(RathenaEvents.SpHp, 0);

            await lifeDeadExpected.WaitAsync(TestServer.DefaultWait);
            await baseDeadExpected.WaitAsync(TestServer.DefaultWait);
            await revivePanelDead.WaitAsync(TestServer.DefaultWait);
            Assert.True(await server.OnLoopAsync(() => Task.FromResult(session.Dead)));

            // 31019 ItemRevive is refused with FeatureUnavailable
            using var itemReviveExpected = bot.Inbox.Expect(e => e.IsGame(WorldCoreService.ReliveItem));
            await bot.SendGameAsync(WorldCoreService.ReliveItem, new EntityReliveCostItemReq());
            var itemReviveRsp = EntityReliveCostItemResp.Parser.ParseFrom((await itemReviveExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(ErrorCodes.FeatureUnavailable, itemReviveRsp.Result);

            // 31013 Relive sends 0x00B2 (type 0) to rAthena, replies Result=0, keeps session.Dead=true until rAthena answers
            using var reliveAckExpected = bot.Inbox.Expect(e => e.IsGame(CombatService.Relive));
            await bot.SendGameAsync(CombatService.Relive, new EntityReliveReq());
            var reliveAck = EntityReliveAck.Parser.ParseFrom((await reliveAckExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(0, reliveAck.Result);
            Assert.Equal((byte)0, await fake.WaitForRestartAsync(TestServer.DefaultWait));
            Assert.True(await server.OnLoopAsync(() => Task.FromResult(session.Dead)));

            // 0x00B0 (SpHp=1250) + 0x0091 warp to prontera -> scene switches alive and 30112 BDead=false fires
            using var switchExpected = bot.Inbox.Expect(e => e.IsGame(MsgId.SwitchSceneLine));
            using var reviveClearExpected = bot.Inbox.Expect(e => e.IsGame(CombatService.ReviveInfo)
                && !SyncClientPlayerReviveInfoNtf.Parser.ParseFrom(e.Body).BDead);
            byte[] burst = [.. FakeRathenaServer.BuildParChange(RathenaEvents.SpHp, 1250), .. FakeRathenaServer.BuildWarp("prontera", 150, 186)];
            await fake.SendRawAsync(burst);
            await fake.WaitForLoadEndAckAsync(TestServer.DefaultWait);

            var sw = SwitchSceneLineResp.Parser.ParseFrom((await switchExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(SyntheticData.Town, sw.SceneEntry);
            Assert.False(await server.OnLoopAsync(() => Task.FromResult(session.Dead)));
            Assert.Equal(1250, await server.OnLoopAsync(() => Task.FromResult(session.CurrentHp)));

            await bot.SendGameAsync(MsgId.SceneLoaded, new SceneLoadedReq { SceneId = sw.SceneEntry });
            var clearNtf = SyncClientPlayerReviveInfoNtf.Parser.ParseFrom((await reviveClearExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.False(clearNtf.BDead);

            // Same-map resurrection via 0x0148 when dead restores Alive immediately without scene reload
            await fake.SendParChangeAsync(RathenaEvents.SpHp, 0);
            await server.UntilAsync(() => session.Dead, "player should enter dead state again");
            using var resAliveExpected = bot.Inbox.Expect(e => e.IsGame(CombatService.ReviveInfo)
                && !SyncClientPlayerReviveInfoNtf.Parser.ParseFrom(e.Body).BDead);
            await fake.SendResurrectionAsync(fake.AccountId, type: 1);
            await resAliveExpected.WaitAsync(TestServer.DefaultWait);
            Assert.False(await server.OnLoopAsync(() => Task.FromResult(session.Dead)));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task NonHybridServerLeavesCombatAndVitalsHooksUnwired()
    {
        await using var server = await TestServer.StartSyntheticAsync(clock: TestServer.CreateFakeClock());
        Assert.False(server.Service<RathenaLink>().Enabled);
        Assert.Null(server.Service<CombatService>().Hybrid);
        Assert.Null(server.Service<CharacterService>().HybridVitals);
    }
}
