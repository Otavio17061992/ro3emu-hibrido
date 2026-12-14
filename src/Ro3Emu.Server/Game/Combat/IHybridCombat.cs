using Romsg;

namespace Ro3Emu.Server.Game;

/// <summary>
/// Hybrid mode's combat (Rathena.HybridCombat): rAthena decides every hit, death and respawn of a session that has a
/// live rAthena player. <see cref="CombatService.Hybrid"/> is null when the link is off, and each method returns false
/// (or does nothing) for a session without one, so native RO3 combat runs unchanged.
/// </summary>
public interface IHybridCombat
{
    /// <summary>The session's combat belongs to rAthena: no native regeneration, no item revive.</summary>
    bool OwnsCombat(GameSession s);

    /// <summary>31029 LockEnemyReq: a new target ends the tracked attack on the old one.</summary>
    void OnLock(GameSession s, long targetId);

    /// <summary>31102 CastSkillReq; true when hybrid answered it.</summary>
    Task<bool> TryCastAsync(GameSession s, CastSkillReq req);

    /// <summary>31124 SkillInterruptReq; true when hybrid answered it.</summary>
    Task<bool> TryInterruptAsync(GameSession s, SkillInterruptReq? req);

    /// <summary>A walk report (WalkReq) of the session.</summary>
    void OnWalked(GameSession s, WalkReq walk);

    /// <summary>31013 EntityReliveReq; true when hybrid answered it.</summary>
    Task<bool> TryReviveAsync(GameSession s, EntityReliveReq req);
}
