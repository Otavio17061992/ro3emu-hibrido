using Romsg;
using Ro3Emu.ClientHooks;
using Ro3Emu.Server.Accounts;
using Ro3Emu.Server.Game;
using Ro3Emu.Server.Maps;
using Ro3Emu.Server.Rathena;
using Ro3Emu.Tests.Fixtures;
using Xunit;

namespace Ro3Emu.Tests;

public sealed class HybridNpcTests
{
    private static string NewTempDir(string tag)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"ro3emu-npc-{tag}-{Guid.NewGuid():N}");
        FakeRathenaServer.CreateHybridDataDir(dir);
        return dir;
    }

    private static string[] HybridArgs(FakeRathenaServer fake) =>
        ["--Rathena:Enabled=true", "--Rathena:Host=127.0.0.1", $"--Rathena:LoginPort={fake.LoginPort}"];

    private static bool TryDecodeDown(Ro3Emu.Bot.BotEvent msg, out NpcDownMessage? down)
    {
        down = null;
        return msg.IsGame(HybridNpcProtocol.DownMsgId) && HybridNpcProtocol.TryDecodeDown(msg.Body, out down);
    }

    private static NpcDownMessage DecodeDown(Ro3Emu.Bot.BotEvent msg)
    {
        Assert.True(TryDecodeDown(msg, out var down));
        return down!;
    }

    [Fact]
    public async Task NpcClickForwards0090WithoutBreakingNativeNpcsOrFloorDrops()
    {
        string dir = NewTempDir("npc01");
        try
        {
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prontera.gat",
                StartX = 20,
                StartY = 20,
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = await server.InWorldAsync("NpcClickHero", account: "npcclickuser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            const uint npcAid = 110_000_050;
            const uint dropAid = 500_050;
            long npcUid = HybridUid.FromAid(npcAid);
            long dropUid = HybridUid.FromFloorItem(dropAid);

            using var npcEnter = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.SyncAoiView)
                && AoIViewChangeData.Parser.ParseFrom(e.Body).Bases.Any(b => b.Uuid == (ulong)npcUid));
            await fake.SendIdleUnitAsync(npcAid, RathenaUnitKind.Npc, job: 112, x: 22, y: 20, dir: 4, name: "Kafra Employee#prt_01");
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await npcEnter.WaitAsync(TestServer.DefaultWait);

            using var dropEnter = bot.Inbox.Expect(e => e.IsGame(GameAoiSink.SyncAoiView)
                && AoIViewChangeData.Parser.ParseFrom(e.Body).Bases.Any(b => b.Uuid == (ulong)dropUid));
            await fake.SendFloorItemAsync(dropAid, itemId: 909, x: 21, y: 20, count: 1);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await dropEnter.WaitAsync(TestServer.DefaultWait);

            // 32700 on mirrored NPC -> Result ErrorCodes.Silent (167) to suppress native RO3 actions, forwards 0x0090
            using var npcRspExpected = bot.Inbox.Expect(e => e.IsGame(SceneService.NpcInteraction));
            await bot.SendGameAsync(SceneService.NpcInteraction, new NpcInteractionReq { NpcUid = npcUid });
            var npcRsp = NpcInteractionRsp.Parser.ParseFrom((await npcRspExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(ErrorCodes.Silent, npcRsp.Result);
            var (contactAid, contactType) = await fake.WaitForNpcContactAsync(TestServer.DefaultWait);
            Assert.Equal((npcAid, (byte)0), (contactAid, contactType));

            // 32700 on floor drop still belongs to HybridInventory (Order -100): Result 0 + 0x0362, no 0x0090
            using var dropRspExpected = bot.Inbox.Expect(e => e.IsGame(SceneService.NpcInteraction));
            await bot.SendGameAsync(SceneService.NpcInteraction, new NpcInteractionReq { NpcUid = dropUid });
            var dropRsp = NpcInteractionRsp.Parser.ParseFrom((await dropRspExpected.WaitAsync(TestServer.DefaultWait)).Body);
            Assert.Equal(0, dropRsp.Result);
            Assert.Equal(dropAid, await fake.WaitForPickupAsync(TestServer.DefaultWait));
            Assert.False(fake.TryReadNpcContact(out _));

            // 32700 on unknown non-hybrid UID -> HybridNpc declines and SceneService returns NpcMissing
            using var nativeMissingExpected = bot.Inbox.Expect(e => e.IsGame(SceneService.NpcInteraction));
            await bot.SendGameAsync(SceneService.NpcInteraction, new NpcInteractionReq { NpcUid = 999_999 });
            Assert.Equal(ErrorCodes.NpcMissing, NpcInteractionRsp.Parser.ParseFrom((await nativeMissingExpected.WaitAsync(TestServer.DefaultWait)).Body).Result);

            // 32700 on unknown hybrid unit UID -> ErrorCodes.NpcMissing, zero 0x0090
            using var hybridMissingExpected = bot.Inbox.Expect(e => e.IsGame(SceneService.NpcInteraction));
            await bot.SendGameAsync(SceneService.NpcInteraction, new NpcInteractionReq { NpcUid = HybridUid.FromAid(999_999) });
            Assert.Equal(ErrorCodes.NpcMissing, NpcInteractionRsp.Parser.ParseFrom((await hybridMissingExpected.WaitAsync(TestServer.DefaultWait)).Body).Result);
            Assert.False(fake.TryReadNpcContact(out _));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task MultiPageDialogClearMenuWithEmptyMiddleSlotInputsAndCloseRoundTrip()
    {
        string dir = NewTempDir("npc02");
        try
        {
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prontera.gat",
                StartX = 20,
                StartY = 20,
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = await server.InWorldAsync("DialogHero", account: "dialoguser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            const uint npcId = 110_000_051;
            await fake.SendIdleUnitAsync(npcId, RathenaUnitKind.Npc, job: 112, x: 22, y: 20, dir: 4, name: "Kafra Employee#prt_02");
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            // Coalesced multi-line say + Next -> single 77020 DialogState with cleaned title and Unity-safe rich text
            using var nextDialogExpected = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownDialogState && d.DialogMode == HybridNpcProtocol.DialogModeNext);
            await fake.SendRawAsync([
                .. FakeRathenaServer.BuildNpcSay(npcId, "^FF0000[Kafra]^000000"),
                .. FakeRathenaServer.BuildNpcSay(npcId, "Olá <Mundo>!"),
                .. FakeRathenaServer.BuildNpcWaitNext(npcId),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var nextDialog = DecodeDown(await nextDialogExpected.WaitAsync(TestServer.DefaultWait));
            Assert.Equal(npcId, nextDialog.NpcId);
            Assert.Equal("Kafra Employee", nextDialog.Title);
            Assert.Equal("<color=#FF0000>[Kafra]</color>\nOlá \u2039Mundo\u203A!", nextDialog.BodyRichText);

            // A2: DialogClose while in DialogModeNext is refused (rAthena has no cancel on Next)
            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeDialogClose(npcId));
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(50));
            Assert.False(fake.TryReadNpcClose(out _));

            // DialogNext -> 0x00B9
            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeDialogNext(npcId));
            Assert.Equal(npcId, await fake.WaitForNpcNextAsync(TestServer.DefaultWait));

            // Clear (0x08D6) + say + menu with empty middle slot ("Save::Teleport:") -> indices 1 and 3
            using var menuDialogExpected = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownDialogState && d.DialogMode == HybridNpcProtocol.DialogModeMenu);
            await fake.SendRawAsync([
                .. FakeRathenaServer.BuildNpcSay(npcId, "Old page line"),
                .. FakeRathenaServer.BuildNpcClearDialog(npcId),
                .. FakeRathenaServer.BuildNpcSay(npcId, "Choose:"),
                .. FakeRathenaServer.BuildNpcMenuList(npcId, "Save::Teleport:"),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var menuDialog = DecodeDown(await menuDialogExpected.WaitAsync(TestServer.DefaultWait));
            Assert.Equal("Choose:", menuDialog.BodyRichText);
            Assert.Equal(2, menuDialog.MenuOptions.Count);
            Assert.Equal(((byte)1, "Save"), (menuDialog.MenuOptions[0].Index, menuDialog.MenuOptions[0].Label));
            Assert.Equal(((byte)3, "Teleport"), (menuDialog.MenuOptions[1].Index, menuDialog.MenuOptions[1].Label));

            // Select choice 3 -> 0x00B8 (npcId, 3)
            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeDialogMenu(npcId, 3));
            Assert.Equal((npcId, (byte)3), await fake.WaitForNpcMenuAsync(TestServer.DefaultWait));

            // Menu cancel (choice 255) -> 0x00B8 (npcId, 255) + 77020 CloseAll
            using var menu2Expected = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownDialogState && d.DialogMode == HybridNpcProtocol.DialogModeMenu);
            await fake.SendNpcMenuListAsync(npcId, "A::B:");
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await menu2Expected.WaitAsync(TestServer.DefaultWait);

            using var menuCancelClose = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownCloseAll);
            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeDialogMenu(npcId, HybridNpcProtocol.MenuCancelChoice));
            Assert.Equal((npcId, HybridNpcProtocol.MenuCancelChoice), await fake.WaitForNpcMenuAsync(TestServer.DefaultWait));
            await menuCancelClose.WaitAsync(TestServer.DefaultWait);

            // InputInt 0x0142 -> 77021 -> 0x0143
            using var intPromptExpected = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownDialogState && d.DialogMode == HybridNpcProtocol.DialogModeInputInt);
            await fake.SendNpcInputIntAsync(npcId);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await intPromptExpected.WaitAsync(TestServer.DefaultWait);

            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeDialogInputInt(npcId, 42));
            Assert.Equal((npcId, 42), await fake.WaitForNpcInputIntAsync(TestServer.DefaultWait));

            // InputStr 0x01D4 -> 77021 -> 0x01D5
            using var strPromptExpected = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownDialogState && d.DialogMode == HybridNpcProtocol.DialogModeInputStr);
            await fake.SendNpcInputStrAsync(npcId);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await strPromptExpected.WaitAsync(TestServer.DefaultWait);

            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeDialogInputStr(npcId, "Prontera"));
            Assert.Equal((npcId, "Prontera"), await fake.WaitForNpcInputStrAsync(TestServer.DefaultWait));

            // DialogClose cancels InputInt cleanly via 0x0146 + 77020 CloseAll
            using var intCancelPrompt = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownDialogState && d.DialogMode == HybridNpcProtocol.DialogModeInputInt);
            await fake.SendNpcInputIntAsync(npcId);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await intCancelPrompt.WaitAsync(TestServer.DefaultWait);

            using var intCancelClose = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownCloseAll);
            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeDialogClose(npcId));
            Assert.Equal(npcId, await fake.WaitForNpcCloseAsync(TestServer.DefaultWait));
            await intCancelClose.WaitAsync(TestServer.DefaultWait);

            // 0x00B4 + 0x00B6 ClosePrompt -> 77021 DialogClose -> 0x0146 + 77020 CloseAll
            using var closePromptExpected = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownDialogState && d.DialogMode == HybridNpcProtocol.DialogModeClose);
            await fake.SendRawAsync([
                .. FakeRathenaServer.BuildNpcSay(npcId, "Farewell!"),
                .. FakeRathenaServer.BuildNpcClosePrompt(npcId),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await closePromptExpected.WaitAsync(TestServer.DefaultWait);

            using var finalCloseExpected = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownCloseAll);
            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeDialogClose(npcId));
            Assert.Equal(npcId, await fake.WaitForNpcCloseAsync(TestServer.DefaultWait));
            await finalCloseExpected.WaitAsync(TestServer.DefaultWait);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task HealerRestoreSameTickWarpAutoCloseAndSceneLeaveClose()
    {
        string dir = NewTempDir("npc03-warp");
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
                    await s.SendParChangeAsync(RathenaEvents.SpHp, 120);
                    await s.SendParChangeAsync(RathenaEvents.SpMaxSp, 100);
                    await s.SendParChangeAsync(RathenaEvents.SpSp, 20);
                },
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = await server.InWorldAsync("HealerHero", account: "healeruser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var session = server.Session(bot);
            var character = server.Service<CharacterService>();
            await server.UntilAsync(() => character.Stats(session)[AttributeId.Hp] == 120, "initial low HP synced");

            // Healer script heals via 0x00B0 and sends bare 0x00B6 without any open dialog -> HP/SP restored, zero 77020 dialog
            const uint healerId = 110_000_052;
            await fake.SendRawAsync([
                .. FakeRathenaServer.BuildParChange(RathenaEvents.SpHp, 500),
                .. FakeRathenaServer.BuildParChange(RathenaEvents.SpSp, 100),
                .. FakeRathenaServer.BuildNpcClosePrompt(healerId),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await server.UntilAsync(() =>
                character.Stats(session)[AttributeId.Hp] == 500 && character.Stats(session)[AttributeId.Sp] == 100,
                "Healer restored full HP and SP");
            Assert.DoesNotContain(bot.Inbox.Snapshot(), e => e.IsGame(HybridNpcProtocol.DownMsgId));

            // Open Kafra dialog, then receive same-tick 0x00B4 + 0x0091 warp -> ONLY CloseAll emitted (no stale DialogState)
            const uint kafraId = 110_000_053;
            using var openExpected = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownDialogState);
            await fake.SendRawAsync([
                .. FakeRathenaServer.BuildNpcSay(kafraId, "Where to?"),
                .. FakeRathenaServer.BuildNpcWaitNext(kafraId),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await openExpected.WaitAsync(TestServer.DefaultWait);

            int downBeforeWarp = bot.Inbox.Snapshot().Count(e => e.IsGame(HybridNpcProtocol.DownMsgId));
            using var warpCloseExpected = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownCloseAll);
            await fake.SendRawAsync([
                .. FakeRathenaServer.BuildNpcSay(kafraId, "Teleporting..."),
                .. FakeRathenaServer.BuildWarp("prt_fild08.gat", 15, 15),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await warpCloseExpected.WaitAsync(TestServer.DefaultWait);
            await server.UntilAsync(() => session.SceneEntry == 10112, "warped to prt_fild08");

            var downAfterWarp = bot.Inbox.Snapshot().Where(e => e.IsGame(HybridNpcProtocol.DownMsgId)).Skip(downBeforeWarp).Select(DecodeDown).ToList();
            var onlyClose = Assert.Single(downAfterWarp);
            Assert.Equal(HybridNpcProtocol.DownCloseAll, onlyClose.Kind);

            // Open a dialog on prt_fild08, then leave scene (OnSceneLeavingAsync) -> CloseAndPublishAsync pushes CloseAll
            using var fieldDialogExpected = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownDialogState);
            await fake.SendRawAsync([
                .. FakeRathenaServer.BuildNpcSay(kafraId, "Field NPC"),
                .. FakeRathenaServer.BuildNpcClosePrompt(kafraId),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await fieldDialogExpected.WaitAsync(TestServer.DefaultWait);

            using var leaveCloseExpected = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownCloseAll);
            await server.OnLoopAsync(() => server.Service<HybridNpc>().CloseAndPublishAsync(session));
            await leaveCloseExpected.WaitAsync(TestServer.DefaultWait);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task KafraStorageSyncsInvType2IsolatedFromBagForwardsDepositWithdrawCloseWithoutSqliteMutation()
    {
        string dir = NewTempDir("npc03-storage");
        try
        {
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prontera.gat",
                StartX = 20,
                StartY = 20,
                OnLoadEndAck = async s =>
                {
                    await s.SendInventoryStartAsync(RathenaEvents.InvTypeInventory);
                    await s.SendInventoryNormalListAsync(RathenaEvents.InvTypeInventory,
                    [
                        new(Index: 2, ItemId: 501, ItemType: RathenaEvents.ItHealing, Count: 5, WearState: 0, Identified: true),
                    ]);
                    await s.SendInventoryEquipListAsync(RathenaEvents.InvTypeInventory,
                    [
                        new(Index: 4, ItemId: 2301, ItemType: RathenaEvents.ItArmor, Location: 0x10, WearState: 0, Refine: 0, Identified: true, Damaged: false),
                        new(Index: 5, ItemId: 1201, ItemType: RathenaEvents.ItWeapon, Location: 0x02, WearState: 0x02, Refine: 3, Identified: true, Damaged: false),
                    ]);
                    await s.SendInventoryEndAsync(RathenaEvents.InvTypeInventory);
                },
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = await server.InWorldAsync("StorageHero", account: "storageuser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var session = server.Session(bot);
            var itemStore = server.Service<ItemStore>();
            var roleStore = server.Service<RoleStore>();
            long roleId = session.Role!.Id;
            long potionGuid = HybridUid.MakeItemGuid(2, 501);

            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.ItemsSync) is DBItemsInfo b
                && b.PackInfo.TryGetValue(1, out var p1) && p1.Items.ContainsKey(potionGuid),
                "initial player bag synced");

            var sqliteItemsBefore = itemStore.Load(roleId).Select(i => (i.Guid, i.Entry, i.Stack, i.Grid)).ToList();
            long sqliteZenyBefore = roleStore.LoadProgress(roleId)!.Currency.GetValueOrDefault(ItemId.Zeny);

            // Open a Kafra dialog (waits for Close after storage shuts) + open storage (invType 2) + 0x00F2 count
            const uint kafraId = 110_000_054;
            using var storageOpenExpected = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownStorageState && d.MaxSlots == 600);
            await fake.SendRawAsync([
                .. FakeRathenaServer.BuildNpcSay(kafraId, "Here is your storage."),
                .. FakeRathenaServer.BuildNpcClosePrompt(kafraId),
                .. FakeRathenaServer.BuildInventoryStart(RathenaEvents.InvTypeStorage, "Storage"),
                .. FakeRathenaServer.BuildInventoryNormalList(RathenaEvents.InvTypeStorage,
                [
                    new(Index: 1, ItemId: 909, ItemType: RathenaEvents.ItEtc, Count: 10, WearState: 0, Identified: true),
                ]),
                .. FakeRathenaServer.BuildInventoryEquipList(RathenaEvents.InvTypeStorage,
                [
                    new(Index: 2, ItemId: 2101, ItemType: RathenaEvents.ItArmor, Location: 0x20, WearState: 0, Refine: 4, Identified: true, Damaged: false),
                ]),
                .. FakeRathenaServer.BuildInventoryEnd(RathenaEvents.InvTypeStorage),
                .. FakeRathenaServer.BuildStorageCount(used: 2, max: 600),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var stMsg = DecodeDown(await storageOpenExpected.WaitAsync(TestServer.DefaultWait));
            Assert.Equal(((ushort)2, (ushort)600), (stMsg.UsedSlots, stMsg.MaxSlots));
            Assert.Equal(2, stMsg.StorageItems.Count);
            Assert.Equal(((ushort)1, 909u, 10, "Jellopy"),
                (stMsg.StorageItems[0].StoreIndex, stMsg.StorageItems[0].ItemId, stMsg.StorageItems[0].Count, stMsg.StorageItems[0].Name));
            Assert.Equal(((ushort)2, 2101u, (byte)4, "Guard"),
                (stMsg.StorageItems[1].StoreIndex, stMsg.StorageItems[1].ItemId, stMsg.StorageItems[1].Refine, stMsg.StorageItems[1].Name));

            // Bag deposit list: unworn Cotton Shirt has Equipped == false, worn Knife has Equipped == true
            Assert.Equal(3, stMsg.BagItems.Count);
            Assert.False(stMsg.BagItems.Single(b => b.InvIndex == 2).Equipped);
            Assert.False(stMsg.BagItems.Single(b => b.InvIndex == 4).Equipped);
            Assert.True(stMsg.BagItems.Single(b => b.InvIndex == 5).Equipped);

            // 5009 bag must stay completely isolated from invType == 2 storage items
            var bag5009 = await server.OnLoopAsync(() =>
                Task.FromResult(Assert.IsType<DBItemsInfo>(session.Synced[CharacterService.ItemsSync])));
            Assert.Single(bag5009.PackInfo[1].Items);
            Assert.True(bag5009.PackInfo[1].Items.ContainsKey(potionGuid));

            // Deposit unworn Red Potion (bag index 2, amount 3) -> 0x0364; worn Knife (index 5) -> refused
            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeStorageDeposit(5, 1));
            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeStorageDeposit(2, 3));
            Assert.Equal(((ushort)2, 3), await fake.WaitForStorageDepositAsync(TestServer.DefaultWait));

            // 0x0A0A adds Red Potion to storage slot 3 -> 77020 StorageState updates
            using var storageAddedExpected = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownStorageState
                && d.StorageItems.Any(s => s.StoreIndex == 3 && s.ItemId == 501 && s.Count == 3));
            await fake.SendStorageItemAddedAsync(index: 3, amount: 3, itemId: 501, itemType: RathenaEvents.ItHealing);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await storageAddedExpected.WaitAsync(TestServer.DefaultWait);

            // Withdraw 4 Jellopy from storage index 1 -> 0x0365
            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeStorageWithdraw(1, 4));
            Assert.Equal(((ushort)1, 4), await fake.WaitForStorageWithdrawAsync(TestServer.DefaultWait));

            // 0x00F6 amount 0 (refused deposit echo) ignored; amount 4 reduces Jellopy from 10 to 6
            using var storageRemovedExpected = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownStorageState
                && d.StorageItems.Any(s => s.StoreIndex == 1 && s.Count == 6));
            await fake.SendRawAsync([
                .. FakeRathenaServer.BuildStorageItemRemoved(index: 1, amount: 0),
                .. FakeRathenaServer.BuildStorageItemRemoved(index: 1, amount: 4),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await storageRemovedExpected.WaitAsync(TestServer.DefaultWait);

            // Close storage via 77021 -> forwards 0x0193, sends CloseAll + immediately redraws still-open Kafra dialog (05-04 fix)
            using var closeAllExpected = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownCloseAll);
            using var dialogRedrawExpected = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownDialogState
                && d.NpcId == kafraId && d.DialogMode == HybridNpcProtocol.DialogModeClose);
            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeStorageClose());
            await fake.WaitForStorageCloseAsync(TestServer.DefaultWait);
            await closeAllExpected.WaitAsync(TestServer.DefaultWait);
            await dialogRedrawExpected.WaitAsync(TestServer.DefaultWait);

            // Re-open storage and verify server-initiated 0x00F8 also closes cleanly and redraws the open dialog
            using var reopenExpected = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownStorageState);
            await fake.SendRawAsync([
                .. FakeRathenaServer.BuildInventoryStart(RathenaEvents.InvTypeStorage, "Storage"),
                .. FakeRathenaServer.BuildInventoryEnd(RathenaEvents.InvTypeStorage),
                .. FakeRathenaServer.BuildStorageCount(used: 0, max: 600),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await reopenExpected.WaitAsync(TestServer.DefaultWait);

            using var serverCloseExpected = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownCloseAll);
            using var serverRedrawExpected = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownDialogState && d.NpcId == kafraId);
            await fake.SendStorageClosedAsync();
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await serverCloseExpected.WaitAsync(TestServer.DefaultWait);
            await serverRedrawExpected.WaitAsync(TestServer.DefaultWait);

            // SQLite must remain untouched
            var sqliteItemsAfter = itemStore.Load(roleId).Select(i => (i.Guid, i.Entry, i.Stack, i.Grid)).ToList();
            Assert.Equal(sqliteItemsBefore, sqliteItemsAfter);
            Assert.Equal(sqliteZenyBefore, roleStore.LoadProgress(roleId)!.Currency.GetValueOrDefault(ItemId.Zeny));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task NpcShopBuySellDirectCallshopAndCancelAcrossModesWorkEndToEnd()
    {
        string dir = NewTempDir("npc03-shop");
        try
        {
            await using var fake = new FakeRathenaServer
            {
                StartMap = "prontera.gat",
                StartX = 20,
                StartY = 20,
                CharMoney = 5000,
                OnLoadEndAck = async s =>
                {
                    await s.SendInventoryStartAsync(RathenaEvents.InvTypeInventory);
                    await s.SendInventoryNormalListAsync(RathenaEvents.InvTypeInventory,
                    [
                        new(Index: 3, ItemId: 909, ItemType: RathenaEvents.ItEtc, Count: 5, WearState: 0, Identified: true),
                    ]);
                    await s.SendInventoryEndAsync(RathenaEvents.InvTypeInventory);
                },
            };

            await using var server = await TestServer.StartSyntheticAsync(
                clock: TestServer.CreateFakeClock(),
                dataDir: dir,
                args: HybridArgs(fake));

            await using var bot = await server.InWorldAsync("ShopHero", account: "shopuser");
            await fake.MapEntered.Task.WaitAsync(TestServer.DefaultWait);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));

            var session = server.Session(bot);
            long jellopyGuid = HybridUid.MakeItemGuid(3, 909);
            await server.UntilAsync(() =>
                session.Synced.GetValueOrDefault(CharacterService.ItemsSync) is DBItemsInfo b
                && b.PackInfo.TryGetValue(1, out var p1) && p1.Items.ContainsKey(jellopyGuid),
                "initial Jellopy synced for sell list join");

            const uint shopNpcId = 110_000_060;

            // 0x00C4 -> ShopPrompt; cancel 255 from Prompt -> CloseAll with zero 0x00C5 (A4)
            using var prompt1Expected = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownShopPrompt);
            await fake.SendShopDealTypeAsync(shopNpcId);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            Assert.Equal(shopNpcId, DecodeDown(await prompt1Expected.WaitAsync(TestServer.DefaultWait)).NpcId);

            using var cancelPromptClose = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownCloseAll);
            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeShopSelectMode(shopNpcId, HybridNpcProtocol.ShopCancelMode));
            await cancelPromptClose.WaitAsync(TestServer.DefaultWait);
            Assert.False(fake.TryReadShopDealSelect(out _));

            // 0x00C4 -> Select Buy (0) -> 0x00C5 (shopNpcId, 0) -> 0x00C6 (13B) -> Buy -> 0x00C8 (6B) -> 0x00CA
            using var prompt2Expected = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownShopPrompt);
            await fake.SendShopDealTypeAsync(shopNpcId);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await prompt2Expected.WaitAsync(TestServer.DefaultWait);

            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeShopSelectMode(shopNpcId, 0));
            Assert.Equal((shopNpcId, (byte)0), await fake.WaitForShopDealSelectAsync(TestServer.DefaultWait));

            using var buyListExpected = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownShopBuyList);
            await fake.SendShopBuyListAsync(
            [
                new(Price: 50, DiscountPrice: 38, ItemType: RathenaEvents.ItHealing, ItemId: 501),
                new(Price: 60, DiscountPrice: 45, ItemType: RathenaEvents.ItUsable, ItemId: 601),
            ]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            var buyMsg = DecodeDown(await buyListExpected.WaitAsync(TestServer.DefaultWait));
            Assert.Equal(5000L, buyMsg.Zeny);
            Assert.Equal(2, buyMsg.BuyItems.Count);
            Assert.Equal(("Red Potion", 50u, 38u), (buyMsg.BuyItems[0].Name, buyMsg.BuyItems[0].Price, buyMsg.BuyItems[0].DiscountPrice));
            Assert.Equal(("Fly Wing", 60u, 45u), (buyMsg.BuyItems[1].Name, buyMsg.BuyItems[1].Price, buyMsg.BuyItems[1].DiscountPrice));

            NpcShopBuyOrder[] buyOrders = [new(501, 3), new(601, 2)];
            (uint ItemId, ushort Amount)[] expectedBuys = [(501u, (ushort)3), (601u, (ushort)2)];
            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeShopBuy(buyOrders));
            var capturedBuys = await fake.WaitForShopBuyAsync(TestServer.DefaultWait);
            Assert.Equal(expectedBuys, capturedBuys);

            using var buyResultExpected = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownShopResult && !d.IsSell);
            await fake.SendShopBuyResultAsync(ShopBuyResultEvent.Ok);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            Assert.Equal((byte)0, DecodeDown(await buyResultExpected.WaitAsync(TestServer.DefaultWait)).ResultCode);

            // 0x00C4 -> Select Sell (1) -> 0x00C5 -> 0x00C7 joined with HybridInventory bag -> Sell -> 0x00C9 -> 0x00CB
            using var prompt3Expected = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownShopPrompt);
            await fake.SendShopDealTypeAsync(shopNpcId);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            await prompt3Expected.WaitAsync(TestServer.DefaultWait);

            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeShopSelectMode(shopNpcId, 1));
            Assert.Equal((shopNpcId, (byte)1), await fake.WaitForShopDealSelectAsync(TestServer.DefaultWait));

            using var sellListExpected = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownShopSellList);
            await fake.SendShopSellListAsync([new(Index: 3, Price: 3, OverchargePrice: 4)]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            var sellMsg = DecodeDown(await sellListExpected.WaitAsync(TestServer.DefaultWait));
            var sellItem = Assert.Single(sellMsg.SellItems);
            Assert.Equal(((ushort)3, 909u, (ushort)5, 3u, 4u, "Jellopy"),
                (sellItem.InvIndex, sellItem.ItemId, sellItem.MaxCount, sellItem.Price, sellItem.OverchargePrice, sellItem.Name));

            NpcShopSellOrder[] sellOrders = [new(3, 2)];
            (ushort Index, ushort Amount)[] expectedSells = [((ushort)3, (ushort)2)];
            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeShopSell(sellOrders));
            Assert.Equal(expectedSells, await fake.WaitForShopSellAsync(TestServer.DefaultWait));

            using var sellResultExpected = bot.Inbox.Expect(e =>
                TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownShopResult && d.IsSell);
            await fake.SendShopSellResultAsync(0);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            Assert.Equal((byte)0, DecodeDown(await sellResultExpected.WaitAsync(TestServer.DefaultWait)).ResultCode);

            // Direct callshop (0x00C6 without 0x00C4 -> npcId == 0) + cancel 255 from BuyList and SellList
            using var callshopBuyExpected = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownShopBuyList);
            await fake.SendShopBuyListAsync([new(Price: 50, DiscountPrice: 50, ItemType: RathenaEvents.ItHealing, ItemId: 501)]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            Assert.Equal(0u, DecodeDown(await callshopBuyExpected.WaitAsync(TestServer.DefaultWait)).NpcId);

            using var cancelBuyClose = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownCloseAll);
            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeShopSelectMode(0, HybridNpcProtocol.ShopCancelMode));
            await cancelBuyClose.WaitAsync(TestServer.DefaultWait);

            using var callshopSellExpected = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownShopSellList);
            await fake.SendShopSellListAsync([new(Index: 3, Price: 3, OverchargePrice: 4)]);
            await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
            Assert.Equal(0u, DecodeDown(await callshopSellExpected.WaitAsync(TestServer.DefaultWait)).NpcId);

            using var cancelSellClose = bot.Inbox.Expect(e => TryDecodeDown(e, out var d) && d!.Kind == HybridNpcProtocol.DownCloseAll);
            await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeShopSelectMode(0, HybridNpcProtocol.ShopCancelMode));
            await cancelSellClose.WaitAsync(TestServer.DefaultWait);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task NonHybridServerLeavesHybridNpcInertAndNative32700Unchanged()
    {
        await using var server = await TestServer.StartSyntheticAsync(clock: TestServer.CreateFakeClock());

        Assert.False(server.Service<RathenaLink>().Enabled);

        await using var bot = await server.InWorldAsync("NativeNpcHero", account: "nativenpcuser");

        // 77021 is silently ignored in non-hybrid mode (no disconnect, no 77020 response)
        await bot.SendGameBytesAsync(HybridNpcProtocol.UpMsgId, HybridNpcProtocol.EncodeDialogNext(110_000_050));
        await server.AdvanceAsync(TimeSpan.FromMilliseconds(100));
        Assert.DoesNotContain(bot.Inbox.Snapshot(), e => e.IsGame(HybridNpcProtocol.DownMsgId));

        // Native 32700 still runs through SceneService unchanged
        using var rspExpected = bot.Inbox.Expect(e => e.IsGame(SceneService.NpcInteraction));
        await bot.SendGameAsync(SceneService.NpcInteraction, new NpcInteractionReq { NpcUid = 999_999 });
        Assert.Equal(ErrorCodes.NpcMissing, NpcInteractionRsp.Parser.ParseFrom((await rspExpected.WaitAsync(TestServer.DefaultWait)).Body).Result);
    }
}
