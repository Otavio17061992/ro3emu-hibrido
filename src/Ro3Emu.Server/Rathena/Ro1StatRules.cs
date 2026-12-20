namespace Ro3Emu.Server.Rathena;

/// <summary>
/// RO1 pre-renewal stat rules the hybrid bridge checks before it forwards a raise to rAthena, which stays the authority
/// (pc.cpp pc_statusup answers ZC_STATUS_CHANGE_ACK 0x00BC). Cost of raising a stat from v to v + 1 is
/// <c>floor((v - 1) / 10) + 2</c>, the same as pre-renewal pc.cpp <c>PC_STATUS_POINT_COST(low) (1 + ((low) + 9) / 10)</c>
/// summed by pc_need_status_point; cap 99 (conf/battle/player.conf max_parameter).
/// </summary>
public static class Ro1StatRules
{
    public const int MaxStat = 99;
    public const int StatCount = 6;

    /// <summary>RO3 AttributeConfig ids of STR..LUK (the six base stats of 5067 BaseProperty).</summary>
    public const int AttrStr = 1, AttrAgi = 2, AttrVit = 3, AttrInt = 4, AttrDex = 5, AttrLuk = 6;

    /// <summary>Points that raising a stat from <paramref name="current"/> to current + 1 costs; 0 at or over the cap.</summary>
    public static int StepCost(int current) => current is < 1 or >= MaxStat ? 0 : (current - 1) / 10 + 2;

    /// <summary>Points that raising a stat from <paramref name="from"/> to <paramref name="to"/> costs.</summary>
    public static int RaiseCost(int from, int to)
    {
        if (to <= from) return 0;
        int cost = 0;
        for (int v = Math.Max(1, from); v < Math.Min(to, MaxStat); v++) cost += StepCost(v);
        return cost;
    }

    /// <summary>Points spent to bring every stat from 1 to its value.</summary>
    public static int TotalSpent(ReadOnlySpan<int> baseStats)
    {
        int spent = 0;
        foreach (int s in baseStats) spent += RaiseCost(1, s);
        return spent;
    }

    /// <summary>
    /// rAthena's EXP within the level, as the same fraction of RO3's need for the level, so 5066's bar shows RO1's
    /// progress (inferred: RO3's bar divides by its own BaseLvConfig/JobLvConfig need). Computed in double, never long *
    /// long; any EXP shows at least 1 and the bar never reads full.
    /// </summary>
    public static long ScaleExp(long ro1Exp, long ro1Next, long ro3Need)
    {
        if (ro1Next <= 0 || ro3Need <= 0) return Math.Max(0, ro1Exp);
        if (ro1Exp <= 0) return 0;
        if (ro1Exp >= ro1Next) return ro3Need;
        long scaled = (long)Math.Floor((double)ro1Exp / ro1Next * ro3Need);
        if (scaled == 0 && ro3Need > 1) scaled = 1;
        return Math.Clamp(scaled, 0, Math.Max(0, ro3Need - 1));
    }

    /// <summary>The RO1 client's ASPD from rAthena's amotion (ZC_STATUS 0x00BD ASPD, SP_ASPD): (2000 - amotion) / 10.</summary>
    public static int AmotionToAspd(int amotion) => Math.Clamp((2000 - amotion) / 10, 1, 190);

    /// <summary>
    /// Highest RO3 Speed attribute sent in hybrid mode: RO3 switches to its sprint/run animation at 875
    /// (CharacterService.Progression.cs), which breaks combat-stance walk blending after attacking (character slides
    /// frozen in attack pose). Keeping speed &lt;= 850 preserves smooth walk and combat-walk animations.
    /// </summary>
    public const int MaxRo3WalkSpeed = 850;

    /// <summary>
    /// Converts rAthena's SP_SPEED (ms per cell, map.hpp DEFAULT_WALK_SPEED = 150) to RO3's Speed attribute (cm/s,
    /// where 1 cell = 1 m): 150 ms/cell -> 667 (6.67 m/s), 120 ms/cell (Increase AGI) -> 833 (8.33 m/s), capped at
    /// <see cref="MaxRo3WalkSpeed"/> (below RO3's 875 run-animation threshold).
    /// </summary>
    public static int WalkSpeedToRo3(int msPerCell) => Math.Clamp((int)Math.Round(100_000.0 / Math.Max(1, msPerCell)), 200, MaxRo3WalkSpeed);
}
