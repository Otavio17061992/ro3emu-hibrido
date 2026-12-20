using Microsoft.Extensions.Options;
using Romsg;
using Ro3Emu.Server.Game;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// Hybrid progression on the game loop: rAthena (RO1 pre-renewal) owns base/job level, EXP, status points, STR..LUK and
/// the derived stats; RO3 only shows them. ZC_STATUS 0x00BD, ZC_COUPLESTATUS 0x0141, ZC_STATUS_CHANGE 0x00BE,
/// ZC_PAR_CHANGE 0x00B0 and ZC_LONGLONGPAR_CHANGE 0x0ACB fill a per-account cache that 5066 (RoleBaseInfo), 5067
/// (BaseAttrInfo) and the stat sheet (31008/31048) read; an EXP gain floats as 31322. 31500 becomes CZ_STATUS_CHANGE
/// 0x00BB after the RO1 cost check; rAthena answers 0x00BC. Nothing is written to RO3's RoleProgress.
/// </summary>
public sealed partial class HybridProgression(
    RathenaLink link, CharacterService character, IOptions<ServerOptions> options, ILogger<HybridProgression> log) : IHybridProgression
{
    /// <summary>Diagnostic trace of the progression bridge, appended while the link is on (below 2 MB). Not game rules.</summary>
    private readonly string? _tracePath = link.Enabled ? Path.Combine(options.Value.DataDir, "rathena", "hybrid-progression.log") : null;

    private void Trace(string? account, string text)
    {
        if (_tracePath == null) return;
        try
        {
            var file = new FileInfo(_tracePath);
            if (file.Exists && file.Length > 2 * 1024 * 1024) file.Delete();
            File.AppendAllText(_tracePath, $"{DateTime.Now:HH:mm:ss.fff} {account ?? "-"} {text}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>What one tick's progression events changed, published once by <see cref="PublishAsync"/>.</summary>
    public sealed class ProgressionChange
    {
        public bool BaseInfo, StatPlan, Stats, ShowStatChange, ForceStatPlanResync;
        public long BaseExpGain, JobExpGain;

        public bool Any => BaseInfo || StatPlan || Stats || BaseExpGain > 0 || JobExpGain > 0;
    }

    private sealed class AccountProgressionState
    {
        public int BaseLevel = 1, JobLevel = 1, LastBaseExpLevel, LastJobExpLevel, StatusPoints, SkillPoints;
        public bool HasBaseLevel, HasJobLevel, HasBaseExp, HasJobExp, HasStatus, PendingStatsRefresh;
        public long BaseExp, NextBaseExp, PreviousNextBaseExp, JobExp, NextJobExp, PreviousNextJobExp;
        public readonly int[] BaseStats = [1, 1, 1, 1, 1, 1];
        public readonly int[] BonusStats = new int[Ro1StatRules.StatCount];
        public readonly int[] NeededPoints = [2, 2, 2, 2, 2, 2];
        public int Atk1, Atk2, Matk1, Matk2, Def1, Def2, Mdef1, Mdef2, Hit, Flee1, Flee2, Crit, Amotion, WalkSpeedMs;
    }

    private readonly Dictionary<string, AccountProgressionState> _states = new(StringComparer.OrdinalIgnoreCase);

    private AccountProgressionState State(string account)
    {
        if (!_states.TryGetValue(account, out var st)) _states[account] = st = new AccountProgressionState();
        return st;
    }

    public bool OwnsProgression(GameSession s) => s.Account is { } acc && link.Player(acc) != null;

    public void Clear(string account) => _states.Remove(account);

    /// <summary>The account's rAthena base level (0 without an rAthena player).</summary>
    public int BaseLevel(string account) =>
        link.Player(account) is not { } player ? 0 : _states.TryGetValue(account, out var st) ? EffectiveBaseLevel(st, player) : player.Character.Level;

    private static int EffectiveBaseLevel(AccountProgressionState st, RathenaPlayer player) => st.HasBaseLevel ? st.BaseLevel : player.Character.Level;

    private static int EffectiveJobLevel(AccountProgressionState st, RathenaPlayer player) => st.HasJobLevel ? st.JobLevel : player.Character.JobLevel;

    /// <summary>STR..LUK index of SP_STR..SP_LUK, or -1.</summary>
    private static int StatIndex(long sp) => sp is >= RathenaEvents.SpStr and <= RathenaEvents.SpLuk ? (int)(sp - RathenaEvents.SpStr) : -1;

    // ---- 5066 / 5067 / stat sheet ----

    public void ApplyBaseInfo(GameSession s, RoleBaseInfo info)
    {
        if (s.Account is not { } acc || link.Player(acc) is not { } player)
        {
            Trace(s.Account, $"5066 native: knows={s.Account != null && link.Knows(s.Account)} player={s.Account != null && link.Player(s.Account) != null}");
            return;
        }
        var st = _states.GetValueOrDefault(acc);
        Trace(acc, $"5066 hybrid: rathena lv {player.Character.Level}/{player.Character.JobLevel} state={(st == null ? "none" : $"{st.BaseLevel}/{st.JobLevel} exp {st.BaseExp}/{st.NextBaseExp}")}");
        info.Level = Math.Max(1, st != null ? EffectiveBaseLevel(st, player) : player.Character.Level);
        info.JobLevel = Math.Max(1, st != null ? EffectiveJobLevel(st, player) : player.Character.JobLevel);
        if (st == null) return;
        info.Exp = Ro1StatRules.ScaleExp(st.BaseExp, st.NextBaseExp, character.BaseExpNeed(info.Level));
        info.JobExp = Ro1StatRules.ScaleExp(st.JobExp, st.NextJobExp, character.JobExpNeed(info.Career, info.JobLevel));
    }

    public BaseAttrInfo? BuildAttr(GameSession s)
    {
        if (!OwnsProgression(s) || s.Account is not { } acc)
        {
            Trace(s.Account, "5067 native");
            return null;
        }
        var st = State(acc);
        Trace(acc, $"5067 hybrid: stats {string.Join(',', st.BaseStats)} points {st.StatusPoints} hasStatus={st.HasStatus}");
        var plan = BuildPlan(st);
        var info = new BaseAttrInfo { CurPlanIndex = 0, AllAttrPoints = st.StatusPoints + plan.UsedAttrPoints };
        info.AllPlanBaseProperty[0] = plan;
        return info;
    }

    /// <summary>
    /// The single RO1 plan: rAthena's base STR..LUK and free points. The panel shows "remaining" as allAttrPoints less
    /// what the values cost by RO3's own BasePointConfig, so the used points are priced that way (CharacterService.StatCost)
    /// and allAttrPoints is rAthena's free points plus them: the panel then shows rAthena's free points (inferred from
    /// the panel showing 605 for 69 free RO1 points while RO1 prices were sent).
    /// </summary>
    private PlanBaseProperty BuildPlan(AccountProgressionState st) => ProjectPlan(st, st.BaseStats, 0);

    private PlanBaseProperty ProjectPlan(AccountProgressionState st, int[] stats, int pendingCost)
    {
        var plan = new PlanBaseProperty
        {
            AttrPoints = Math.Max(0, st.StatusPoints - pendingCost), UsedAttrPoints = stats.Sum(character.StatCost),
        };
        for (int i = 0; i < Ro1StatRules.StatCount; i++) plan.BaseProperty[Ro1StatRules.AttrStr + i] = stats[i];
        return plan;
    }

    public StatSheet? BuildStats(GameSession s)
    {
        if (s.Account is not { } acc || link.Player(acc) is not { } player || !_states.TryGetValue(acc, out var st) || !st.HasStatus) return null;
        var sheet = new StatSheet();
        void Set(int id, long data, long @base)
        {
            sheet.Data[id] = data;
            sheet.Base[id] = @base;
        }
        for (int i = 0; i < Ro1StatRules.StatCount; i++) Set(Ro1StatRules.AttrStr + i, st.BaseStats[i] + st.BonusStats[i], st.BaseStats[i]);
        Set(AttributeId.MaxHp, 1, 1); // replaced by CharacterStatsService.ApplyHpSp from HybridCombat.GetVitals
        Set(AttributeId.MaxSp, 1, 1);
        Set(AttributeId.Atk, st.Atk1 + st.Atk2, st.Atk1);
        Set(AttributeId.Matk, st.Matk1, st.Matk2);
        Set(AttributeId.Def, st.Def1 + st.Def2, st.Def1 + st.Def2);
        Set(AttributeId.Mdef, st.Mdef1 + st.Mdef2, st.Mdef1 + st.Mdef2);
        Set(AttributeId.Hit, st.Hit, st.Hit);
        Set(AttributeId.Flee, st.Flee1, st.Flee1);
        Set(AttributeId.Cri, st.Crit, st.Crit);
        // Match RO3's walk speed to rAthena's SP_SPEED once received so neither side outruns the other
        long speed = st.WalkSpeedMs > 0 ? Ro1StatRules.WalkSpeedToRo3(st.WalkSpeedMs) : RoleSessionService.DefaultSpeed;
        Set(AttributeId.Speed, speed, speed);
        int aspd = Ro1StatRules.AmotionToAspd(st.Amotion);
        Set(AttributeId.BaseAspd, aspd, aspd);
        int level = EffectiveBaseLevel(st, player);
        Set(AttributeId.Level, level, level);
        return sheet;
    }

    // ---- rAthena events (HybridSync.Dispatch, on the loop) ----

    /// <summary>ZC_STATUS 0x00BD: the whole status window. Bonuses come only from 0x0141 and are kept.</summary>
    public void ApplyFullStatus(string account, RathenaPlayer player, FullStatusLoadedEvent ev, ProgressionChange change)
    {
        var st = State(account);
        SeedLevels(st, player);
        st.StatusPoints = ev.StatusPoints;
        (st.BaseStats[0], st.BaseStats[1], st.BaseStats[2], st.BaseStats[3], st.BaseStats[4], st.BaseStats[5]) = (ev.Str, ev.Agi, ev.Vit, ev.Int, ev.Dex, ev.Luk);
        (st.NeededPoints[0], st.NeededPoints[1], st.NeededPoints[2]) = (ev.NeededStr, ev.NeededAgi, ev.NeededVit);
        (st.NeededPoints[3], st.NeededPoints[4], st.NeededPoints[5]) = (ev.NeededInt, ev.NeededDex, ev.NeededLuk);
        (st.Atk1, st.Atk2, st.Matk1, st.Matk2, st.Def1, st.Def2) = (ev.Atk1, ev.Atk2, ev.Matk1, ev.Matk2, ev.Def1, ev.Def2);
        (st.Mdef1, st.Mdef2, st.Hit, st.Flee1, st.Flee2, st.Crit, st.Amotion) = (ev.Mdef1, ev.Mdef2, ev.Hit, ev.Flee1, ev.Flee2, ev.Crit, ev.Aspd);
        st.HasStatus = true;
        change.BaseInfo = change.StatPlan = change.Stats = true;
        Trace(account, $"0x00BD: points {ev.StatusPoints} stats {string.Join(',', st.BaseStats)} amotion {ev.Aspd}");
    }

    private static void SeedLevels(AccountProgressionState st, RathenaPlayer player)
    {
        if (!st.HasBaseLevel) (st.BaseLevel, st.HasBaseLevel) = (Math.Max(1, player.Character.Level), true);
        if (!st.HasJobLevel) (st.JobLevel, st.HasJobLevel) = (Math.Max(1, player.Character.JobLevel), true);
    }

    /// <summary>ZC_COUPLESTATUS 0x0141: one of STR..LUK with its bonus (battle status minus base).</summary>
    public void ApplyCoupleStatus(string account, RathenaPlayer player, CoupleStatusChangedEvent ev, ProgressionChange change)
    {
        int i = StatIndex(ev.StatusType);
        if (i < 0) return;
        var st = State(account);
        SeedLevels(st, player);
        st.BaseStats[i] = ev.BaseValue;
        st.BonusStats[i] = ev.BonusValue;
        st.HasStatus = true;
        change.StatPlan = change.Stats = true;
    }

    /// <summary>ZC_STATUS_CHANGE 0x00BE: the cost of the next point of one stat (SP_USTR..SP_ULUK).</summary>
    public void ApplyUpgradeCost(string account, StatusUpgradeCostChangedEvent ev, ProgressionChange change)
    {
        if (ev.StatusId is < RathenaEvents.SpUStr or > RathenaEvents.SpULuk) return;
        State(account).NeededPoints[ev.StatusId - RathenaEvents.SpUStr] = ev.NeededPoints;
        change.StatPlan = true;
    }

    /// <summary>ZC_STATUS_CHANGE_ACK 0x00BC: rAthena's answer to 0x00BB. A refusal resends 5067 so the panel drops its preview.</summary>
    public void ApplyStatusAck(string account, StatusChangeAckEvent ev, ProgressionChange change)
    {
        int i = StatIndex(ev.StatusId);
        if (!ev.Ok || i < 0)
        {
            LogRaiseRefused(log, account, ev.StatusId);
            change.StatPlan = change.ForceStatPlanResync = true;
            return;
        }
        State(account).BaseStats[i] = ev.Value;
        change.StatPlan = change.Stats = change.ShowStatChange = true;
    }

    /// <summary>ZC_NOTIFY_EFFECT 0x019B: the player's own base or job level-up effect.</summary>
    public static void ApplyUnitEffect(RathenaPlayer player, UnitEffectEvent ev, ProgressionChange change)
    {
        if (ev.Aid == player.Character.AccountId && ev.EffectId is RathenaEvents.EffectBaseLevelUp or RathenaEvents.EffectJobLevelUp)
            change.BaseInfo = true;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Hybrid: rAthena refused raising status {Status} of {Account}")]
    private static partial void LogRaiseRefused(ILogger log, string account, ushort status);

    [LoggerMessage(Level = LogLevel.Information, Message = "Hybrid: {Name} raises stats to {Stats} for {Cost} RO1 points: {Result}")]
    private static partial void LogAllocate(ILogger log, string? name, string stats, int cost, int result);
}
