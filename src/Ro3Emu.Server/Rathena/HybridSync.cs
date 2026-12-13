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
    RathenaLink link, HybridWorldMirror mirror, GameLoop loop, SessionRegistry sessions, SceneService scene,
    WorldData worldData, FunctionService functions, ILogger<HybridSync> log) : IStartupInitializer, IGameTicker
{
    /// <summary>Events drained per session and tick (20 Hz): a burst of rAthena packets cannot stall the loop.</summary>
    public const int MaxEventsPerTick = 256;

    /// <summary>Same-map warps that came while the client was loading that map, applied on Scene.Loaded.</summary>
    private readonly Dictionary<string, RathenaChar> _pendingWarps = new(StringComparer.OrdinalIgnoreCase);

    public void Initialize()
    {
        if (!link.Enabled) return;
        functions.HybridMode = true;
        scene.HybridOwnsTravel = s => s.Account != null && link.Player(s.Account) != null;
        scene.HybridPortalTouched = OnPortalTouched;
        scene.HybridSuppressesNativeSpawns = link.IsCalibratedScene;
        scene.HybridSuppressesNativeNpcs = s => s.Account != null && link.IsCalibratedScene(s.SceneEntry);
        sessions.AccountGone = OnAccountGone;
        scene.Loaded.Subscribe(OnSceneLoadedAsync);
        scene.Resync.Subscribe(OnSceneResyncAsync);
        scene.Leaving.Subscribe(OnSceneLeavingAsync);
        loop.Add(this);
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
        }
    }

    private void Drain(GameSession session, string account, RathenaPlayer player)
    {
        var batch = new HybridTickBatch();
        RathenaChar? warp = null;
        for (int i = 0; i < MaxEventsPerTick && player.TryDequeueEvent(out var ev); i++)
        {
            switch (ev)
            {
                case PlayerWarpedEvent w:
                    // what the client shows of the old map leaves; the new map's units follow in this same queue
                    mirror.Forget(session, batch);
                    warp = w.Character; // several warps in one tick: the last one wins
                    break;
                case PlayerDisconnectedEvent d:
                    mirror.Forget(session, batch);
                    LogDisconnected(log, account, d.Reason);
                    break;
                default:
                    mirror.Apply(session, ev, batch);
                    break;
            }
        }
        mirror.TickMovementCompletion(session, batch);
        if (!batch.IsEmpty) loop.PostOwned(session, () => mirror.SendBatchAsync(session, batch), "hybrid aoi");
        if (warp is { } target) loop.PostOwned(session, () => ApplyWarpAsync(session, target), "hybrid warp");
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
        mirror.Clear(account);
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
        await mirror.FlushSnapshotAsync(s); // units that came before 30005 SceneLoaded
    }

    private Task OnSceneResyncAsync(GameSession s) => mirror.FlushSnapshotAsync(s);

    /// <summary>
    /// Only the departed scene's units go. On an rAthena warp (0x0091) the reader answers 0x007D at once and rAthena sends
    /// the destination's units before RO3's EnterSceneAsync runs this hook: those are already kept under the destination.
    /// </summary>
    private Task OnSceneLeavingAsync(GameSession s)
    {
        if (s.Account is { } account) mirror.ClearScene(account, s.SceneEntry);
        return Task.CompletedTask;
    }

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
}
