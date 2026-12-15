using System.Text.Json;
using System.Text.Json.Nodes;
using Romsg;
using Ro3Emu.Server.Accounts;
using Ro3Emu.Server.Game;
using Ro3Emu.Server.Maps;
using Ro3Emu.Server.Rathena;
using Ro3Emu.Tests.Fixtures;
using Xunit;

namespace Ro3Emu.Tests;

public sealed class HybridInventoryTests
{
    private static string NewTempDir(string tag)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"ro3emu-inv-{tag}-{Guid.NewGuid():N}");
        FakeRathenaServer.CreateHybridDataDir(dir);
        return dir;
    }

    private static string[] HybridArgs(FakeRathenaServer fake) =>
        ["--Rathena:Enabled=true", "--Rathena:Host=127.0.0.1", $"--Rathena:LoginPort={fake.LoginPort}"];

    private static string CopySyntheticGameDataWithItems(string destDir)
    {
        CopyDirectory(SyntheticData.Dir, destDir);
        string itemConfigPath = Path.Combine(destDir, "config", "ItemConfig.json");
        var root = JsonNode.Parse(File.ReadAllText(itemConfigPath))!.AsObject();
        root["1000000"] = JsonNode.Parse(
            """{"_iID":1000000,"_iType":2,"_iBagTab":1,"_iStackLimit":50,"_iTrade":1,"_iIsUse":1,"_iLevelNeed":1,"_iUseEffect":[[100,1,50,0]],"_iName":[990000001]}""");
        root["1251015"] = JsonNode.Parse(
            """{"_iID":1251015,"_iType":9,"_iSubType":900,"_iBagTab":1,"_iStackLimit":9999,"_iTrade":1,"_iLevelNeed":1,"_iName":[990000001]}""");
        root["1420300"] = JsonNode.Parse(
            """{"_iID":1420300,"_iType":4,"_iSubType":400,"_iBagTab":3,"_iStackLimit":999,"_iTrade":1,"_iLevelNeed":1,"_iName":[990000001]}""");
        File.WriteAllText(itemConfigPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = false }));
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
    public async Task FloorDropSpawnsIn31037Forwards0362On32700And31029AndVanishesOn00A1()
    {
        string dir = NewTempDir("item01");
        string customGameData = Path.Combine(Path.GetTempPath(), $"ro3emu-gamedata-item01-{Guid.NewGuid():N}");
        CopySyntheticGameDataWithItems(customGameData);
        try
        {
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prontera.gat",
                StartX = 20,
                StartY = 20,
            };

            await using var server = await TestServer.StartSyntheticAsync(
                configure: o => o.GameDataDir = customGameData,
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = await server.InWorldAsync("DropHero", account: "dropuser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var session = server.Session(bot);
            long drop1Uid = HybridUid.FromFloorItem(500_001);
            long drop2Uid = HybridUid.FromFloorItem(500_002);
            long farDropUid = HybridUid.FromFloorItem(500_003);

            // 0x0ADD near drop -> 31037 enter with EntityType 2, HybridUid.IsFloorItem, DropNpcTemplateId, item label
            using var drop1Enter = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.SyncAoiView)
                && AoIViewChangeData.Parser.ParseFrom(e.Body).Bases.Any(b => b.Uuid == (ulong)drop1Uid));
            await fake.SendFloorItemAsync(itemAid: 500_001, itemId: 909, x: 21, y: 20, count: 3, viewType: RathenaEvents.ItEtc, subX: 9, subY: 3);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var enterView = AoIViewChangeData.Parser.ParseFrom((await drop1Enter.WaitAsync(TestServer.DefaultWait)).Body);
            var dropEntity = Assert.Single(enterView.Bases, b => b.Uuid == (ulong)drop1Uid);
            Assert.Equal(2, dropEntity.EntityType);
            Assert.Equal((ulong)HybridItemMap.DefaultDropNpcTemplateId, dropEntity.EntityTemplateID);
            Assert.Equal("Synthetic Jellopy x3", dropEntity.Name);
            Assert.True(HybridUid.IsFloorItem((long)dropEntity.Uuid));
            Assert.InRange(dropEntity.MovementInfo.Pos.X, 21.7f, 21.9f); // 21.5 + (9-6)*0.1 = 21.8
            Assert.InRange(dropEntity.MovementInfo.Pos.Z, 20.1f, 20.3f); // 20.5 + (3-6)*0.1 = 20.2

            // 32700 NpcInteractionReq within 2 cells -> Result 0 + immediate 0x0362
            using var interactRspExpected = bot.Inbox.Expect(e => e.IsGame(SceneService.NpcInteraction));
            await bot.SendGameAsync(SceneService.NpcInteraction, new NpcInteractionReq { NpcUid = drop1Uid });
            var interactRsp = NpcInteractionRsp.Parser.ParseFrom((await interactRspExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(0, interactRsp.Result);
            Assert.Equal(500_001u, await fake.WaitForPickupAsync(TestServer.DefaultWait));

            // 31029 LockEnemyReq on a second drop triggers 0x0362 pickup and never sends 0x0437 attack
            using var drop2Enter = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.SyncAoiView)
                && AoIViewChangeData.Parser.ParseFrom(e.Body).Bases.Any(b => b.Uuid == (ulong)drop2Uid));
            await fake.SendFloorItemAsync(itemAid: 500_002, itemId: 909, x: 20, y: 21, count: 1);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await drop2Enter.WaitAsync(TestServer.DefaultWait);

            await bot.SendGameAsync(CombatService.LockEnemy, new LockEnemyReq { EnemyId = drop2Uid });
            Assert.Equal(500_002u, await fake.WaitForPickupAsync(TestServer.DefaultWait));
            Assert.False(fake.TryReadAttack(out _), "Locking a floor drop must never emit 0x0437 attack");

            // Far drop (>2 cells away): 32700 walks first (0x035F), sends 0x0362 after walk delay, and retries on 0x0A37 result=6
            using var farDropEnter = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.SyncAoiView)
                && AoIViewChangeData.Parser.ParseFrom(e.Body).Bases.Any(b => b.Uuid == (ulong)farDropUid));
            await fake.SendFloorItemAsync(itemAid: 500_003, itemId: 909, x: 26, y: 20, count: 1);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await farDropEnter.WaitAsync(TestServer.DefaultWait);

            using var farInteractRsp = bot.Inbox.Expect(e => e.IsGame(SceneService.NpcInteraction));
            await bot.SendGameAsync(SceneService.NpcInteraction, new NpcInteractionReq { NpcUid = farDropUid });
            Assert.Equal(0, NpcInteractionRsp.Parser.ParseFrom((await farInteractRsp.WaitAsync(TestServer.DefaultWait)).Body).Result);
            Assert.Equal((26, 20), await fake.WaitForWalkAsync(TestServer.DefaultWait));
            Assert.False(fake.TryReadPickup(out _), "Pickup farther than 2 cells must wait for the walk");

            await server.AdvanceAsync(TimeSpan.FromMilliseconds(900)); // (6 - 2) * 210 ms = 840 ms
            Assert.Equal(500_003u, await fake.WaitForPickupAsync(TestServer.DefaultWait));

            // 0x0A37 result=6 refusal schedules a retry after 300 ms
            await fake.SendItemPickupAckAsync(index: 0, count: 0, itemId: 0, itemType: 0, result: RathenaEvents.PickupFailed);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(350));
            Assert.Equal(500_003u, await fake.WaitForPickupAsync(TestServer.DefaultWait));

            // Scene.Resync replays live floor drops in 31037
            using var resyncExpected = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.SyncAoiView)
                && AoIViewChangeData.Parser.ParseFrom(e.Body).Bases.Any(b => b.Uuid == (ulong)drop1Uid));
            await server.OnLoopAsync(() => server.Service<SceneService>().ResyncAsync(session, () => true));
            var resyncView = AoIViewChangeData.Parser.ParseFrom((await resyncExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Contains(resyncView.Bases, b => b.Uuid == (ulong)drop1Uid);
            Assert.Contains(resyncView.Bases, b => b.Uuid == (ulong)drop2Uid);
            Assert.Contains(resyncView.Bases, b => b.Uuid == (ulong)farDropUid);

            // 0x00A1 vanish -> 31037 LeaveAoi
            using var drop1Leave = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.SyncAoiView)
                && AoIViewChangeData.Parser.ParseFrom(e.Body).LeaveAoi.Contains((ulong)drop1Uid));
            await fake.SendFloorItemDisappearAsync(500_001);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            var leaveView = AoIViewChangeData.Parser.ParseFrom((await drop1Leave.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Contains((ulong)drop1Uid, leaveView.LeaveAoi);

            // 0x0091 warp clears remaining drops of the old map
            using var warpLeave = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.SyncAoiView)
                && AoIViewChangeData.Parser.ParseFrom(e.Body).LeaveAoi.Contains((ulong)drop2Uid));
            await fake.SendWarpAsync("prt_fild08.gat", 15, 15);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            var warpLeaveView = AoIViewChangeData.Parser.ParseFrom((await warpLeave.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Contains((ulong)drop2Uid, warpLeaveView.LeaveAoi);
            Assert.Contains((ulong)farDropUid, warpLeaveView.LeaveAoi);
            await server.UntilAsync(() => session.SceneEntry == 10112, "player followed warp to prt_fild08");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            if (Directory.Exists(customGameData)) Directory.Delete(customGameData, recursive: true);
        }
    }

    [Fact]
    public async Task InventoryListAddRemoveZenyAndWeightSync5009And5007WithoutMutatingSqlite()
    {
        string dir = NewTempDir("item02");
        string customGameData = Path.Combine(Path.GetTempPath(), $"ro3emu-gamedata-item02-{Guid.NewGuid():N}");
        CopySyntheticGameDataWithItems(customGameData);
        try
        {
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prontera.gat",
                StartX = 20,
                StartY = 20,
                CharMoney = 4200,
                OnLoadEndAck = async s =>
                {
                    await s.SendInventoryStartAsync(RathenaEvents.InvTypeInventory);
                    await s.SendInventoryNormalListAsync(RathenaEvents.InvTypeInventory,
                    [
                        new(Index: 2, ItemId: 501, ItemType: RathenaEvents.ItHealing, Count: 10, WearState: 0, Identified: true),
                        new(Index: 3, ItemId: 909, ItemType: RathenaEvents.ItEtc, Count: 3, WearState: 0, Identified: true),
                    ]);
                    await s.SendInventoryEquipListAsync(RathenaEvents.InvTypeInventory,
                    [
                        new(Index: 4, ItemId: 1201, ItemType: RathenaEvents.ItWeapon, Location: 0x02, WearState: 0x02, Refine: 0, Identified: true, Damaged: false),
                        new(Index: 5, ItemId: 2301, ItemType: RathenaEvents.ItArmor, Location: 0x10, WearState: 0, Refine: 0, Identified: true, Damaged: false),
                        new(Index: 6, ItemId: 2607, ItemType: RathenaEvents.ItArmor, Location: 0x88, WearState: 0x80, Refine: 0, Identified: true, Damaged: false), // EQP_ACC_L -> Grid 6
                        new(Index: 7, ItemId: 2601, ItemType: RathenaEvents.ItArmor, Location: 0x88, WearState: 0x08, Refine: 0, Identified: true, Damaged: false), // EQP_ACC_R -> Grid 7
                        new(Index: 8, ItemId: 2220, ItemType: RathenaEvents.ItArmor, Location: 0x100, WearState: 0x100, Refine: 0, Identified: true, Damaged: false), // headgear -> omitted
                    ]);
                    await s.SendInventoryEndAsync(RathenaEvents.InvTypeInventory);
                },
            };

            await using var server = await TestServer.StartSyntheticAsync(
                configure: o => o.GameDataDir = customGameData,
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = await server.InWorldAsync("BagHero", account: "baguser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var session = server.Session(bot);
            var itemStore = server.Service<ItemStore>();
            var roleStore = server.Service<RoleStore>();
            var inventory = server.Service<HybridInventory>();
            long roleId = session.Role!.Id;

            long potionGuid = HybridUid.MakeItemGuid(2, 501);
            long jellopyGuid = HybridUid.MakeItemGuid(3, 909);
            long knifeGuid = HybridUid.MakeItemGuid(4, 1201);
            long shirtGuid = HybridUid.MakeItemGuid(5, 2301);
            long leftAccGuid = HybridUid.MakeItemGuid(6, 2607);
            long rightAccGuid = HybridUid.MakeItemGuid(7, 2601);
            long hatGuid = HybridUid.MakeItemGuid(8, 2220);

            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.ItemsSync) is DBItemsInfo bag
                && bag.PackInfo.TryGetValue(1, out var p1) && p1.Items.ContainsKey(potionGuid) && p1.Items.ContainsKey(jellopyGuid)
                && bag.PackInfo.TryGetValue(2, out var p2) && p2.Items.ContainsKey(shirtGuid)
                && bag.Currency.GetValueOrDefault(ItemId.Zeny) == 4200
                && session.Synced.GetValueOrDefault(CharacterService.EquipSync) is DBEquipInfo eq
                && eq.Items.ContainsKey(knifeGuid) && eq.Items.ContainsKey(leftAccGuid) && eq.Items.ContainsKey(rightAccGuid),
                "initial rAthena inventory and worn gear synced into 5009 and 5007");

            // Snapshot SQLite before further mutations
            var sqliteItemsBefore = itemStore.Load(roleId).Select(i => (i.Guid, i.Entry, i.Stack, i.Grid)).ToList();
            long sqliteZenyBefore = roleStore.LoadProgress(roleId)!.Currency.GetValueOrDefault(ItemId.Zeny);

            var projected = await server.OnLoopAsync(() => Task.FromResult(inventory.ItemsOf(session)!));
            Assert.Equal(1, projected.Single(i => i.Guid == knifeGuid).Grid);
            Assert.Equal(6, projected.Single(i => i.Guid == leftAccGuid).Grid);
            Assert.Equal(7, projected.Single(i => i.Guid == rightAccGuid).Grid);
            Assert.DoesNotContain(projected, i => i.Guid == hatGuid);

            var syncedEquip = await server.OnLoopAsync(() =>
                Task.FromResult(Assert.IsType<DBEquipInfo>(session.Synced[CharacterService.EquipSync])));
            Assert.False(syncedEquip.Items.ContainsKey(shirtGuid));
            Assert.False(syncedEquip.Items.ContainsKey(hatGuid));

            // Kafra storage (invType=2) and cart (invType=1) lists must leave 5009 untouched
            await fake.SendRawAsync([
                .. FakeRathenaServer.BuildInventoryStart(invType: 2, name: "Storage"),
                .. FakeRathenaServer.BuildInventoryNormalList(invType: 2,
                [
                    new(Index: 2, ItemId: 501, ItemType: RathenaEvents.ItHealing, Count: 99, WearState: 0, Identified: true),
                    new(Index: 20, ItemId: 909, ItemType: RathenaEvents.ItEtc, Count: 50, WearState: 0, Identified: true),
                ]),
                .. FakeRathenaServer.BuildInventoryEnd(invType: 2),
                .. FakeRathenaServer.BuildInventoryStart(invType: 1, name: "Cart"),
                .. FakeRathenaServer.BuildInventoryNormalList(invType: 1,
                [
                    new(Index: 21, ItemId: 909, ItemType: RathenaEvents.ItEtc, Count: 10, WearState: 0, Identified: true),
                ]),
                .. FakeRathenaServer.BuildInventoryEnd(invType: 1),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var bagAfterStorage = await server.OnLoopAsync(() =>
                Task.FromResult(Assert.IsType<DBItemsInfo>(session.Synced[CharacterService.ItemsSync])));
            Assert.Equal(10, bagAfterStorage.PackInfo[1].Items[potionGuid].Stack);
            Assert.Equal(2, bagAfterStorage.PackInfo[1].Items.Count);

            // 0x0A37 pickup (+2 Jellopy) -> stack becomes 5 + 31322 GetRewardNotify emitted
            using var rewardExpected = bot.Inbox.Expect(e =>
                e.IsGame(CharacterService.GetRewardNotify)
                && GetRewardNotify.Parser.ParseFrom(e.Body).Rewards.Any(r => r.ItemEntry == 1251015 && r.Stack == 2));
            await fake.SendItemPickupAckAsync(index: 3, count: 2, itemId: 909, itemType: RathenaEvents.ItEtc);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await rewardExpected.WaitAsync(TestServer.DefaultWait);
            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.ItemsSync) is DBItemsInfo b
                && b.PackInfo[1].Items[jellopyGuid].Stack == 5,
                "0x0A37 incremented Jellopy stack to 5");

            // 0x07FA removes 2 -> stack 3; 0x00AF removes remaining 3 -> slot deleted
            await fake.SendItemDeleteAsync(deleteType: 0, index: 3, count: 2);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.ItemsSync) is DBItemsInfo b
                && b.PackInfo[1].Items[jellopyGuid].Stack == 3,
                "0x07FA decremented Jellopy stack to 3");

            await fake.SendItemThrowAckAsync(index: 3, count: 3);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.ItemsSync) is DBItemsInfo b
                && !b.PackInfo[1].Items.ContainsKey(jellopyGuid),
                "0x00AF removed Jellopy slot at 0");

            // 0x00B1 SP_ZENY updates 5009 Currency[Zeny]
            await fake.SendLongParChangeAsync(RathenaEvents.SpZeny, 9876);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.ItemsSync) is DBItemsInfo b
                && b.Currency.GetValueOrDefault(ItemId.Zeny) == 9876,
                "0x00B1 SP_ZENY updated 5009 Currency[Zeny]");

            // 0x00B0 SP_WEIGHT / SP_MAXWEIGHT crossing 50%, 90%, and back below 50% -> BroadCastNotify notices
            using var w50Expected = bot.Inbox.Expect(e =>
                e.IsGame(GmCommands.BroadcastNotify)
                && BroadCastNotify.Parser.ParseFrom(e.Body).Content.Contains("50%", StringComparison.Ordinal));
            await fake.SendRawAsync([
                .. FakeRathenaServer.BuildParChange(RathenaEvents.SpMaxWeight, 20000),
                .. FakeRathenaServer.BuildParChange(RathenaEvents.SpWeight, 10500),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await w50Expected.WaitAsync(TestServer.DefaultWait);

            using var w90Expected = bot.Inbox.Expect(e =>
                e.IsGame(GmCommands.BroadcastNotify)
                && BroadCastNotify.Parser.ParseFrom(e.Body).Content.Contains("90%", StringComparison.Ordinal));
            await fake.SendParChangeAsync(RathenaEvents.SpWeight, 18200);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await w90Expected.WaitAsync(TestServer.DefaultWait);

            using var wBelowExpected = bot.Inbox.Expect(e =>
                e.IsGame(GmCommands.BroadcastNotify)
                && BroadCastNotify.Parser.ParseFrom(e.Body).Content.Contains("below 50%", StringComparison.Ordinal));
            await fake.SendParChangeAsync(RathenaEvents.SpWeight, 5000);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await wBelowExpected.WaitAsync(TestServer.DefaultWait);

            // SQLite items and roles must remain untouched
            var sqliteItemsAfter = itemStore.Load(roleId).Select(i => (i.Guid, i.Entry, i.Stack, i.Grid)).ToList();
            long sqliteZenyAfter = roleStore.LoadProgress(roleId)!.Currency.GetValueOrDefault(ItemId.Zeny);
            Assert.Equal(sqliteItemsBefore, sqliteItemsAfter);
            Assert.Equal(sqliteZenyBefore, sqliteZenyAfter);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            if (Directory.Exists(customGameData)) Directory.Delete(customGameData, recursive: true);
        }
    }

    [Fact]
    public async Task PotionUseVia31323AndShortcutBar31336And31337Forwards0439AndReconcilesOn01C8()
    {
        string dir = NewTempDir("item03");
        string customGameData = Path.Combine(Path.GetTempPath(), $"ro3emu-gamedata-item03-{Guid.NewGuid():N}");
        CopySyntheticGameDataWithItems(customGameData);
        try
        {
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prontera.gat",
                StartX = 20,
                StartY = 20,
                OnLoadEndAck = async s =>
                {
                    await s.SendParChangeAsync(RathenaEvents.SpMaxHp, 500);
                    await s.SendParChangeAsync(RathenaEvents.SpHp, 200);
                    await s.SendInventoryStartAsync(RathenaEvents.InvTypeInventory);
                    await s.SendInventoryNormalListAsync(RathenaEvents.InvTypeInventory,
                    [
                        new(Index: 2, ItemId: 501, ItemType: RathenaEvents.ItHealing, Count: 5, WearState: 0, Identified: true),
                        new(Index: 3, ItemId: 909, ItemType: RathenaEvents.ItEtc, Count: 2, WearState: 0, Identified: true),
                    ]);
                    await s.SendInventoryEndAsync(RathenaEvents.InvTypeInventory);
                },
            };

            await using var server = await TestServer.StartSyntheticAsync(
                configure: o => o.GameDataDir = customGameData,
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = await server.InWorldAsync("PotionHero", account: "potionuser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var session = server.Session(bot);
            var character = server.Service<CharacterService>();
            var itemStore = server.Service<ItemStore>();
            long roleId = session.Role!.Id;
            long potionGuid = HybridUid.MakeItemGuid(2, 501);
            long jellopyGuid = HybridUid.MakeItemGuid(3, 909);

            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.ItemsSync) is DBItemsInfo b
                && b.PackInfo.TryGetValue(1, out var p1) && p1.Items.ContainsKey(potionGuid)
                && character.Stats(session)[AttributeId.Hp] == 200,
                "initial potion stack and HP synced");

            var sqliteItemsBefore = itemStore.Load(roleId).Select(i => (i.Guid, i.Entry, i.Stack)).ToList();

            // 31323 ItemUseReq on Red Potion -> ItemUseResp ok with ItemCd 0, 0x0439 sent, native RO3 heal does NOT run
            using var useRspExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.ItemUse));
            await bot.SendGameAsync(CharacterService.ItemUse, new ItemUseReq { ItemGuid = potionGuid, ItemCount = 1 });
            var useRsp = ItemUseResp.Parser.ParseFrom((await useRspExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(0, useRsp.Result);
            Assert.Equal(1, useRsp.ItemCount);
            Assert.Equal(1000000, useRsp.ItemId);
            Assert.Equal(0, useRsp.ItemCd);

            var (usedIndex, usedAid) = await fake.WaitForUseItemAsync(TestServer.DefaultWait);
            Assert.Equal((ushort)2, usedIndex);
            Assert.Equal(fake.AccountId, usedAid);
            Assert.Equal(200, await server.OnLoopAsync(() => Task.FromResult(character.Stats(session)[AttributeId.Hp])));

            // 0x01C8 for another player's AID is ignored; own AID updates remaining stack and 0x00B0 updates HP
            await fake.SendUseItemAckAsync(index: 2, itemId: 501, aid: fake.AccountId + 99, remainingCount: 1, ok: true);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            var bagAfterOther = await server.OnLoopAsync(() =>
                Task.FromResult(Assert.IsType<DBItemsInfo>(session.Synced[CharacterService.ItemsSync])));
            Assert.Equal(5, bagAfterOther.PackInfo[1].Items[potionGuid].Stack);

            await fake.SendRawAsync([
                .. FakeRathenaServer.BuildUseItemAck(index: 2, itemId: 501, aid: fake.AccountId, remainingCount: 4, ok: true),
                .. FakeRathenaServer.BuildParChange(RathenaEvents.SpHp, 260),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.ItemsSync) is DBItemsInfo b
                && b.PackInfo[1].Items[potionGuid].Stack == 4
                && character.Stats(session)[AttributeId.Hp] == 260,
                "0x01C8 updated potion stack to 4 and 0x00B0 healed HP to 260");

            // Invalid GUID -> ItemMissing; non-usable IT_ETC -> FeatureUnavailable (zero 0x0439)
            using var missingRsp = bot.Inbox.Expect(e => e.IsGame(CharacterService.ItemUse));
            await bot.SendGameAsync(CharacterService.ItemUse, new ItemUseReq { ItemGuid = HybridUid.MakeItemGuid(99, 501), ItemCount = 1 });
            Assert.Equal(ErrorCodes.ItemMissing, ItemUseResp.Parser.ParseFrom((await missingRsp.WaitAsync(TestServer.DefaultWait)).Body).Result);

            using var etcRsp = bot.Inbox.Expect(e => e.IsGame(CharacterService.ItemUse));
            await bot.SendGameAsync(CharacterService.ItemUse, new ItemUseReq { ItemGuid = jellopyGuid, ItemCount = 1 });
            Assert.Equal(ErrorCodes.FeatureUnavailable, ItemUseResp.Parser.ParseFrom((await etcRsp.WaitAsync(TestServer.DefaultWait)).Body).Result);
            Assert.False(fake.TryReadUseItem(out _), "Invalid or non-usable items must not emit 0x0439");

            // 31336 ShortcutBarSave + 31337 ShortcutBarUse forwards 0x0439
            using var saveRspExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.ShortcutBarSave));
            await bot.SendGameAsync(CharacterService.ShortcutBarSave, new ShortcutBarSaveReq { SlotIndex = 0, ItemGuid = potionGuid });
            Assert.Equal(0, ShortcutBarSaveRes.Parser.ParseFrom((await saveRspExpected.WaitAsync(TestServer.DefaultWait)).Body).Result);

            using var shortcutUseExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.ShortcutBarUse));
            await bot.SendGameAsync(CharacterService.ShortcutBarUse, new ShortcutBarUseReq { SlotIndex = 0 });
            var shortcutRsp = ShortcutBarUseRes.Parser.ParseFrom((await shortcutUseExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(0, shortcutRsp.Result);
            Assert.Equal(0, shortcutRsp.SlotIndex);
            Assert.Equal(((ushort)2, fake.AccountId), await fake.WaitForUseItemAsync(TestServer.DefaultWait));

            // 0x01C8 remaining 0 removes stack from 5009
            await fake.SendUseItemAckAsync(index: 2, itemId: 501, aid: fake.AccountId, remainingCount: 0, ok: true);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.ItemsSync) is DBItemsInfo b
                && !b.PackInfo[1].Items.ContainsKey(potionGuid),
                "0x01C8 remaining 0 removed potion slot");

            // 31301 Sort succeeds without SQLite mutation; 31400 Equip of a non-equipment slot refuses with NotEquipment (wearing goes
            // through rAthena's 0x0998); 31335 Cart Transfer refuses with FeatureUnavailable
            using var sortRspExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.PackItems));
            await bot.SendGameAsync(CharacterService.PackItems, new ArrangeItemReq { PackType = (PackType)1 });
            Assert.Equal(0, ArrangeItemRes.Parser.ParseFrom((await sortRspExpected.WaitAsync(TestServer.DefaultWait)).Body).Result);

            using var equipRspExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.EquipItemOpr));
            await bot.SendGameAsync(CharacterService.EquipItemOpr, new EquipItemOprReq { Opr = 0, Pos = (EquipGridType)1, ItemGUID = jellopyGuid });
            Assert.Equal(ErrorCodes.NotEquipment, EquipItemOprResp.Parser.ParseFrom((await equipRspExpected.WaitAsync(TestServer.DefaultWait)).Body).Result);

            using var cartRspExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.CareerSpecialTransfer));
            await bot.SendGameAsync(CharacterService.CareerSpecialTransfer, new CareerSpecialTransferItemsReq
            {
                TransType = CareerSpecialTransferItemsType.ToCart,
                ItemGuidCountMap = { [jellopyGuid] = 1 },
            });
            Assert.Equal(ErrorCodes.FeatureUnavailable, CareerSpecialTransferItemsRsp.Parser.ParseFrom((await cartRspExpected.WaitAsync(TestServer.DefaultWait)).Body).Result);

            var sqliteItemsAfter = itemStore.Load(roleId).Select(i => (i.Guid, i.Entry, i.Stack)).ToList();
            Assert.Equal(sqliteItemsBefore, sqliteItemsAfter);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            if (Directory.Exists(customGameData)) Directory.Delete(customGameData, recursive: true);
        }
    }

    [Fact]
    public async Task NonHybridServerLeavesInventoryHookUnwiredAndNativeUseWorks()
    {
        string customGameData = Path.Combine(Path.GetTempPath(), $"ro3emu-gamedata-native-{Guid.NewGuid():N}");
        CopySyntheticGameDataWithItems(customGameData);
        try
        {
            await using var server = await TestServer.StartSyntheticAsync(
                configure: o => o.GameDataDir = customGameData,
                clock: TestServer.CreateFakeClock());

            Assert.False(server.Service<RathenaLink>().Enabled);
            Assert.Null(server.Service<CharacterService>().HybridItems);

            await using var bot = await server.InWorldAsync("NativeBagHero", account: "nativebaguser");
            var session = server.Session(bot);
            var itemStore = server.Service<ItemStore>();
            long roleId = session.Role!.Id;

            var starterPotion = await server.OnLoopAsync(() =>
                Task.FromResult(session.Items.First(i => i.Entry == 1000000 && i.Grid == 0)));
            int stackBefore = starterPotion.Stack;

            using var useRspExpected = bot.Inbox.Expect(e => e.IsGame(CharacterService.ItemUse));
            await bot.SendGameAsync(CharacterService.ItemUse, new ItemUseReq { ItemGuid = starterPotion.Guid, ItemCount = 1 });
            var useRsp = ItemUseResp.Parser.ParseFrom((await useRspExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(0, useRsp.Result);

            var persisted = itemStore.Load(roleId).First(i => i.Guid == starterPotion.Guid);
            Assert.Equal(stackBefore - 1, persisted.Stack);
        }
        finally
        {
            if (Directory.Exists(customGameData)) Directory.Delete(customGameData, recursive: true);
        }
    }
}
