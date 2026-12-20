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

            // Deliberate walk far away cancels attack hold and forwards a safe stepped 0x035F hop (<= 12 cells)
            await bot.WalkAsync(40.5f, 0f, 40.5f, stop: false);
            var (awayX, awayY) = await fake.WaitForWalkAsync(TestServer.DefaultWait);
            Assert.Equal((32, 32), (awayX, awayY));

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

            // A mob's skill on the player (ZC_NOTIFY_SKILL 0x01DE, Earthquake 653, 3 hits) is drawn as its hit with the number;
            // damage -1 (no display) draws nothing
            using var hitSkill = bot.Inbox.Expect(e => e.IsGame(CombatService.SkillHit)
                && SkillHitInfo.Parser.ParseFrom(e.Body).Dsts[0].Damage == 777);
            await fake.SendRawAsync(FakeRathenaServer.BuildSkillDamage(653, poringAid, fake.AccountId, damage: -1));
            await fake.SendRawAsync(FakeRathenaServer.BuildSkillDamage(653, poringAid, fake.AccountId, damage: 777, count: 3, action: 8));
            var hs = SkillHitInfo.Parser.ParseFrom((await hitSkill.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(3, hs.Split);
            Assert.Equal(DamageHitResult.Normal, hs.Dsts[0].HitResult);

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
    public async Task PositionDesyncRecoversViaSteppedHopsHitlockFreezeSpiralAndSpeedSync()
    {
        string dir = NewTempDir("pos-sync");
        try
        {
            const uint orcAid = 110_016_292;
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prt_fild08.gat",
                StartX = 20,
                StartY = 20,
                OnLoadEndAck = async f =>
                {
                    await f.SendSpawnUnitAsync(orcAid, RathenaUnitKind.Mob, 1002, 22, 20, 4, "Orc", hp: 500, maxHp: 500);
                    await f.SendFullStatusAsync(
                        statusPoints: 0,
                        str: 10, neededStr: 2, agi: 10, neededAgi: 2, vit: 10, neededVit: 2,
                        @int: 10, neededInt: 2, dex: 10, neededDex: 2, luk: 10, neededLuk: 2);
                    await f.SendParChangeAsync(RathenaEvents.SpSpeed, 150);
                },
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = await server.InWorldAsync("SyncHero", account: "syncuser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var session = server.Session(bot);
            var character = server.Service<CharacterService>();
            var link = server.Service<RathenaLink>();

            // SP_SPEED 150 ms/cell -> 667 cm/s, then Increase AGI SP_SPEED 120 ms/cell -> 833 cm/s
            await server.UntilAsync(() => character.Stats(session)[AttributeId.Speed] == 667, "initial SP_SPEED 150 synced");
            await fake.SendParChangeAsync(RathenaEvents.SpSpeed, 120);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await server.UntilAsync(() => character.Stats(session)[AttributeId.Speed] == 833, "Increase AGI SP_SPEED 120 synced");

            // Walk 28 cells away (reproduces orcsdun01 > max_walk_path=17 deadlock): first hop MUST be clamped <= 12 cells
            await bot.WalkAsync(48.5f, 0f, 20.5f, stop: true);
            var (hop1X, hop1Y) = await fake.WaitForWalkAsync(TestServer.DefaultWait);
            Assert.Equal((32, 20), (hop1X, hop1Y));

            // rAthena confirms 0x0087 (20,20 -> 32,20); advance 360 ms (3 cells at 120 ms/cell -> interpolated at 23,20)
            await fake.SendPlayerMoveAsync(20, 20, 32, 20);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(360));
            var player = link.Player("syncuser")!;
            var (midX, midY) = player.CurrentCell();
            Assert.InRange(midX, 22, 24);
            Assert.Equal(20, midY);

            // Mob hits player with dmotion=600 (rAthena stops walking WITHOUT 0x0088): CurrentCell freezes at ~23,20
            await fake.SendCombatActionAsync(orcAid, fake.AccountId, damage: 50, div: 1, actionType: 0, srcSpeed: 400, dmgSpeed: 600);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            var (frozenX, frozenY) = player.CurrentCell();
            Assert.InRange(frozenX, 22, 25);
            Assert.Equal(20, frozenY);

            // Drain any pull emitted on the hit, then advance past hitlock so proactive TickFollow sends a stepped hop
            while (fake.TryReadWalk(out _)) { }
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(900));
            var (resumeX, resumeY) = await fake.WaitForWalkAsync(TestServer.DefaultWait);
            Assert.True(resumeX > frozenX && resumeX <= frozenX + RathenaPlayer.MaxWalkStepCells + 2);
            Assert.InRange(resumeY, 18, 22);

            // If rAthena silently rejects that hop (unwalkable .gat cell -> no 0x0087), TickFollow retries via spiral offset
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(400));
            var (spiralX, spiralY) = await fake.WaitForWalkAsync(TestServer.DefaultWait);
            Assert.NotEqual((resumeX, resumeY), (spiralX, spiralY));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task TheRathenaCharacterFollowsARunningPlayerBetweenItsWalkReports()
    {
        string dir = NewTempDir("pos-ahead");
        const uint OrcAid = 110_016_300;
        try
        {
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prt_fild08.gat",
                StartX = 20,
                StartY = 20,
                OnLoadEndAck = async f =>
                {
                    await f.SendSpawnUnitAsync(OrcAid, RathenaUnitKind.Mob, 1002, 21, 23, 4, "Orc", hp: 500, maxHp: 500);
                    await f.SendFullStatusAsync(
                        statusPoints: 0,
                        str: 10, neededStr: 2, agi: 10, neededAgi: 2, vit: 10, neededVit: 2,
                        @int: 10, neededInt: 2, dex: 10, neededDex: 2, luk: 10, neededLuk: 2);
                    await f.SendParChangeAsync(RathenaEvents.SpSpeed, 150);
                },
            };
            await using var server = await TestServer.StartSyntheticAsync(clock: TestServer.CreateFakeClock(), dataDir: dir, args: HybridArgs(fake));
            await using var bot = await server.InWorldAsync("RunHero", account: "runuser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            var session = server.Session(bot);
            var character = server.Service<CharacterService>();
            await server.UntilAsync(() => character.Stats(session)[AttributeId.Speed] == 667, "SP_SPEED 150 synced");

            // one report of a run toward +z from the character's own cell, then none for 0.6 s (the client sends one about
            // every 0.9 s): the character must head where the player has got to, about 4 cells on, not stay on the report
            await bot.WalkAsync(20.5f, 0f, 20.5f);
            await server.UntilAsync(() => session.WorldState.Walking, "the run report taken");
            while (fake.TryReadWalk(out _)) { }
            (int X, int Y) walk = default;
            for (int i = 0; i < 6 && !fake.TryReadWalk(out walk); i++) await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            if (walk == default) walk = await fake.WaitForWalkAsync(TestServer.DefaultWait);
            Assert.Equal(20, walk.X);
            Assert.InRange(walk.Y, 22, 26);

            // a mob's hit stops the character on its cell (official damage_walk_delay 0: no walk delay): once it reaches that
            // cell it walks on, well within the 0.8 s damage motion, while the RO3 player keeps running. The hit's own pull
            // (the player stands apart) goes first; what is measured is the walk after it.
            await fake.SendPlayerMoveAsync(20, 20, walk.X, walk.Y);
            await bot.WalkAsync(20.5f, 0f, 24.5f);
            await server.UntilAsync(() => session.Position.Z > 24f, "the second run report taken");
            using var drawn = bot.Inbox.Expect(e => e.IsGame(CombatService.SkillHit));
            await fake.SendCombatActionAsync(OrcAid, fake.AccountId, damage: 50, div: 1, actionType: 0, srcSpeed: 400, dmgSpeed: 800);
            await drawn.WaitAsync(TestServer.DefaultWait);
            while (fake.TryReadWalk(out _)) { }
            (int X, int Y) resumed = default;
            for (int i = 0; i < 6 && !fake.TryReadWalk(out resumed); i++) await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            Assert.True(resumed != default, "no walk within 0.6 s of the hit");
            Assert.InRange(resumed.Y, 22, 30);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task AttackingMovingMonsterChasesDestinationAndRedirectsOnMove()
    {
        string dir = NewTempDir("chase-moving");
        try
        {
            const uint orcAid = 110_016_766;
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prt_fild08.gat",
                StartX = 20,
                StartY = 20,
                OnLoadEndAck = async f =>
                {
                    await f.SendAttackRangeAsync(1);
                    await f.SendWalkingUnitAsync(orcAid, RathenaUnitKind.Mob, 1002, 24, 20, 28, 22, "Orc", hp: 500, maxHp: 500);
                },
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = await server.InWorldAsync("ChaseHero", account: "chaseuser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            // Locking a walking mob walks straight to its destination (28,22), not its stale start cell (24,20)
            await bot.SendGameAsync(CombatService.LockEnemy, new LockEnemyReq { EnemyId = HybridUid.FromAid(orcAid) });
            var (chase1X, chase1Y) = await fake.WaitForWalkAsync(TestServer.DefaultWait);
            Assert.Equal((28, 22), (chase1X, chase1Y));
            var (atk1, _) = await fake.WaitForAttackAsync(TestServer.DefaultWait);
            Assert.Equal(orcAid, atk1);

            // While chasing (rAthena confirmed 0x0087), periodic TickFollow must NOT pull rAthena back to (20,20)
            await fake.SendPlayerMoveAsync(20, 20, 28, 22);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(400));
            Assert.False(fake.TryReadWalk(out _), "TickFollow must not cancel an active chase on a living mob");

            // When the mob moves again (0x09FD -> 32,26), RathenaPlayer redirects immediately without waiting for 0x0139
            await fake.SendWalkingUnitAsync(orcAid, RathenaUnitKind.Mob, 1002, 28, 22, 32, 26, "Orc", hp: 500, maxHp: 500);
            var (chase2X, chase2Y) = await fake.WaitForWalkAsync(TestServer.DefaultWait);
            Assert.Equal((32, 26), (chase2X, chase2Y));
            var (atk2, _) = await fake.WaitForAttackAsync(TestServer.DefaultWait);
            Assert.Equal(orcAid, atk2);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task ChasingAMobThatRanOffKeepsTheAttack()
    {
        string dir = NewTempDir("chase-fled");
        try
        {
            const uint orcAid = 110_016_767;
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prt_fild08.gat",
                StartX = 20,
                StartY = 20,
                OnLoadEndAck = async f =>
                {
                    await f.SendAttackRangeAsync(1);
                    await f.SendIdleUnitAsync(orcAid, RathenaUnitKind.Mob, 1002, 21, 20, 4, "Orc", hp: 500, maxHp: 500);
                },
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = await server.InWorldAsync("FledHero", account: "fleduser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            await bot.SendGameAsync(CombatService.LockEnemy, new LockEnemyReq { EnemyId = HybridUid.FromAid(orcAid) });
            Assert.Equal(orcAid, (await fake.WaitForAttackAsync(TestServer.DefaultWait)).Item1);
            await bot.WalkAsync(20.5f, 0f, 20.5f, stop: true);

            // the mob runs 10 cells off; rAthena chases it (0x035F to its destination) and the RO3 client walks after it
            await fake.SendWalkingUnitAsync(orcAid, RathenaUnitKind.Mob, 1002, 21, 20, 31, 20, "Orc", hp: 500, maxHp: 500);
            Assert.Equal((31, 20), await fake.WaitForWalkAsync(TestServer.DefaultWait));
            await fake.WaitForAttackAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(400));
            await bot.WalkAsync(23.5f, 0f, 20.5f, stop: false);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(200));
            await bot.WalkAsync(25.5f, 0f, 20.5f, stop: false);
            await bot.HeartbeatAsync();
            Assert.False(fake.TryReadWalk(out _), "a walk that closes on the fled mob is a chase, not a walk away");

            // walking back away from it still ends the attack, as in RO1
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(200));
            await bot.WalkAsync(15.5f, 0f, 20.5f, stop: false);
            Assert.Equal((15, 20), await fake.WaitForWalkAsync(TestServer.DefaultWait));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task AnotherMobsHitLeavesTheCharacterAtItsTarget()
    {
        string dir = NewTempDir("hit-at-target");
        try
        {
            const uint targetAid = 110_016_771, otherAid = 110_016_772;
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prt_fild08.gat",
                StartX = 20,
                StartY = 20,
                OnLoadEndAck = async f =>
                {
                    await f.SendAttackRangeAsync(1);
                    await f.SendIdleUnitAsync(targetAid, RathenaUnitKind.Mob, 1002, 21, 20, 4, "Orc", hp: 500, maxHp: 500);
                    await f.SendIdleUnitAsync(otherAid, RathenaUnitKind.Mob, 1002, 20, 21, 4, "Orc", hp: 500, maxHp: 500);
                },
            };
            await using var server = await TestServer.StartSyntheticAsync(clock: TestServer.CreateFakeClock(), dataDir: dir, args: HybridArgs(fake));
            await using var bot = await server.InWorldAsync("HeldHero", account: "helduser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            // the character strikes its target from the next cell while the RO3 player stopped three metres off (RO3's range)
            await bot.SendGameAsync(CombatService.LockEnemy, new LockEnemyReq { EnemyId = HybridUid.FromAid(targetAid) });
            Assert.Equal(targetAid, (await fake.WaitForAttackAsync(TestServer.DefaultWait)).Item1);
            await bot.WalkAsync(17.5f, 0f, 20.5f, stop: true);
            await bot.HeartbeatAsync();
            while (fake.TryReadWalk(out _)) { }

            // another mob strikes the player: the character stays at its target instead of being pulled to the RO3 player
            using var drawn = bot.Inbox.Expect(e => e.IsGame(CombatService.SkillHit));
            await fake.SendCombatActionAsync(otherAid, fake.AccountId, damage: 50, div: 1, actionType: 0, srcSpeed: 400, dmgSpeed: 600);
            await drawn.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(400));
            await bot.HeartbeatAsync();
            Assert.False(fake.TryReadWalk(out var walk), $"pulled off its target to {walk}");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task TheLevel99AuraEndsWithARathenaDeathAndComesBackOnTheRevive()
    {
        const int auraBuff = 11439501; // HybridLooks' aura row; its values below are invented
        string dir = NewTempDir("aura-death");
        string gameData = Path.Combine(Path.GetTempPath(), $"ro3emu-aura-data-{Guid.NewGuid():N}");
        try
        {
            foreach (var file in Directory.GetFiles(SyntheticData.Dir, "*", SearchOption.AllDirectories))
            {
                string dest = Path.Combine(gameData, Path.GetRelativePath(SyntheticData.Dir, file));
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file, dest);
            }
            File.WriteAllText(Path.Combine(gameData, "config", "BuffConfig.json"), System.Text.Json.JsonSerializer.Serialize(
                new Dictionary<string, object>
                {
                    [auraBuff.ToString(System.Globalization.CultureInfo.InvariantCulture)] =
                    new { _iID = auraBuff, _iBuffID = 4242, _iDeadClear = 1, _iSceneClear = 1 }
                }));

            await using var fake = new FakeRathenaServer { StartMap = "prt_fild08.gat", StartX = 20, StartY = 20, CharBaseLevel = 99 };
            await using var server = await TestServer.StartSyntheticAsync(
                o => o.GameDataDir = gameData, clock: TestServer.CreateFakeClock(), dataDir: dir, args: HybridArgs(fake));
            await using var bot = await server.InWorldAsync("AuraHero", account: "aurauser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            var session = server.Session(bot);
            Task<bool> HasAura() => server.OnLoopAsync(() => Task.FromResult(session.Buffs.Any(b => b.ConfigId == auraBuff)));
            async Task<bool> Settles(Func<Task<bool>> check)
            {
                // the rAthena packets arrive on a socket: wait in real time, not a fixed number of loop turns
                var deadline = DateTime.UtcNow + TestServer.DefaultWait;
                while (!await check())
                {
                    if (DateTime.UtcNow > deadline) return false;
                    await server.AdvanceAsync(TimeSpan.FromMilliseconds(50));
                }
                return true;
            }
            Assert.True(await Settles(HasAura));

            await fake.SendParChangeAsync(RathenaEvents.SpHp, 0);
            Assert.True(await Settles(() => server.OnLoopAsync(() => Task.FromResult(session.Dead))));
            Assert.True(await Settles(async () => !await HasAura())); // _iDeadClear, as a native death clears it

            using var auraBack = bot.Inbox.Expect(e => e.IsGame(BuffService.BuffUpdate)
                && BuffUpdateNotify.Parser.ParseFrom(e.Body).Buffs.Any(b => b.ConfigId == auraBuff));
            await fake.SendResurrectionAsync(fake.AccountId, type: 1);
            Assert.True(await Settles(HasAura));
            await auraBack.WaitAsync(TestServer.DefaultWait);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            if (Directory.Exists(gameData)) Directory.Delete(gameData, recursive: true);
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
