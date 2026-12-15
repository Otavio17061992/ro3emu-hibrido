using Microsoft.Extensions.Options;
using Romsg;
using Ro3Emu.Server.Data;
using Ro3Emu.Server.Game;
using Ro3Emu.Server.Maps;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// Hybrid items on the game loop: rAthena owns the floor drops, the inventory, the worn gear, zeny and weight; RO3 only
/// shows them. Floor items (packet_dropflooritem 0x0ADD, ZC_ITEM_DISAPPEAR 0x00A1) are drawn per session as RO3 pickup
/// boxes (31037, EntityType 2) and a 32700 on one becomes CZ_ITEM_PICKUP2 0x0362. The inventory lists (0x0B08..0x0B0B)
/// and their changes (0x0A37, 0x07FA, 0x00AF, 0x01C8) fill a per-account cache that 5009 and 5007 read through
/// <see cref="IHybridInventory.ItemsOf"/>; using an item (31323, 31337) becomes CZ_USE_ITEM2 0x0439. Nothing is written
/// to RO3's SQLite items or roles.
/// </summary>
public sealed partial class HybridInventory(
    RathenaLink link, HybridItemMap itemMap, CharacterService character, GameData data, WorldData worldData, TimeProvider clock,
    IOptions<ServerOptions> options, ILogger<HybridInventory> log) : IHybridInventory, Game.Messaging.INpcInteractionHandler
{
    /// <summary>Diagnostic trace of drops and pickups, in the combat bridge's file while the link is on (below 2 MB). Not game rules.</summary>
    private readonly string? _tracePath = link.Enabled ? Path.Combine(options.Value.DataDir, "rathena", "hybrid-timing.log") : null;

    private void Trace(string? account, string text)
    {
        if (_tracePath == null) return;
        try
        {
            var file = new FileInfo(_tracePath);
            if (file.Exists && file.Length > 2 * 1024 * 1024) file.Delete();
            File.AppendAllText(_tracePath, $"{DateTime.Now:HH:mm:ss.fff} {account ?? "-"} {text}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Metres one rAthena sub-cell step (subX/subY are 3, 6, 9 or 12: map.cpp map_addflooritem rnd_value(1, 4) * 3)
    /// moves a drop off its cell's centre, so drops on one cell stand apart. (inferred)</summary>
    private const float SubCellMetres = 0.1f;

    private sealed class Slot
    {
        public ushort Index;
        public uint ItemId;
        public byte Type;
        public int Count;
        public uint Location, WearState;
        public byte Refine;
        public bool Equip;
    }

    private sealed class FloorDrop
    {
        public uint Aid;
        public uint ItemId;
        public int Count, Ro1X, Ro1Y;
        public long Scene, BornTimeMs;
        public float X, Y, Z;
        public string Name = "";
    }

    private sealed class AccountInventory
    {
        public Dictionary<ushort, Slot> Slots = [];
        public Dictionary<ushort, Slot>? Staging;
        public bool Loaded;
        public long? Zeny;
        public int Weight, MaxWeight, WeightBand;
        public readonly Dictionary<uint, FloorDrop> Drops = [];
    }

    /// <summary>What one tick's item events changed, published once by <see cref="PublishAsync"/>.</summary>
    public sealed class InventoryChange
    {
        public bool Items, Equip, ForceItemsResync;
        public List<(int Entry, int Count)> Pickups { get; } = [];
        public List<EquipItemOprResp> EquipReplies { get; } = [];
        public string? Notice;

        public bool Any => Items || Equip || Pickups.Count > 0 || EquipReplies.Count > 0 || Notice != null;
    }

    private readonly Dictionary<string, AccountInventory> _states = new(StringComparer.OrdinalIgnoreCase);

    private long NowMs => clock.GetUtcNow().ToUnixTimeMilliseconds();

    private AccountInventory State(string account)
    {
        if (!_states.TryGetValue(account, out var st)) _states[account] = st = new AccountInventory();
        return st;
    }

    public bool OwnsInventory(GameSession s) => s.Account is { } acc && link.Player(acc) != null;

    public void Clear(string account)
    {
        _states.Remove(account);
        _pendingEquips.Remove(account);
    }

    /// <summary>A drop of <paramref name="scene"/> may be sent now: the session stands on it, loaded, and takes messages.</summary>
    private static bool Live(GameSession s, long scene) => scene == s.SceneEntry && !s.SceneLoading && s.ReceivesMessages;

    // ---- floor items ----

    /// <summary>0x0ADD: the drop stands on the ground of the scene its map is calibrated to, under RO3's own floor height.</summary>
    public void ApplyFloorItemEntered(GameSession s, string account, FloorItemEnteredEvent ev, HybridTickBatch batch)
    {
        if (link.ToRo3(ev.Map, ev.X, ev.Y) is not { } at) return;
        var world = worldData.Map(at.Scene);
        float x = at.X + (ev.SubX - 6) * SubCellMetres, z = at.Z + (ev.SubY - 6) * SubCellMetres;
        float y = world?.Nav?.WalkHeight(x, z, world.Born?.Y ?? 0f) ?? world?.Born?.Y ?? 0f;
        int entry = itemMap.Resolve((int)ev.ItemId, (byte)ev.ViewType, data);
        var drops = State(account).Drops;
        bool known = drops.TryGetValue(ev.ItemAid, out var old) && old.Scene == at.Scene;
        var drop = new FloorDrop
        {
            Aid = ev.ItemAid, ItemId = ev.ItemId, Count = Math.Max(1, (int)ev.Count), Ro1X = ev.X, Ro1Y = ev.Y, Scene = at.Scene,
            BornTimeMs = NowMs, X = x, Y = y, Z = z, Name = DropLabel(entry, ev.Count),
        };
        drops[ev.ItemAid] = drop;
        Trace(account, $"0x0ADD drop {ev.ItemAid} item {ev.ItemId}x{ev.Count} at {ev.Map} {ev.X},{ev.Y} -> scene {at.Scene} entry {entry} live={Live(s, drop.Scene)}");
        if (!Live(s, drop.Scene)) return;
        if (known) batch.Leaves.Add((ulong)HybridUid.FromFloorItem(ev.ItemAid)); // seen again (re-entered sight): drawn anew
        batch.Enters.Add(DropEntity(drop));
    }

    /// <summary>0x00A1: picked up by anyone, expired, or out of sight.</summary>
    public void ApplyFloorItemVanished(GameSession s, string account, FloorItemVanishedEvent ev, HybridTickBatch batch)
    {
        if (!_states.TryGetValue(account, out var st) || !st.Drops.Remove(ev.ItemAid, out var drop)) return;
        Trace(account, $"0x00A1 drop {ev.ItemAid} gone");
        if (Live(s, drop.Scene)) batch.Leaves.Add((ulong)HybridUid.FromFloorItem(ev.ItemAid));
    }

    /// <summary>The RO3 item's name, with the stack after it: rAthena names nothing on the ground. (inferred)</summary>
    private string DropLabel(int entry, short count)
    {
        string name = data.ItemName(entry);
        return count > 1 ? $"{name} x{count}" : name;
    }

    /// <summary>A pickup box as FactionWorldService draws its world drops: an NPC (EntityType 2) of the drop template.</summary>
    private EntityBase DropEntity(FloorDrop d) => new()
    {
        Uuid = (ulong)HybridUid.FromFloorItem(d.Aid), EntityTemplateID = (ulong)itemMap.DropNpcTemplateId, EntityType = 2,
        Name = d.Name, State = EntityState.Alive, NotifyType = EntityBase.Types.NotifyType.All, BornTimeMs = d.BornTimeMs,
        MovementInfo = new MovementInfo
        {
            Pos = new Vec3 { X = d.X, Y = d.Y, Z = d.Z }, ServerTime = NowMs, MoveType = MovementType.MoveTypeNone,
        },
    };

    /// <summary>Every drop of the session's scene in one 31037 (Scene.Loaded and Scene.Resync).</summary>
    public async Task FlushDropsAsync(GameSession s)
    {
        if (s.Account is not { } account || !_states.TryGetValue(account, out var st) || !s.ReceivesMessages) return;
        var view = new AoIViewChangeData();
        foreach (var d in st.Drops.Values)
            if (d.Scene == s.SceneEntry) view.Bases.Add(DropEntity(d));
        if (view.Bases.Count > 0) await s.SendGameAsync(GameAoiSink.SyncAoiView, view);
    }

    /// <summary>Forgets every drop of the account; the ones the client shows leave in the batch (a warp, a lost link).</summary>
    public void ForgetDrops(GameSession s, HybridTickBatch batch)
    {
        if (s.Account is not { } account || !_states.TryGetValue(account, out var st)) return;
        foreach (var d in st.Drops.Values)
            if (Live(s, d.Scene)) batch.Leaves.Add((ulong)HybridUid.FromFloorItem(d.Aid));
        st.Drops.Clear();
    }

    /// <summary>Forgets the account's drops of one scene, keeping those already buffered for another (a warp's destination).</summary>
    public void ClearSceneDrops(string account, long scene)
    {
        if (!_states.TryGetValue(account, out var st)) return;
        foreach (var aid in st.Drops.Where(d => d.Value.Scene == scene).Select(d => d.Key).ToList()) st.Drops.Remove(aid);
    }

    int Game.Messaging.INpcInteractionHandler.Order => -100;

    /// <summary>
    /// 32700 on a mirrored drop: rAthena picks it up (CZ_ITEM_PICKUP2 0x0362, walking there first) and answers 0x0A37 and
    /// 0x00A1, which take it off the ground and into the bag. The reply carries no wait: the box has no exec action.
    /// </summary>
    public async Task<bool> TryInteractAsync(GameSession session, NpcInteractionReq request)
    {
        if (!link.Enabled) return false;
        if (!HybridUid.IsFloorItem(request.NpcUid))
        {
            Trace(session.Account, $"32700 npc={request.NpcUid} interaction={request.InteractionId}: not a floor item");
            return false;
        }
        int result = PickUp(session, request.NpcUid) ? 0 : ErrorCodes.NpcMissing;
        Trace(session.Account, $"32700 drop {HybridUid.ToItemAid(request.NpcUid)} interaction={request.InteractionId} result={result}");
        await session.SendGameAsync(SceneService.NpcInteraction, new NpcInteractionRsp { Result = result, Req = request });
        return true;
    }

    /// <summary>31029 on a mirrored drop (a click that selects it): picked up as RO1 does on a click. (inferred)</summary>
    public bool PickUp(GameSession s, long uid)
    {
        if (s.Account is not { } account || s.Dead || s.SceneLoading || link.Player(account) is not { } player) return false;
        if (!_states.TryGetValue(account, out var st) || !st.Drops.TryGetValue(HybridUid.ToItemAid(uid), out var drop)
            || drop.Scene != s.SceneEntry)
        {
            Trace(account, $"pickup {HybridUid.ToItemAid(uid)}: unknown drop (known {_states.GetValueOrDefault(account)?.Drops.Count ?? 0}, scene {s.SceneEntry})");
            return false;
        }
        Trace(account, $"pickup {drop.Aid} item {drop.ItemId}: me {player.Character.X},{player.Character.Y} drop {drop.Ro1X},{drop.Ro1Y}");
        player.PickUpItem(drop.Aid, drop.Ro1X, drop.Ro1Y);
        LogPickup(log, s.Role?.Name, drop.ItemId, drop.Aid);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Hybrid: {Name} picks up rAthena item {ItemId} (floor {ItemAid})")]
    private static partial void LogPickup(ILogger log, string? name, uint itemId, uint itemAid);
}
