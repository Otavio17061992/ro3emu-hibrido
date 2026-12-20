using Microsoft.Extensions.Options;
using Romsg;
using Ro3Emu.Server.Data;
using Ro3Emu.Server.Data.Config;
using Ro3Emu.Server.Game;

namespace Ro3Emu.Server.Rathena;

/// <summary>What the rAthena events of one tick did to the player's life.</summary>
public enum HybridLifeChange
{
    None,
    Died,
    Revived,
}

/// <summary>
/// Hybrid combat on the game loop: rAthena (RO1 pre-renewal) decides every hit, death and respawn, RO3 only draws them.
/// A normal attack (31102) on a mirrored mob becomes CZ_REQUEST_ACT2 0x0437 (continuous); ZC_NOTIFY_ACT 0x08C8 becomes
/// a 31100 swing and its 31101 hit; ZC_HP_INFO 0x0977 the mob's HP bar; the player's HP and SP are rAthena's
/// (ZC_PAR_CHANGE 0x00B0, <see cref="GetVitals"/>), its death enters RO3's dead state, and 31013 asks rAthena to respawn
/// (CZ_RESTART 0x00B2), whose heal and warp (0x00B0, 0x0091) bring it back. Active skills are Phase 6.
/// </summary>
public sealed partial class HybridCombat(
    RathenaLink link, HybridWorldMirror mirror, CombatService combat, CharacterService character, SkillService skills,
    MonsterService monsters, GameData data, GameLoop loop, IOptions<ServerOptions> options, ILogger<HybridCombat> log) : IHybridCombat
{
    /// <summary>Diagnostic timing of the attack path (31102 to rAthena's hits), appended while the link is on; kept below
    /// <see cref="TimingLogMaxBytes"/>. Not part of the game rules.</summary>
    private readonly string? _timingPath = link.Enabled ? Path.Combine(options.Value.DataDir, "rathena", "hybrid-timing.log") : null;
    private const long TimingLogMaxBytes = 2 * 1024 * 1024;

    /// <summary>A repeated 31102 on the same target resends 0x0437 at most this often. (inferred)</summary>
    private const long AttackResendMs = 500;

    /// <summary>A walk report this far (metres) from where the attack began ends it (RO1: walking cancels an attack). (inferred)</summary>
    private const float WalkAwayMetres = 2.5f;

    /// <summary>The 31100 skillMs drawn for a swing: rAthena's srcSpeed (amotion), within these bounds. (inferred)</summary>
    private const int MinSwingMs = 150, MaxSwingMs = 2000, DefaultSwingMs = 500;

    /// <summary>RO3's auto-revive countdown shown with the Dead state (30112 reviveTime), as CombatService.PlayerDiesAsync.</summary>
    private const long ReviveCountdownSec = 30;

    /// <summary>
    /// Lua_Config_EffectData 1: an m_kActionDamge with no m_kAni, gfx or sound (m_kDamageType 3, as the normal hits), so a
    /// miss draws only its "Miss" word, without the ReceivingDamage flinch and spark of the swing's own show (1000002).
    /// </summary>
    private const int QuietHitShow = 1;

    private readonly Dictionary<string, AccountCombatState> _states = new(StringComparer.OrdinalIgnoreCase);

    private sealed class AccountCombatState
    {
        public uint ActiveTargetAid;
        public long LastAttackSentMs;
        public float AttackOriginX, AttackOriginZ;
        public long Hp, MaxHp, Sp, MaxSp;
        public bool HasHp, HasMaxHp, HasSp, HasMaxSp;
        public bool PendingReviveClear;
        public long CastAtMs, LastSwingMs, LastApartMs;
        public bool FirstHitPending;
    }

    /// <summary>Cells apart from which the RO3 player and the rAthena character are logged as out of step.</summary>
    private const int ApartLogCells = 4;

    /// <summary>
    /// Writes to the timing log, at most every 2 s, when the RO3 player (where it is now, at <paramref name="x"/>,
    /// <paramref name="z"/>) and the rAthena character stand <see cref="ApartLogCells"/> or more cells apart: where a
    /// position report of the player says the two drifted, and what each was doing.
    /// </summary>
    public void NoteApart(GameSession s, string account, float x, float z)
    {
        if (_timingPath == null || link.Player(account) is not { } player || link.ToRathena(s.SceneEntry, x, z) is not { } ro3) return;
        if (ro3.Map != player.Character.Map) return;
        var (cx, cy) = player.CurrentCell();
        int apart = Math.Max(Math.Abs(ro3.X - cx), Math.Abs(ro3.Y - cy));
        var st = State(account);
        long now = loop.NowMs;
        if (apart < ApartLogCells || now - st.LastApartMs < 2000) return;
        st.LastApartMs = now;
        Timing(account, $"apart {apart} cells: me {cx},{cy} ro3 {ro3.X},{ro3.Y} walking={s.WorldState.Walking} {player.FollowState()}");
    }

    private void Timing(string account, string text)
    {
        if (_timingPath == null) return;
        try
        {
            var file = new FileInfo(_timingPath);
            if (file.Exists && file.Length > TimingLogMaxBytes) file.Delete();
            File.AppendAllText(_timingPath, $"{DateTime.Now:HH:mm:ss.fff} {account} {text}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private AccountCombatState State(string account)
    {
        if (!_states.TryGetValue(account, out var st)) _states[account] = st = new AccountCombatState();
        return st;
    }

    public bool OwnsCombat(GameSession s) => s.Account is { } acc && link.Player(acc) != null;

    public void Clear(string account) => _states.Remove(account);

    /// <summary>
    /// The player's HP, max HP, SP and max SP as rAthena last sent them, for CharacterStatsService's sheet; null before the
    /// first 0x00B0 (the sheet keeps RO3's). A missing maximum takes the current value, a missing current the maximum.
    /// </summary>
    public (long Hp, long MaxHp, long Sp, long MaxSp)? GetVitals(GameSession s)
    {
        if (!OwnsCombat(s) || s.Account is not { } acc || !_states.TryGetValue(acc, out var st)) return null;
        if (!st.HasHp && !st.HasMaxHp && !st.HasSp && !st.HasMaxSp) return null;
        long maxHp = Math.Max(1, st.HasMaxHp ? st.MaxHp : st.Hp);
        long maxSp = Math.Max(1, st.HasMaxSp ? st.MaxSp : st.Sp);
        long hp = st.HasHp ? Math.Clamp(st.Hp, 0, maxHp) : maxHp;
        long sp = st.HasSp ? Math.Clamp(st.Sp, 0, maxSp) : maxSp;
        return (hp, maxHp, sp, maxSp);
    }

    // ---- RO3 requests ----

    /// <summary>A lock (31029) on a mirrored floor item: Rathena.HybridInventory.PickUp, set by HybridSync.</summary>
    public Func<GameSession, long, bool>? FloorItemLocked { get; set; }

    public void OnLock(GameSession s, long targetId)
    {
        if (s.Account is not { } acc) return;
        if (_states.TryGetValue(acc, out var st)
            && (targetId == 0 || !HybridUid.IsHybrid(targetId) || HybridUid.ToAid(targetId) != st.ActiveTargetAid)) st.ActiveTargetAid = 0;
        if (link.Player(acc) is not { } player || s.Dead || s.SceneLoading) return;
        if (HybridUid.IsFloorItem(targetId))
        {
            player.CancelApproach();
            FloorItemLocked?.Invoke(s, targetId);
            return;
        }
        if (!HybridUid.IsUnit(targetId) || !mirror.TryGetAliveMonster(acc, HybridUid.ToAid(targetId), out var mob))
        {
            player.CancelApproach();
            return;
        }
        // RO1: a click on a monster is the attack. Start it at the lock: rAthena walks (0x035F) and swings on arrival, the
        // 0x0437 kept as its step action, instead of waiting for RO3's client to walk there and send 31102, which then
        // finds the attack running. (inferred: the delay players saw was that walk plus a re-chase)
        if (player.AttackTarget == mob.Aid) return;
        StartAttack(s, acc, player, mob.Aid, "31029 lock");
    }

    /// <summary>
    /// 31102: a normal attack on a living mirrored mob is answered (CastSkillRsp result 0) and sent to rAthena as a
    /// continuous 0x0437; rAthena walks into range and swings. Anything else is refused: other skills are Phase 6.
    /// </summary>
    public async Task<bool> TryCastAsync(GameSession s, CastSkillReq req)
    {
        if (s.Account is not { } acc || link.Player(acc) is not { } player) return false;
        if (s.Role == null || s.Dead || s.SceneLoading)
        {
            await combat.RefuseCastAsync(s, req, ErrorCodes.SkillBadState, 0);
            return true;
        }
        bool isNormal = SkillConfig.Get(data, req.SkillId) is { } row ? row.IsNormalAttack(data) : req.SkillId == skills.CurrentAttack(s);
        if (!isNormal)
        {
            await combat.RefuseCastAsync(s, req, ErrorCodes.FeatureUnavailable, 0);
            return true;
        }
        if (!HybridUid.IsHybrid(req.TargetId) || !mirror.TryGetAliveMonster(acc, HybridUid.ToAid(req.TargetId), out var target))
        {
            await combat.RefuseCastAsync(s, req, ErrorCodes.SkillTargetInvalid, 0);
            return true;
        }
        await s.SendGameAsync(CombatService.UseSkill, new CastSkillRsp { Result = 0, SessionId = combat.NextSessionId(), IsAutoCast = req.IsAutoCast });
        var st = State(acc);
        long now = loop.NowMs;
        // each 0x0437 restarts rAthena's attack (clif_parse_ActionRequest_sub: unit_stop_attack first): repeat it only when
        // the running one ended
        bool running = player.AttackTarget == target.Aid;
        Timing(acc, $"31102 target={target.Aid} running={running}");
        if (running || st.ActiveTargetAid == target.Aid && now - st.LastAttackSentMs < AttackResendMs) return true;
        StartAttack(s, acc, player, target.Aid, "31102");
        return true;
    }

    /// <summary>A continuous 0x0437 on a mob, with the state that draws its swings and ends it on a walk away.</summary>
    private void StartAttack(GameSession s, string acc, RathenaPlayer player, uint aid, string cause)
    {
        var st = State(acc);
        long now = loop.NowMs;
        (st.CastAtMs, st.FirstHitPending) = (now, true);
        player.Attack(aid, continuous: true);
        var (curX, curY) = player.CurrentCell();
        string where = player.Units.TryGetValue(aid, out var u) ? $" mob {u.X},{u.Y}" : "";
        Timing(acc, $"0x0437 sent ({cause}) target={aid} me {curX},{curY}{where}");
        (st.ActiveTargetAid, st.LastAttackSentMs, st.AttackOriginX, st.AttackOriginZ) = (aid, now, s.Position.X, s.Position.Z);
    }

    /// <summary>31124: always answered (the client waits on it); a next skill in it is cast as a new 31102.</summary>
    public async Task<bool> TryInterruptAsync(GameSession s, SkillInterruptReq? req)
    {
        if (s.Account is not { } acc || link.Player(acc) is not { } player) return false;
        bool hadActive = _states.TryGetValue(acc, out var st) && st.ActiveTargetAid != 0;
        if (st != null) st.ActiveTargetAid = 0;
        player.ClearAttackHold();
        await s.SendGameAsync(CombatService.SkillInterrupt, new SkillInterruptResp { IsInterruptSucc = hadActive });
        if (req?.NxtSkill is { } next) await TryCastAsync(s, next);
        return true;
    }

    public void OnWalked(GameSession s, WalkReq walk)
    {
        if (s.Account is not { } acc || !_states.TryGetValue(acc, out var st) || st.ActiveTargetAid == 0 || walk.BStop || walk.Pos == null) return;
        float dx = walk.Pos.X - st.AttackOriginX, dz = walk.Pos.Z - st.AttackOriginZ;
        if (dx * dx + dz * dz > WalkAwayMetres * WalkAwayMetres) st.ActiveTargetAid = 0;
    }

    /// <summary>31013: a dead player asks rAthena to respawn at its save point (0x00B2 type 0); rAthena's heal and warp revive it.</summary>
    public async Task<bool> TryReviveAsync(GameSession s, EntityReliveReq req)
    {
        if (s.Account is not { } acc || link.Player(acc) is not { } player) return false;
        if (s.Role is not { } role) return true;
        if (!s.Dead)
        {
            await s.SendGameAsync(CombatService.Relive, new EntityReliveAck { Result = ErrorCodes.TargetAlive, EntityID = (ulong)role.Id });
            return true;
        }
        player.Respawn();
        LogRespawn(log, role.Name);
        await s.SendGameAsync(CombatService.Relive, new EntityReliveAck { Result = 0, EntityID = (ulong)role.Id });
        return true;
    }

    // ---- rAthena events (HybridSync.Drain, game loop) ----

    /// <summary>
    /// ZC_NOTIFY_ACT 0x08C8 between the player and a mirrored unit: the swing (31100) and its hit (31101) in the batch.
    /// Pick-up, sit and stand share the packet and are skipped. A miss is damage 0 or DMG_LUCY_DODGE; DMG_CRITICAL and
    /// DMG_MULTI_HIT_CRITICAL are critical; div hits (or both hands of a dual wield) split the number.
    /// </summary>
    public void ApplyAction(GameSession s, string account, RathenaPlayer player, ActionPerformedEvent ev, HybridTickBatch batch)
    {
        if (!RathenaEvents.IsCombatAction(ev.ActionType) || s.Role is not { } role || s.SceneLoading || !s.ReceivesMessages) return;
        if (Side(s, role.Id, account, player, ev.SrcId) is not { } src || Side(s, role.Id, account, player, ev.TargetId) is not { } dst) return;
        if (src.Self && dst.Self) return;
        // a skill's hit (ZC_NOTIFY_SKILL 0x01DE) with damage -1 shows no number (clif_skill_damage); drawn as a swing until
        // RO1 skills have their RO3 look (Phase 6)
        if (ev.SkillId != 0 && ev.Damage < 0) return;
        if (ev.SkillId != 0) Timing(account, $"0x01DE skill {ev.SkillId} {ev.SrcId}->{ev.TargetId} dmg={ev.Damage} x{ev.Div} type={ev.ActionType}");
        // rAthena fights where its character stands: one left apart from the RO3 player (an attack hold) is pulled over,
        // so a mob must come near the player that is seen to strike again
        // (only when the player is struck: its own attack may lead the RO3 walk by a cell or two while it closes in)
        // (where the RO3 player is now: its last walk report, up to 0.9 s old, pulled the character back the way it came)
        var (ro3X, ro3Z) = WalkEstimate.Where(s);
        if (dst.Self && link.PullToRo3(account, s.SceneEntry, ro3X, ro3Z, out int apart))
        {
            var (curX, curY) = player.CurrentCell();
            Timing(account, $"0x08C8 {ev.SrcId}->{ev.TargetId} me {curX},{curY} ro3 {(int)MathF.Floor(ro3X)},{(int)MathF.Floor(ro3Z)} ({apart} cells): stepped over");
        }
        if (src.Self) TimeSwing(account, ev);
        long damage = Math.Max(0L, ev.Damage) + Math.Max(0L, ev.Damage2);
        bool miss = ev.ActionType == RathenaEvents.DmgLuckyDodge || damage <= 0;
        var result = miss ? DamageHitResult.Miss
            : ev.ActionType is RathenaEvents.DmgCritical or RathenaEvents.DmgMultiHitCritical ? DamageHitResult.Critical : DamageHitResult.Normal;
        int split = miss ? 1 : Math.Max(1, ev.Div > 1 ? ev.Div : ev.Damage > 0 && ev.Damage2 > 0 ? 2 : 1);
        var (skillId, showPoint) = SwingSkill(s, src);
        if (miss) showPoint = QuietHitShow; // RO1: a miss does not stagger its target
        float face = MonsterService.Angle(src.Pos.X, src.Pos.Z, dst.Pos.X, dst.Pos.Z);
        if (!src.Self) mirror.SetFacing(account, ev.SrcId, face);
        long sid = combat.NextSessionId();
        if (skillId > 0)
            batch.UseSkills.Add(new UseInSkillInfo
            {
                SrcID = src.Uid, SkillID = skillId, TargetId = dst.Uid, TargetPos = dst.Pos.Clone(), Face = face, SessionId = sid,
                SkillMs = ev.SrcSpeed > 0 ? Math.Clamp(ev.SrcSpeed, MinSwingMs, MaxSwingMs) : DefaultSwingMs, StartTime = loop.NowMs, PlayAct = true,
            });
        batch.SkillHits.Add(new SkillHitInfo
        {
            SrcID = src.Uid, SkillId = skillId, ShowPoint = showPoint, Split = split, SessionId = sid, RootCtxGuid = sid, SrcElement = src.Element,
            Dsts = { new DamageInfo { DstID = dst.Uid, Damage = miss ? 0 : damage, DamageType = DamageType.Damage, HitResult = result, DstElement = dst.Element } },
        });
    }

    private readonly record struct CombatSide(bool Self, long Uid, Vec3 Pos, int Element, long TemplateId);

    /// <summary>One side of a 0x08C8: the player itself, or a mirrored unit on the session's scene; null otherwise.</summary>
    private CombatSide? Side(GameSession s, long selfUid, string account, RathenaPlayer player, uint aid)
    {
        if (aid == player.Character.AccountId) return new CombatSide(true, selfUid, s.Position, 0, 0);
        if (!mirror.TryGetUnit(account, aid, out var u) || u.SceneEntry != s.SceneEntry) return null;
        return new CombatSide(false, u.Uid, new Vec3 { X = u.X, Y = u.Y, Z = u.Z }, u.Element, u.TemplateId);
    }

    private void TimeSwing(string account, ActionPerformedEvent ev)
    {
        var st = State(account);
        long now = loop.NowMs;
        string since = st.FirstHitPending ? $"first hit +{now - st.CastAtMs} ms after 0x0437" : $"swing +{now - st.LastSwingMs} ms after previous";
        Timing(account, $"0x08C8 {since} dmg={ev.Damage} type={ev.ActionType} amotion={ev.SrcSpeed} dmotion={ev.DmgSpeed}");
        (st.FirstHitPending, st.LastSwingMs) = (false, now);
    }

    /// <summary>
    /// The RO3 skill a swing is drawn with: the player's current normal attack, a mob's template NormalSkill. Its hit
    /// effect is the skill's (CombatService.HitEffect), else the default hit. (inferred: RO1 sends no skill for a normal hit)
    /// </summary>
    private (int SkillId, int ShowPoint) SwingSkill(GameSession s, CombatSide src)
    {
        int skillId = src.Self ? skills.CurrentAttack(s) : monsters.Template((int)src.TemplateId)?.NormalSkill ?? 0;
        int show = SkillConfig.Get(data, skillId) is { } row ? combat.HitEffect(row.ScriptShow) : CombatService.DefaultHitEffect;
        return (skillId, show);
    }

    /// <summary>ZC_HP_INFO 0x0977: the mob's HP bar.</summary>
    public void ApplyMonsterHp(GameSession s, string account, MonsterHpUpdatedEvent ev, HybridTickBatch batch) =>
        mirror.UpdateMonsterHp(s, account, ev.Aid, ev.Hp, ev.MaxHp, batch);

    /// <summary>ZC_ATTACK_FAILURE_FOR_DISTANCE 0x0139: the target was out of reach; RathenaPlayer already walked toward it and asked again (logged).</summary>
    public void ApplyAttackRangeFail(GameSession s, AttackFailedDistanceEvent ev)
    {
        if (s.Account is { } acc)
            Timing(acc, $"0x0139 out of reach: target {ev.TargetX},{ev.TargetY} me {ev.PlayerX},{ev.PlayerY} range {ev.AttackRange}");
        LogOutOfRange(log, s.Role?.Name, ev.TargetAid, ev.TargetX, ev.TargetY, ev.PlayerX, ev.PlayerY, ev.AttackRange);
    }

    /// <summary>
    /// ZC_PAR_CHANGE 0x00B0 of HP, max HP, SP or max SP. HP reaching 0 is a death (pc_dead), HP above 0 while dead a
    /// revive (pc_respawn heals before it warps). Changes the session's life state at once; <see cref="PublishAsync"/> draws it.
    /// </summary>
    public HybridLifeChange ApplyVitals(GameSession s, string account, RathenaPlayer player, PlayerVitalsChangedEvent ev, bool warpPending)
    {
        var st = State(account);
        switch (ev.VarId)
        {
            case RathenaEvents.SpHp: (st.Hp, st.HasHp) = (ev.Value, true); s.CurrentHp = Math.Max(0, ev.Value); break;
            case RathenaEvents.SpMaxHp: (st.MaxHp, st.HasMaxHp) = (ev.Value, true); break;
            case RathenaEvents.SpSp: (st.Sp, st.HasSp) = (ev.Value, true); s.CurrentSp = Math.Max(0, ev.Value); break;
            case RathenaEvents.SpMaxSp: (st.MaxSp, st.HasMaxSp) = (ev.Value, true); break;
        }
        if (ev.VarId != RathenaEvents.SpHp) return HybridLifeChange.None;
        if (ev.Value <= 0 && !s.Dead) return EnterDead(s, account, player);
        if (ev.Value > 0 && s.Dead) return ExitDead(s, account, warpPending);
        return HybridLifeChange.None;
    }

    /// <summary>ZC_NOTIFY_VANISH 0x0080 type 1 of the player itself (status_damage: clif_clearunit_area CLR_DEAD goes to AREA, self included).</summary>
    public HybridLifeChange ApplySelfDied(GameSession s, string account, RathenaPlayer player)
    {
        if (s.Dead) return HybridLifeChange.None;
        var st = State(account);
        (st.Hp, st.HasHp) = (0, true);
        return EnterDead(s, account, player);
    }

    /// <summary>ZC_RESURRECTION 0x0148 of the player itself (status_revive, or pc_respawn when its warp failed).</summary>
    public HybridLifeChange ApplyResurrected(GameSession s, string account, RathenaPlayer player, UnitResurrectedEvent ev, bool warpPending) =>
        ev.Aid == player.Character.AccountId && s.Dead ? ExitDead(s, account, warpPending) : HybridLifeChange.None;

    private HybridLifeChange EnterDead(GameSession s, string account, RathenaPlayer player)
    {
        if (s.Role == null) return HybridLifeChange.None;
        s.Dead = true;
        s.CurrentHp = 0;
        s.Attack = null;
        State(account).ActiveTargetAid = 0;
        player.ClearAttackHold();
        LogDied(log, s.Role.Name);
        return HybridLifeChange.Died;
    }

    /// <summary>Alive before any warp of the same tick enters the next scene, which then draws the player alive; a client that
    /// loads a scene (now or by that warp) gets 30112 BDead false again on Scene.Loaded.</summary>
    private HybridLifeChange ExitDead(GameSession s, string account, bool warpPending)
    {
        if (s.Role == null) return HybridLifeChange.None;
        s.Dead = false;
        State(account).PendingReviveClear = warpPending || s.SceneLoading;
        LogRevived(log, s.Role.Name);
        return HybridLifeChange.Revived;
    }

    /// <summary>
    /// Draws what the tick's vitals and life changes did: HP/SP (31008 + 31048; with the maxima when they moved), then a
    /// death (31024, 31049, 30112 BDead true) or a revive (31024, 31049, 30112 BDead false). Nothing while the client loads.
    /// </summary>
    public async Task PublishAsync(GameSession s, HybridLifeChange life, bool maximaChanged)
    {
        if (s.Role == null || s.Progress == null) return;
        character.Refresh(s);
        if (s.SceneLoading || !s.ReceivesMessages) return;
        if (maximaChanged) await character.RefreshStatsAsync(s);
        else await character.SetHpSpAsync(s, null, null);
        if (life == HybridLifeChange.None || s.Role is not { } role) return;
        bool dead = life == HybridLifeChange.Died;
        await combat.ToPlayerAndViewersAsync(s, WorldCoreService.LifeStatus, new PlayerLifeStatusNotify
        { EntityId = role.Id, PlayerLifeStatus = dead ? EPlayerLifeStatus.Dead : EPlayerLifeStatus.Alive });
        await combat.ToPlayerAndViewersAsync(s, CombatService.EntityBaseChange, new EntityBase
        {
            Uuid = (ulong)role.Id, EntityTemplateID = (ulong)role.Career, EntityCamp = 1, State = dead ? EntityState.Dead : EntityState.Alive,
            PlayerLifeStatus = dead ? EPlayerLifeStatus.Dead : EPlayerLifeStatus.Alive, NotifyType = EntityBase.Types.NotifyType.Base,
        });
        await SendReviveInfoAsync(s, dead);
    }

    private Task SendReviveInfoAsync(GameSession s, bool dead) => s.SendGameAsync(CombatService.ReviveInfo, new SyncClientPlayerReviveInfoNtf
    {
        BDead = dead, ReviveTime = dead ? loop.NowSec + ReviveCountdownSec : 0, SceneEntry = s.SceneEntry,
    });

    /// <summary>Scene.Loaded: the revive panel follows the life state rAthena left (dead, or revived during the load or by its warp).</summary>
    public async Task OnSceneLoadedAsync(GameSession s)
    {
        if (s.Account is not { } acc || !_states.TryGetValue(acc, out var st) || s.Role == null) return;
        if (s.Dead) await SendReviveInfoAsync(s, dead: true);
        else if (st.PendingReviveClear)
        {
            st.PendingReviveClear = false;
            await SendReviveInfoAsync(s, dead: false);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Hybrid: {Name} died in rAthena")]
    private static partial void LogDied(ILogger log, string name);

    [LoggerMessage(Level = LogLevel.Information, Message = "Hybrid: {Name} revived in rAthena")]
    private static partial void LogRevived(ILogger log, string name);

    [LoggerMessage(Level = LogLevel.Information, Message = "Hybrid: {Name} asks rAthena to respawn")]
    private static partial void LogRespawn(ILogger log, string name);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Hybrid: {Name} out of range of {Target} ({TX},{TY} from {X},{Y}, range {Range})")]
    private static partial void LogOutOfRange(ILogger log, string? name, uint target, short tx, short ty, short x, short y, short range);
}
