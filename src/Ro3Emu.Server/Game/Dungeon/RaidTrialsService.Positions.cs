namespace Ro3Emu.Server.Game;

/// <summary>
/// Where a player stands now, for the raid trials' moving hazards: <see cref="WalkEstimate"/>, the last walk report
/// carried on along its direction between the client's reports.
/// </summary>
public sealed partial class RaidTrialsService
{
    /// <summary>A trial's tick while a moving hazard (a sweep, a hunter, a turning beam, a walker, a charge) is out.</summary>
    private const int MovingTrialTickMs = 100;

    /// <summary>The player's place now: the last report, carried on along its walk if it is walking.</summary>
    internal static (float X, float Z) Where(GameSession p) => WalkEstimate.Where(p);

    /// <summary>The player's place at <paramref name="utcNow"/> (<see cref="WalkEstimate.Where(GameSession, DateTime)"/>).</summary>
    internal static (float X, float Z) Where(GameSession p, DateTime utcNow) => WalkEstimate.Where(p, utcNow);

    /// <summary>The player's estimated place as a point at their reported height.</summary>
    private static Romsg.Vec3 WherePoint(GameSession p)
    {
        var (x, z) = Where(p);
        return new Romsg.Vec3 { X = x, Y = p.Position.Y, Z = z };
    }

    /// <summary>Whether the trial in play has a hazard that moves through the players and is judged each tick (a sweep,
    /// a hunter, a turning beam), so it is looked at more often. A charge runs on its own schedule.</summary>
    private static bool MovingHazards(TrialRun? run) => run is { Over: false } r
        && r.Objects.Any(o => !o.Gone && (o.Spec.Sweep || o.Spec.Chase != null || o.SpinActive));
}
