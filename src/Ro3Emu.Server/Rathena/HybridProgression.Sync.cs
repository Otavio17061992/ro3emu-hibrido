using Romsg;
using Ro3Emu.Server.Accounts;
using Ro3Emu.Server.Game;

namespace Ro3Emu.Server.Rathena;

public sealed partial class HybridProgression
{
    /// <summary>A progression value of ZC_PAR_CHANGE 0x00B0 or ZC_LONGLONGPAR_CHANGE 0x0ACB (clif.cpp clif_updatestatus).</summary>
    public void ApplyStatParam(string account, RathenaPlayer player, StatParamChangedEvent ev, ProgressionChange change)
    {
        var st = State(account);
        int clamped = (int)Math.Clamp(ev.Value, 0, int.MaxValue);
        switch (ev.VarId)
        {
            case RathenaEvents.SpSpeed when clamped > 0:
                st.WalkSpeedMs = clamped;
                change.Stats = true;
                break;
            case RathenaEvents.SpBaseLevel:
                (st.PreviousNextBaseExp, st.BaseLevel, st.HasBaseLevel) = (st.NextBaseExp, Math.Max(1, clamped), true);
                change.BaseInfo = change.Stats = change.ShowStatChange = true;
                break;
            case RathenaEvents.SpJobLevel:
                (st.PreviousNextJobExp, st.JobLevel, st.HasJobLevel) = (st.NextJobExp, Math.Max(1, clamped), true);
                change.BaseInfo = true;
                break;
            case RathenaEvents.SpStatusPoint:
                st.StatusPoints = clamped;
                change.StatPlan = true;
                break;
            case RathenaEvents.SpSkillPoint: st.SkillPoints = clamped; break; // kept for Phase 6 (RoleBaseInfo has no job point field)
            case RathenaEvents.SpNextBaseExp:
                (st.PreviousNextBaseExp, st.NextBaseExp) = (st.NextBaseExp > 0 ? st.NextBaseExp : ev.Value, Math.Max(0, ev.Value));
                change.BaseInfo = true;
                break;
            case RathenaEvents.SpNextJobExp:
                (st.PreviousNextJobExp, st.NextJobExp) = (st.NextJobExp > 0 ? st.NextJobExp : ev.Value, Math.Max(0, ev.Value));
                change.BaseInfo = true;
                break;
            case RathenaEvents.SpBaseExp: ApplyBaseExp(st, player, ev.Value, change); break;
            case RathenaEvents.SpJobExp: ApplyJobExp(st, player, ev.Value, change); break;
            case >= RathenaEvents.SpStr and <= RathenaEvents.SpLuk:
                st.BaseStats[ev.VarId - RathenaEvents.SpStr] = clamped;
                change.StatPlan = change.Stats = true;
                break;
            default:
                if (ApplyDerived(st, ev.VarId, (int)Math.Clamp(ev.Value, int.MinValue, int.MaxValue))) change.Stats = true;
                break;
        }
    }

    /// <summary>SP_ATK1..SP_ASPD of 0x00B0, the same values as their 0x00BD fields.</summary>
    private static bool ApplyDerived(AccountProgressionState st, ushort varId, int v)
    {
        switch (varId)
        {
            case RathenaEvents.SpAttack1: st.Atk1 = v; break;
            case RathenaEvents.SpAttack2: st.Atk2 = v; break;
            case RathenaEvents.SpMatk1: st.Matk1 = v; break;
            case RathenaEvents.SpMatk2: st.Matk2 = v; break;
            case RathenaEvents.SpDef1: st.Def1 = v; break;
            case RathenaEvents.SpDef2: st.Def2 = v; break;
            case RathenaEvents.SpMdef1: st.Mdef1 = v; break;
            case RathenaEvents.SpMdef2: st.Mdef2 = v; break;
            case RathenaEvents.SpHit: st.Hit = v; break;
            case RathenaEvents.SpFlee1: st.Flee1 = v; break;
            case RathenaEvents.SpFlee2: st.Flee2 = v; break;
            case RathenaEvents.SpCritical: st.Crit = v; break;
            case RathenaEvents.SpAspd: st.Amotion = v; break;
            default: return false;
        }
        st.HasStatus = true;
        return true;
    }

    /// <summary>
    /// SP_BASEEXP. The first value (login) is only a baseline: no 31322. A level-up (pc.cpp pc_checkbaselevelup sends
    /// SP_BASELEVEL, then SP_BASEEXP, then SP_NEXTBASEEXP) wraps the EXP, so it is checked before a plain increase; a
    /// decrease (death penalty) is no gain.
    /// </summary>
    private static void ApplyBaseExp(AccountProgressionState st, RathenaPlayer player, long value, ProgressionChange change)
    {
        int level = EffectiveBaseLevel(st, player);
        if (st.HasBaseExp) change.BaseExpGain += ExpGain(st.BaseExp, value, st.PreviousNextBaseExp, level > st.LastBaseExpLevel);
        (st.BaseExp, st.HasBaseExp, st.LastBaseExpLevel) = (Math.Max(0, value), true, level);
        change.BaseInfo = true;
    }

    private static void ApplyJobExp(AccountProgressionState st, RathenaPlayer player, long value, ProgressionChange change)
    {
        int level = EffectiveJobLevel(st, player);
        if (st.HasJobExp) change.JobExpGain += ExpGain(st.JobExp, value, st.PreviousNextJobExp, level > st.LastJobExpLevel);
        (st.JobExp, st.HasJobExp, st.LastJobExpLevel) = (Math.Max(0, value), true, level);
        change.BaseInfo = true;
    }

    private static long ExpGain(long before, long now, long previousNext, bool leveledUp)
    {
        if (leveledUp) return Math.Max(0, previousNext - before) + Math.Max(0, now);
        return now > before ? now - before : 0;
    }

    // ---- publishing (posted by HybridSync.Drain) ----

    /// <summary>5066, 5067, the 31322 EXP float and the stat sheet (31008/31048), once per tick. During a scene load the
    /// stat sheet waits for <see cref="OnSceneLoadedAsync"/>.</summary>
    public async Task PublishAsync(GameSession s, ProgressionChange change)
    {
        if (s.Role == null || s.Progress == null || s.Account is not { } acc) return;
        Trace(acc, $"publish base={change.BaseInfo} plan={change.StatPlan} stats={change.Stats} exp+{change.BaseExpGain}/{change.JobExpGain} loading={s.SceneLoading}");
        if (change.BaseInfo) await character.SyncBaseInfoAsync(s);
        if (change.StatPlan)
        {
            if (change.ForceStatPlanResync) s.Synced.Remove(CharacterService.BaseAttrSync); // an unchanged 5067 is otherwise skipped
            await character.SendStatPlanAsync(s);
        }
        if (s.SceneLoading || !s.ReceivesMessages)
        {
            if (change.Stats) State(acc).PendingStatsRefresh = true;
            return;
        }
        if (change.BaseExpGain > 0 || change.JobExpGain > 0)
        {
            var notify = new GetRewardNotify { TargetUid = s.Role.Id, RewardType = { 1 } };
            character.AddVirtualReward(notify, ItemId.BaseExp, change.BaseExpGain); // rAthena's real gain, not the scaled bar
            character.AddVirtualReward(notify, ItemId.JobExp, change.JobExpGain);
            await s.SendGameAsync(CharacterService.GetRewardNotify, notify);
        }
        if (!change.Stats) return;
        State(acc).PendingStatsRefresh = false;
        await character.SendStatsAsync(s, change.ShowStatChange);
    }

    /// <summary>Scene.Loaded: a stat change held during the load.</summary>
    public async Task OnSceneLoadedAsync(GameSession s)
    {
        if (!OwnsProgression(s) || s.Role == null || s.Progress == null || s.Account is not { } acc) return;
        if (!_states.TryGetValue(acc, out var st) || !st.PendingStatsRefresh) return;
        st.PendingStatsRefresh = false;
        await character.RefreshStatsAsync(s);
    }

    /// <summary>Scene.Resync: the client asked for everything again.</summary>
    public async Task OnSceneResyncAsync(GameSession s)
    {
        if (!OwnsProgression(s) || s.Role == null || s.Progress == null || s.Account is not { } acc || !_states.TryGetValue(acc, out var st)) return;
        st.PendingStatsRefresh = false;
        await character.SyncBaseInfoAsync(s);
        await character.SendStatPlanAsync(s);
        await character.RefreshStatsAsync(s);
    }

    // ---- client requests ----

    /// <summary>
    /// 31500 AllocateAttrPointReq: six absolute values for plan 0. RO1 forbids lowering a stat, caps it at 99 and charges
    /// <see cref="Ro1StatRules.RaiseCost"/>; a valid raise goes to rAthena as one CZ_STATUS_CHANGE 0x00BB per stat with its
    /// amount (pc_statusup honors amount > 1), whose answers (0x00BC, 0x00BE, 0x00B0) update the cache.
    /// </summary>
    public async Task<bool> TryAllocateAsync(GameSession s, AllocateAttrPointReq req)
    {
        if (s.Account is not { } acc || link.Player(acc) is not { } player) return false;
        var st = State(acc);
        if (s.Role == null || s.Dead || s.SceneLoading) return await ReplyAllocateAsync(s, req, ErrorCodes.SkillBadState, BuildPlan(st));
        if (req.PlanIndex != 0 || req.Points.Keys.Any(k => k is < Ro1StatRules.AttrStr or > Ro1StatRules.AttrLuk))
            return await ReplyAllocateAsync(s, req, ErrorCodes.Parameter, BuildPlan(st));
        var wanted = (int[])st.BaseStats.Clone();
        foreach (var (stat, value) in req.Points) wanted[stat - Ro1StatRules.AttrStr] = value;
        int cost = 0;
        for (int i = 0; i < Ro1StatRules.StatCount; i++)
        {
            if (wanted[i] < st.BaseStats[i] || (wanted[i] > st.BaseStats[i] && wanted[i] > Ro1StatRules.MaxStat)) return await RefuseAllocateAsync(s, req, ErrorCodes.Parameter, st);
            cost += Ro1StatRules.RaiseCost(st.BaseStats[i], wanted[i]);
        }
        if (cost == 0) return await ReplyAllocateAsync(s, req, 0, BuildPlan(st));
        if (cost > st.StatusPoints) return await RefuseAllocateAsync(s, req, ErrorCodes.StatPointsShort, st);
        for (int i = 0; i < Ro1StatRules.StatCount; i++)
            if (wanted[i] > st.BaseStats[i]) player.RaiseStat((ushort)(RathenaEvents.SpStr + i), (byte)(wanted[i] - st.BaseStats[i]));
        LogAllocate(log, s.Role.Name, string.Join(',', wanted), cost, 0);
        return await ReplyAllocateAsync(s, req, 0, ProjectPlan(st, wanted, cost));
    }

    private async Task<bool> RefuseAllocateAsync(GameSession s, AllocateAttrPointReq req, int code, AccountProgressionState st)
    {
        LogAllocate(log, s.Role?.Name, string.Join(',', req.Points.Select(p => $"{p.Key}={p.Value}")), 0, code);
        await ReplyAllocateAsync(s, req, code, BuildPlan(st));
        s.Synced.Remove(CharacterService.BaseAttrSync); // the panel previewed RO3's costs: resend rAthena's values
        await character.SendStatPlanAsync(s);
        return true;
    }

    private static async Task<bool> ReplyAllocateAsync(GameSession s, AllocateAttrPointReq req, int code, PlanBaseProperty plan)
    {
        await s.SendGameAsync(CharacterService.AllocateAttrPoints, new AllocateAttrPointRsp { Result = code, PlanIndex = req.PlanIndex, PlanBaseProperty = plan });
        return true;
    }

    /// <summary>31501: RO1 has no free stat reset (inferred: rAthena resets only by NPC or @streset).</summary>
    public async Task<bool> TryResetStatsAsync(GameSession s, ResetAttrPointReq? req)
    {
        if (!OwnsProgression(s) || s.Account is not { } acc) return false;
        await s.SendGameAsync(CharacterService.ResetAttrPoints, new ResetAttrPointResp
        { Result = ErrorCodes.FeatureUnavailable, PlanIndex = req?.PlanIndex ?? 0, PlanBaseProperty = BuildPlan(State(acc)) });
        return true;
    }

    /// <summary>31504: RO1 has one stat build; the client keeps plan 0 (it changes curPlanIndex even on error).</summary>
    public async Task<bool> TryChangeStatPlanAsync(GameSession s, PlanAttrPointChangeReq req)
    {
        if (!OwnsProgression(s)) return false;
        await s.SendGameAsync(CharacterService.ChangeStatPlan, new PlanAttrPointChangeResq { Result = ErrorCodes.FeatureUnavailable, DestPlanIndex = 0, Flag = 1 });
        return true;
    }
}
