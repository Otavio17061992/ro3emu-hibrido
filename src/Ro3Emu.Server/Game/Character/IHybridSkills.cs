using Romsg;
using Ro3Emu.Server.Accounts;

namespace Ro3Emu.Server.Game;

/// <summary>
/// Hybrid mode's skill bridge (Rathena.HybridSkills): rAthena owns learned RO1 skills, skill points, and hotbar
/// projections for a session that has a live rAthena player. <see cref="SkillService.Hybrid"/> is null when the link
/// is off, and <see cref="BuildSkillData"/> returns null for a native session so RO3's own skill plans run unchanged.
/// </summary>
public interface IHybridSkills
{
    /// <summary>The session's skill tree and hotbar belong to rAthena.</summary>
    bool OwnsSkills(GameSession s);

    /// <summary>
    /// Projects rAthena's bound RO1 skills and skill points into a 5025 <see cref="DBSkillData"/> snapshot without
    /// modifying SQLite <see cref="RoleProgress.Skills"/>. Returns null for a native session.
    /// </summary>
    DBSkillData? BuildSkillData(GameSession s);
}
