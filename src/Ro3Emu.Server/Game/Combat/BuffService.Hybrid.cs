using Romsg;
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

    /// <summary>
    /// Hybrid mode: play a BuffBehaviorConfig effect (the cast glow of Blessing, Increase AGI) on the player, seen by the
    /// player and its viewers. RO3's own BuffConfig rows of these skills carry no start effect (_kStartEffect is empty);
    /// the client shows a widget's BuffBehaviorConfig row through LC_BuffDisplay_Component (WidgetUpdateNotify 31130,
    /// configId = the row, expireTime the end; the component drops it once expired). (inferred: the skill's own server
    /// sends the widget)
    /// </summary>
    public Task PlayDisplayEffectAsync(GameSession p, int behaviorId, int durationMs)
    {
        if (p.Role is not { } role) return Task.CompletedTask;
        var widget = new WidgetInfo
        {
            WidgetGuid = Interlocked.Increment(ref _guids), SourceGuid = role.Id, ConfigId = behaviorId,
            ExpireTime = _loop.NowMs + durationMs, PileCount = 1,
        };
        return ToPlayerAndViewersAsync(p, WidgetUpdate, new WidgetUpdateNotify { UnitId = role.Id, Widgets = { widget } });
    }

    /// <summary>Hybrid mode: the RO3 buffs of BuffConfig group <paramref name="buffGroup"/> (_iBuffID) end with the rAthena status.</summary>
    public async Task RemoveGroupAsync(GameSession p, int buffGroup)
    {
        var ending = p.Buffs.Where(b => !b.IsPassive && BuffConfig.Get(_data, b.ConfigId)?.BuffId == buffGroup).ToList();
        foreach (var buff in ending) await RemoveAsync(p, buff);
    }
}
