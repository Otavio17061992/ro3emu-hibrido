using System.Collections.Frozen;
using Romsg;
using Ro3Emu.Server.Data;
using Ro3Emu.Server.Data.Config;
using Ro3Emu.Server.Game;
using Ro3Emu.Server.Game.Bots;
using Ro3Emu.ClientHooks;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// The player's own rAthena status icons and looks, drawn with RO3's pieces:
/// <list type="bullet">
/// <item>a status icon (0x0983 / 0x0196; the Healer's Blessing and Increase AGI) becomes the RO3 buff of the same skill,
/// display only (<see cref="BuffService.AddDisplayOnlyAsync"/>), at the RO1 level clamped to the RO3 rows, with the
/// skill's glow when RO3 has one (<see cref="ShowSkillGlowAsync"/>);</item>
/// <item>a hair style (0x01D7 LOOK_HAIR; the Stylist, @hairstyle) becomes the RO3 default hair of the same rank: RO1
/// style n is the n-th hair (id order) of the role's sex, wrapping when RO1 has more (inferred mapping).</item>
/// </list>
/// Hair and clothes colors have no RO3 table: the client tints the RO3 hair and body (Ro3Emu.ClientHooks ColorTint), told
/// on 77022 (<see cref="HybridTintProtocol"/>) with every player of the scene whenever one changes or arrives.
/// </summary>
public sealed partial class HybridLooks(
    BuffService buffs, CombatService combat, WardrobeService wardrobe, GameData data, RathenaLink link, SessionRegistry sessions, ILogger<HybridLooks> log)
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

    /// <summary>The last 0x01D7 colors per account, with the rAthena player they came on: a Stylist preview (changelook) is
    /// never saved, so it must not outlive that login.</summary>
    private readonly Dictionary<string, (RathenaPlayer Player, int HairColor, int ClothesColor)> _colors = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The RO1 hair and clothes colors of an account: the last 0x01D7 of this login, else the character list's
    /// palettes, which hold the saved colors (0 = none).</summary>
    public (int HairColor, int ClothesColor) Colors(string account)
    {
        if (link.Player(account) is not { } player) return (0, 0);
        if (_colors.TryGetValue(account, out var c) && ReferenceEquals(c.Player, player)) return (c.HairColor, c.ClothesColor);
        return (player.Character.HairColor, player.Character.ClothesColor);
    }

    private void SetColors(string account, int hair, int clothes)
    {
        if (link.Player(account) is { } player) _colors[account] = (player, hair, clothes);
    }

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
        // the skill's glow: RO3 draws it as the cast's hit effect, the buff has none
        await ShowSkillGlowAsync(session, icon.Base + level);
        LogStatus(log, session.Role.Name, ev.Efst, icon.Base + level, ms);
    }

    private long _glowHits;

    /// <summary>
    /// The glow of a support skill rAthena cast on the player (the Healer's Blessing, Increase AGI). RO3 draws it as the
    /// skill's hit effect (EffectData show*100+k with m_kActionDamge: 1400102 fx_buff_angelblessing, 1401004
    /// fx_buff_increaseagi), played on the units a 31101 SkillHit names; the buff carries none (BuffConfig _kStartEffect is
    /// empty). The same zero-value DamageShare entry as a RO3 buff-only cast (CombatEffectsService.ShowBuffHitAsync), with
    /// the player as its own source. Nothing is sent when the show has no drawn hit entry (CombatService.BuffHitEffect).
    /// </summary>
    private Task ShowSkillGlowAsync(GameSession p, int skillConfigId)
    {
        if (p.Role is not { } role || SkillConfig.Get(data, skillConfigId) is not { } skill
            || combat.BuffHitEffect(skill.ScriptShow) is not (> 0 and var show)) return Task.CompletedTask;
        var hit = new SkillHitInfo
        {
            SrcID = role.Id, SkillId = skillConfigId, ShowPoint = show, Split = 1, SessionId = Interlocked.Increment(ref _glowHits),
            Dsts = { new DamageInfo { DstID = role.Id, DamageType = DamageType.DamageShare, HitResult = DamageHitResult.Normal, DstElement = 1 } },
        };
        return combat.ToPlayerAndViewersAsync(p, CombatService.SkillHit, hit);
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
                SetColors(account, ev.Value, Colors(account).ClothesColor);
                await PublishSceneAsync(session.SceneEntry);
                break;
            case RathenaEvents.LookClothesColor:
                SetColors(account, Colors(account).HairColor, ev.Value);
                await PublishSceneAsync(session.SceneEntry);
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

    /// <summary>Scene.Loaded: the arrival learns the scene's colors and the scene the arrival's.</summary>
    public Task OnSceneLoadedAsync(GameSession session) => PublishSceneAsync(session.SceneEntry);

    /// <summary>Every player of <paramref name="scene"/> gets the colors of all of them (a scene holds few players here).</summary>
    private async Task PublishSceneAsync(long scene)
    {
        var here = sessions.Players().Where(p => p.Role != null && p.SceneEntry == scene && !p.SceneLoading).ToList();
        var entries = new List<HybridTintEntry>();
        foreach (var p in here)
        {
            if (p.Account is not { } account || p.Role is not { } role) continue;
            var (hair, clothes) = Colors(account);
            if (hair > 0 || clothes > 0) entries.Add(new HybridTintEntry(role.Id, Byte(hair), Byte(clothes)));
        }
        var body = HybridTintProtocol.Encode(entries);
        foreach (var p in here.Where(p => p.ReceivesMessages)) await p.SendGameRawAsync(HybridTintProtocol.DownMsgId, body);
    }

    private static byte Byte(int value) => (byte)Math.Clamp(value, 0, byte.MaxValue);

    public void Clear(string account) => _colors.Remove(account);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Hybrid: {Name} status {Efst} shown as RO3 buff {Buff} for {Ms} ms")]
    private static partial void LogStatus(ILogger log, string name, ushort efst, int buff, int ms);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Hybrid: {Name} rAthena hair {Style} (RO3 {Hair}) not worn")]
    private static partial void LogHairRefused(ILogger log, string name, int style, int hair);
}
