using Ro3Emu.Server.Game;
using Ro3Emu.Server.Maps;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// Hybrid movement, rAthena side to RO3 side: when rAthena moves a character (a portal walked into, @warp, a Kafra or
/// NPC warp), the RO3 player goes to the same map and cell. The RO3 to rAthena half is <see cref="RathenaLink.Ro3Walked"/>
/// from RoleSessionService.WalkAsync.
/// </summary>
public sealed class HybridSync(RathenaLink link, GameLoop loop, SessionRegistry sessions, SceneService scene, ILogger<HybridSync> log)
    : IStartupInitializer
{
    public void Initialize()
    {
        if (!link.Enabled) return;
        scene.HybridOwnsTravel = s => s.Account != null && link.Player(s.Account) != null;
        link.OnWarp = (account, c) =>
        {
            var session = sessions.All().FirstOrDefault(s => string.Equals(s.Account, account, StringComparison.OrdinalIgnoreCase));
            if (session?.Role == null) return;
            loop.PostOwned(session, () => ApplyWarpAsync(session, c), "hybrid warp");
        };
    }

    private async Task ApplyWarpAsync(GameSession s, RathenaChar c)
    {
        if (s.Role == null) return;
        if (link.ToRo3(c.Map, c.X, c.Y) is not { } at)
        {
            log.LogWarning("Hybrid: rAthena sent {Name} to {Map} {X},{Y}, a map RO3 does not have", c.Name, c.Map, c.X, c.Y);
            return;
        }
        var point = scene.HybridPoint(at.Scene, at.X, at.Z, s.Face) ?? new MapPoint(at.X, s.Position.Y, at.Z, s.Face);
        if (at.Scene == s.SceneEntry)
        {
            if (s.SceneLoading) return;
            float dx = s.Position.X - point.X, dz = s.Position.Z - point.Z;
            if (dx * dx + dz * dz < 4f) return; // already there (the warp RO3 walked into)
            await scene.TeleportInMapAsync(s, point);
        }
        else if (!await scene.EnterSceneAsync(s, at.Scene, point))
        {
            log.LogWarning("Hybrid: RO3 refused to move {Name} to scene {Scene}", c.Name, at.Scene);
            return;
        }
        log.LogInformation("Hybrid: {Name} follows rAthena to {Map} {X},{Y} (scene {Scene})", c.Name, c.Map, c.X, c.Y, at.Scene);
    }
}
