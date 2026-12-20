namespace Ro3Emu.Server.Game;

/// <summary>
/// Where a player stands now. The client reports its walk only every so often (31082 WALK: a running player sends one
/// about every 0.9 s, each with its place, direction and speed rate), so between two reports the server carries the
/// last one on along its direction at the speed it reported, for at most <see cref="AheadSeconds"/>. It does so only
/// while that report still describes the player: alive, free to walk (no ForbiddenState.Walk), still where the report
/// put them (no teleport, shadow step or other move since), with a real direction and speed. Otherwise, and once the
/// report is older than that, the reported place counts. Inferred: the client's own movement between reports is not sent.
/// </summary>
public static class WalkEstimate
{
    /// <summary>How long a reported walk is carried on; an older one is not (a report that should have come and did not
    /// means it stopped or turned: better the last known place than a guess far beyond it).</summary>
    public const double AheadSeconds = 1.5;

    /// <summary>The player's place now: the last report, carried on along its walk if it is walking.</summary>
    public static (float X, float Z) Where(GameSession p) => Where(p, p.WorldState.Walking ? p.UtcNow : default);

    /// <summary>The player's place at <paramref name="utcNow"/> (see <see cref="Where(GameSession)"/>).</summary>
    public static (float X, float Z) Where(GameSession p, DateTime utcNow)
    {
        var at = p.Position;
        var walk = p.WorldState;
        double seconds = (utcNow - walk.LastWalkUtc).TotalSeconds;
        bool carried = walk.Walking && !p.Dead && !p.Combat.ForbiddenOrdinals.Contains(ForbiddenState.Walk)
            && float.IsFinite(walk.WalkDir) && walk.WalkSpeedMps > 0 && seconds > 0 && seconds <= AheadSeconds
            && at.X == walk.WalkFromX && at.Z == walk.WalkFromZ;
        if (!carried) return (at.X, at.Z);
        double metres = walk.WalkSpeedMps * seconds, turn = walk.WalkDir * Math.PI / 180;
        return ((float)(at.X + Math.Sin(turn) * metres), (float)(at.Z + Math.Cos(turn) * metres));
    }
}
