using Ro3Emu.Server.Game;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// The RO1 aura of a character at the highest base level. The RO1 client draws it by itself from the level (rAthena sends
/// nothing for it); RO3 has no such effect, so the server puts a display-only RO3 buff whose keep effect loops on the
/// character: BuffConfig 4911201 (_kKeepEffect 4911201 → BuffBehaviorConfig _kFxName fx_escortcart_halo_001, attach node
/// 4, no icon, no attributes). The choice of effect is inferred: the closest looping halo RO3 has.
/// </summary>
public sealed partial class HybridLooks
{
    /// <summary>db/pre-re/job_exp.yml MaxBaseLevel 99 (pre-renewal).</summary>
    internal const int AuraBaseLevel = 99;

    /// <summary>BuffConfig row of the aura (see the class comment).</summary>
    internal const int AuraBuff = 4911201;

    /// <summary>The row's _iTime is -1 (endless): a day, refreshed on every scene load. (inferred)</summary>
    private const int AuraMs = 24 * 60 * 60 * 1000;

    /// <summary>Puts the aura on a character at <see cref="AuraBaseLevel"/> or above that lacks it; the RO3 buff ends on a
    /// scene change and on death (_iSceneClear, _iDeadClear), so this runs again on scene load, level up and revive.</summary>
    public async Task KeepAuraAsync(GameSession session, int baseLevel)
    {
        if (session.Role is not { } role || baseLevel < AuraBaseLevel) return;
        if (session.Buffs.Any(b => b.ConfigId == AuraBuff)) return;
        await buffs.AddDisplayOnlyAsync(session, AuraBuff, AuraMs);
        LogAura(log, role.Name, baseLevel);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Hybrid: {Name} is base level {Level}: RO1 aura shown")]
    private static partial void LogAura(ILogger log, string name, int level);
}
