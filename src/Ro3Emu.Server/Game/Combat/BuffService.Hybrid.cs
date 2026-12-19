using Ro3Emu.Server.Data.Config;

namespace Ro3Emu.Server.Game;

public sealed partial class BuffService
{
    /// <summary>
    /// Hybrid mode: a status rAthena runs (Blessing from the Healer) shown with the RO3 buff of the same skill. The icon,
    /// timer and effect are RO3's; the attributes stay rAthena's (its stats replace RO3's, CharacterStatsService), so the
    /// row's _kChangeAttri is applied at zero.
    /// </summary>
    public Task AddDisplayOnlyAsync(GameSession p, int configId, int durationMs) =>
        AddCoreAsync(p, configId, durationMs, p.Role?.Id ?? 0, null, new BuffAddOptions { AttributeMultiplier = 0 });

    /// <summary>Hybrid mode: the RO3 buffs of BuffConfig group <paramref name="buffGroup"/> (_iBuffID) end with the rAthena status.</summary>
    public async Task RemoveGroupAsync(GameSession p, int buffGroup)
    {
        var ending = p.Buffs.Where(b => !b.IsPassive && BuffConfig.Get(_data, b.ConfigId)?.BuffId == buffGroup).ToList();
        foreach (var buff in ending) await RemoveAsync(p, buff);
    }
}
