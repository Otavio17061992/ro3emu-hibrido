using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;
using Ro3Emu.Server.Rathena;

namespace Ro3Emu.Tests.Fixtures;

/// <summary>
/// In-process loopback TCP fake rAthena server (Login + Char + Map) speaking PACKETVER 20200401
/// for deterministic hybrid bridge tests without live rAthena or Unity.
/// </summary>
internal sealed class FakeRathenaServer : IAsyncDisposable
{
    private readonly TcpListener _loginListener = new(IPAddress.Loopback, 0);
    private readonly TcpListener _charListener = new(IPAddress.Loopback, 0);
    private readonly TcpListener _mapListener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _cts = new();
    private readonly Channel<(int X, int Y)> _walks = Channel.CreateUnbounded<(int X, int Y)>();
    private readonly Channel<(uint TargetAid, byte Action)> _attacks = Channel.CreateUnbounded<(uint TargetAid, byte Action)>();
    private readonly Channel<byte> _restarts = Channel.CreateUnbounded<byte>();
    private readonly Channel<uint> _nameRequests = Channel.CreateUnbounded<uint>();
    private readonly Channel<bool> _loadEndAcks = Channel.CreateUnbounded<bool>();
    private readonly Channel<(ushort StatusType, byte Amount)> _statusUps = Channel.CreateUnbounded<(ushort StatusType, byte Amount)>();
    private readonly Channel<string> _chats = Channel.CreateUnbounded<string>();
    private readonly Channel<uint> _pickups = Channel.CreateUnbounded<uint>();
    private readonly Channel<(ushort Index, uint Aid)> _itemUses = Channel.CreateUnbounded<(ushort Index, uint Aid)>();
    private readonly Channel<(uint NpcAid, byte Type)> _npcContacts = Channel.CreateUnbounded<(uint NpcAid, byte Type)>();
    private readonly Channel<uint> _npcNexts = Channel.CreateUnbounded<uint>();
    private readonly Channel<uint> _npcCloses = Channel.CreateUnbounded<uint>();
    private readonly Channel<(uint NpcId, byte Choice)> _npcMenus = Channel.CreateUnbounded<(uint NpcId, byte Choice)>();
    private readonly Channel<(uint NpcId, int Value)> _npcInputInts = Channel.CreateUnbounded<(uint NpcId, int Value)>();
    private readonly Channel<(uint NpcId, string Text)> _npcInputStrs = Channel.CreateUnbounded<(uint NpcId, string Text)>();
    private readonly Channel<(uint NpcId, byte DealType)> _shopDeals = Channel.CreateUnbounded<(uint NpcId, byte DealType)>();
    private readonly Channel<IReadOnlyList<(uint ItemId, ushort Amount)>> _shopBuys = Channel.CreateUnbounded<IReadOnlyList<(uint ItemId, ushort Amount)>>();
    private readonly Channel<IReadOnlyList<(ushort Index, ushort Amount)>> _shopSells = Channel.CreateUnbounded<IReadOnlyList<(ushort Index, ushort Amount)>>();
    private readonly Channel<(ushort Index, int Amount)> _storageDeposits = Channel.CreateUnbounded<(ushort Index, int Amount)>();
    private readonly Channel<(ushort Index, int Amount)> _storageWithdraws = Channel.CreateUnbounded<(ushort Index, int Amount)>();
    private readonly Channel<bool> _storageCloses = Channel.CreateUnbounded<bool>();
    private readonly SemaphoreSlim _mapSendLock = new(1, 1);

    private readonly Task _loginLoop;
    private readonly Task _charLoop;
    private readonly Task _mapLoop;

    private TcpClient? _activeMapClient;
    private NetworkStream? _activeMapStream;

    public int LoginPort => ((IPEndPoint)_loginListener.LocalEndpoint).Port;
    public int CharPort => ((IPEndPoint)_charListener.LocalEndpoint).Port;
    public int MapPort => ((IPEndPoint)_mapListener.LocalEndpoint).Port;

    public uint AccountId { get; set; } = 2_000_001;
    public uint CharId { get; set; } = 150_001;
    public string CharName { get; set; } = "HybridHero";
    public int CharBaseLevel { get; set; } = 1;
    public int CharJobLevel { get; set; } = 1;
    public int CharMoney { get; set; }
    public string StartMap { get; set; } = "prontera.gat";
    public int StartX { get; set; } = 150;
    public int StartY { get; set; } = 186;
    public Func<string, string, bool> CredentialsPredicate { get; set; } = (_, _) => true;
    public Func<FakeRathenaServer, Task>? OnLoadEndAck { get; set; }

    public TaskCompletionSource<bool> MapEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public FakeRathenaServer()
    {
        _loginListener.Start();
        _charListener.Start();
        _mapListener.Start();
        _loginLoop = Task.Run(RunLoginAsync);
        _charLoop = Task.Run(RunCharAsync);
        _mapLoop = Task.Run(RunMapAsync);
    }

    public static string CreateHybridDataDir(string rootDir)
    {
        string rathenaDir = Path.Combine(rootDir, "rathena");
        Directory.CreateDirectory(rathenaDir);

        File.WriteAllText(Path.Combine(rathenaDir, "packet_lengths_20200401.txt"), string.Join(Environment.NewLine,
            "0x0064 55",
            "0x007D 2",
            "0x0080 7",
            "0x0086 16",
            "0x0087 12",
            "0x0088 10",
            "0x008E -1",
            "0x0090 7",
            "0x0091 22",
            "0x0095 30",
            "0x00A1 6",
            "0x00AF 6",
            "0x00B0 8",
            "0x00B1 8",
            "0x00B2 3",
            "0x00B3 3",
            "0x00B4 -1",
            "0x00B5 6",
            "0x00B6 6",
            "0x00B7 -1",
            "0x00B8 7",
            "0x00B9 6",
            "0x00BB 5",
            "0x00BC 6",
            "0x00BD 44",
            "0x00BE 5",
            "0x00C4 6",
            "0x00C5 7",
            "0x00C6 -1",
            "0x00C7 -1",
            "0x00C8 -1",
            "0x00C9 -1",
            "0x00CA 3",
            "0x00CB 3",
            "0x00F2 6",
            "0x00F3 -1",
            "0x00F6 8",
            "0x00F8 2",
            "0x0139 16",
            "0x013A 4",
            "0x0141 14",
            "0x0142 6",
            "0x0143 10",
            "0x0146 6",
            "0x0148 8",
            "0x0193 2",
            "0x0195 102",
            "0x019B 10",
            "0x01B3 67",
            "0x01C8 15",
            "0x01D4 6",
            "0x01D5 -1",
            "0x02C1 -1",
            "0x035F 5",
            "0x0360 6",
            "0x0362 6",
            "0x0364 8",
            "0x0365 8",
            "0x0368 6",
            "0x0437 7",
            "0x0439 8",
            "0x07FA 8",
            "0x08C8 34",
            "0x08D6 6",
            "0x0977 14",
            "0x0999 11",
            "0x099A 9",
            "0x09FD -1",
            "0x09FE -1",
            "0x09FF -1",
            "0x0A0A 57",
            "0x0A18 14",
            "0x0A30 106",
            "0x0A37 69",
            "0x0AC4 -1",
            "0x0AC5 156",
            "0x0ACB 12",
            "0x0ADD 24",
            "0x0ADF 58",
            "0x0B08 -1",
            "0x0B09 -1",
            "0x0B0A -1",
            "0x0B0B 4"));

        File.WriteAllText(Path.Combine(rathenaDir, "map_calibration.json"), """
            {
              "maps": {
                "prontera": { "sceneEntry": 10111, "offsetX": 0, "offsetZ": 0, "ok": true },
                "prt_fild08": { "sceneEntry": 10112, "offsetX": 0, "offsetZ": 0, "ok": true }
              }
            }
            """);

        return rootDir;
    }

    public async Task<(int X, int Y)> WaitForWalkAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _walks.Reader.ReadAsync(cts.Token);
    }

    public bool TryReadWalk(out (int X, int Y) walk) => _walks.Reader.TryRead(out walk);

    public async Task<(uint TargetAid, byte Action)> WaitForAttackAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _attacks.Reader.ReadAsync(cts.Token);
    }

    public bool TryReadAttack(out (uint TargetAid, byte Action) attack) => _attacks.Reader.TryRead(out attack);

    public async Task<byte> WaitForRestartAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _restarts.Reader.ReadAsync(cts.Token);
    }

    public async Task WaitForLoadEndAckAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        await _loadEndAcks.Reader.ReadAsync(cts.Token);
    }

    public async Task<(ushort StatusType, byte Amount)> WaitForStatusUpAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _statusUps.Reader.ReadAsync(cts.Token);
    }

    public bool TryReadStatusUp(out (ushort StatusType, byte Amount) statusUp) => _statusUps.Reader.TryRead(out statusUp);

    public async Task<string> WaitForChatAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _chats.Reader.ReadAsync(cts.Token);
    }

    public bool TryReadChat(out string line) => _chats.Reader.TryRead(out line!);

    public async Task<uint> WaitForPickupAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _pickups.Reader.ReadAsync(cts.Token);
    }

    public bool TryReadPickup(out uint itemAid) => _pickups.Reader.TryRead(out itemAid);

    public async Task<(ushort Index, uint Aid)> WaitForUseItemAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _itemUses.Reader.ReadAsync(cts.Token);
    }

    public bool TryReadUseItem(out (ushort Index, uint Aid) use) => _itemUses.Reader.TryRead(out use);

    public async Task<(uint NpcAid, byte Type)> WaitForNpcContactAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _npcContacts.Reader.ReadAsync(cts.Token);
    }

    public bool TryReadNpcContact(out (uint NpcAid, byte Type) contact) => _npcContacts.Reader.TryRead(out contact);

    public async Task<uint> WaitForNpcNextAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _npcNexts.Reader.ReadAsync(cts.Token);
    }

    public bool TryReadNpcNext(out uint npcId) => _npcNexts.Reader.TryRead(out npcId);

    public async Task<uint> WaitForNpcCloseAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _npcCloses.Reader.ReadAsync(cts.Token);
    }

    public bool TryReadNpcClose(out uint npcId) => _npcCloses.Reader.TryRead(out npcId);

    public async Task<(uint NpcId, byte Choice)> WaitForNpcMenuAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _npcMenus.Reader.ReadAsync(cts.Token);
    }

    public bool TryReadNpcMenu(out (uint NpcId, byte Choice) menu) => _npcMenus.Reader.TryRead(out menu);

    public async Task<(uint NpcId, int Value)> WaitForNpcInputIntAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _npcInputInts.Reader.ReadAsync(cts.Token);
    }

    public async Task<(uint NpcId, string Text)> WaitForNpcInputStrAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _npcInputStrs.Reader.ReadAsync(cts.Token);
    }

    public async Task<(uint NpcId, byte DealType)> WaitForShopDealSelectAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _shopDeals.Reader.ReadAsync(cts.Token);
    }

    public bool TryReadShopDealSelect(out (uint NpcId, byte DealType) deal) => _shopDeals.Reader.TryRead(out deal);

    public async Task<IReadOnlyList<(uint ItemId, ushort Amount)>> WaitForShopBuyAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _shopBuys.Reader.ReadAsync(cts.Token);
    }

    public async Task<IReadOnlyList<(ushort Index, ushort Amount)>> WaitForShopSellAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _shopSells.Reader.ReadAsync(cts.Token);
    }

    public async Task<(ushort Index, int Amount)> WaitForStorageDepositAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _storageDeposits.Reader.ReadAsync(cts.Token);
    }

    public async Task<(ushort Index, int Amount)> WaitForStorageWithdrawAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        return await _storageWithdraws.Reader.ReadAsync(cts.Token);
    }

    public async Task WaitForStorageCloseAsync(TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        await _storageCloses.Reader.ReadAsync(cts.Token);
    }

    public async Task SendRawAsync(byte[] bytes)
    {
        var stream = _activeMapStream ?? throw new InvalidOperationException("No active map client connected.");
        await _mapSendLock.WaitAsync(_cts.Token);
        try
        {
            await stream.WriteAsync(bytes, _cts.Token);
            await stream.FlushAsync(_cts.Token);
        }
        finally
        {
            _mapSendLock.Release();
        }
    }

    public void DropMapConnection()
    {
        try { _activeMapStream?.Dispose(); } catch (IOException) { }
        try { _activeMapClient?.Dispose(); } catch (SocketException) { }
        _activeMapStream = null;
        _activeMapClient = null;
    }

    public Task SendSpawnUnitAsync(uint aid, RathenaUnitKind kind, ushort job, int x, int y, int dir, string name,
        int speed = 200, int level = 1, int hp = 50, int maxHp = 50, bool isBoss = false) =>
        SendRawAsync(BuildSpawnUnit(aid, kind, job, x, y, dir, name, speed, level, hp, maxHp, isBoss));

    public Task SendIdleUnitAsync(uint aid, RathenaUnitKind kind, ushort job, int x, int y, int dir, string name,
        int speed = 200, int level = 1, int hp = 50, int maxHp = 50, bool isBoss = false, byte state = 0) =>
        SendRawAsync(BuildIdleUnit(aid, kind, job, x, y, dir, name, speed, level, hp, maxHp, isBoss, state));

    public Task SendWalkingUnitAsync(uint aid, RathenaUnitKind kind, ushort job, int fromX, int fromY, int toX, int toY,
        string name, int speed = 200, int level = 1, int hp = 50, int maxHp = 50, bool isBoss = false) =>
        SendRawAsync(BuildWalkingUnit(aid, kind, job, fromX, fromY, toX, toY, name, speed, level, hp, maxHp, isBoss));

    public Task SendPlayerMoveAsync(int fromX, int fromY, int toX, int toY, uint startTick = 1) =>
        SendRawAsync(BuildPlayerMove(fromX, fromY, toX, toY, startTick));

    public Task SendUnitMoveAsync(uint aid, int fromX, int fromY, int toX, int toY, uint startTick = 1) =>
        SendRawAsync(BuildUnitMove(aid, fromX, fromY, toX, toY, startTick));

    public Task SendStopMoveAsync(uint aid, int x, int y) =>
        SendRawAsync(BuildStopMove(aid, x, y));

    public Task SendUnitVanishAsync(uint aid, byte vanishType = 0) =>
        SendRawAsync(BuildUnitVanish(aid, vanishType));

    public Task SendWarpAsync(string map, int x, int y) =>
        SendRawAsync(BuildWarp(map, x, y));

    public Task SendCombatActionAsync(uint srcId, uint targetId, int damage, byte actionType = 0, short div = 1, int damage2 = 0,
        int srcSpeed = 500, int dmgSpeed = 400, uint serverTick = 1000, bool isSpDamage = false) =>
        SendRawAsync(BuildCombatAction(srcId, targetId, damage, actionType, div, damage2, srcSpeed, dmgSpeed, serverTick, isSpDamage));

    public Task SendMonsterHpAsync(uint aid, int hp, int maxHp) =>
        SendRawAsync(BuildMonsterHp(aid, hp, maxHp));

    public Task SendParChangeAsync(ushort varId, int value) =>
        SendRawAsync(BuildParChange(varId, value));

    public Task SendRestartAckAsync(byte type = 0) =>
        SendRawAsync(BuildRestartAck(type));

    public Task SendResurrectionAsync(uint aid, short type = 1) =>
        SendRawAsync(BuildResurrection(aid, type));

    public Task SendAttackRangeFailAsync(uint targetAid, short tx, short ty, short px, short py, short range = 1) =>
        SendRawAsync(BuildAttackRangeFail(targetAid, tx, ty, px, py, range));

    public Task SendAttackRangeAsync(short range) =>
        SendRawAsync(BuildAttackRange(range));

    public Task SendFullStatusAsync(ushort statusPoints,
        byte str, byte neededStr, byte agi, byte neededAgi, byte vit, byte neededVit,
        byte @int, byte neededInt, byte dex, byte neededDex, byte luk, byte neededLuk,
        short atk1 = 10, short atk2 = 0, short matk1 = 10, short matk2 = 5,
        short def1 = 0, short def2 = 1, short mdef1 = 0, short mdef2 = 1,
        short hit = 10, short flee1 = 10, short flee2 = 1, short crit = 1, short aspd = 647) =>
        SendRawAsync(BuildFullStatus(statusPoints, str, neededStr, agi, neededAgi, vit, neededVit,
            @int, neededInt, dex, neededDex, luk, neededLuk,
            atk1, atk2, matk1, matk2, def1, def2, mdef1, mdef2, hit, flee1, flee2, crit, aspd));

    public Task SendCoupleStatusAsync(uint statusType, int baseValue, int bonusValue) =>
        SendRawAsync(BuildCoupleStatus(statusType, baseValue, bonusValue));

    public Task SendStatusUpgradeCostAsync(ushort statusId, byte neededPoints) =>
        SendRawAsync(BuildStatusUpgradeCost(statusId, neededPoints));

    public Task SendStatusChangeAckAsync(ushort statusId, bool ok, byte value) =>
        SendRawAsync(BuildStatusChangeAck(statusId, ok, value));

    public Task SendLongParChangeAsync(ushort varId, int amount) =>
        SendRawAsync(BuildLongParChange(varId, amount));

    public Task SendLongLongParChangeAsync(ushort varId, long amount) =>
        SendRawAsync(BuildLongLongParChange(varId, amount));

    public Task SendUnitEffectAsync(uint aid, uint effectId) =>
        SendRawAsync(BuildUnitEffect(aid, effectId));

    public Task SendChatReplyAsync(string text) =>
        SendRawAsync(BuildChatReply(text));

    public Task SendColoredChatReplyAsync(string text, uint aid = 0, uint color = 0xFFFFFF) =>
        SendRawAsync(BuildColoredChatReply(text, aid, color));

    public Task SendFloorItemAsync(uint itemAid, uint itemId, short x, short y, short count = 1, ushort viewType = RathenaEvents.ItEtc,
        bool identified = true, byte subX = 6, byte subY = 6, bool showDropEffect = false, ushort dropEffectMode = 0) =>
        SendRawAsync(BuildFloorItem(itemAid, itemId, x, y, count, viewType, identified, subX, subY, showDropEffect, dropEffectMode));

    public Task SendFloorItemDisappearAsync(uint itemAid) =>
        SendRawAsync(BuildFloorItemDisappear(itemAid));

    public Task SendInventoryStartAsync(byte invType = RathenaEvents.InvTypeInventory, string name = "") =>
        SendRawAsync(BuildInventoryStart(invType, name));

    public Task SendInventoryNormalListAsync(byte invType, IReadOnlyList<RathenaNormalItem> items) =>
        SendRawAsync(BuildInventoryNormalList(invType, items));

    public Task SendInventoryEquipListAsync(byte invType, IReadOnlyList<RathenaEquipItem> items) =>
        SendRawAsync(BuildInventoryEquipList(invType, items));

    public Task SendInventoryEndAsync(byte invType = RathenaEvents.InvTypeInventory, byte flag = 0) =>
        SendRawAsync(BuildInventoryEnd(invType, flag));

    public Task SendItemPickupAckAsync(ushort index, ushort count, uint itemId, byte itemType, uint location = 0, byte refine = 0,
        byte result = 0, bool identified = true, bool damaged = false) =>
        SendRawAsync(BuildItemPickupAck(index, count, itemId, itemType, location, refine, result, identified, damaged));

    public Task SendItemDeleteAsync(short deleteType, ushort index, short count) =>
        SendRawAsync(BuildItemDelete(deleteType, index, count));

    public Task SendItemThrowAckAsync(ushort index, short count) =>
        SendRawAsync(BuildItemThrowAck(index, count));

    public Task SendUseItemAckAsync(ushort index, uint itemId, uint aid, short remainingCount, bool ok = true) =>
        SendRawAsync(BuildUseItemAck(index, itemId, aid, remainingCount, ok));

    public Task SendNpcSayAsync(uint npcId, string text) => SendRawAsync(BuildNpcSay(npcId, text));
    public Task SendNpcWaitNextAsync(uint npcId) => SendRawAsync(BuildNpcWaitNext(npcId));
    public Task SendNpcClosePromptAsync(uint npcId) => SendRawAsync(BuildNpcClosePrompt(npcId));
    public Task SendNpcMenuListAsync(uint npcId, string rawMenu) => SendRawAsync(BuildNpcMenuList(npcId, rawMenu));
    public Task SendNpcInputIntAsync(uint npcId) => SendRawAsync(BuildNpcInputInt(npcId));
    public Task SendNpcInputStrAsync(uint npcId) => SendRawAsync(BuildNpcInputStr(npcId));
    public Task SendNpcClearDialogAsync(uint npcId) => SendRawAsync(BuildNpcClearDialog(npcId));
    public Task SendNpcCutinAsync(string imageName, byte cutinType = 2) => SendRawAsync(BuildNpcCutin(imageName, cutinType));
    public Task SendShopDealTypeAsync(uint npcId) => SendRawAsync(BuildShopDealType(npcId));
    public Task SendShopBuyListAsync(IReadOnlyList<RathenaShopBuyEntry> items) => SendRawAsync(BuildShopBuyList(items));
    public Task SendShopSellListAsync(IReadOnlyList<RathenaShopSellEntry> items) => SendRawAsync(BuildShopSellList(items));
    public Task SendShopBuyResultAsync(byte result = 0) => SendRawAsync(BuildShopBuyResult(result));
    public Task SendShopSellResultAsync(byte result = 0) => SendRawAsync(BuildShopSellResult(result));
    public Task SendStorageCountAsync(ushort used, ushort max) => SendRawAsync(BuildStorageCount(used, max));
    public Task SendStorageItemAddedAsync(ushort index, int amount, uint itemId, byte itemType, byte refine = 0, bool identified = true, bool damaged = false) =>
        SendRawAsync(BuildStorageItemAdded(index, amount, itemId, itemType, refine, identified, damaged));
    public Task SendStorageItemRemovedAsync(ushort index, uint amount) => SendRawAsync(BuildStorageItemRemoved(index, amount));
    public Task SendStorageClosedAsync() => SendRawAsync(BuildStorageClosed());

    // ---- PACKETVER 20200401 builders ----

    public static byte[] BuildSpawnUnit(uint aid, RathenaUnitKind kind, ushort job, int x, int y, int dir, string name,
        int speed = 200, int level = 1, int hp = 50, int maxHp = 50, bool isBoss = false)
    {
        byte[] nameBytes = Encoding.ASCII.GetBytes(name);
        int len = 83 + nameBytes.Length;
        byte[] p = Pkt.Make(len, 0x09FE);
        Pkt.W16(p, 2, (ushort)len);
        p[4] = (byte)kind;
        Pkt.W32(p, 5, aid);
        Pkt.W32(p, 9, aid);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(13), (short)speed);
        Pkt.W16(p, 23, job);
        Pkt.WritePos(p, 63, x, y, dir);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(68), (short)level);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(72), maxHp);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(76), hp);
        p[80] = (byte)(isBoss ? 1 : 0);
        Array.Copy(nameBytes, 0, p, 83, nameBytes.Length);
        return p;
    }

    public static byte[] BuildIdleUnit(uint aid, RathenaUnitKind kind, ushort job, int x, int y, int dir, string name,
        int speed = 200, int level = 1, int hp = 50, int maxHp = 50, bool isBoss = false, byte state = 0)
    {
        byte[] nameBytes = Encoding.ASCII.GetBytes(name);
        int len = 84 + nameBytes.Length;
        byte[] p = Pkt.Make(len, 0x09FF);
        Pkt.W16(p, 2, (ushort)len);
        p[4] = (byte)kind;
        Pkt.W32(p, 5, aid);
        Pkt.W32(p, 9, aid);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(13), (short)speed);
        Pkt.W16(p, 23, job);
        Pkt.WritePos(p, 63, x, y, dir);
        p[68] = state;
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(69), (short)level);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(73), maxHp);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(77), hp);
        p[81] = (byte)(isBoss ? 1 : 0);
        Array.Copy(nameBytes, 0, p, 84, nameBytes.Length);
        return p;
    }

    public static byte[] BuildWalkingUnit(uint aid, RathenaUnitKind kind, ushort job, int fromX, int fromY, int toX, int toY,
        string name, int speed = 200, int level = 1, int hp = 50, int maxHp = 50, bool isBoss = false)
    {
        byte[] nameBytes = Encoding.ASCII.GetBytes(name);
        int len = 90 + nameBytes.Length;
        byte[] p = Pkt.Make(len, 0x09FD);
        Pkt.W16(p, 2, (ushort)len);
        p[4] = (byte)kind;
        Pkt.W32(p, 5, aid);
        Pkt.W32(p, 9, aid);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(13), (short)speed);
        Pkt.W16(p, 23, job);
        WriteMoveData(p, 67, fromX, fromY, toX, toY);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(75), (short)level);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(79), maxHp);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(83), hp);
        p[87] = (byte)(isBoss ? 1 : 0);
        Array.Copy(nameBytes, 0, p, 90, nameBytes.Length);
        return p;
    }

    public static byte[] BuildPlayerMove(int fromX, int fromY, int toX, int toY, uint startTick = 1)
    {
        byte[] p = Pkt.Make(12, 0x0087);
        Pkt.W32(p, 2, startTick);
        WriteMoveData(p, 6, fromX, fromY, toX, toY);
        return p;
    }

    public static byte[] BuildUnitMove(uint aid, int fromX, int fromY, int toX, int toY, uint startTick = 1)
    {
        byte[] p = Pkt.Make(16, 0x0086);
        Pkt.W32(p, 2, aid);
        WriteMoveData(p, 6, fromX, fromY, toX, toY);
        Pkt.W32(p, 12, startTick);
        return p;
    }

    public static byte[] BuildStopMove(uint aid, int x, int y)
    {
        byte[] p = Pkt.Make(10, 0x0088);
        Pkt.W32(p, 2, aid);
        Pkt.W16(p, 6, (ushort)x);
        Pkt.W16(p, 8, (ushort)y);
        return p;
    }

    public static byte[] BuildUnitVanish(uint aid, byte vanishType = 0)
    {
        byte[] p = Pkt.Make(7, 0x0080);
        Pkt.W32(p, 2, aid);
        p[6] = vanishType;
        return p;
    }

    public static byte[] BuildWarp(string map, int x, int y)
    {
        byte[] p = Pkt.Make(22, 0x0091);
        string gat = map.EndsWith(".gat", StringComparison.OrdinalIgnoreCase) ? map : map + ".gat";
        Pkt.Str(p, 2, gat, 16);
        Pkt.W16(p, 18, (ushort)x);
        Pkt.W16(p, 20, (ushort)y);
        return p;
    }

    public static byte[] BuildCombatAction(uint srcId, uint targetId, int damage, byte actionType = 0, short div = 1, int damage2 = 0,
        int srcSpeed = 500, int dmgSpeed = 400, uint serverTick = 1000, bool isSpDamage = false)
    {
        byte[] p = Pkt.Make(34, 0x08C8);
        Pkt.W32(p, 2, srcId);
        Pkt.W32(p, 6, targetId);
        Pkt.W32(p, 10, serverTick);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(14), srcSpeed);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(18), dmgSpeed);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(22), damage);
        p[26] = (byte)(isSpDamage ? 1 : 0);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(27), div);
        p[29] = actionType;
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(30), damage2);
        return p;
    }

    /// <summary>ZC_NOTIFY_SKILL 0x01DE, 33 bytes: SKID, AID, targetID, startTime, attackMT, attackedMT, damage, level, count, action.</summary>
    public static byte[] BuildSkillDamage(ushort skillId, uint srcId, uint targetId, int damage, short level = 1, short count = 1,
        byte action = 6, int attackMt = 500, int attackedMt = 400)
    {
        byte[] p = Pkt.Make(33, 0x01DE);
        BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(2), skillId);
        Pkt.W32(p, 4, srcId);
        Pkt.W32(p, 8, targetId);
        Pkt.W32(p, 12, 1000);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(16), attackMt);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(20), attackedMt);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(24), damage);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(28), level);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(30), count);
        p[32] = action;
        return p;
    }

    public static byte[] BuildMonsterHp(uint aid, int hp, int maxHp)
    {
        byte[] p = Pkt.Make(14, 0x0977);
        Pkt.W32(p, 2, aid);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(6), hp);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(10), maxHp);
        return p;
    }

    public static byte[] BuildParChange(ushort varId, int value)
    {
        byte[] p = Pkt.Make(8, 0x00B0);
        Pkt.W16(p, 2, varId);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(4), value);
        return p;
    }

    public static byte[] BuildRestartAck(byte type = 0)
    {
        byte[] p = Pkt.Make(3, 0x00B3);
        p[2] = type;
        return p;
    }

    public static byte[] BuildResurrection(uint aid, short type = 1)
    {
        byte[] p = Pkt.Make(8, 0x0148);
        Pkt.W32(p, 2, aid);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(6), type);
        return p;
    }

    public static byte[] BuildAttackRangeFail(uint targetAid, short tx, short ty, short px, short py, short range = 1)
    {
        byte[] p = Pkt.Make(16, 0x0139);
        Pkt.W32(p, 2, targetAid);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(6), tx);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(8), ty);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(10), px);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(12), py);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(14), range);
        return p;
    }

    public static byte[] BuildAttackRange(short range)
    {
        byte[] p = Pkt.Make(4, 0x013A);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(2), range);
        return p;
    }

    public static byte[] BuildFullStatus(ushort statusPoints,
        byte str, byte neededStr, byte agi, byte neededAgi, byte vit, byte neededVit,
        byte @int, byte neededInt, byte dex, byte neededDex, byte luk, byte neededLuk,
        short atk1 = 10, short atk2 = 0, short matk1 = 10, short matk2 = 5,
        short def1 = 0, short def2 = 1, short mdef1 = 0, short mdef2 = 1,
        short hit = 10, short flee1 = 10, short flee2 = 1, short crit = 1, short aspd = 647)
    {
        byte[] p = Pkt.Make(44, 0x00BD);
        Pkt.W16(p, 2, statusPoints);
        p[4] = str; p[5] = neededStr;
        p[6] = agi; p[7] = neededAgi;
        p[8] = vit; p[9] = neededVit;
        p[10] = @int; p[11] = neededInt;
        p[12] = dex; p[13] = neededDex;
        p[14] = luk; p[15] = neededLuk;
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(16), atk1);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(18), atk2);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(20), matk1);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(22), matk2);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(24), def1);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(26), def2);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(28), mdef1);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(30), mdef2);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(32), hit);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(34), flee1);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(36), flee2);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(38), crit);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(40), aspd);
        return p;
    }

    public static byte[] BuildCoupleStatus(uint statusType, int baseValue, int bonusValue)
    {
        byte[] p = Pkt.Make(14, 0x0141);
        Pkt.W32(p, 2, statusType);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(6), baseValue);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(10), bonusValue);
        return p;
    }

    public static byte[] BuildStatusUpgradeCost(ushort statusId, byte neededPoints)
    {
        byte[] p = Pkt.Make(5, 0x00BE);
        Pkt.W16(p, 2, statusId);
        p[4] = neededPoints;
        return p;
    }

    public static byte[] BuildStatusChangeAck(ushort statusId, bool ok, byte value)
    {
        byte[] p = Pkt.Make(6, 0x00BC);
        Pkt.W16(p, 2, statusId);
        p[4] = (byte)(ok ? 1 : 0);
        p[5] = value;
        return p;
    }

    public static byte[] BuildLongParChange(ushort varId, int amount)
    {
        byte[] p = Pkt.Make(8, 0x00B1);
        Pkt.W16(p, 2, varId);
        BinaryPrimitives.WriteInt32LittleEndian(p.AsSpan(4), amount);
        return p;
    }

    public static byte[] BuildLongLongParChange(ushort varId, long amount)
    {
        byte[] p = Pkt.Make(12, 0x0ACB);
        Pkt.W16(p, 2, varId);
        Pkt.W64(p, 4, amount);
        return p;
    }

    public static byte[] BuildUnitEffect(uint aid, uint effectId)
    {
        byte[] p = Pkt.Make(10, 0x019B);
        Pkt.W32(p, 2, aid);
        Pkt.W32(p, 6, effectId);
        return p;
    }

    public static byte[] BuildChatReply(string text)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(text);
        byte[] p = Pkt.Make(4 + bytes.Length + 1, 0x008E);
        Pkt.W16(p, 2, (ushort)p.Length);
        bytes.CopyTo(p, 4);
        return p;
    }

    public static byte[] BuildColoredChatReply(string text, uint aid = 0, uint color = 0xFFFFFF)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(text);
        byte[] p = Pkt.Make(12 + bytes.Length + 1, 0x02C1);
        Pkt.W16(p, 2, (ushort)p.Length);
        Pkt.W32(p, 4, aid);
        Pkt.W32(p, 8, color);
        bytes.CopyTo(p, 12);
        return p;
    }

    public static byte[] BuildFloorItem(uint itemAid, uint itemId, short x, short y, short count = 1, ushort viewType = RathenaEvents.ItEtc,
        bool identified = true, byte subX = 6, byte subY = 6, bool showDropEffect = false, ushort dropEffectMode = 0)
    {
        byte[] p = Pkt.Make(24, 0x0ADD);
        Pkt.W32(p, 2, itemAid);
        Pkt.W32(p, 6, itemId);
        Pkt.W16(p, 10, viewType);
        p[12] = (byte)(identified ? 1 : 0);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(13), x);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(15), y);
        p[17] = subX;
        p[18] = subY;
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(19), count);
        p[21] = (byte)(showDropEffect ? 1 : 0);
        Pkt.W16(p, 22, dropEffectMode);
        return p;
    }

    public static byte[] BuildFloorItemDisappear(uint itemAid)
    {
        byte[] p = Pkt.Make(6, 0x00A1);
        Pkt.W32(p, 2, itemAid);
        return p;
    }

    public static byte[] BuildInventoryStart(byte invType = RathenaEvents.InvTypeInventory, string name = "")
    {
        byte[] nameBytes = Encoding.ASCII.GetBytes(name);
        byte[] p = Pkt.Make(5 + nameBytes.Length, 0x0B08);
        Pkt.W16(p, 2, (ushort)p.Length);
        p[4] = invType;
        nameBytes.CopyTo(p, 5);
        return p;
    }

    public static byte[] BuildInventoryNormalList(byte invType, IReadOnlyList<RathenaNormalItem> items)
    {
        const int Stride = 34;
        byte[] p = Pkt.Make(5 + items.Count * Stride, 0x0B09);
        Pkt.W16(p, 2, (ushort)p.Length);
        p[4] = invType;
        for (int i = 0; i < items.Count; i++)
        {
            int o = 5 + i * Stride;
            var item = items[i];
            Pkt.W16(p, o, item.Index);
            Pkt.W32(p, o + 2, item.ItemId);
            p[o + 6] = item.ItemType;
            BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(o + 7), item.Count);
            Pkt.W32(p, o + 9, item.WearState);
            p[o + 33] = (byte)(item.Identified ? 1 : 0);
        }
        return p;
    }

    public static byte[] BuildInventoryEquipList(byte invType, IReadOnlyList<RathenaEquipItem> items)
    {
        const int Stride = 67;
        byte[] p = Pkt.Make(5 + items.Count * Stride, 0x0B0A);
        Pkt.W16(p, 2, (ushort)p.Length);
        p[4] = invType;
        for (int i = 0; i < items.Count; i++)
        {
            int o = 5 + i * Stride;
            var item = items[i];
            Pkt.W16(p, o, item.Index);
            Pkt.W32(p, o + 2, item.ItemId);
            p[o + 6] = item.ItemType;
            Pkt.W32(p, o + 7, item.Location);
            Pkt.W32(p, o + 11, item.WearState);
            p[o + 15] = item.Refine;
            p[o + 66] = (byte)((item.Identified ? 1 : 0) | (item.Damaged ? 2 : 0));
        }
        return p;
    }

    public static byte[] BuildInventoryEnd(byte invType = RathenaEvents.InvTypeInventory, byte flag = 0)
    {
        byte[] p = Pkt.Make(4, 0x0B0B);
        p[2] = invType;
        p[3] = flag;
        return p;
    }

    public static byte[] BuildItemPickupAck(ushort index, ushort count, uint itemId, byte itemType, uint location = 0, byte refine = 0,
        byte result = 0, bool identified = true, bool damaged = false)
    {
        byte[] p = Pkt.Make(69, 0x0A37);
        Pkt.W16(p, 2, index);
        Pkt.W16(p, 4, count);
        Pkt.W32(p, 6, itemId);
        p[10] = (byte)(identified ? 1 : 0);
        p[11] = (byte)(damaged ? 1 : 0);
        p[12] = refine;
        Pkt.W32(p, 29, location);
        p[33] = itemType;
        p[34] = result;
        return p;
    }

    public static byte[] BuildItemDelete(short deleteType, ushort index, short count)
    {
        byte[] p = Pkt.Make(8, 0x07FA);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(2), deleteType);
        Pkt.W16(p, 4, index);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(6), count);
        return p;
    }

    public static byte[] BuildItemThrowAck(ushort index, short count)
    {
        byte[] p = Pkt.Make(6, 0x00AF);
        Pkt.W16(p, 2, index);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(4), count);
        return p;
    }

    public static byte[] BuildUseItemAck(ushort index, uint itemId, uint aid, short remainingCount, bool ok = true)
    {
        byte[] p = Pkt.Make(15, 0x01C8);
        Pkt.W16(p, 2, index);
        Pkt.W32(p, 4, itemId);
        Pkt.W32(p, 8, aid);
        BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(12), remainingCount);
        p[14] = (byte)(ok ? 1 : 0);
        return p;
    }

    public static byte[] BuildNpcSay(uint npcId, string text)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(text);
        byte[] p = Pkt.Make(8 + bytes.Length + 1, 0x00B4);
        Pkt.W16(p, 2, (ushort)p.Length);
        Pkt.W32(p, 4, npcId);
        bytes.CopyTo(p, 8);
        return p;
    }

    public static byte[] BuildNpcWaitNext(uint npcId) => BuildNpcIdFrame(0x00B5, npcId);
    public static byte[] BuildNpcClosePrompt(uint npcId) => BuildNpcIdFrame(0x00B6, npcId);

    public static byte[] BuildNpcMenuList(uint npcId, string rawMenu)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(rawMenu);
        byte[] p = Pkt.Make(8 + bytes.Length + 1, 0x00B7);
        Pkt.W16(p, 2, (ushort)p.Length);
        Pkt.W32(p, 4, npcId);
        bytes.CopyTo(p, 8);
        return p;
    }

    public static byte[] BuildNpcInputInt(uint npcId) => BuildNpcIdFrame(0x0142, npcId);
    public static byte[] BuildNpcInputStr(uint npcId) => BuildNpcIdFrame(0x01D4, npcId);
    public static byte[] BuildNpcClearDialog(uint npcId) => BuildNpcIdFrame(0x08D6, npcId);

    public static byte[] BuildNpcCutin(string imageName, byte cutinType = 2)
    {
        byte[] p = Pkt.Make(67, 0x01B3);
        byte[] bytes = Encoding.Latin1.GetBytes(imageName);
        Array.Copy(bytes, 0, p, 2, Math.Min(bytes.Length, 64));
        p[66] = cutinType;
        return p;
    }

    public static byte[] BuildShopDealType(uint npcId) => BuildNpcIdFrame(0x00C4, npcId);

    public static byte[] BuildShopBuyList(IReadOnlyList<RathenaShopBuyEntry> items)
    {
        byte[] p = Pkt.Make(4 + items.Count * 13, 0x00C6);
        Pkt.W16(p, 2, (ushort)p.Length);
        for (int i = 0; i < items.Count; i++)
        {
            int o = 4 + i * 13;
            Pkt.W32(p, o, items[i].Price);
            Pkt.W32(p, o + 4, items[i].DiscountPrice);
            p[o + 8] = items[i].ItemType;
            Pkt.W32(p, o + 9, items[i].ItemId);
        }
        return p;
    }

    public static byte[] BuildShopSellList(IReadOnlyList<RathenaShopSellEntry> items)
    {
        byte[] p = Pkt.Make(4 + items.Count * 10, 0x00C7);
        Pkt.W16(p, 2, (ushort)p.Length);
        for (int i = 0; i < items.Count; i++)
        {
            int o = 4 + i * 10;
            Pkt.W16(p, o, items[i].Index);
            Pkt.W32(p, o + 2, items[i].Price);
            Pkt.W32(p, o + 6, items[i].OverchargePrice);
        }
        return p;
    }

    public static byte[] BuildShopBuyResult(byte result = 0)
    {
        byte[] p = Pkt.Make(3, 0x00CA);
        p[2] = result;
        return p;
    }

    public static byte[] BuildShopSellResult(byte result = 0)
    {
        byte[] p = Pkt.Make(3, 0x00CB);
        p[2] = result;
        return p;
    }

    public static byte[] BuildStorageCount(ushort used, ushort max)
    {
        byte[] p = Pkt.Make(6, 0x00F2);
        Pkt.W16(p, 2, used);
        Pkt.W16(p, 4, max);
        return p;
    }

    public static byte[] BuildStorageItemAdded(ushort index, int amount, uint itemId, byte itemType, byte refine = 0,
        bool identified = true, bool damaged = false)
    {
        byte[] p = Pkt.Make(57, 0x0A0A);
        Pkt.W16(p, 2, index);
        Pkt.W32(p, 4, unchecked((uint)amount));
        Pkt.W32(p, 8, itemId);
        p[12] = itemType;
        p[13] = (byte)(identified ? 1 : 0);
        p[14] = (byte)(damaged ? 1 : 0);
        p[15] = refine;
        return p;
    }

    public static byte[] BuildStorageItemRemoved(ushort index, uint amount)
    {
        byte[] p = Pkt.Make(8, 0x00F6);
        Pkt.W16(p, 2, index);
        Pkt.W32(p, 4, amount);
        return p;
    }

    public static byte[] BuildStorageClosed() => Pkt.Make(2, 0x00F8);

    private static byte[] BuildNpcIdFrame(ushort opcode, uint npcId)
    {
        byte[] p = Pkt.Make(6, opcode);
        Pkt.W32(p, 2, npcId);
        return p;
    }

    public static void WriteMoveData(byte[] b, int o, int fx, int fy, int tx, int ty)
    {
        b[o] = (byte)(fx >> 2);
        b[o + 1] = (byte)(((fx & 0x03) << 6) | ((fy >> 4) & 0x3F));
        b[o + 2] = (byte)(((fy & 0x0F) << 4) | ((tx >> 6) & 0x0F));
        b[o + 3] = (byte)(((tx & 0x3F) << 2) | ((ty >> 8) & 0x03));
        b[o + 4] = (byte)(ty & 0xFF);
        b[o + 5] = 0x88;
    }

    // ---- server accept loops ----

    private async Task RunLoginAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                using var client = await _loginListener.AcceptTcpClientAsync(_cts.Token);
                using var stream = client.GetStream();
                byte[] req = await ReadExactAsync(stream, 55, _cts.Token);
                string user = Pkt.Str(req, 6, 24);
                string pass = Pkt.Str(req, 30, 24);
                if (!CredentialsPredicate(user, pass))
                {
                    await stream.WriteAsync(Pkt.Make(26, 0x083E), _cts.Token);
                    continue;
                }
                byte[] ok = Pkt.Make(224, 0x0AC4);
                Pkt.W16(ok, 2, (ushort)ok.Length);
                Pkt.W32(ok, 4, 111); // loginId1
                Pkt.W32(ok, 8, AccountId);
                Pkt.W32(ok, 12, 222); // loginId2
                ok[46] = 1; // sex
                Pkt.W16(ok, 68, (ushort)CharPort);
                await stream.WriteAsync(ok, _cts.Token);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or IOException or ObjectDisposedException) { }
    }

    private async Task RunCharAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                using var client = await _charListener.AcceptTcpClientAsync(_cts.Token);
                using var stream = client.GetStream();
                await ReadExactAsync(stream, 17, _cts.Token); // 0x0065 CH_ENTER
                byte[] aidRaw = new byte[4];
                Pkt.W32(aidRaw, 0, AccountId);
                await stream.WriteAsync(aidRaw, _cts.Token);

                byte[] pin = Pkt.Make(12, 0x08B9);
                Pkt.W32(pin, 6, AccountId);
                Pkt.W16(pin, 10, 0); // PIN ok
                await stream.WriteAsync(pin, _cts.Token);

                await stream.WriteAsync(Pkt.Make(6, 0x09A0), _cts.Token);
                await ReadExactAsync(stream, 2, _cts.Token); // 0x09A1 CH_CHARLIST_REQ

                byte[] page = Pkt.Make(4 + 155, 0x099D);
                Pkt.W16(page, 2, (ushort)page.Length);
                Pkt.W32(page, 4, CharId);
                BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(4 + 12), CharMoney);
                BinaryPrimitives.WriteInt32LittleEndian(page.AsSpan(4 + 24), CharJobLevel);
                Pkt.W16(page, 4 + 64, 0); // Novice
                Pkt.W16(page, 4 + 72, (ushort)CharBaseLevel);
                Pkt.Str(page, 4 + 88, CharName, 24);
                page[4 + 118] = 0; // slot 0
                await stream.WriteAsync(page, _cts.Token);

                byte[] endPage = Pkt.Make(4, 0x099D);
                Pkt.W16(endPage, 2, 4);
                await stream.WriteAsync(endPage, _cts.Token);

                await ReadExactAsync(stream, 3, _cts.Token); // 0x0066 CH_SELECT_CHAR
                byte[] zone = Pkt.Make(156, 0x0AC5);
                Pkt.W32(zone, 2, CharId);
                Pkt.Str(zone, 6, StartMap, 16);
                Pkt.W16(zone, 26, (ushort)MapPort);
                await stream.WriteAsync(zone, _cts.Token);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or IOException or ObjectDisposedException) { }
    }

    private async Task RunMapAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var client = await _mapListener.AcceptTcpClientAsync(_cts.Token);
                var stream = client.GetStream();
                _activeMapClient = client;
                _activeMapStream = stream;

                await ReadExactAsync(stream, 19, _cts.Token); // 0x0436 CZ_ENTER2
                byte[] enter = Pkt.Make(14, 0x0A18);
                Pkt.WritePos(enter, 6, StartX, StartY, 0);
                await SendRawAsync(enter);

                await ReadExactAsync(stream, 2, _cts.Token); // 0x007D LoadEndAck
                _loadEndAcks.Writer.TryWrite(true);
                if (OnLoadEndAck is { } hook) await hook(this);
                MapEntered.TrySetResult(true);

                await ReadMapClientPacketsAsync(stream);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or IOException or ObjectDisposedException) { }
    }

    private async Task ReadMapClientPacketsAsync(NetworkStream stream)
    {
        while (!_cts.IsCancellationRequested)
        {
            byte[] header = await ReadExactAsync(stream, 2, _cts.Token);
            ushort id = BinaryPrimitives.ReadUInt16LittleEndian(header);
            switch (id)
            {
                case 0x035F: // CZ_REQUEST_MOVE2 (5B total: 2 id + 3 PosDir)
                    byte[] pos = await ReadExactAsync(stream, 3, _cts.Token);
                    var (x, y, _) = Pkt.PosDir(pos, 0);
                    _walks.Writer.TryWrite((x, y));
                    break;
                case 0x0360: // CZ_REQUEST_TIME2 (6B total)
                    await ReadExactAsync(stream, 4, _cts.Token);
                    break;
                case 0x0368: // CZ_REQNAME2 (6B total)
                    byte[] req = await ReadExactAsync(stream, 4, _cts.Token);
                    _nameRequests.Writer.TryWrite(BinaryPrimitives.ReadUInt32LittleEndian(req));
                    break;
                case 0x007D: // LoadEndAck (2B total)
                    _loadEndAcks.Writer.TryWrite(true);
                    break;
                case 0x0437: // CZ_REQUEST_ACT2 (7B total: 2 id + 4 targetAid + 1 action)
                    byte[] act = await ReadExactAsync(stream, 5, _cts.Token);
                    _attacks.Writer.TryWrite((BinaryPrimitives.ReadUInt32LittleEndian(act.AsSpan(0, 4)), act[4]));
                    break;
                case 0x0362: // CZ_ITEM_PICKUP2 (6B total: 2 id + 4 itemAid)
                    byte[] pick = await ReadExactAsync(stream, 4, _cts.Token);
                    _pickups.Writer.TryWrite(BinaryPrimitives.ReadUInt32LittleEndian(pick));
                    break;
                case 0x0439: // CZ_USE_ITEM2 (8B total: 2 id + 2 index + 4 aid)
                    byte[] use = await ReadExactAsync(stream, 6, _cts.Token);
                    _itemUses.Writer.TryWrite((BinaryPrimitives.ReadUInt16LittleEndian(use.AsSpan(0, 2)),
                        BinaryPrimitives.ReadUInt32LittleEndian(use.AsSpan(2, 4))));
                    break;
                case 0x00B2: // CZ_RESTART (3B total: 2 id + 1 type)
                    byte[] rst = await ReadExactAsync(stream, 1, _cts.Token);
                    _restarts.Writer.TryWrite(rst[0]);
                    break;
                case 0x00BB: // CZ_STATUS_CHANGE (5B total: 2 id + 2 statusType + 1 amount)
                    byte[] st = await ReadExactAsync(stream, 3, _cts.Token);
                    _statusUps.Writer.TryWrite((BinaryPrimitives.ReadUInt16LittleEndian(st.AsSpan(0, 2)), st[2]));
                    break;
                case 0x00F3: // CZ_REQUEST_CHAT (variable: 2 id + 2 len + NUL-terminated Latin1 text)
                    byte[] lenBytes = await ReadExactAsync(stream, 2, _cts.Token);
                    ushort totalLen = BinaryPrimitives.ReadUInt16LittleEndian(lenBytes);
                    byte[] chatPayload = totalLen > 4 ? await ReadExactAsync(stream, totalLen - 4, _cts.Token) : [];
                    int nul = Array.IndexOf(chatPayload, (byte)0);
                    string line = Encoding.Latin1.GetString(chatPayload, 0, nul < 0 ? chatPayload.Length : nul);
                    _chats.Writer.TryWrite(line);
                    break;
                case 0x0090: // CZ_CONTACTNPC (7B total: 2 id + 4 npcAid + 1 type)
                    byte[] npcClick = await ReadExactAsync(stream, 5, _cts.Token);
                    _npcContacts.Writer.TryWrite((BinaryPrimitives.ReadUInt32LittleEndian(npcClick.AsSpan(0, 4)), npcClick[4]));
                    break;
                case 0x00B9: // CZ_REQ_NEXT_SCRIPT (6B total: 2 id + 4 npcId)
                    byte[] npcNext = await ReadExactAsync(stream, 4, _cts.Token);
                    _npcNexts.Writer.TryWrite(BinaryPrimitives.ReadUInt32LittleEndian(npcNext));
                    break;
                case 0x0146: // CZ_CLOSE_DIALOG (6B total: 2 id + 4 npcId)
                    byte[] npcClose = await ReadExactAsync(stream, 4, _cts.Token);
                    _npcCloses.Writer.TryWrite(BinaryPrimitives.ReadUInt32LittleEndian(npcClose));
                    break;
                case 0x00B8: // CZ_CHOOSE_MENU (7B total: 2 id + 4 npcId + 1 choice)
                    byte[] npcMenu = await ReadExactAsync(stream, 5, _cts.Token);
                    _npcMenus.Writer.TryWrite((BinaryPrimitives.ReadUInt32LittleEndian(npcMenu.AsSpan(0, 4)), npcMenu[4]));
                    break;
                case 0x0143: // CZ_INPUT_EDITDLG (10B total: 2 id + 4 npcId + 4 int32 value)
                    byte[] npcInt = await ReadExactAsync(stream, 8, _cts.Token);
                    _npcInputInts.Writer.TryWrite((BinaryPrimitives.ReadUInt32LittleEndian(npcInt.AsSpan(0, 4)),
                        BinaryPrimitives.ReadInt32LittleEndian(npcInt.AsSpan(4, 4))));
                    break;
                case 0x01D5: // CZ_INPUT_EDITDLGSTR (varlen: 2 id + 2 len + 4 npcId + Latin1 text)
                    byte[] strLenBytes = await ReadExactAsync(stream, 2, _cts.Token);
                    ushort strTotalLen = BinaryPrimitives.ReadUInt16LittleEndian(strLenBytes);
                    byte[] strPayload = strTotalLen > 4 ? await ReadExactAsync(stream, strTotalLen - 4, _cts.Token) : [];
                    uint strNpcId = BinaryPrimitives.ReadUInt32LittleEndian(strPayload.AsSpan(0, 4));
                    int strNul = Array.IndexOf(strPayload, (byte)0, 4);
                    string strVal = Encoding.Latin1.GetString(strPayload, 4, (strNul < 0 ? strPayload.Length : strNul) - 4);
                    _npcInputStrs.Writer.TryWrite((strNpcId, strVal));
                    break;
                case 0x00C5: // CZ_ACK_SELECT_DEALTYPE (7B total: 2 id + 4 npcId + 1 dealType)
                    byte[] deal = await ReadExactAsync(stream, 5, _cts.Token);
                    _shopDeals.Writer.TryWrite((BinaryPrimitives.ReadUInt32LittleEndian(deal.AsSpan(0, 4)), deal[4]));
                    break;
                case 0x00C8: // CZ_PC_PURCHASE_ITEMLIST (varlen: 2 id + 2 len + {amount u16, itemId u32}[6])
                    byte[] buyLenBytes = await ReadExactAsync(stream, 2, _cts.Token);
                    ushort buyTotalLen = BinaryPrimitives.ReadUInt16LittleEndian(buyLenBytes);
                    byte[] buyPayload = buyTotalLen > 4 ? await ReadExactAsync(stream, buyTotalLen - 4, _cts.Token) : [];
                    var buys = new List<(uint ItemId, ushort Amount)>();
                    for (int o = 0; o + 6 <= buyPayload.Length; o += 6)
                        buys.Add((BinaryPrimitives.ReadUInt32LittleEndian(buyPayload.AsSpan(o + 2, 4)),
                            BinaryPrimitives.ReadUInt16LittleEndian(buyPayload.AsSpan(o, 2))));
                    _shopBuys.Writer.TryWrite(buys);
                    break;
                case 0x00C9: // CZ_PC_SELL_ITEMLIST (varlen: 2 id + 2 len + {index u16, amount u16}[4])
                    byte[] sellLenBytes = await ReadExactAsync(stream, 2, _cts.Token);
                    ushort sellTotalLen = BinaryPrimitives.ReadUInt16LittleEndian(sellLenBytes);
                    byte[] sellPayload = sellTotalLen > 4 ? await ReadExactAsync(stream, sellTotalLen - 4, _cts.Token) : [];
                    var sells = new List<(ushort Index, ushort Amount)>();
                    for (int o = 0; o + 4 <= sellPayload.Length; o += 4)
                        sells.Add((BinaryPrimitives.ReadUInt16LittleEndian(sellPayload.AsSpan(o, 2)),
                            BinaryPrimitives.ReadUInt16LittleEndian(sellPayload.AsSpan(o + 2, 2))));
                    _shopSells.Writer.TryWrite(sells);
                    break;
                case RathenaPlayer.StorageDepositOpcode: // 0x0364 (8B total: 2 id + 2 bagIndex + 4 amount)
                    byte[] dep = await ReadExactAsync(stream, 6, _cts.Token);
                    _storageDeposits.Writer.TryWrite((BinaryPrimitives.ReadUInt16LittleEndian(dep.AsSpan(0, 2)),
                        BinaryPrimitives.ReadInt32LittleEndian(dep.AsSpan(2, 4))));
                    break;
                case RathenaPlayer.StorageWithdrawOpcode: // 0x0365 (8B total: 2 id + 2 storeIndex + 4 amount)
                    byte[] wdr = await ReadExactAsync(stream, 6, _cts.Token);
                    _storageWithdraws.Writer.TryWrite((BinaryPrimitives.ReadUInt16LittleEndian(wdr.AsSpan(0, 2)),
                        BinaryPrimitives.ReadInt32LittleEndian(wdr.AsSpan(2, 4))));
                    break;
                case RathenaPlayer.StorageCloseOpcode: // 0x0193 (2B total)
                    _storageCloses.Writer.TryWrite(true);
                    break;
                default:
                    throw new InvalidDataException(string.Format(CultureInfo.InvariantCulture, "Unexpected client packet 0x{0:X4}", id));
            }
        }
    }

    private static async Task<byte[]> ReadExactAsync(Stream stream, int count, CancellationToken ct)
    {
        byte[] buf = new byte[count];
        int offset = 0;
        while (offset < count)
        {
            int n = await stream.ReadAsync(buf.AsMemory(offset, count - offset), ct);
            if (n == 0) throw new EndOfStreamException();
            offset += n;
        }
        return buf;
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        DropMapConnection();
        _loginListener.Stop();
        _charListener.Stop();
        _mapListener.Stop();
        try { await Task.WhenAll(_loginLoop, _charLoop, _mapLoop); } catch (Exception) { }
        _mapSendLock.Dispose();
        _cts.Dispose();
    }
}
