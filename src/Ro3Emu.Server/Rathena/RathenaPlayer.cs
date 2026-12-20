using System.Collections.Concurrent;
using System.Text;
using System.Threading.Channels;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// One live rAthena player connection: logged in, character selected, inside the map server. A background reader
/// follows the map server (own position, map changes, units around) and queues what it sees as
/// <see cref="RathenaEvent"/>s for the game loop; one writer task sends every outbound packet in order, and a
/// keep-alive stops rAthena's stall timeout.
/// </summary>
public sealed partial class RathenaPlayer : IDisposable
{
    /// <summary>Events kept for a game loop that does not drain them (no RO3 session yet): newer ones are dropped.</summary>
    public const int MaxQueuedEvents = 4096;

    private readonly RoConnection _map;
    private readonly CancellationTokenSource _stop = new();
    private readonly ILogger _log;
    private readonly ConcurrentQueue<RathenaEvent> _events = new();
    private readonly Channel<byte[]> _outbound = Channel.CreateBounded<byte[]>(
        new BoundedChannelOptions(128) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    private volatile RathenaChar _character;
    private volatile bool _alive = true;
    private int _queued, _overflowWarned;
    private long _lastWalk = PackCell(-1, -1);
    private long _lastWalkMs;
    private long _portalFrom = PackCell(-1, -1);
    private long _portalHoldUntilMs;
    private long _arrival;
    private volatile bool _portalArmed;
    private readonly TimeProvider _clock;
    private long _attackTarget; // AID of the continuous attack, 0 none
    private long _approachTarget; // AID locked in RO3 and walked to before its attack (Approach), 0 none
    private long _approachUntilMs;
    private int _attackRadius;
    private long _followCell = PackCell(-1, -1); // the RO3 player's previous reported cell (FollowRo3)
    private long _lastChaseMs;
    private volatile int _attackRange = 1;
    private int _signalled;

    /// <summary>
    /// Cells the RO3 player must get away from where it arrived (login or warp) before a touch of its client's portal walks
    /// onto an RO1 warp again. RO1 drops a warped character next to the warp it leads to (prt_fild08 170,378 -> prontera
    /// 156,26, outside prontera's 156,22 warp), but RO3 puts its own portal trigger on that very spot (sc_prontera_001
    /// TravelPoint 36 at 156,26 radius 2; sc_prt_fild08_001 TravelPoint 2653 at 170,375): without this, every arrival
    /// would touch the portal and warp straight back. (inferred)
    /// </summary>
    private const int PortalRearmCells = 4;

    /// <summary>rAthena npc.hpp e_job_types: JT_WARPNPC (NPC_RANGE1_START + 1) and JT_HIDDEN_WARP_NPC, the classes of
    /// "warp" script lines. clif_spawn_unit sends them like any NPC (0x09FE/0x09FF, type 0x6).</summary>
    public const int WarpNpcJob = 45, HiddenWarpNpcJob = 139;

    /// <summary>How long, and within how many cells of where the RO3 player touched a portal, its own position reports
    /// are ignored so they do not cancel the walk onto the RO1 warp. (inferred: the client stops at its trigger)</summary>
    private const long PortalHoldMs = 2000;
    private const int PortalHoldCells = 2;

    /// <summary>
    /// While a continuous attack (CZ_REQUEST_ACT2 0x0437) runs, rAthena walks to the target and chases it itself, and any
    /// CZ_REQUEST_MOVE2 would end it (unit.cpp unit_walktoxy flag 4: unit_stop_attack). So the RO3 player's stops are
    /// never forwarded then, nor walks that stay within this many cells of the target (or of the distance the attack
    /// began at, if larger): the RO3 client approaches, stops and chases on its own. Only a walk away from the target is
    /// sent, which ends the attack as in RO1. (inferred)
    /// </summary>
    internal const int AttackChaseCells = 4;

    /// <summary>Shortest gap between two chases of the same attack (<see cref="ChaseTarget"/>), so an unreachable target
    /// cannot make rAthena and the bridge answer each other in a loop. (inferred)</summary>
    internal const long ChaseIntervalMs = 300;

    /// <summary>How long after a lock (<see cref="Approach"/>) the walk toward the target holds back the RO3 player's
    /// position reports while no attack (31102) came. (inferred: the client attacks within this once it arrives)</summary>
    internal const long ApproachHoldMs = 2000;

    public RathenaChar Character { get => _character; private set => _character = value; }

    /// <summary>Called on the reader thread when events wait and the game loop was not yet told (once until <see cref="AckEvents"/>),
    /// so they are drained at once instead of on the next 50 ms tick.</summary>
    public Action? EventsWaiting { get; set; }

    /// <summary>The game loop is draining: the next queued event signals <see cref="EventsWaiting"/> again.</summary>
    public void AckEvents() => Interlocked.Exchange(ref _signalled, 0);
    public bool Alive => _alive;
    public ConcurrentDictionary<uint, RathenaUnit> Units { get; } = new();

    private RathenaPlayer(RoConnection map, RathenaChar character, ILogger log, TimeProvider clock)
    {
        _map = map;
        _character = character;
        _log = log;
        _clock = clock;
        _arrival = PackCell(character.X, character.Y);
    }

    /// <summary>The next event the reader queued, oldest first (drained on the game loop).</summary>
    public bool TryDequeueEvent(out RathenaEvent ev)
    {
        if (!_events.TryDequeue(out var e)) { ev = null!; return false; }
        Interlocked.Decrement(ref _queued);
        ev = e;
        return true;
    }

    private void Enqueue(RathenaEvent ev)
    {
        if (Interlocked.Increment(ref _queued) > MaxQueuedEvents)
        {
            Interlocked.Decrement(ref _queued);
            if (Interlocked.Exchange(ref _overflowWarned, 1) == 0) LogQueueFull(_log, Character.Name, MaxQueuedEvents);
            return;
        }
        _events.Enqueue(ev);
        if (Interlocked.Exchange(ref _signalled, 1) == 0) EventsWaiting?.Invoke();
    }

    private static long PackCell(int x, int y) => ((long)x << 32) | (uint)y;

    private long NowMs => _clock.GetUtcNow().ToUnixTimeMilliseconds();

    /// <summary>
    /// The RO3 player stands on this cell: ask rAthena to walk there. At most every 150 ms while walking (the RO3 client
    /// reports every 100 ms), always on a stop; rAthena paths the gap itself. Never blocks the caller.
    /// </summary>
    public void FollowRo3(int x, int y, bool stop)
    {
        if (!Alive) return;
        long cell = PackCell(x, y);
        long previous = Interlocked.Exchange(ref _followCell, cell);
        long now = NowMs;
        if (!_portalArmed && Cells(cell, Interlocked.Read(ref _arrival)) >= PortalRearmCells) _portalArmed = true;
        if (now < Interlocked.Read(ref _portalHoldUntilMs) && Cells(cell, Interlocked.Read(ref _portalFrom)) <= PortalHoldCells) return;
        if (PickupHolds(now)) return;
        uint target = (uint)Interlocked.Read(ref _attackTarget);
        if (target == 0 && now < Interlocked.Read(ref _approachUntilMs)) target = (uint)Interlocked.Read(ref _approachTarget);
        if (target != 0)
        {
            if (Units.TryGetValue(target, out var t) && !t.Dead)
            {
                var (tx, ty) = TargetCell(t);
                int toTarget = Cells(cell, PackCell(tx, ty));
                // the hold narrows as RO3's player closes in: an attack started from afar (at the lock) would otherwise keep
                // the rAthena character at the mob while the RO3 one walked back up to its starting distance, hit from afar.
                // A step that closes on the target is a chase (the RO3 client follows a mob that ran off), never a walk
                // away, however far the mob got: the hold widens to it. (inferred)
                bool closing = Cells(previous, PackCell(tx, ty)) > toTarget;
                int radius = closing ? Math.Max(AttackChaseCells, toTarget + 1)
                    : Math.Min(Volatile.Read(ref _attackRadius), Math.Max(AttackChaseCells, toTarget + 1));
                Volatile.Write(ref _attackRadius, radius);
                if (ShouldSuppressWalkForAttack(stop, toTarget, radius)) return;
                stop = true; // a deliberate walk away: send it now so rAthena ends the continuous attack
            }
            ClearAttackHold();
        }
        if (IsAlreadyHeadingTo(x, y, now)) return;
        if (!stop && now - Interlocked.Read(ref _lastWalkMs) < FollowWalkGapMs) return;
        SendSteppedWalk(x, y, updateLastWalk: true);
    }

    /// <summary>
    /// The RO3 player touched one of its client's portals while standing on cell (x, y): walk the rAthena character onto
    /// the nearest RO1 warp NPC within <paramref name="reach"/> cells (CZ_REQUEST_MOVE2 0x035F to the warp's cell), so
    /// rAthena's own OnTouch moves it and answers 0x0091. RO3's gates and RO1's warp cells overlap only in part (prontera:
    /// RO3 trigger at 156,26 radius 2, RO3 floor down to y 24; RO1 warp 156,22 spanning y 20..24), so the RO3 player
    /// rarely reaches the RO1 cells by walking. False when no warp of the current map is that near.
    /// </summary>
    public bool WalkOntoNearestWarp(int x, int y, int reach)
    {
        if (!Alive || !_portalArmed) return false;
        long from = PackCell(x, y);
        RathenaUnit? best = null;
        int bestCells = int.MaxValue;
        foreach (var u in Units.Values)
        {
            if (!u.IsNpc || u.Job is not (WarpNpcJob or HiddenWarpNpcJob)) continue;
            int d = Cells(from, PackCell(u.X, u.Y));
            if (d <= reach && d < bestCells) (best, bestCells) = (u, d);
        }
        if (best is null) return false;
        Interlocked.Exchange(ref _portalFrom, from);
        Interlocked.Exchange(ref _portalHoldUntilMs, NowMs + PortalHoldMs);
        Interlocked.Exchange(ref _lastWalk, PackCell(best.X, best.Y));
        var mv = Pkt.Make(5, 0x035F); // CZ_REQUEST_MOVE2
        Pkt.WritePos(mv, 2, best.X, best.Y, 0);
        Send(mv);
        return true;
    }

    /// <summary>Chebyshev distance in cells between two packed cells (rAthena's square ranges).</summary>
    private static int Cells(long a, long b) =>
        Math.Max(Math.Abs((int)(a >> 32) - (int)(b >> 32)), Math.Abs((int)(uint)a - (int)(uint)b));

    /// <summary>Whether a position report of the RO3 player, <paramref name="cellsToTarget"/> from the attacked unit, stays
    /// with rAthena's attack (not forwarded): any stop, or a walk within <paramref name="radius"/> cells.</summary>
    internal static bool ShouldSuppressWalkForAttack(bool stop, int cellsToTarget, int radius) => stop || cellsToTarget <= radius;

    /// <summary>
    /// Attacks a unit: CZ_REQUEST_ACT2 0x0437 (7 bytes: targetID at 2, action at 6; clif_packetdb.hpp / clif_shuffle.hpp
    /// for PACKETVER > 20180307), action DMG_REPEAT 7 for a continuous attack or DMG_NORMAL 0 for one hit. rAthena walks
    /// into range itself (unit_attack). A continuous attack holds back the RO3 player's position reports
    /// (<see cref="AttackChaseCells"/>) until it walks away, dies, warps or interrupts.
    /// </summary>
    public void Attack(uint targetAid, bool continuous = true)
    {
        if (!Alive) return;
        if (continuous)
        {
            var (curX, curY) = CurrentCell();
            int start = 0;
            int tx = 0, ty = 0;
            bool hasTarget = Units.TryGetValue(targetAid, out var t) && !t.Dead;
            if (hasTarget)
            {
                (tx, ty) = TargetCell(t!);
                start = Cells(PackCell(curX, curY), PackCell(tx, ty));
            }
            Volatile.Write(ref _attackRadius, Math.Max(AttackChaseCells, start + 1));
            Interlocked.Exchange(ref _attackTarget, targetAid);
            Interlocked.Exchange(ref _approachTarget, 0);
            if (hasTarget && start > _attackRange) WalkTo(tx, ty); // walk to moving target's destination, not its stale start cell
        }
        var p = Pkt.Make(7, 0x0437); // CZ_REQUEST_ACT2
        Pkt.W32(p, 2, targetAid);
        p[6] = continuous ? RathenaEvents.ActAttackRepeat : RathenaEvents.ActAttackOnce;
        Send(p);
    }

    /// <summary>
    /// Respawns a dead character at its save point: CZ_RESTART 0x00B2 type 0 (clif_parse_Restart -> pc_respawn, which heals
    /// (0x00B0 SP_HP) and warps (0x0091)). Type 1, back to character select, is never sent.
    /// </summary>
    public void Respawn()
    {
        if (!Alive) return;
        var p = Pkt.Make(3, 0x00B2); // CZ_RESTART
        p[2] = 0;
        ClearAttackHold();
        Send(p);
    }

    /// <summary>The unit of the running continuous attack, 0 when none (walked away, interrupted, dead, warped).</summary>
    public uint AttackTarget => (uint)Interlocked.Read(ref _attackTarget);

    /// <summary>Stops holding back position reports for the attack (interrupt, death, walk away, target gone).</summary>
    public void ClearAttackHold()
    {
        Interlocked.Exchange(ref _attackTarget, 0);
        Interlocked.Exchange(ref _approachTarget, 0);
    }

    /// <summary>
    /// The RO3 player locked a mob (31029): its client walks there and sends the attack (31102) only on arrival, while
    /// the rAthena character would trail its position reports by a few cells and start its swings that much later. So
    /// the character starts walking to the target now (CZ_REQUEST_MOVE2 0x035F, no attack) and RO3's own reports near
    /// it are held back for <see cref="ApproachHoldMs"/>. True when it walked.
    /// </summary>
    public bool Approach(uint targetAid)
    {
        if (!Alive || Interlocked.Read(ref _attackTarget) == targetAid || !Units.TryGetValue(targetAid, out var t) || t.Dead) return false;
        var (curX, curY) = CurrentCell();
        var (tx, ty) = TargetCell(t);
        int start = Cells(PackCell(curX, curY), PackCell(tx, ty));
        if (start <= _attackRange) return false;
        Volatile.Write(ref _attackRadius, Math.Max(AttackChaseCells, start + 1));
        Interlocked.Exchange(ref _approachTarget, targetAid);
        Interlocked.Exchange(ref _approachUntilMs, NowMs + ApproachHoldMs);
        WalkTo(tx, ty);
        return true;
    }

    private long _lastForceMs;

    /// <summary>
    /// The RO3 player stands well apart from the rAthena character: walk the character toward (x, y) in a safe stepped
    /// hop (&lt;= 12 cells), clearing any attack hold, at most every <see cref="ForceFollowIntervalMs"/>. False when it did not walk.
    /// </summary>
    public bool ForceFollow(int x, int y)
    {
        long now = NowMs;
        if (!Alive || now - Interlocked.Read(ref _lastForceMs) < ForceFollowIntervalMs) return false;
        // the character fights a living target: it stands next to it (RO1 melee range 1) while the RO3 player stops a few
        // metres off at RO3's own range. Pulled there by another mob's hit, it left its target, walked back to it (0x0139)
        // and was pulled again. A walk away from the target ends the hold in FollowRo3 instead.
        if (IsAttackHolding(now)) return false;
        Interlocked.Exchange(ref _lastForceMs, now);
        ClearAttackHold();
        SendSteppedWalk(x, y, updateLastWalk: true);
        return true;
    }

    private const long ForceFollowIntervalMs = 300;

    /// <summary>The lock went to nothing or elsewhere: RO3's position reports count again.</summary>
    public void CancelApproach() => Interlocked.Exchange(ref _approachTarget, 0);

    /// <summary>Asks rAthena for a unit's name (CZ_REQNAME2 0x0368); the answer comes as a <see cref="UnitNameUpdatedEvent"/>.</summary>
    public void RequestName(uint aid)
    {
        var p = Pkt.Make(6, 0x0368);
        Pkt.W32(p, 2, aid);
        Send(p);
    }

    private void Send(byte[] packet)
    {
        if (Alive) _outbound.Writer.TryWrite(packet);
    }

    // ---- handshake: login server -> char server -> map server ----

    private sealed record LoginTicket(uint LoginId1, uint Aid, uint LoginId2, byte Sex, int CharPort);

    private readonly record struct CharEntry(uint Cid, string Name, int Slot, int Job, int Level, int JobLevel, int Money,
        int HairColor = 0, int ClothesColor = 0);

    private sealed record CharTicket(CharEntry Chosen, uint Cid, string Map, int MapPort);

    /// <summary>Highest char slot rAthena offers (MAX_CHARS 15 in the char select of PACKETVER 20200401). (inferred)</summary>
    private const int MaxCharSlots = 15;

    /// <summary>
    /// Which of the account's rAthena characters an RO3 role plays (index into <paramref name="chars"/>), or -1 for a new
    /// one: the character it is linked to; else the one of its name no other role plays; else, for a role from before the
    /// links, the account's first character (by slot) when no other role plays it and it is not named after another role
    /// of the account: every role without a character of its name used to play that one, so the first to come keeps it.
    /// Any other character the account has was never played by a role without its name, and is not taken.
    /// </summary>
    internal static int PickChar(IReadOnlyList<(uint Cid, string Name, int Slot)> chars, CharChoice choice)
    {
        int Find(Func<(uint Cid, string Name, int Slot), bool> match)
        {
            int best = -1;
            for (int i = 0; i < chars.Count; i++)
                if (match(chars[i]) && (best < 0 || chars[i].Slot < chars[best].Slot)) best = i;
            return best;
        }
        if (choice.LinkedCid is uint linked && Find(c => c.Cid == linked) is >= 0 and var own) return own;
        bool Free((uint Cid, string Name, int Slot) c) => !choice.TakenByOthers.Contains(c.Cid);
        int named = Find(c => Free(c) && string.Equals(c.Name, choice.Name, StringComparison.OrdinalIgnoreCase));
        if (named >= 0) return named;
        int first = Find(_ => true);
        return choice.LinkedCid == null && first >= 0 && Free(chars[first]) && !choice.OtherRoleNames.Contains(chars[first].Name) ? first : -1;
    }

    internal static async Task<RathenaPlayer?> ConnectAsync(RathenaLink link, string user, string pass, CharChoice preferred, ILogger log)
    {
        var table = link.PacketTable;
        if (await LoginServerAsync(link.Host, link.LoginPort, table, user, pass, log) is not { } ticket) return null;
        // a home server answers its LAN address for the char server; the bridge runs next to it
        if (await CharServerAsync(link.Host, table, ticket, link.Pin, user, preferred, log) is not { } chosen) return null;
        return await MapServerAsync(link.Host, table, ticket, chosen, log, link.Clock);
    }

    private static async Task<LoginTicket?> LoginServerAsync(string host, int port, RoPacketTable table, string user, string pass, ILogger log)
    {
        using var login = await RoConnection.ConnectAsync(host, port, table);
        await login.SendAsync(RathenaLink.LoginPacket(user, pass));
        var lr = await login.ReadPacketAsync();
        if (lr?.Id != 0x0AC4) // AC_ACCEPT_LOGIN
        {
            LogLoginRefused(log, user, lr?.Id ?? 0);
            return null;
        }
        var a = lr.Value.Data;
        return new LoginTicket(Pkt.U32(a, 4), Pkt.U32(a, 8), Pkt.U32(a, 12), a[46], Pkt.U16(a, 68));
    }

    private static async Task<CharTicket?> CharServerAsync(string host, RoPacketTable table, LoginTicket ticket, string pin, string user,
        CharChoice preferred, ILogger log)
    {
        using var chr = await RoConnection.ConnectAsync(host, ticket.CharPort, table);
        var p = Pkt.Make(17, 0x0065); // CH_ENTER
        Pkt.W32(p, 2, ticket.Aid); Pkt.W32(p, 6, ticket.LoginId1); Pkt.W32(p, 10, ticket.LoginId2); p[16] = ticket.Sex;
        await chr.SendAsync(p);
        await chr.ReadRawAsync(4);
        var chars = await ReadCharListAsync(chr, ticket, pin);
        int pick = PickChar([.. chars.Select(c => (c.Cid, c.Name, c.Slot))], preferred);
        CharEntry chosen;
        if (pick >= 0) chosen = chars[pick];
        else
        {
            // a role's own new character, in the first free slot (a role of another account may hold its name: refused)
            string name = preferred.Name.Length is >= 4 and <= 23 ? preferred.Name : user;
            int slot = Enumerable.Range(0, MaxCharSlots).FirstOrDefault(s => chars.All(c => c.Slot != s), -1);
            if (slot < 0 || await CreateCharAsync(chr, ticket, name, slot, log) is not { } made) return null;
            chosen = made;
            LogCharCreated(log, name, user);
        }
        return await SelectCharAsync(chr, chosen, log);
    }

    /// <summary>HC_ACK_CHARINFO_PER_PAGE pages until an empty one, answering the pincode check (0x08B9) on the way.</summary>
    private static async Task<List<CharEntry>> ReadCharListAsync(RoConnection chr, LoginTicket ticket, string pin)
    {
        var chars = new List<CharEntry>();
        bool pinOk = false, listDone = false, requested = false;
        for (int guard = 0; guard < 40 && !(pinOk && listDone); guard++)
        {
            var pk = await chr.ReadPacketAsync(4000);
            if (pk is null)
            {
                if (requested) break;
                await chr.SendAsync(Pkt.Make(2, 0x09A1)); // CH_CHARLIST_REQ
                requested = true;
                continue;
            }
            var (id, d) = pk.Value;
            switch (id)
            {
                case 0x09A0 when !requested: // HC_CHARLIST_NOTIFY
                    await chr.SendAsync(Pkt.Make(2, 0x09A1));
                    requested = true;
                    break;
                case 0x099D or 0x0B72:
                    if (d.Length <= 4) { listDone = true; break; }
                    for (int o = 4; o + 155 <= d.Length; o += 155) // CHARACTER_INFO, PACKETVER 20200401
                        // money: int32 at o + 12, joblevel: int32 at o + 24 (packets.hpp CHARACTER_INFO: GID, int64 exp, money,
                        // int64 jobexp, joblevel); headpalette int16 at o + 84, bodypalette int16 at o + 86
                        chars.Add(new CharEntry(Pkt.U32(d, o), Pkt.Str(d, o + 88, 24), d[o + 118], Pkt.U16(d, o + 64), Pkt.U16(d, o + 72),
                            Math.Max(1, Pkt.I32(d, o + 24)), Pkt.I32(d, o + 12), Pkt.U16(d, o + 84), Pkt.U16(d, o + 86)));
                    break;
                case 0x08B9: // HC_SECOND_PASSWD_LOGIN: seed, AID, state
                    uint seed = Pkt.U32(d, 2);
                    int state = Pkt.U16(d, 10);
                    if (state == 0) { pinOk = true; break; }
                    var pp = Pkt.Make(10, (ushort)(state == 1 ? 0x08B8 : 0x08BA));
                    Pkt.W32(pp, 2, ticket.Aid); Pkt.Str(pp, 6, Pkt.EncryptPin(seed, pin), 4);
                    await chr.SendAsync(pp);
                    break;
            }
        }
        return chars;
    }

    /// <summary>CH_MAKE_CHAR 0x0A39 in <paramref name="slot"/>; HC_ACCEPT_MAKECHAR (0x006D / 0x0B6F) carries the new char id.</summary>
    private static async Task<CharEntry?> CreateCharAsync(RoConnection chr, LoginTicket ticket, string name, int slot, ILogger log)
    {
        var mk = Pkt.Make(36, 0x0A39);
        Pkt.Str(mk, 2, name, 23); mk[26] = (byte)slot; Pkt.W16(mk, 27, 0); Pkt.W16(mk, 29, 1); Pkt.W32(mk, 31, 0); mk[35] = ticket.Sex;
        await chr.SendAsync(mk);
        var made = await chr.ReadPacketAsync(5000);
        if (made?.Id is not (0x006D or 0x0B6F))
        {
            LogCharRefused(log, name, made?.Id ?? 0);
            return null;
        }
        return new CharEntry(Pkt.U32(made.Value.Data, 2), name, slot, 0, 1, 1, 0);
    }

    /// <summary>CH_SELECT_CHAR 0x0066, then HC_NOTIFY_ZONESVR 0x0AC5: char id, map name, map server port.</summary>
    private static async Task<CharTicket?> SelectCharAsync(RoConnection chr, CharEntry chosen, ILogger log)
    {
        var sel = Pkt.Make(3, 0x0066);
        sel[2] = (byte)chosen.Slot;
        await chr.SendAsync(sel);
        (ushort Id, byte[] Data)? zone = null;
        for (int i = 0; i < 6 && zone?.Id != 0x0AC5; i++)
        {
            zone = await chr.ReadPacketAsync(5000);
            if (zone is null) break;
        }
        if (zone?.Id != 0x0AC5)
        {
            LogNoMap(log, chosen.Name);
            return null;
        }
        var z = zone.Value.Data;
        return new CharTicket(chosen, Pkt.U32(z, 2), StripExt(Pkt.Str(z, 6, 16)), Pkt.U16(z, 26));
    }

    /// <summary>CZ_ENTER2 0x0436, then ZC_ACCEPT_ENTER2/3 (0x02EB / 0x0A18) with the spawn cell; LoadEndAck 0x007D starts the world.</summary>
    private static async Task<RathenaPlayer?> MapServerAsync(string host, RoPacketTable table, LoginTicket ticket, CharTicket chosen, ILogger log,
        TimeProvider clock)
    {
        var map = await RoConnection.ConnectAsync(host, chosen.MapPort, table);
        try
        {
            var w = Pkt.Make(19, 0x0436);
            Pkt.W32(w, 2, ticket.Aid); Pkt.W32(w, 6, chosen.Cid); Pkt.W32(w, 10, ticket.LoginId1);
            Pkt.W32(w, 14, (uint)Environment.TickCount); w[18] = ticket.Sex;
            await map.SendAsync(w);
            for (int i = 0; i < 40; i++)
            {
                if (await map.ReadPacketAsync(5000) is not { } pk) break;
                var (id, d) = pk;
                if (id == 0x0074) { LogMapRefused(log, chosen.Chosen.Name); break; }
                if (id is not (0x02EB or 0x0A18)) continue;
                var (x, y, _) = Pkt.PosDir(d, 6);
                await map.SendAsync(Pkt.Make(2, 0x007D));
                var c = chosen.Chosen;
                var rc = new RathenaChar(ticket.Aid, chosen.Cid, c.Name, c.Job, c.Level, chosen.Map, x, y, c.JobLevel, c.Money,
                    c.HairColor, c.ClothesColor);
                var player = new RathenaPlayer(map, rc, log, clock);
                player.Start();
                LogEntered(log, c.Name, c.Job, c.Level, chosen.Map, x, y);
                return player;
            }
        }
        catch { map.Dispose(); throw; }
        map.Dispose();
        return null;
    }

    private static string StripExt(string map) => map.EndsWith(".gat", StringComparison.OrdinalIgnoreCase) ? map[..^4] : map;

    // ---- live connection ----

    private void Start()
    {
        _ = Task.Run(ReadLoopAsync);
        _ = Task.Run(WriteLoopAsync);
        _ = Task.Run(KeepAliveAsync);
    }

    private async Task WriteLoopAsync()
    {
        try
        {
            await foreach (var packet in _outbound.Reader.ReadAllAsync(_stop.Token))
                await _map.SendAsync(packet, _stop.Token);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException or InvalidOperationException) { }
    }

    private async Task KeepAliveAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(10), _stop.Token);
                var t = Pkt.Make(6, 0x0360); // CZ_REQUEST_TIME2
                Pkt.W32(t, 2, (uint)Environment.TickCount);
                Send(t);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { }
    }

    private async Task ReadLoopAsync()
    {
        string reason = "stopped";
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var pk = await _map.ReadPacketAsync(30000, _stop.Token);
                if (pk is { } p) HandlePacket(p.Id, p.Data);
            }
        }
        catch (Exception e) when (e is EndOfStreamException or InvalidDataException or TimeoutException)
        {
            reason = e.Message;
            LogReadFailed(_log, Character.Name, e.Message);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException or InvalidOperationException)
        {
            reason = e.GetType().Name;
        }
        finally
        {
            _alive = false;
            _outbound.Writer.TryComplete();
            Enqueue(new PlayerDisconnectedEvent(reason));
            LogClosed(_log, Character.Name);
        }
    }

    /// <summary>One map server packet, on the reader thread: updates <see cref="Character"/> and <see cref="Units"/>, queues events.</summary>
    private void HandlePacket(ushort id, byte[] d)
    {
        switch (id)
        {
            case 0x0087 when d.Length >= 12: // ZC_NOTIFY_PLAYERMOVE: moveStartTime, MoveData; own walk accepted
                OnPlayerMoveAccepted(Pkt.MoveData(d, 6));
                break;
            case 0x0088 when d.Length >= 10: // ZC_STOPMOVE
                StopMove(Pkt.U32(d, 2), Pkt.U16(d, 6), Pkt.U16(d, 8));
                break;
            case 0x0086 when d.Length >= 16: // ZC_NOTIFY_MOVE
                NotifyMove(Pkt.U32(d, 2), Pkt.MoveData(d, 6), Pkt.U32(d, 12));
                break;
            case 0x0091 when d.Length >= 22: // ZC_NPCACK_MAPMOVE
                MapMove(StripExt(Pkt.Str(d, 2, 16)), Pkt.U16(d, 18), Pkt.U16(d, 20));
                break;
            case 0x09FD or 0x09FE or 0x09FF:
                if (TryParseUnitPacket(id, d) is { } unit && unit.Aid != Character.AccountId)
                {
                    Units[unit.Aid] = unit;
                    if (unit.IsWalking) OnAttackTargetMoved(unit.Aid, unit.ToX, unit.ToY);
                    Enqueue(new UnitEnteredEvent(Character.Map, unit));
                }
                break;
            case 0x0080 when d.Length >= 7: // ZC_NOTIFY_VANISH
                uint gone = Pkt.U32(d, 2);
                Units.TryRemove(gone, out _);
                Enqueue(new UnitVanishedEvent(gone, d[6]));
                break;
            case 0x0095 or 0x0195 or 0x0A30 or 0x0ADF:
                NameAnswer(id, d);
                break;
            default:
                HandleCombatPacket(id, d);
                break;
        }
    }

    /// <summary>The combat packets of the map server (Phase 2): damage, mob HP, own vitals, resurrection, range failures.</summary>
    private void HandleCombatPacket(ushort id, byte[] d)
    {
        switch (id)
        {
            case 0x08C8 when TryParseActionPacket(d) is { } act: // ZC_NOTIFY_ACT
                OnSelfHit(act);
                Enqueue(act);
                break;
            case 0x01DE when TryParseSkillDamagePacket(d) is { } skillHit: // ZC_NOTIFY_SKILL
                OnSelfHit(skillHit);
                Enqueue(skillHit);
                break;
            case 0x0977 when TryParseMonsterHpPacket(d) is { } hp: // ZC_HP_INFO
                if (Units.TryGetValue(hp.Aid, out var u)) Units[hp.Aid] = u with { Hp = hp.Hp, MaxHp = hp.MaxHp };
                Enqueue(hp);
                break;
            case 0x00B0 when TryParseParChangePacket(d) is { VarId: RathenaEvents.SpHp or RathenaEvents.SpMaxHp or RathenaEvents.SpSp or RathenaEvents.SpMaxSp } par:
                Enqueue(par); // ZC_PAR_CHANGE of a tracked vital; progression values go to HandleProgressionPacket
                break;
            case 0x013A when d.Length >= 4: // ZC_ATTACK_RANGE: the weapon's reach in cells (sent on login and equip)
                _attackRange = Math.Max(1, (int)Pkt.I16(d, 2));
                break;
            case 0x0148 when d.Length >= 8: // ZC_RESURRECTION
                Enqueue(new UnitResurrectedEvent(Pkt.U32(d, 2), Pkt.I16(d, 6)));
                break;
            case 0x0139 when d.Length >= 16: // ZC_ATTACK_FAILURE_FOR_DISTANCE
                var far = new AttackFailedDistanceEvent(Pkt.U32(d, 2), Pkt.I16(d, 6), Pkt.I16(d, 8), Pkt.I16(d, 10), Pkt.I16(d, 12), Pkt.I16(d, 14));
                ChaseTarget(far.TargetAid, far.TargetX, far.TargetY);
                Enqueue(far);
                break;
            default:
                HandleProgressionPacket(id, d);
                break;
        }
    }

    /// <summary>The progression packets of the map server (Phase 3): status window, stat costs, levels, EXP, level-up effects.</summary>
    private void HandleProgressionPacket(ushort id, byte[] d)
    {
        RathenaEvent? ev = id switch
        {
            0x00BD => TryParseFullStatusPacket(d),
            0x0141 => TryParseCoupleStatusPacket(d),
            0x00BE => TryParseStatusUpgradeCostPacket(d),
            0x00BC => TryParseStatusChangeAckPacket(d),
            0x00B0 => TryParseParChangePacket(d) is { } par ? new StatParamChangedEvent(par.VarId, par.Value) : null,
            0x00B1 => TryParseLongParChangePacket(d),
            0x0ACB => TryParseLongLongParChangePacket(d),
            0x019B => TryParseUnitEffectPacket(d),
            0x008E or 0x02C1 => TryParseChatReplyPacket(d),
            0x0983 or 0x043F or 0x0196 => TryParseStatusIconPacket(d),
            0x01D7 => TryParseSpriteChangePacket(d),
            _ => null,
        };
        if (ev is null)
        {
            HandleInventoryPacket(id, d);
            return;
        }
        // Other units' icons and looks: their own RO3 sessions show them (another player) or RO3 has no place for them.
        if (ev is StatusIconEvent { Aid: var iconAid } && iconAid != Character.AccountId) return;
        if (ev is SpriteChangedEvent { Aid: var lookAid } && lookAid != Character.AccountId) return;
        if (ev is StatParamChangedEvent stat)
        {
            if (RathenaEvents.IsTrackedInventoryParam(stat.VarId))
            {
                InventoryParamChanged(stat.VarId, (int)Math.Clamp(stat.Value, int.MinValue, int.MaxValue));
                return;
            }
            if (!RathenaEvents.IsTrackedProgressionParam(stat.VarId)) return;
            if (stat.VarId == RathenaEvents.SpSpeed)
            {
                SetWalkSpeed((int)Math.Clamp(stat.Value, 1, int.MaxValue));
            }
            else
            {
                int level = (int)Math.Clamp(stat.Value, 1, int.MaxValue);
                if (stat.VarId == RathenaEvents.SpBaseLevel) Character = Character with { Level = level };
                else if (stat.VarId == RathenaEvents.SpJobLevel) Character = Character with { JobLevel = level };
            }
        }
        if (ev != null) Enqueue(ev);
    }

    /// <summary>
    /// CZ_STATUS_CHANGE 0x00BB, 5 bytes: statusType (SP_STR..SP_LUK) 2, amount 4 (clif_packetdb.hpp
    /// <c>parseable_packet(0x00bb,5,clif_parse_StatusUp,2,4)</c>). pc.cpp pc_statusup honors amount > 1, caps it at the
    /// affordable increase and answers ZC_STATUS_CHANGE 0x00BE (SP_U*), ZC_PAR_CHANGE SP_STATUSPOINT and
    /// ZC_STATUS_CHANGE_ACK 0x00BC ok=1 with the new value; a refusal is 0x00BC ok=0.
    /// </summary>
    public void RaiseStat(ushort statusType, byte amount = 1)
    {
        if (!Alive || amount == 0) return;
        var p = Pkt.Make(5, 0x00BB);
        Pkt.W16(p, 2, statusType);
        p[4] = amount;
        Send(p);
    }

    /// <summary>
    /// rAthena does not walk a player to its target: unit_attack_timer_sub answers an attack out of reach with
    /// ZC_ATTACK_FAILURE_FOR_DISTANCE 0x0139 (clif_movetoattack) and leaves the walk to the client. As the RO1 client
    /// does, walk toward the target's cell (0x035F) and ask again (0x0437): unit_attack keeps an attack requested while
    /// walking as a step action and swings once in range. Only for the running continuous attack.
    /// </summary>
    private void ChaseTarget(uint targetAid, int x, int y)
    {
        if (!Alive || (uint)Interlocked.Read(ref _attackTarget) != targetAid) return;
        long now = NowMs;
        if (now - Interlocked.Read(ref _lastChaseMs) < ChaseIntervalMs) return;
        WalkTo(x, y);
        var act = Pkt.Make(7, 0x0437); // CZ_REQUEST_ACT2
        Pkt.W32(act, 2, targetAid);
        act[6] = RathenaEvents.ActAttackRepeat;
        Send(act);
    }

    /// <summary>Walks toward an attack target's cell in a safe stepped hop (CZ_REQUEST_MOVE2 0x035F); the 0x0437 sent next becomes rAthena's step action.</summary>
    private void WalkTo(int x, int y)
    {
        Interlocked.Exchange(ref _lastChaseMs, NowMs);
        SendSteppedWalk(x, y, updateLastWalk: false);
    }

    /// <summary>ZC_NOTIFY_ACT 0x08C8 (see <see cref="ActionPerformedEvent"/>), or null when short or another packet.</summary>
    internal static ActionPerformedEvent? TryParseActionPacket(byte[] d)
    {
        if (d.Length < 34 || Pkt.U16(d, 0) != 0x08C8) return null;
        return new ActionPerformedEvent(Pkt.U32(d, 2), Pkt.U32(d, 6), Pkt.U32(d, 10), Pkt.I32(d, 14), Pkt.I32(d, 18), Pkt.I32(d, 22),
            d[26] != 0, Pkt.I16(d, 27), d[29], Pkt.I32(d, 30));
    }

    /// <summary>
    /// ZC_NOTIFY_SKILL 0x01DE, 33 bytes (packets_struct.hpp PACKET_ZC_NOTIFY_SKILL, clif_skill_damage): SKID 2, AID 4,
    /// targetID 8, startTime 12, attackMT 16, attackedMT 20, damage 24, level 28, count 30, action 32. A skill's damage
    /// (a mob's Earthquake or Dark Strike), read as the hit of a <see cref="ActionPerformedEvent"/> so it is drawn like a
    /// swing; count is its number of hits. Null when short or another packet.
    /// </summary>
    internal static ActionPerformedEvent? TryParseSkillDamagePacket(byte[] d)
    {
        if (d.Length < 33 || Pkt.U16(d, 0) != 0x01DE) return null;
        return new ActionPerformedEvent(Pkt.U32(d, 4), Pkt.U32(d, 8), Pkt.U32(d, 12), Pkt.I32(d, 16), Pkt.I32(d, 20), Pkt.I32(d, 24),
            false, Pkt.I16(d, 30), d[32], 0)
        { SkillId = Pkt.U16(d, 2) };
    }

    /// <summary>ZC_HP_INFO 0x0977: id 2, hp 6, maxHp 10; null when short or another packet.</summary>
    internal static MonsterHpUpdatedEvent? TryParseMonsterHpPacket(byte[] d) =>
        d.Length < 14 || Pkt.U16(d, 0) != 0x0977 ? null : new MonsterHpUpdatedEvent(Pkt.U32(d, 2), Pkt.I32(d, 6), Pkt.I32(d, 10));

    /// <summary>ZC_PAR_CHANGE 0x00B0: varID 2, count 4; null when short or another packet.</summary>
    internal static PlayerVitalsChangedEvent? TryParseParChangePacket(byte[] d) =>
        d.Length < 8 || Pkt.U16(d, 0) != 0x00B0 ? null : new PlayerVitalsChangedEvent(Pkt.U16(d, 2), Pkt.I32(d, 4));

    /// <summary>ZC_STATUS 0x00BD (see <see cref="FullStatusLoadedEvent"/>); null when short or another packet.</summary>
    internal static FullStatusLoadedEvent? TryParseFullStatusPacket(byte[] d)
    {
        if (d.Length < 44 || Pkt.U16(d, 0) != 0x00BD) return null;
        return new FullStatusLoadedEvent(Pkt.U16(d, 2), d[4], d[5], d[6], d[7], d[8], d[9], d[10], d[11], d[12], d[13], d[14], d[15],
            Pkt.I16(d, 16), Pkt.I16(d, 18), Pkt.I16(d, 20), Pkt.I16(d, 22), Pkt.I16(d, 24), Pkt.I16(d, 26), Pkt.I16(d, 28),
            Pkt.I16(d, 30), Pkt.I16(d, 32), Pkt.I16(d, 34), Pkt.I16(d, 36), Pkt.I16(d, 38), Pkt.I16(d, 40));
    }

    /// <summary>ZC_COUPLESTATUS 0x0141: statusType 2 (uint32), defaultStatus 6, plusStatus 10.</summary>
    internal static CoupleStatusChangedEvent? TryParseCoupleStatusPacket(byte[] d) =>
        d.Length < 14 || Pkt.U16(d, 0) != 0x0141 ? null : new CoupleStatusChangedEvent(Pkt.U32(d, 2), Pkt.I32(d, 6), Pkt.I32(d, 10));

    /// <summary>ZC_STATUS_CHANGE 0x00BE: statusID 2, value 4.</summary>
    internal static StatusUpgradeCostChangedEvent? TryParseStatusUpgradeCostPacket(byte[] d) =>
        d.Length < 5 || Pkt.U16(d, 0) != 0x00BE ? null : new StatusUpgradeCostChangedEvent(Pkt.U16(d, 2), d[4]);

    /// <summary>ZC_STATUS_CHANGE_ACK 0x00BC: sp 2, ok 4, value 5.</summary>
    internal static StatusChangeAckEvent? TryParseStatusChangeAckPacket(byte[] d) =>
        d.Length < 6 || Pkt.U16(d, 0) != 0x00BC ? null : new StatusChangeAckEvent(Pkt.U16(d, 2), d[4] != 0, d[5]);

    /// <summary>ZC_LONGPAR_CHANGE 0x00B1: varID 2, amount 4 (int32).</summary>
    internal static StatParamChangedEvent? TryParseLongParChangePacket(byte[] d) =>
        d.Length < 8 || Pkt.U16(d, 0) != 0x00B1 ? null : new StatParamChangedEvent(Pkt.U16(d, 2), Pkt.I32(d, 4));

    /// <summary>ZC_LONGLONGPAR_CHANGE 0x0ACB: varID 2, amount 4 (int64).</summary>
    internal static StatParamChangedEvent? TryParseLongLongParChangePacket(byte[] d) =>
        d.Length < 12 || Pkt.U16(d, 0) != 0x0ACB ? null : new StatParamChangedEvent(Pkt.U16(d, 2), Pkt.I64(d, 4));

    /// <summary>ZC_NOTIFY_PLAYERCHAT 0x008E: len 2, text 4; ZC_NPC_CHAT 0x02C1: len 2, accountID 4, color 8, text 12.</summary>
    internal static ChatReplyEvent? TryParseChatReplyPacket(byte[] d)
    {
        int start = d.Length >= 4 && Pkt.U16(d, 0) == 0x008E ? 4 : d.Length >= 12 && Pkt.U16(d, 0) == 0x02C1 ? 12 : -1;
        if (start < 0) return null;
        int end = Array.IndexOf(d, (byte)0, start);
        string text = Encoding.Latin1.GetString(d, start, (end < 0 ? d.Length : end) - start).Trim();
        return text.Length == 0 ? null : new ChatReplyEvent(text);
    }

    /// <summary>
    /// CZ_REQUEST_CHAT 0x00F3 (clif_packetdb.hpp <c>parseable_packet(0x00f3,-1,clif_parse_GlobalMessage,2,4)</c>): len, then
    /// "name : message". clif_process_message kicks a player whose text does not start with its exact name, and runs an
    /// @command (is_atcommand) instead of saying it; the group's permissions decide which commands work.
    /// </summary>
    public bool SendChat(string message)
    {
        if (!Alive || string.IsNullOrWhiteSpace(message)) return false;
        var text = Encoding.Latin1.GetBytes($"{Character.Name} : {message.Trim()}");
        if (text.Length > MaxChatBytes) return false;
        var p = Pkt.Make(4 + text.Length + 1, 0x00F3);
        Pkt.W16(p, 2, (ushort)p.Length);
        text.CopyTo(p, 4);
        Send(p);
        return true;
    }

    /// <summary>rAthena's CHAT_SIZE_MAX (255 + 1) less the NUL: a longer line is refused there.</summary>
    private const int MaxChatBytes = 255;

    /// <summary>0x0983 / 0x043F / 0x0196, see <see cref="StatusIconEvent"/>; a start without timers (0x0196 state 1) has no time.</summary>
    internal static StatusIconEvent? TryParseStatusIconPacket(byte[] d)
    {
        if (d.Length < 9) return null;
        ushort id = Pkt.U16(d, 0);
        bool on = d[8] != 0;
        return id switch
        {
            0x0983 when d.Length >= 29 => new StatusIconEvent(Pkt.U16(d, 2), Pkt.U32(d, 4), on, Pkt.I32(d, 13), Pkt.I32(d, 17)),
            0x043F when d.Length >= 25 => new StatusIconEvent(Pkt.U16(d, 2), Pkt.U32(d, 4), on, Pkt.I32(d, 9), Pkt.I32(d, 13)),
            0x0196 => new StatusIconEvent(Pkt.U16(d, 2), Pkt.U32(d, 4), on, 0, 0),
            _ => null,
        };
    }

    /// <summary>ZC_SPRITE_CHANGE2 0x01D7, see <see cref="SpriteChangedEvent"/>.</summary>
    internal static SpriteChangedEvent? TryParseSpriteChangePacket(byte[] d) =>
        d.Length < 15 || Pkt.U16(d, 0) != 0x01D7 ? null : new SpriteChangedEvent(Pkt.U32(d, 2), d[6], Pkt.I32(d, 7), Pkt.I32(d, 11));

    /// <summary>ZC_NOTIFY_EFFECT 0x019B: aid 2, effectId 6.</summary>
    internal static UnitEffectEvent? TryParseUnitEffectPacket(byte[] d) =>
        d.Length < 10 || Pkt.U16(d, 0) != 0x019B ? null : new UnitEffectEvent(Pkt.U32(d, 2), Pkt.U32(d, 6));

    private void StopMove(uint aid, int x, int y)
    {
        if (aid == Character.AccountId) { OnSelfStopMove(x, y); return; }
        if (Units.TryGetValue(aid, out var u)) Units[aid] = u with { X = x, Y = y, ToX = x, ToY = y, IsWalking = false };
        OnAttackTargetMoved(aid, x, y);
        Enqueue(new UnitStoppedEvent(Character.Map, aid, x, y));
    }

    private void NotifyMove(uint aid, (int FromX, int FromY, int ToX, int ToY) m, uint startTime)
    {
        if (aid == Character.AccountId) return;
        if (Units.TryGetValue(aid, out var u)) Units[aid] = u with { X = m.FromX, Y = m.FromY, ToX = m.ToX, ToY = m.ToY, IsWalking = true };
        OnAttackTargetMoved(aid, m.ToX, m.ToY);
        Enqueue(new UnitMovedEvent(Character.Map, aid, m.FromX, m.FromY, m.ToX, m.ToY, startTime));
    }

    private void MapMove(string map, int x, int y)
    {
        Character = Character with { Map = map, X = x, Y = y };
        OnSelfMapMoved();
        Units.Clear();
        Send(Pkt.Make(2, 0x007D)); // CZ_NOTIFY_ACTORINIT (LoadEndAck): rAthena then sends the new map's units
        Interlocked.Exchange(ref _lastWalk, PackCell(x, y));
        Interlocked.Exchange(ref _arrival, PackCell(x, y));
        ClearAttackHold();
        _portalArmed = false;
        LogWarped(_log, Character.Name, map, x, y);
        Enqueue(new PlayerWarpedEvent(Character));
    }

    /// <summary>0x0095/0x0195/0x0A30: gid at 2, name[24] at 6. 0x0ADF: gid at 2, groupId at 6, name[24] at 10.</summary>
    private void NameAnswer(ushort id, byte[] d)
    {
        int at = id == 0x0ADF ? 10 : 6;
        if (d.Length < at + 1) return;
        uint aid = Pkt.U32(d, 2);
        string name = Pkt.Str(d, at, 24);
        if (Units.TryGetValue(aid, out var u)) Units[aid] = u with { Name = name };
        Enqueue(new UnitNameUpdatedEvent(aid, name));
    }

    /// <summary>
    /// A unit entry of PACKETVER 20200401, or null when too short. Fixed headers (rAthena packets_struct.hpp, verified
    /// against a live capture): packet_spawn_unit 0x09FE 83 bytes, packet_idle_unit 0x09FF 84 (state byte at 68 shifts
    /// what follows by one), packet_unit_walking 0x09FD 90 (moveStartTime at 37, MoveData[6] at 67); the name follows.
    /// Common: objecttype 4, AID 5, GID 9, speed 13, job 23.
    /// </summary>
    internal static RathenaUnit? TryParseUnitPacket(ushort id, byte[] d)
    {
        int header = id switch { 0x09FE => 83, 0x09FF => 84, 0x09FD => 90, _ => 0 };
        if (header == 0 || d.Length < header) return null;
        var kind = (RathenaUnitKind)d[4];
        uint aid = Pkt.U32(d, 5);
        int speed = Pkt.I16(d, 13), job = Pkt.U16(d, 23);
        string name = Pkt.Str(d, header, 24);
        if (id == 0x09FD)
        {
            var (fx, fy, tx, ty) = Pkt.MoveData(d, 67);
            return new RathenaUnit(aid, kind, job, name, fx, fy, 0, speed, Pkt.I16(d, 75), Pkt.I32(d, 83), Pkt.I32(d, 79),
                d[87] != 0, true, tx, ty, 0);
        }
        var (x, y, dir) = Pkt.PosDir(d, 63);
        if (id == 0x09FE)
            return new RathenaUnit(aid, kind, job, name, x, y, dir, speed, Pkt.I16(d, 68), Pkt.I32(d, 76), Pkt.I32(d, 72),
                d[80] != 0, false, x, y, 0);
        return new RathenaUnit(aid, kind, job, name, x, y, dir, speed, Pkt.I16(d, 69), Pkt.I32(d, 77), Pkt.I32(d, 73),
            d[81] != 0, false, x, y, d[68]);
    }

    public void Dispose()
    {
        _alive = false;
        _outbound.Writer.TryComplete();
        _stop.Cancel();
        _map.Dispose();
        _stop.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "rAthena refused login of {User}: 0x{Id:X4}")]
    private static partial void LogLoginRefused(ILogger log, string user, ushort id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "rAthena refused to create {Name}: 0x{Id:X4}")]
    private static partial void LogCharRefused(ILogger log, string name, ushort id);

    [LoggerMessage(Level = LogLevel.Information, Message = "rAthena character {Name} created for {User}")]
    private static partial void LogCharCreated(ILogger log, string name, string user);

    [LoggerMessage(Level = LogLevel.Warning, Message = "rAthena char server gave no map for {Name}")]
    private static partial void LogNoMap(ILogger log, string name);

    [LoggerMessage(Level = LogLevel.Warning, Message = "rAthena map server refused {Name}")]
    private static partial void LogMapRefused(ILogger log, string name);

    [LoggerMessage(Level = LogLevel.Information, Message = "rAthena: {Name} (job {Job}, lv {Level}) is in {Map} at {X},{Y}")]
    private static partial void LogEntered(ILogger log, string name, int job, int level, string map, int x, int y);

    [LoggerMessage(Level = LogLevel.Information, Message = "rAthena: {Name} moved to {Map} {X},{Y}")]
    private static partial void LogWarped(ILogger log, string name, string map, int x, int y);

    [LoggerMessage(Level = LogLevel.Warning, Message = "rAthena connection of {Name} broke: {Error}")]
    private static partial void LogReadFailed(ILogger log, string name, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "rAthena connection of {Name} closed")]
    private static partial void LogClosed(ILogger log, string name);

    [LoggerMessage(Level = LogLevel.Warning, Message = "rAthena events of {Name} over {Max} undrained: dropping new ones")]
    private static partial void LogQueueFull(ILogger log, string name, int max);
}
