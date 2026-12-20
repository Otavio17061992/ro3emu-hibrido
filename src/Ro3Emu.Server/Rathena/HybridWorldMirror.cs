using Romsg;
using Ro3Emu.Server.Data;
using Ro3Emu.Server.Data.Config;
using Ro3Emu.Server.Game;
using Ro3Emu.Server.Maps;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// What one game-loop tick has for one session: at most one 31037, then 31081 walks/stops, 31014 facings, then combat:
/// 31100 swings, 31101 hits, 31048 HP changes and 31049 deaths, in that order (a hit's numbers after its swing, a death
/// after the hit that killed).
/// </summary>
public sealed class HybridTickBatch
{
    public List<EntityBase> Enters { get; } = [];
    public List<ulong> Leaves { get; } = [];
    public List<MovementChangeNtf> Moves { get; } = [];
    public List<EntityFaceToAll> Faces { get; } = [];
    public List<UseInSkillInfo> UseSkills { get; } = [];
    public List<SkillHitInfo> SkillHits { get; } = [];
    public List<AOIAttrChange> AttrChanges { get; } = [];
    public List<EntityBase> StateChanges { get; } = [];

    public bool IsEmpty => Enters.Count == 0 && Leaves.Count == 0 && Moves.Count == 0 && Faces.Count == 0
        && UseSkills.Count == 0 && SkillHits.Count == 0 && AttrChanges.Count == 0 && StateChanges.Count == 0;
}

/// <summary>A mirrored rAthena unit as combat reads it: where it is now (RO3 metres), its HP and its template's camp and element.</summary>
public readonly record struct MirroredUnitSnapshot(uint Aid, long Uid, int Job, long TemplateId, long SceneEntry, float X, float Y, float Z,
    float Face, int Hp, int MaxHp, bool IsMonster, bool Dead, int Camp, int Element);

/// <summary>
/// The rAthena monsters and NPCs around each hybrid player, drawn by its RO3 client. rAthena already filters what a
/// player sees, so the mirror is per session (never a shared map unit: native combat and AI must not see them). Units
/// arrive by account from <see cref="HybridSync"/> on the game loop and are kept under the scene their rAthena map is
/// calibrated to, also while the client loads it or before a warp reached RO3: they are sent live only on the session's
/// own loaded scene, and replayed whole on Scene.Loaded and Scene.Resync. Phase 1 mirrors mobs and visible NPCs only.
/// </summary>
public sealed partial class HybridWorldMirror(
    RathenaLink link, HybridModelMap modelMap, WorldData worldData, GameData data, TimeProvider clock, ILogger<HybridWorldMirror> log)
{
    /// <summary>rAthena DEFAULT_WALK_SPEED (ms per cell), for a unit that sent none.</summary>
    private const int DefaultWalkSpeed = 150;

    /// <summary>HP drawn for a unit rAthena sends -1 for (unhurt mobs: clif.cpp sends HP only below max).</summary>
    private const int UnknownHp = 100;

    /// <summary>
    /// How long a killed mob's body stays before it leaves the client: NPCConfig._iBodyRemainTime of its template, kept
    /// within these bounds (RO1 removes a dead mob at once with 0x0080 type 1; RO3 needs time for its death animation).
    /// (inferred)
    /// </summary>
    private const long CorpseMinMs = 1500, CorpseMaxMs = 2500, CorpseDefaultMs = 2000;

    private readonly Dictionary<string, Dictionary<uint, MirroredUnit>> _byAccount = new(StringComparer.OrdinalIgnoreCase);

    private sealed class MirroredUnit
    {
        public uint Aid;
        public long Uid;
        public RathenaUnitKind Kind;
        public int Job;
        public long TemplateId;
        public bool IsFallback;
        public string Name = "";
        public long SceneEntry;
        public float X, Y, Z, Face;
        public int Speed, Level, Hp, MaxHp;
        public bool Dead, Moving;
        public float ToX, ToY, ToZ, SegmentSpeed;
        public long BornTimeMs, MoveStartMs, MoveEndMs, CorpseRemoveMs;

        public bool IsMonster => Kind is RathenaUnitKind.Mob or RathenaUnitKind.MobAbr or RathenaUnitKind.MobBionic;
    }

    private long NowMs => clock.GetUtcNow().ToUnixTimeMilliseconds();

    /// <summary>A unit of <paramref name="scene"/> may be sent now: the session stands on it, loaded, and takes messages.</summary>
    private static bool Live(GameSession s, long scene) => scene == s.SceneEntry && !s.SceneLoading && s.ReceivesMessages;

    private Dictionary<uint, MirroredUnit> UnitsOf(string account)
    {
        if (!_byAccount.TryGetValue(account, out var units)) _byAccount[account] = units = [];
        return units;
    }

    /// <summary>One rAthena unit event of the session's account (game loop).</summary>
    public void Apply(GameSession session, RathenaEvent ev, HybridTickBatch batch)
    {
        if (session.Account is not { } account) return;
        switch (ev)
        {
            case UnitEnteredEvent e: OnUnitEntered(session, account, e, batch); break;
            case UnitMovedEvent e: OnUnitMoved(session, account, e, batch); break;
            case UnitStoppedEvent e: OnUnitStopped(session, account, e, batch); break;
            case UnitVanishedEvent e: OnUnitVanished(session, account, e, batch); break;
            case UnitNameUpdatedEvent e: OnUnitNameUpdated(account, e); break;
        }
    }

    /// <summary>An rAthena cell as an RO3 point on the ground of its calibrated scene, or null for an uncalibrated map.</summary>
    private (long Scene, float X, float Y, float Z)? ResolvePoint(string map, int ro1X, int ro1Y, float? hintY)
    {
        if (link.ToRo3(map, ro1X, ro1Y) is not { } at) return null;
        var world = worldData.Map(at.Scene);
        float hint = hintY ?? world?.Born?.Y ?? 0f;
        float y = world?.Nav?.WalkHeight(at.X, at.Z, hint) ?? world?.Born?.Y ?? hint;
        return (at.Scene, at.X, y, at.Z);
    }

    private static float SpeedMps(int msPerCell) => Math.Clamp(1000f / (msPerCell > 0 ? msPerCell : DefaultWalkSpeed), 0.5f, 15f);

    private void OnUnitEntered(GameSession session, string account, UnitEnteredEvent ev, HybridTickBatch batch)
    {
        var unit = ev.Unit;
        if (!unit.IsMob && !unit.IsNpc) return; // Phase 1: players, pets and the rest are not mirrored yet
        if (unit.IsNpc && modelMap.IsHiddenNpc(unit.Job)) return; // warps and invisible triggers: RO3 keeps its portals
        var units = UnitsOf(account);
        units.TryGetValue(unit.Aid, out var old);
        if (ResolvePoint(ev.Map, unit.X, unit.Y, old?.Y) is not { } at) return;
        long now = NowMs;
        if (old is { CorpseRemoveMs: > 0 })
        {
            // the AID came back while its body still lay there: the body leaves first, the unit enters anew
            units.Remove(unit.Aid);
            if (Live(session, old.SceneEntry)) batch.Leaves.Add((ulong)old.Uid);
            old = null;
        }
        bool known = old != null && old.SceneEntry == at.Scene;
        var m = known ? old! : NewUnit(unit, at.Scene, now);
        units[unit.Aid] = m;
        Refresh(m, unit);
        var (oldX, oldZ, oldFace) = (m.X, m.Z, m.Face);
        (m.X, m.Y, m.Z) = (at.X, at.Y, at.Z);
        m.Moving = false;
        if (unit.IsWalking && ResolvePoint(ev.Map, unit.ToX, unit.ToY, at.Y) is { } to && to.Scene == at.Scene)
            StartWalk(m, to.X, to.Y, to.Z, now);
        else
            m.Face = HybridUid.Ro1DirToRo3Face(unit.Dir);
        if (!Live(session, m.SceneEntry)) return;
        if (!known) batch.Enters.Add(BuildEntity(m, now));
        else if (m.Moving) batch.Moves.Add(BuildMoveWalk(m, now)); // 0x09FD of a unit already seen: a walk
        else if (MathF.Abs(m.X - oldX) + MathF.Abs(m.Z - oldZ) > 0.01f) batch.Moves.Add(BuildMoveStop(m, now));
        else if (m.Face != oldFace) batch.Faces.Add(new EntityFaceToAll { EntityID = (ulong)m.Uid, Face = m.Face });
    }

    private MirroredUnit NewUnit(RathenaUnit unit, long scene, long now)
    {
        bool fallback;
        long template = unit.IsMob ? modelMap.ResolveMonster(unit.Job, out fallback, data) : modelMap.ResolveNpc(unit.Job, out fallback, data);
        if (fallback) LogFallbackModel(log, unit.Kind, unit.Job, template);
        return new MirroredUnit
        {
            Aid = unit.Aid, Uid = HybridUid.FromAid(unit.Aid), Kind = unit.Kind, Job = unit.Job, TemplateId = template,
            IsFallback = fallback, SceneEntry = scene, BornTimeMs = now,
        };
    }

    private static void Refresh(MirroredUnit m, RathenaUnit unit)
    {
        if (unit.Name.Length > 0) m.Name = unit.Name;
        m.Speed = unit.Speed;
        m.Level = unit.Level;
        if (unit.MaxHp > 0) (m.Hp, m.MaxHp) = (Math.Max(0, unit.Hp), unit.MaxHp);
        else if (m.MaxHp <= 0) (m.Hp, m.MaxHp) = (UnknownHp, UnknownHp);
        m.Dead = unit.Dead;
    }

    /// <summary>
    /// A walk from the unit's cell to (toX, toZ), timed as rAthena walks it (unit_walktoxy_timer: a straight step takes
    /// the unit's speed, a diagonal one speed * MOVE_DIAGONAL_COST 14 / MOVE_COST 10), drawn as one straight line at the
    /// speed that covers it in that time. Timed by its straight-line length instead, a walk mixing straight and diagonal
    /// steps ended on the client before it did in rAthena, and the unit stood at its end cell ahead of the real one.
    /// </summary>
    private static void StartWalk(MirroredUnit m, float toX, float toY, float toZ, long now)
    {
        float dx = toX - m.X, dz = toZ - m.Z;
        float dist = MathF.Sqrt(dx * dx + dz * dz);
        (m.ToX, m.ToY, m.ToZ) = (toX, toY, toZ);
        if (dist > 0.01f) m.Face = MonsterService.Angle(m.X, m.Z, toX, toZ);
        long ms = Math.Clamp(WalkMs(dx, dz, m.Speed > 0 ? m.Speed : DefaultWalkSpeed), 1, 30000);
        m.SegmentSpeed = dist > 0.01f ? Math.Clamp(dist * 1000f / ms, 0.5f, 15f) : SpeedMps(m.Speed);
        m.MoveStartMs = now;
        m.MoveEndMs = now + ms;
        m.Moving = true;
    }

    /// <summary>rAthena's time for a walk of (dx, dz) cells (one cell = one metre): straight steps at the speed, diagonal ones 1.4 times it.</summary>
    internal static long WalkMs(float dx, float dz, int msPerCell)
    {
        int ax = (int)MathF.Round(MathF.Abs(dx)), az = (int)MathF.Round(MathF.Abs(dz));
        int diagonal = Math.Min(ax, az), straight = Math.Max(ax, az) - diagonal;
        return straight * (long)msPerCell + diagonal * (long)msPerCell * 14 / 10;
    }

    private void OnUnitMoved(GameSession session, string account, UnitMovedEvent ev, HybridTickBatch batch)
    {
        if (!UnitsOf(account).TryGetValue(ev.Aid, out var m)) return;
        if (ResolvePoint(ev.Map, ev.FromX, ev.FromY, m.Y) is not { } from || from.Scene != m.SceneEntry) return;
        if (ResolvePoint(ev.Map, ev.ToX, ev.ToY, from.Y) is not { } to || to.Scene != m.SceneEntry) return;
        long now = NowMs;
        (m.X, m.Y, m.Z) = (from.X, from.Y, from.Z);
        StartWalk(m, to.X, to.Y, to.Z, now);
        if (Live(session, m.SceneEntry)) batch.Moves.Add(BuildMoveWalk(m, now));
    }

    private void OnUnitStopped(GameSession session, string account, UnitStoppedEvent ev, HybridTickBatch batch)
    {
        if (!UnitsOf(account).TryGetValue(ev.Aid, out var m)) return;
        if (ResolvePoint(ev.Map, ev.X, ev.Y, m.Y) is not { } at || at.Scene != m.SceneEntry) return;
        (m.X, m.Y, m.Z) = (at.X, at.Y, at.Z);
        m.Moving = false;
        if (Live(session, m.SceneEntry)) batch.Moves.Add(BuildMoveStop(m, NowMs));
    }

    private void OnUnitVanished(GameSession session, string account, UnitVanishedEvent ev, HybridTickBatch batch)
    {
        var units = UnitsOf(account);
        if (!units.TryGetValue(ev.Aid, out var m)) return;
        if (ev.VanishType == 1 && m.IsMonster && !m.Dead && m.CorpseRemoveMs == 0)
        {
            KillMonster(session, m, batch);
            return;
        }
        units.Remove(ev.Aid);
        if (Live(session, m.SceneEntry)) batch.Leaves.Add((ulong)m.Uid);
    }

    /// <summary>
    /// ZC_NOTIFY_VANISH type 1 (CLR_DEAD) of a mob: it stops, shows HP 0 and the Dead state (31048, 31049), and its body
    /// leaves after <see cref="CorpseMinMs"/>..<see cref="CorpseMaxMs"/> (<see cref="TickCorpses"/>).
    /// </summary>
    private void KillMonster(GameSession session, MirroredUnit m, HybridTickBatch batch)
    {
        long now = NowMs;
        bool live = Live(session, m.SceneEntry);
        if (m.Moving)
        {
            var at = CurrentPos(m, now);
            (m.X, m.Y, m.Z) = (at.X, at.Y, at.Z);
            m.Moving = false;
            if (live) batch.Moves.Add(BuildMoveStop(m, now));
        }
        m.Dead = true;
        m.Hp = 0;
        var template = NPCConfig.Get(data, m.TemplateId);
        long remain = template?.BodyRemainTime is > 0 and var ms ? ms : CorpseDefaultMs;
        m.CorpseRemoveMs = now + Math.Clamp(remain, CorpseMinMs, CorpseMaxMs);
        if (!live) return;
        var hp = new AOIAttrChange { EntityUuid = (ulong)m.Uid };
        hp.Property.Add(new AoIProperty { Idx = CharacterService.Hp, Data = 0, BaseData = 0 });
        batch.AttrChanges.Add(hp);
        batch.StateChanges.Add(new EntityBase
        {
            Uuid = (ulong)m.Uid, EntityTemplateID = (ulong)m.TemplateId, EntityCamp = (int)(template?.Camp ?? 3),
            ElementType = (int)(template?.Element ?? 0), State = EntityState.Dead, NotifyType = EntityBase.Types.NotifyType.Base,
        });
    }

    /// <summary>Bodies whose time ran out leave the client (31037).</summary>
    public void TickCorpses(GameSession session, HybridTickBatch batch)
    {
        if (session.Account is not { } account || !_byAccount.TryGetValue(account, out var units)) return;
        long now = NowMs;
        List<uint>? expired = null;
        foreach (var m in units.Values)
            if (m.CorpseRemoveMs > 0 && now >= m.CorpseRemoveMs) (expired ??= []).Add(m.Aid);
        if (expired == null) return;
        foreach (var aid in expired)
            if (units.Remove(aid, out var m) && Live(session, m.SceneEntry)) batch.Leaves.Add((ulong)m.Uid);
    }

    /// <summary>A mirrored unit of the account, alive or a body, where it stands now.</summary>
    public bool TryGetUnit(string account, uint aid, out MirroredUnitSnapshot unit)
    {
        unit = default;
        if (!_byAccount.TryGetValue(account, out var units) || !units.TryGetValue(aid, out var m)) return false;
        var template = m.IsMonster ? NPCConfig.Get(data, m.TemplateId) : null;
        var at = CurrentPos(m, NowMs);
        unit = new MirroredUnitSnapshot(m.Aid, m.Uid, m.Job, m.TemplateId, m.SceneEntry, at.X, at.Y, at.Z, m.Face, m.Hp, m.MaxHp,
            m.IsMonster, m.Dead || m.CorpseRemoveMs > 0, (int)(template?.Camp ?? 3), (int)(template?.Element ?? 0));
        return true;
    }

    /// <summary>
    /// A mirrored rAthena NPC (not a monster) of the account and the name its dialog shows: the rAthena name without its
    /// "#hidden" part, else the RO3 template's name, else "NPC".
    /// </summary>
    public bool TryGetNpc(string account, uint aid, out MirroredUnitSnapshot npc, out string name)
    {
        name = "";
        if (!TryGetUnit(account, aid, out npc) || npc.IsMonster || npc.Dead) return false;
        string clean = HybridModelMap.CleanNpcName(_byAccount[account][aid].Name);
        name = clean.Length > 0 ? clean : NPCConfig.Get(data, npc.TemplateId)?.DisplayName(data) is { Length: > 0 } shown ? shown : "NPC";
        return true;
    }

    /// <summary>A living mirrored monster of the account: what a normal attack may target.</summary>
    public bool TryGetAliveMonster(string account, uint aid, out MirroredUnitSnapshot monster) =>
        TryGetUnit(account, aid, out monster) && monster.IsMonster && !monster.Dead;

    /// <summary>
    /// ZC_HP_INFO 0x0977: the mob's HP and max HP, drawn with 31048 carrying both 101 (max HP) and 2000 (HP): an unhurt mob
    /// entered with <see cref="UnknownHp"/> as its maximum, so the bar needs the real one.
    /// </summary>
    public bool UpdateMonsterHp(GameSession session, string account, uint aid, int hp, int maxHp, HybridTickBatch batch)
    {
        if (!_byAccount.TryGetValue(account, out var units) || !units.TryGetValue(aid, out var m) || !m.IsMonster) return false;
        m.MaxHp = Math.Max(1, maxHp);
        m.Hp = Math.Clamp(hp, 0, m.MaxHp);
        if (!Live(session, m.SceneEntry)) return true;
        var change = new AOIAttrChange { EntityUuid = (ulong)m.Uid };
        change.Property.Add(new AoIProperty { Idx = AttributeId.MaxHp, Data = m.MaxHp, BaseData = m.MaxHp });
        change.Property.Add(new AoIProperty { Idx = CharacterService.Hp, Data = m.Hp, BaseData = m.Hp });
        batch.AttrChanges.Add(change);
        return true;
    }

    /// <summary>Turns a mirrored unit toward what it strikes (its 31100 carries the facing too).</summary>
    public void SetFacing(string account, uint aid, float face)
    {
        if (_byAccount.TryGetValue(account, out var units) && units.TryGetValue(aid, out var m) && !m.Moving) m.Face = face;
    }

    private void OnUnitNameUpdated(string account, UnitNameUpdatedEvent ev)
    {
        if (UnitsOf(account).TryGetValue(ev.Aid, out var m) && ev.Name.Length > 0) m.Name = ev.Name;
    }

    /// <summary>Walks that reached their end cell stop there, so a unit never drifts past it on the client.</summary>
    public void TickMovementCompletion(GameSession session, HybridTickBatch batch)
    {
        if (session.Account is not { } account || !_byAccount.TryGetValue(account, out var units)) return;
        long now = NowMs;
        foreach (var m in units.Values)
        {
            if (!m.Moving || now < m.MoveEndMs) continue;
            (m.X, m.Y, m.Z) = (m.ToX, m.ToY, m.ToZ);
            m.Moving = false;
            if (Live(session, m.SceneEntry)) batch.Moves.Add(BuildMoveStop(m, now));
        }
    }

    /// <summary>Forgets every unit of the account; the ones the client shows on its scene leave in the batch (a warp, a lost link).</summary>
    public void Forget(GameSession session, HybridTickBatch batch)
    {
        if (session.Account is not { } account || !_byAccount.Remove(account, out var units)) return;
        foreach (var m in units.Values)
            if (Live(session, m.SceneEntry)) batch.Leaves.Add((ulong)m.Uid);
    }

    public void Clear(string account) => _byAccount.Remove(account);

    /// <summary>Forgets the account's units of one scene, keeping those already buffered for another (a warp's destination).</summary>
    public void ClearScene(string account, long scene)
    {
        if (!_byAccount.TryGetValue(account, out var units)) return;
        foreach (var aid in units.Where(u => u.Value.SceneEntry == scene).Select(u => u.Key).ToList()) units.Remove(aid);
    }

    /// <summary>Every unit of the session's scene in one 31037 (Scene.Loaded and Scene.Resync).</summary>
    public async Task FlushSnapshotAsync(GameSession session)
    {
        if (session.Account is not { } account || !_byAccount.TryGetValue(account, out var units)) return;
        long now = NowMs;
        var view = new AoIViewChangeData();
        foreach (var m in units.Values)
            if (m.SceneEntry == session.SceneEntry && !m.Dead && m.CorpseRemoveMs == 0) view.Bases.Add(BuildEntity(m, now));
        if (view.Bases.Count > 0) await session.SendGameAsync(GameAoiSink.SyncAoiView, view);
    }

    public async Task SendBatchAsync(GameSession session, HybridTickBatch batch)
    {
        if (!session.ReceivesMessages) return;
        // a same-map warp drops and re-adds the same units in one tick: then the leaves go in a 31037 of their own first
        bool reentered = batch.Enters.Count > 0 && batch.Leaves.Count > 0 && batch.Enters.Exists(e => batch.Leaves.Contains(e.Uuid));
        if (reentered)
        {
            var leave = new AoIViewChangeData();
            leave.LeaveAoi.Add(batch.Leaves);
            await session.SendGameAsync(GameAoiSink.SyncAoiView, leave);
        }
        if (batch.Enters.Count > 0 || (batch.Leaves.Count > 0 && !reentered))
        {
            var view = new AoIViewChangeData();
            if (!reentered) view.LeaveAoi.Add(batch.Leaves);
            view.Bases.Add(batch.Enters);
            await session.SendGameAsync(GameAoiSink.SyncAoiView, view);
        }
        foreach (var move in batch.Moves) await session.SendGameAsync(GameAoiSink.MovementChange, move);
        foreach (var face in batch.Faces) await session.SendGameAsync(GameAoiSink.EntityFaceToAllId, face);
        foreach (var use in batch.UseSkills) await session.SendGameAsync(CombatService.UseInSkill, use);
        foreach (var hit in batch.SkillHits) await session.SendGameAsync(CombatService.SkillHit, hit);
        foreach (var change in batch.AttrChanges) await session.SendGameAsync(CombatService.AoiAttrChange, change);
        foreach (var state in batch.StateChanges) await session.SendGameAsync(CombatService.EntityBaseChange, state);
    }

    // ---- RO3 messages ----

    /// <summary>Where a walking unit is now, from its segment start toward its end cell.</summary>
    private static Vec3 CurrentPos(MirroredUnit m, long now)
    {
        if (!m.Moving || m.MoveEndMs <= m.MoveStartMs) return new Vec3 { X = m.X, Y = m.Y, Z = m.Z };
        float t = Math.Clamp((now - m.MoveStartMs) / (float)(m.MoveEndMs - m.MoveStartMs), 0f, 1f);
        return new Vec3 { X = m.X + (m.ToX - m.X) * t, Y = m.Y + (m.ToY - m.Y) * t, Z = m.Z + (m.ToZ - m.Z) * t };
    }

    private static MovementInfo CurrentMovement(MirroredUnit m, long now)
    {
        var info = new MovementInfo { Pos = CurrentPos(m, now), Face = m.Face, ServerTime = now };
        if (m.Moving && m.MoveEndMs > now)
        {
            info.MoveType = MovementType.MoveTypeWalk;
            info.MoveDuration = (int)(m.MoveEndMs - now);
            info.MovementWalk = new MovementWalk { Dir = m.Face, Speed = m.SegmentSpeed, Acc = 0, EndHeight = m.ToY };
        }
        return info;
    }

    private static MovementChangeNtf BuildMoveWalk(MirroredUnit m, long now) => new()
    {
        Uid = m.Uid,
        TransType = MovementTransitionType.MoveTransNormal,
        MovementInfo = CurrentMovement(m, now),
    };

    private static MovementChangeNtf BuildMoveStop(MirroredUnit m, long now) => new()
    {
        Uid = m.Uid,
        TransType = MovementTransitionType.MoveTransNormal,
        MovementInfo = new MovementInfo
        {
            Pos = new Vec3 { X = m.X, Y = m.Y, Z = m.Z }, ServerTime = now, Face = m.Face, MoveType = MovementType.MoveTypeNone,
        },
    };

    /// <summary>
    /// A monster as MonsterUnit.Entity draws one (EntityType 1, empty name so the client shows NPCConfig._kName unless
    /// the model is a stand-in, camp and element of the template, HP/level/speed properties); an NPC as
    /// SceneService.NpcEntity (EntityType 2, camp 0) with rAthena's name without its #tag.
    /// </summary>
    private EntityBase BuildEntity(MirroredUnit m, long now)
    {
        var entity = new EntityBase
        {
            Uuid = (ulong)m.Uid,
            EntityTemplateID = (ulong)m.TemplateId,
            Face = m.Face,
            BornTimeMs = m.BornTimeMs,
            MovementInfo = CurrentMovement(m, now),
            NotifyType = EntityBase.Types.NotifyType.All,
        };
        if (!m.IsMonster)
        {
            entity.EntityType = 2; // UT_Npc
            entity.Name = HybridModelMap.CleanNpcName(m.Name);
            entity.State = EntityState.Alive;
            return entity;
        }
        var template = NPCConfig.Get(data, m.TemplateId);
        entity.EntityType = 1; // UT_Monster
        entity.Name = m.IsFallback ? HybridModelMap.CleanNpcName(m.Name) : "";
        entity.EntityCamp = (int)(template?.Camp ?? 3);
        entity.ElementType = (int)(template?.Element ?? 0);
        entity.State = m.Dead ? EntityState.Dead : EntityState.Alive;
        int speedCm = (int)MathF.Round(SpeedMps(m.Speed) * 100f);
        foreach (var (idx, value) in new (long, long)[]
                 {
                     (101, m.MaxHp), (2000, m.Dead ? 0 : m.Hp), (2002, Math.Max(1, m.Level)), (113, speedCm), (102, 0), (2001, 0),
                 })
            entity.Property.Add(new AoIProperty { Idx = idx, Data = value, BaseData = value });
        return entity;
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Hybrid: no RO3 model for rAthena {Kind} {Job}, drawing template {Template}")]
    private static partial void LogFallbackModel(ILogger log, RathenaUnitKind kind, int job, long template);
}
