using Ro3Emu.Server.Game;
using Ro3Emu.Server.Maps;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// Hybrid, rAthena side to RO3 side, on the game loop: every tick drains what each player's rAthena reader queued.
/// Units around the player go to <see cref="HybridWorldMirror"/>; when rAthena moves the character (a portal walked
/// into, @warp, a Kafra or NPC warp) the RO3 player goes to the same map and cell. The RO3 to rAthena half is
/// <see cref="RathenaLink.Ro3Walked"/> from RoleSessionService.WalkAsync. Nothing is subscribed when the link is off.
/// </summary>
public sealed partial class HybridSync(
    RathenaLink link, HybridBridges bridges, GameLoop loop,
    SessionRegistry sessions, SceneService scene,
    WorldData worldData, FunctionService functions, CombatService combatService, CharacterService characterService, ChatService chat,
    ILogger<HybridSync> log) : IStartupInitializer, IGameTicker
{
    /// <summary>Events drained per session and tick (20 Hz): a burst of rAthena packets cannot stall the loop.</summary>
    public const int MaxEventsPerTick = 256;

    /// <summary>Same-map warps that came while the client was loading that map, applied on Scene.Loaded.</summary>
    private readonly Dictionary<string, RathenaChar> _pendingWarps = new(StringComparer.OrdinalIgnoreCase);

    public void Initialize()
    {
        if (!link.Enabled) return;
        functions.HybridMode = true;
        combatService.Hybrid = bridges.Combat;
        characterService.HybridVitals = bridges.Combat.GetVitals;
        characterService.Hybrid = bridges.Progression;
        characterService.HybridItems = bridges.Inventory;
        bridges.Combat.FloorItemLocked = bridges.Inventory.PickUp;
        chat.HybridCommand = SendCommand;
        scene.HybridOwnsTravel = s => s.Account != null && link.Player(s.Account) != null;
        scene.HybridPortalTouched = OnPortalTouched;
        scene.HybridSuppressesNativeSpawns = link.IsCalibratedScene;
        scene.HybridSuppressesNativeNpcs = s => s.Account != null && link.IsCalibratedScene(s.SceneEntry);
        sessions.AccountGone = OnAccountGone;
        link.EventsWaiting = OnEventsWaiting;
        scene.Loaded.Subscribe(OnSceneLoadedAsync);
        scene.Resync.Subscribe(OnSceneResyncAsync);
        scene.Leaving.Subscribe(OnSceneLeavingAsync);
        loop.Add(this);
    }

    /// <summary>An @command typed in RO3's chat goes to rAthena as the character's own chat line (0x00F3).</summary>
    private bool SendCommand(GameSession s, string line)
    {
        if (s.Account is not { } account || link.Player(account) is not { } player || !player.SendChat(line)) return false;
        LogCommand(log, s.Role?.Name, line);
        return true;
    }

    private void OnPortalTouched(GameSession s)
    {
        if (s.Account is not { } account) return;
        if (!link.Ro3TouchedPortal(account, s.SceneEntry, s.Position.X, s.Position.Z))
            LogNoWarpNear(log, s.Role?.Name, s.SceneEntry, s.Position.X, s.Position.Z);
    }

    public void Tick(GameTime time)
    {
        foreach (var session in sessions.Players())
        {
            if (session.Account is not { } account || session.Role == null || !link.TryGetPlayer(account, out var player)) continue;
            if (!sessions.IsWinner(session)) continue;
            Drain(session, account, player);
            SyncPlayerPosition(session, account);
        }
    }

    /// <summary>
    /// Keeps the rAthena character catching up to the RO3 player across multi-hop walks (&gt; 12 cells), hitlocks and
    /// unwalkable .gat edges, and snaps RO3 back to rAthena's authoritative cell if the two remain unreachable.
    /// </summary>
    private void SyncPlayerPosition(GameSession session, string account)
    {
        if (session.SceneLoading || session.Dead || !session.ReceivesMessages) return;
        // where the RO3 player is now, not where its last walk report (one about every 0.9 s) put it: from the report the
        // rAthena character trailed a running player by up to six cells, so mobs struck it from behind the player
        var (x, z) = WalkEstimate.Where(session);
        bridges.Combat.NoteApart(session, account, x, z);
        if (!link.TickPositionSync(account, session.SceneEntry, x, z, out var snap)) return;
        if (link.ToRo3(snap.Map, snap.X, snap.Y) is not { } at || at.Scene != session.SceneEntry) return;
        var point = scene.HybridPoint(at.Scene, at.X, at.Z, session.Face) ?? GroundedFallback(session, at.Scene, at.X, at.Z);
        LogRubberband(log, session.Role?.Name, snap.Map, snap.X, snap.Y);
        loop.PostOwned(session, () => scene.TeleportInMapAsync(session, point), "hybrid rubberband");
    }

    /// <summary>
    /// rAthena events of an account arrived (reader thread): drain them now rather than on the next tick, so a hit, an HP
    /// change or a death reaches the client without the up to 50 ms of <see cref="GameLoop.TickInterval"/>. The tick
    /// still drains whatever this misses.
    /// </summary>
    private void OnEventsWaiting(string account)
    {
        if (loop.Phase != GameLoopPhase.Accepting) return;
        try
        {
            loop.PostRuntime(() =>
            {
                if (sessions.ByAccount(account) is { Role: not null } session && sessions.IsWinner(session) && link.TryGetPlayer(account, out var player))
                    Drain(session, account, player);
                return Task.CompletedTask;
            }, "hybrid events");
        }
        catch (InvalidOperationException) { } // the loop began quiescing in between
    }

    /// <summary>What one tick's events did to the player itself, for <see cref="HybridCombat.PublishAsync"/>.</summary>
    private sealed class SelfChange
    {
        public RathenaChar? Warp;
        public bool WarpPending, Vitals, Maxima;
        public HybridLifeChange Life;
        public HybridProgression.ProgressionChange Progression { get; } = new();
        public HybridInventory.InventoryChange Inventory { get; } = new();
        public HybridNpc.NpcChange Npc { get; } = new();
    }

    /// <summary>
    /// The tick's events in queue order. Whether a warp (0x0091) is among them is known first: a respawn heals (0x00B0)
    /// and warps in one go (pc_respawn), and the player must be alive before the warp enters the next scene. The batch
    /// (units and combat) goes first, then the player's own HP and life state, then the warp.
    /// </summary>
    private void Drain(GameSession session, string account, RathenaPlayer player)
    {
        player.AckEvents();
        var events = new List<RathenaEvent>();
        for (int i = 0; i < MaxEventsPerTick && player.TryDequeueEvent(out var ev); i++) events.Add(ev);
        var batch = new HybridTickBatch();
        var self = new SelfChange { WarpPending = events.Exists(static e => e is PlayerWarpedEvent) };
        foreach (var ev in events) Dispatch(session, account, player, ev, batch, self);
        if (self.Inventory.Items) bridges.Npc.OnBagChanged(account, self.Npc);
        if (self.Life == HybridLifeChange.Died || self.Warp != null) bridges.Npc.CloseSession(account, self.Npc);
        bridges.Mirror.TickMovementCompletion(session, batch);
        bridges.Mirror.TickCorpses(session, batch);
        if (!batch.IsEmpty) loop.PostOwned(session, () => bridges.Mirror.SendBatchAsync(session, batch), "hybrid aoi");
        if (self.Vitals || self.Life != HybridLifeChange.None)
            loop.PostOwned(session, () => bridges.Combat.PublishAsync(session, self.Life, self.Maxima), "hybrid vitals");
        if (self.Progression.Any) loop.PostOwned(session, () => bridges.Progression.PublishAsync(session, self.Progression), "hybrid progression");
        if (self.Life == HybridLifeChange.Died) loop.PostOwned(session, () => bridges.Looks.OnDiedAsync(session), "hybrid death buffs");
        if (self.Progression.BaseInfo || self.Life == HybridLifeChange.Revived)
            loop.PostOwned(session, () => bridges.Looks.KeepAuraAsync(session, bridges.Progression.BaseLevel(account)), "hybrid aura");
        if (self.Inventory.Any) loop.PostOwned(session, () => bridges.Inventory.PublishAsync(session, self.Inventory), "hybrid inventory");
        if (self.Npc.Any) loop.PostOwned(session, () => bridges.Npc.PublishAsync(session, self.Npc), "hybrid npc");
        if (self.Warp is { } target) loop.PostOwned(session, () => ApplyWarpAsync(session, target), "hybrid warp");
    }

    private void Dispatch(GameSession session, string account, RathenaPlayer player, RathenaEvent ev, HybridTickBatch batch, SelfChange self)
    {
        uint me = player.Character.AccountId;
        switch (ev)
        {
            case PlayerWarpedEvent w:
                // what the client shows of the old map leaves; the new map's units follow in this same queue
                bridges.Mirror.Forget(session, batch);
                bridges.Inventory.ForgetDrops(session, batch);
                self.Warp = w.Character; // several warps in one tick: the last one wins
                break;
            case PlayerDisconnectedEvent d:
                bridges.Mirror.Forget(session, batch);
                bridges.Inventory.ForgetDrops(session, batch);
                bridges.Combat.Clear(account);
                bridges.Progression.Clear(account);
                bridges.Inventory.Clear(account);
                bridges.Npc.CloseSession(account, self.Npc);
                LogDisconnected(log, account, d.Reason);
                break;
            case ActionPerformedEvent act: bridges.Combat.ApplyAction(session, account, player, act, batch); break;
            case MonsterHpUpdatedEvent hp: bridges.Combat.ApplyMonsterHp(session, account, hp, batch); break;
            case AttackFailedDistanceEvent far: bridges.Combat.ApplyAttackRangeFail(session, far); break;
            case PlayerVitalsChangedEvent par:
                self.Vitals = true;
                self.Maxima |= par.VarId is RathenaEvents.SpMaxHp or RathenaEvents.SpMaxSp;
                Merge(self, bridges.Combat.ApplyVitals(session, account, player, par, self.WarpPending));
                break;
            case UnitResurrectedEvent res: Merge(self, bridges.Combat.ApplyResurrected(session, account, player, res, self.WarpPending)); break;
            case UnitVanishedEvent { VanishType: 1 } v when v.Aid == me: Merge(self, bridges.Combat.ApplySelfDied(session, account, player)); break;
            case FullStatusLoadedEvent full: bridges.Progression.ApplyFullStatus(account, player, full, self.Progression); break;
            case CoupleStatusChangedEvent couple: bridges.Progression.ApplyCoupleStatus(account, player, couple, self.Progression); break;
            case StatusUpgradeCostChangedEvent cost: bridges.Progression.ApplyUpgradeCost(account, cost, self.Progression); break;
            case StatusChangeAckEvent ack: bridges.Progression.ApplyStatusAck(account, ack, self.Progression); break;
            case StatParamChangedEvent stat: bridges.Progression.ApplyStatParam(account, player, stat, self.Progression); break;
            case UnitEffectEvent fx: HybridProgression.ApplyUnitEffect(player, fx, self.Progression); break;
            case StatusIconEvent icon: loop.PostOwned(session, () => bridges.Looks.ApplyStatusAsync(session, icon), "hybrid status icon"); break;
            case SpriteChangedEvent look: loop.PostOwned(session, () => bridges.Looks.ApplySpriteAsync(session, look), "hybrid look"); break;
            case ChatReplyEvent reply: loop.PostOwned(session, () => GmCommands.ReplyAsync(session, reply.Text), "hybrid chat"); break;
            default:
                // NPC events and the storage lists (invType 2) first: the bag ignores lists of other types
                if (!bridges.Npc.Apply(account, ev, self.Npc) && !DispatchItem(session, account, ev, batch, self.Inventory))
                    bridges.Mirror.Apply(session, ev, batch);
                break;
        }
    }

    /// <summary>The item events of Phase 4 (floor drops, inventory, zeny and weight); false for any other event.</summary>
    private bool DispatchItem(GameSession session, string account, RathenaEvent ev, HybridTickBatch batch, HybridInventory.InventoryChange change)
    {
        switch (ev)
        {
            case FloorItemEnteredEvent e: bridges.Inventory.ApplyFloorItemEntered(session, account, e, batch); break;
            case FloorItemVanishedEvent e: bridges.Inventory.ApplyFloorItemVanished(session, account, e, batch); break;
            case InventoryStartEvent e: bridges.Inventory.ApplyInventoryStart(account, e); break;
            case InventoryNormalListEvent e: bridges.Inventory.ApplyInventoryNormalList(account, e, change); break;
            case InventoryEquipListEvent e: bridges.Inventory.ApplyInventoryEquipList(account, e, change); break;
            case InventoryEndEvent e: bridges.Inventory.ApplyInventoryEnd(account, e, change); break;
            case InventoryItemAddedEvent e: bridges.Inventory.ApplyItemAdded(account, e, change); break;
            case InventoryItemRemovedEvent e: bridges.Inventory.ApplyItemRemoved(account, e, change); break;
            case ItemUsedAckEvent e: bridges.Inventory.ApplyItemUsed(account, e, change); break;
            case InventoryParamChangedEvent e: bridges.Inventory.ApplyInventoryParam(account, e, change); break;
            case EquipAckEvent e: bridges.Inventory.ApplyEquipAck(account, e, change); break;
            case UnequipAckEvent e: bridges.Inventory.ApplyUnequipAck(account, e, change); break;
            default: return false;
        }
        return true;
    }

    /// <summary>A later life change of the same tick wins (dead then revived in one tick publishes the revive).</summary>
    private static void Merge(SelfChange self, HybridLifeChange life)
    {
        if (life != HybridLifeChange.None) self.Life = life;
    }

    /// <summary>
    /// The account's last session went (on any thread, after the registry's lock): its rAthena player logs out now,
    /// its loop-owned state is dropped on the loop. While the host stops the loop takes no new work, so it is skipped.
    /// </summary>
    private void OnAccountGone(string account)
    {
        link.Leave(account);
        if (loop.IsOnLoop)
        {
            CleanupAccount(account);
            return;
        }
        if (loop.Phase != GameLoopPhase.Accepting) return;
        try
        {
            loop.PostRuntime(() =>
            {
                CleanupAccount(account);
                return Task.CompletedTask;
            }, "hybrid account gone");
        }
        catch (InvalidOperationException) { } // the loop began quiescing in between
    }

    private void CleanupAccount(string account)
    {
        bridges.Mirror.Clear(account);
        bridges.Combat.Clear(account);
        bridges.Progression.Clear(account);
        bridges.Inventory.Clear(account);
        bridges.Npc.Clear(account);
        bridges.Looks.Clear(account);
        _pendingWarps.Remove(account);
    }

    private async Task ApplyWarpAsync(GameSession s, RathenaChar c)
    {
        if (s.Role == null || s.Account is not { } account) return;
        if (link.ToRo3(c.Map, c.X, c.Y) is not { } at)
        {
            LogUnknownMap(log, c.Name, c.Map, c.X, c.Y);
            return;
        }
        var point = scene.HybridPoint(at.Scene, at.X, at.Z, s.Face) ?? GroundedFallback(s, at.Scene, at.X, at.Z);
        if (at.Scene == s.SceneEntry)
        {
            if (s.SceneLoading)
            {
                _pendingWarps[account] = c; // applied once the client has the map (OnSceneLoadedAsync)
                return;
            }
            float dx = s.Position.X - point.X, dz = s.Position.Z - point.Z;
            if (dx * dx + dz * dz < 4f) return; // already there (the warp RO3 walked into)
            await scene.TeleportInMapAsync(s, point);
        }
        else if (!await scene.EnterSceneAsync(s, at.Scene, point))
        {
            LogRefused(log, c.Name, at.Scene);
            return;
        }
        LogFollowed(log, c.Name, c.Map, c.X, c.Y, at.Scene);
    }

    /// <summary>A destination without a walkable cell near it: its floor, else its born height, never the old map's height.</summary>
    private MapPoint GroundedFallback(GameSession s, long sceneEntry, float x, float z)
    {
        var map = worldData.Map(sceneEntry);
        float y = map?.Nav?.WalkHeight(x, z, map.Born?.Y ?? 0f) ?? map?.Born?.Y ?? s.Position.Y;
        return new MapPoint(x, y, z, s.Face);
    }

    private async Task OnSceneLoadedAsync(GameSession s)
    {
        if (s.Account is not { } account) return;
        if (_pendingWarps.Remove(account, out var pending)) await ApplyWarpAsync(s, pending);
        await bridges.Mirror.FlushSnapshotAsync(s); // units that came before 30005 SceneLoaded
        await bridges.Combat.OnSceneLoadedAsync(s);
        await bridges.Progression.OnSceneLoadedAsync(s);
        await bridges.Inventory.FlushDropsAsync(s);
        await bridges.Inventory.OnSceneLoadedAsync(s);
        await bridges.Looks.OnSceneLoadedAsync(s);
        await bridges.Looks.KeepAuraAsync(s, bridges.Progression.BaseLevel(account));
    }

    private async Task OnSceneResyncAsync(GameSession s)
    {
        await bridges.Mirror.FlushSnapshotAsync(s);
        await bridges.Progression.OnSceneResyncAsync(s);
        await bridges.Inventory.FlushDropsAsync(s);
    }

    /// <summary>
    /// Only the departed scene's units go. On an rAthena warp (0x0091) the reader answers 0x007D at once and rAthena sends
    /// the destination's units before RO3's EnterSceneAsync runs this hook: those are already kept under the destination.
    /// </summary>
    private Task OnSceneLeavingAsync(GameSession s)
    {
        if (s.Account is not { } account) return Task.CompletedTask;
        // the scene of the rAthena character's own map keeps its units: entering it (login, a same-scene move) leaves it first
        if (link.Player(account) is { } p && link.ToRo3(p.Character.Map, p.Character.X, p.Character.Y)?.Scene == s.SceneEntry)
            return Task.CompletedTask;
        bridges.Mirror.ClearScene(account, s.SceneEntry);
        bridges.Inventory.ClearSceneDrops(account, s.SceneEntry);
        return bridges.Npc.CloseAndPublishAsync(s);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Hybrid: {Name} sent the rAthena command {Line}")]
    private static partial void LogCommand(ILogger log, string? name, string line);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Hybrid: rAthena sent {Name} to {Map} {X},{Y}, a map RO3 does not have")]
    private static partial void LogUnknownMap(ILogger log, string name, string map, int x, int y);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Hybrid: RO3 refused to move {Name} to scene {Scene}")]
    private static partial void LogRefused(ILogger log, string name, long scene);

    [LoggerMessage(Level = LogLevel.Information, Message = "Hybrid: {Name} follows rAthena to {Map} {X},{Y} (scene {Scene})")]
    private static partial void LogFollowed(ILogger log, string name, string map, int x, int y, long scene);

    [LoggerMessage(Level = LogLevel.Information, Message = "Hybrid: rAthena connection of {Account} ended: {Reason}")]
    private static partial void LogDisconnected(ILogger log, string account, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Hybrid: {Name} touched an RO3 portal in scene {Scene} at {X},{Z} with no rAthena warp near")]
    private static partial void LogNoWarpNear(ILogger log, string? name, long scene, float x, float z);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Hybrid: {Name} stayed unreachable from rAthena, snapping RO3 to {Map} {X},{Y}")]
    private static partial void LogRubberband(ILogger log, string? name, string map, int x, int y);
}
