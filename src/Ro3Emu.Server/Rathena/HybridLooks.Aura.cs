using Ro3Emu.Server.Data.Config;
using Ro3Emu.Server.Game;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// The RO1 aura of a character at the highest base level. The RO1 client draws it by itself from the level (rAthena sends
/// nothing for it); RO3 has no such effect, so the server puts a display-only RO3 buff whose keep effect loops on the
/// character (BuffConfig _kKeepEffect → BuffBehaviorConfig _kFxName). Which RO3 effect stands in is inferred: the
/// candidates are rows with a looping effect, no icon and no attributes, tried in game with !aura.
/// </summary>
public sealed partial class HybridLooks
{
    /// <summary>db/pre-re/job_exp.yml MaxBaseLevel 99 (pre-renewal).</summary>
    internal const int AuraBaseLevel = 99;

    /// <summary>BuffConfig rows tried as the aura, with their BuffBehaviorConfig effect. (inferred)</summary>
    internal static readonly (int Buff, string Effect)[] AuraCandidates =
    [
        (4911201, "fx_escortcart_halo_001"),
        (11439501, "fx_buff_clarify_s1"),
        (11439701, "fx_buff_whispered_loop_s1"),
        (4116901, "fx_buff_middleheal"),
        (1161401, "fx_skill_kingsgrace2"),
        (4380701, "fx_moonlight_skill5_1"),
        (5402001, "fx_substorylingdang_light"),
        (14788201, "fx_melkor_3d_buff_quan1"),
        (1130401, "fx_buff_deathbound1_startloop"),
        (4911401, "fx_escortcart_halo_002"),
    ];

    /// <summary>The BuffConfig row of the aura; !aura changes it until the server restarts.</summary>
    private int _auraBuff = AuraCandidates[1].Buff; // candidate 2, picked in game; the client tints it (Ro3Emu.ClientHooks AuraLook)

    /// <summary>Most rows' _iTime is 0 or -1 (endless): a day, refreshed on every scene load. (inferred)</summary>
    private const int AuraMs = 24 * 60 * 60 * 1000;

    /// <summary>Puts the aura on a character at <see cref="AuraBaseLevel"/> or above that lacks it; the RO3 buff ends on a
    /// scene change and on death (_iSceneClear, _iDeadClear), so this runs again on scene load, level up and revive; a dead
    /// character gets it at its revive.</summary>
    public async Task KeepAuraAsync(GameSession session, int baseLevel)
    {
        // never on the dead body: the death's EXP loss (a progression update) would put it back before the revive,
        // which then finds it and sends nothing
        if (session.Role is not { } role || baseLevel < AuraBaseLevel || session.Dead) return;
        if (session.Buffs.Any(b => b.ConfigId == _auraBuff)) return;
        await buffs.AddDisplayOnlyAsync(session, _auraBuff, AuraMs);
        LogAura(log, role.Name, baseLevel, _auraBuff);
    }

    /// <summary>
    /// A death in rAthena ends the buffs RO3 ends on death (BuffConfig _iDeadClear 1), as CombatService does on a native
    /// death: the aura's row is one, and left in the session it kept <see cref="KeepAuraAsync"/> from sending it again on
    /// the revive, while the client had dropped its effect with the dead body.
    /// </summary>
    public Task OnDiedAsync(GameSession session) => buffs.ClearOnDeathAsync(session);

    /// <summary>!aura: lists the candidates, or makes candidate n (1-based) or a BuffConfig row the aura and shows it on
    /// <paramref name="session"/> at once, whatever its level. A test aid, not original behavior.</summary>
    public async Task<string> AuraCommandAsync(GameSession session, string[] args)
    {
        if (args.Length == 0 || !int.TryParse(args[0], out int pick))
            return "Aura (TEST AID): !aura <n>  " + string.Join("  ", AuraCandidates.Select((c, i) => $"{i + 1}={c.Effect}"));
        int buff = pick >= 1 && pick <= AuraCandidates.Length ? AuraCandidates[pick - 1].Buff : pick;
        if (BuffConfig.Get(data, buff) is null) return $"No BuffConfig row {buff}.";
        foreach (var (old, _) in AuraCandidates.Append((_auraBuff, "")))
            if (BuffConfig.Get(data, old) is { } row && session.Buffs.Any(b => b.ConfigId == old))
                await buffs.RemoveGroupAsync(session, (int)row.BuffId);
        _auraBuff = buff;
        await buffs.AddDisplayOnlyAsync(session, buff, AuraMs);
        string name = AuraCandidates.FirstOrDefault(c => c.Buff == buff).Effect ?? "?";
        return $"Aura is now BuffConfig {buff} ({name}) until the server restarts.";
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Hybrid: {Name} is base level {Level}: RO1 aura shown (BuffConfig {Buff})")]
    private static partial void LogAura(ILogger log, string name, int level, int buff);
}
