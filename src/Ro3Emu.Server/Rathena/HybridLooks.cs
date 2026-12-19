using System.Collections.Frozen;
using Ro3Emu.Server.Data;
using Ro3Emu.Server.Game;
using Ro3Emu.Server.Game.Bots;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// The player's own rAthena status icons and looks, drawn with RO3's pieces:
/// <list type="bullet">
/// <item>a status icon (0x0983 / 0x0196; the Healer's Blessing and Increase AGI) becomes the RO3 buff of the same skill,
/// display only (<see cref="BuffService.AddDisplayOnlyAsync"/>), at the RO1 level clamped to the RO3 rows;</item>
/// <item>a hair style (0x01D7 LOOK_HAIR; the Stylist, @hairstyle) becomes the RO3 default hair of the same rank: RO1
/// style n is the n-th hair (id order) of the role's sex, wrapping when RO1 has more (inferred mapping).</item>
/// </list>
/// Hair and clothes colors have no RO3 table; they are kept for the client tint (inferred: not drawn yet).
/// </summary>
public sealed partial class HybridLooks(BuffService buffs, WardrobeService wardrobe, GameData data, ILogger<HybridLooks> log)
{
    /// <summary>
    /// status.hpp efst_type → BuffConfig row of level 1 less one (row = base + level) and the highest RO3 level. RO3 rows by
    /// icon: icon_buff_acolyte_blessing 1400101-1400110, icon_buff_acolyte_increase_agi 1401001-1401010, and so on.
    /// </summary>
    private static readonly FrozenDictionary<ushort, (int Base, int MaxLevel)> Icons = new Dictionary<ushort, (int, int)>
    {
        [9] = (1401500, 5),    // EFST_ANGELUS → Angelus
        [10] = (1400100, 10),  // EFST_BLESSING → Blessing
        [12] = (1401000, 10),  // EFST_INC_AGI → Increase AGI
        [15] = (1411900, 10),  // EFST_IMPOSITIO → Impositio Manus
        [16] = (1412300, 5),   // EFST_SUFFRAGIUM → Suffragium
        [17] = (1411300, 1),   // EFST_ASPERSIO → Aspersio
        [19] = (1411700, 5),   // EFST_KYRIE → Kyrie Eleison
        [20] = (1410500, 5),   // EFST_MAGNIFICAT → Magnificat
        [21] = (1410600, 10),  // EFST_GLORIA → Gloria
        [23] = (1610500, 5),   // EFST_ADRENALINE → Adrenaline Rush
        [61] = (1140700, 5),   // EFST_PROVIDENCE → Providence
        [110] = (1420100, 10), // EFST_ASSUMPTIO → Assumptio
        [116] = (1320100, 3),  // EFST_WINDWALK → Wind Walker (inferred: the closest RO3 icon)
    }.ToFrozenDictionary();

    private readonly Dictionary<string, (int HairColor, int ClothesColor)> _colors = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The last RO1 hair and clothes colors of an account (0 = none seen), for the client tint.</summary>
    public (int HairColor, int ClothesColor) Colors(string account) => _colors.GetValueOrDefault(account);

    public async Task ApplyStatusAsync(GameSession session, StatusIconEvent ev)
    {
        if (session.Role == null || !Icons.TryGetValue(ev.Efst, out var icon)) return;
        int group = icon.Base / 100;
        if (!ev.On)
        {
            await buffs.RemoveGroupAsync(session, group);
            return;
        }
        int level = Math.Clamp(ev.Val1, 1, icon.MaxLevel);
        // 0x0196 starts carry no time; rAthena sends 9999 ms for an endless status (clif_status_change_sub).
        int ms = ev.RemainMs > 0 ? ev.RemainMs : 9999;
        await buffs.AddDisplayOnlyAsync(session, icon.Base + level, ms);
        LogStatus(log, session.Role.Name, ev.Efst, icon.Base + level, ms);
    }

    public async Task ApplySpriteAsync(GameSession session, SpriteChangedEvent ev)
    {
        if (session.Role is not { } role || session.Account is not { } account) return;
        switch (ev.LookType)
        {
            case RathenaEvents.LookHair:
                if (HairFor(role.Sex, ev.Value) is not int hair) return;
                if (!await wardrobe.WearHybridHairAsync(session, hair)) LogHairRefused(log, role.Name, ev.Value, hair);
                break;
            case RathenaEvents.LookHairColor:
                _colors[account] = (ev.Value, Colors(account).ClothesColor);
                break;
            case RathenaEvents.LookClothesColor:
                _colors[account] = (Colors(account).HairColor, ev.Value);
                break;
        }
    }

    /// <summary>RO1 style n (1-based) → the RO3 default hair of that rank for the sex (1 male, 2 female); null without hairs.</summary>
    internal int? HairFor(int sex, int ro1Style)
    {
        int[] hairs = BotLooks.DefaultHairs(data, sex);
        if (hairs.Length == 0 || ro1Style <= 0) return null;
        return hairs[(ro1Style - 1) % hairs.Length];
    }

    public void Clear(string account) => _colors.Remove(account);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Hybrid: {Name} status {Efst} shown as RO3 buff {Buff} for {Ms} ms")]
    private static partial void LogStatus(ILogger log, string name, ushort efst, int buff, int ms);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Hybrid: {Name} rAthena hair {Style} (RO3 {Hair}) not worn")]
    private static partial void LogHairRefused(ILogger log, string name, int style, int hair);
}
