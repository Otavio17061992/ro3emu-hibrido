using Romsg;

namespace Ro3Emu.Server.Game;

/// <summary>
/// Hybrid mode's progression (Rathena.HybridProgression): rAthena owns levels, EXP, stat points and stats of a session
/// that has a live rAthena player. <see cref="CharacterService.Hybrid"/> is null when the link is off, and each method
/// returns false or null for a session without one, so native RO3 progression runs unchanged.
/// </summary>
public interface IHybridProgression
{
    /// <summary>The session's progression belongs to rAthena.</summary>
    bool OwnsProgression(GameSession s);

    /// <summary>5066: puts rAthena's levels and EXP into a built RoleBaseInfo.</summary>
    void ApplyBaseInfo(GameSession s, RoleBaseInfo info);

    /// <summary>5067: rAthena's STR..LUK and points, or null to build RO3's.</summary>
    BaseAttrInfo? BuildAttr(GameSession s);

    /// <summary>The stat sheet from rAthena's status, or null to compute RO3's.</summary>
    StatSheet? BuildStats(GameSession s);

    /// <summary>31500 AllocateAttrPointReq; true when hybrid answered it.</summary>
    Task<bool> TryAllocateAsync(GameSession s, AllocateAttrPointReq req);

    /// <summary>31501 ResetAttrPointReq; true when hybrid answered it.</summary>
    Task<bool> TryResetStatsAsync(GameSession s, ResetAttrPointReq? req);

    /// <summary>31504 PlanAttrPointChangeReq; true when hybrid answered it.</summary>
    Task<bool> TryChangeStatPlanAsync(GameSession s, PlanAttrPointChangeReq req);
}
