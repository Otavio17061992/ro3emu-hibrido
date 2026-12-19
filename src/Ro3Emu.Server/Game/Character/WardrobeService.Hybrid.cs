using Romsg;
using Ro3Emu.Server.Data.Config;

namespace Ro3Emu.Server.Game;

public sealed partial class WardrobeService
{
    /// <summary>
    /// Hybrid mode: the hair rAthena set (the RO1 Stylist, @hairstyle) worn as an RO3 hair. Only a default hair of the
    /// role's sex (WardRobeConfig _iDefaultLightUp, the create screen's hairs) is taken; a missing ownership row is lit
    /// for good, as LoginAsync does for a new role. Saved like a wardrobe change and shown to the viewers.
    /// </summary>
    public async Task<bool> WearHybridHairAsync(GameSession session, int appearanceId)
    {
        using var _ = await CharacterService.Lock(session);
        if (session.Role == null || session.Profile.Wardrobe is not { } now) return false;
        if (now.CurUseAppearances.TryGetValue(HairSlot, out int worn) && worn == appearanceId) return true;
        if (WardRobeConfig.Get(_data, appearanceId) is not { } row || row.Type != HairSlot || row.DefaultLightUp <= 0)
            return false;
        if (Validate(session, now, appearanceId, requireOwned: false) != 0) return false;
        var next = now.Clone();
        if (!next.AllLightUpAppearances.ContainsKey(appearanceId))
            next.AllLightUpAppearances[appearanceId] = new DBAppearanceInfo { AppearanceId = appearanceId, OverdueTimeMs = 0 };
        next.CurUseAppearances[HairSlot] = appearanceId;
        await CommitAsync(session, next, visible: true);
        _log.LogInformation("{Name} wears hair {Hair} from rAthena", session.Role.Name, appearanceId);
        return true;
    }
}
