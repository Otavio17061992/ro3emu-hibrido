namespace Ro3Emu.Server.Rathena;

/// <summary>
/// Authoritative movement tracking and stepped walk forwarding for <see cref="RathenaPlayer"/>:
/// - Tracks the true interpolated cell during a confirmed walk (0x0087) instead of jumping Character.X/Y to the destination.
/// - Freezes estimated position on self-hit damage (0x08C8), mirroring rAthena's unit_stop_walking(USW_MOVE_FULL_CELL)
///   which stops walking without sending 0x0088.
/// - Clamps every 0x035F hop to <see cref="MaxWalkStepCells"/> (12), strictly below rAthena's OFFICIAL_WALKPATH (14
///   around obstacles) and client.conf max_walk_path (17) so walks are never silently dropped.
/// - Spirals to adjacent cells when a 0x035F goes unacknowledged (RO3 NavMesh vs RO1 .gat wall mismatch), and detects
///   prolonged unreachable divergence so HybridSync can rubberband the RO3 client back to rAthena's authoritative cell.
/// </summary>
public sealed partial class RathenaPlayer
{
    /// <summary>Maximum Chebyshev cells per single 0x035F packet (strictly below rAthena's 14 obstacle / 17 max limits).</summary>
    internal const int MaxWalkStepCells = 12;

    /// <summary>Default RO1 player walk speed in ms per cell (map.hpp DEFAULT_WALK_SPEED) before SP_SPEED arrives.</summary>
    internal const int DefaultWalkSpeedMs = 150;

    /// <summary>Time to wait for 0x0087 after sending 0x035F before treating the destination as rejected/blocked.</summary>
    internal const long WalkAckTimeoutMs = 300;

    /// <summary>Cadence of proactive tick catch-up checks from HybridSync.Tick: the client turns a walk at most every 0.1 s
    /// (LC_Movement_Smooth_Local._detectAndSyncWalk), so the character looks where the player has got to as often.</summary>
    internal const long TickFollowIntervalMs = 100;

    /// <summary>The least time between two forwarded walks of the RO3 player (a stop always goes): the client's own
    /// least time between two walk reports (LC_Movement_Smooth_Local._detectAndSyncWalk, m_fLastSyncTime + 0.1).</summary>
    internal const long FollowWalkGapMs = 100;

    /// <summary>When an intermediate walk leg has this many cells left, chain the next hop seamlessly mid-stride.</summary>
    internal const int MidWalkAdvanceCells = 4;

    /// <summary>Thresholds for last-resort RO3 rubberband when rAthena cannot reach the RO3 cell (closed .gat wall).</summary>
    internal const int StuckRubberbandCells = 12;
    internal const int StuckRejectedAttempts = 8;
    internal const long StuckDurationMs = 2500;

    private static readonly (int Dx, int Dy)[] FallbackOffsets =
    [
        (1, 0), (-1, 0), (0, 1), (0, -1),
        (1, 1), (-1, 1), (1, -1), (-1, -1),
        (2, 0), (-2, 0), (0, 2), (0, -2),
    ];

    private readonly object _moveLock = new();
    private int _walkFromX, _walkFromY, _walkToX, _walkToY;
    private long _walkStartMs, _walkEndMs;
    private bool _isWalking, _hasConfirmedMove, _pendingWalkAck;
    private int _walkSpeedMs = DefaultWalkSpeedMs;
    private long _pendingWalkSentMs, _hitlockUntilMs, _lastTickFollowMs, _stuckSinceMs;
    private int _pendingTargetX, _pendingTargetY, _rejectedAttempts;

    /// <summary>The player's current estimated RO1 cell, interpolated during an active 0x0087 walk.</summary>
    public (int X, int Y) CurrentCell()
    {
        lock (_moveLock) return EstimateCellLocked(NowMs);
    }

    /// <summary>Cells between the rAthena character's current estimated cell and (x, y) (Chebyshev, as RO1's ranges).</summary>
    public int CellsFrom(int x, int y)
    {
        var (cx, cy) = CurrentCell();
        return Math.Max(Math.Abs(x - cx), Math.Abs(y - cy));
    }

    /// <summary>Steps from (fromX, fromY) toward (toX, toY) by at most <paramref name="maxStep"/> Chebyshev cells.</summary>
    internal static (int X, int Y) StepToward(int fromX, int fromY, int toX, int toY, int maxStep)
    {
        int dx = toX - fromX, dy = toY - fromY;
        int cheb = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (cheb <= maxStep || cheb == 0) return (toX, toY);
        double scale = (double)maxStep / cheb;
        return (fromX + (int)Math.Round(dx * scale), fromY + (int)Math.Round(dy * scale));
    }

    /// <summary>
    /// Selects the next 0x035F cell toward (targetX, targetY), clamping within <see cref="MaxWalkStepCells"/> and
    /// spiraling/shortening steps when earlier attempts were rejected by rAthena (unwalkable .gat cell or corner).
    /// </summary>
    internal static (int X, int Y) ChooseWalkCell(int fromX, int fromY, int targetX, int targetY, int rejectedAttempts)
    {
        if (rejectedAttempts <= 0) return StepToward(fromX, fromY, targetX, targetY, MaxWalkStepCells);
        int cheb = Math.Max(Math.Abs(targetX - fromX), Math.Abs(targetY - fromY));
        int step = cheb > 6 && (rejectedAttempts & 1) == 1 ? Math.Max(4, MaxWalkStepCells / 2) : MaxWalkStepCells;
        var (baseX, baseY) = StepToward(fromX, fromY, targetX, targetY, step);
        var (ox, oy) = FallbackOffsets[(rejectedAttempts - 1) % FallbackOffsets.Length];
        return (Math.Max(0, baseX + ox), Math.Max(0, baseY + oy));
    }

    private (int X, int Y) EstimateCellLocked(long now)
    {
        if (!_isWalking) return (Character.X, Character.Y);
        if (now >= _walkEndMs || _walkEndMs <= _walkStartMs)
        {
            _isWalking = false;
            Character = Character with { X = _walkToX, Y = _walkToY };
            return (_walkToX, _walkToY);
        }
        double t = (double)(now - _walkStartMs) / (_walkEndMs - _walkStartMs);
        int curX = (int)Math.Round(_walkFromX + (_walkToX - _walkFromX) * t);
        int curY = (int)Math.Round(_walkFromY + (_walkToY - _walkFromY) * t);
        return (curX, curY);
    }

    /// <summary>ZC_NOTIFY_PLAYERMOVE 0x0087: rAthena accepted a walk from (FromX,FromY) to (ToX,ToY).</summary>
    private void OnPlayerMoveAccepted((int FromX, int FromY, int ToX, int ToY) m)
    {
        lock (_moveLock)
        {
            long now = NowMs;
            int dx = Math.Abs(m.ToX - m.FromX), dy = Math.Abs(m.ToY - m.FromY);
            int diag = Math.Min(dx, dy);
            int straight = Math.Max(dx, dy) - diag;
            long durationMs = straight * (long)_walkSpeedMs + diag * (_walkSpeedMs * 14L / 10L);
            _walkFromX = m.FromX;
            _walkFromY = m.FromY;
            _walkToX = m.ToX;
            _walkToY = m.ToY;
            _walkStartMs = now;
            _walkEndMs = now + Math.Max(durationMs, 1);
            _isWalking = durationMs > 0;
            _hasConfirmedMove = true;
            _pendingWalkAck = false;
            _rejectedAttempts = 0;
            _stuckSinceMs = 0;
            Character = Character with { X = _isWalking ? m.FromX : m.ToX, Y = _isWalking ? m.FromY : m.ToY };
        }
    }

    /// <summary>ZC_STOPMOVE 0x0088 for own AID: authoritative stop cell.</summary>
    private void OnSelfStopMove(int x, int y)
    {
        lock (_moveLock)
        {
            _isWalking = false;
            _pendingWalkAck = false;
            _rejectedAttempts = 0;
            _stuckSinceMs = 0;
            Character = Character with { X = x, Y = y };
        }
    }

    /// <summary>ZC_NPCACK_MAPMOVE 0x0091: reset walk tracking on map/cell warp.</summary>
    private void OnSelfMapMoved()
    {
        lock (_moveLock)
        {
            _isWalking = false;
            _pendingWalkAck = false;
            _rejectedAttempts = 0;
            _stuckSinceMs = 0;
            _hitlockUntilMs = 0;
        }
    }

    /// <summary>
    /// ZC_NOTIFY_ACT 0x08C8 hitting the player with positive damage and dmotion: rAthena calls
    /// unit_stop_walking(bl, USW_MOVE_FULL_CELL) without USW_FIXPOS (no 0x0088 is sent), so freeze our interpolated
    /// position at the current cell. The hold before walking on is the time to reach that cell's centre, not the damage
    /// motion: with rAthena's official damage_walk_delay 0 (conf/battle/battle.conf) unit_set_walkdelay only stops the unit
    /// on the closest cell centre and sets no canmove_tick, so the next move is taken at once. Held for the whole damage
    /// motion (up to 0.84 s a hit), the character stood still under every mob that struck it while the RO3 player ran on,
    /// three to six cells ahead.
    /// </summary>
    private void OnSelfHit(ActionPerformedEvent act)
    {
        if (act.TargetId != Character.AccountId || act.SrcId == Character.AccountId) return;
        if (!RathenaEvents.IsCombatAction(act.ActionType) || act.DmgSpeed <= 0) return;
        if (Math.Max(0, act.Damage) + Math.Max(0, act.Damage2) <= 0) return;
        lock (_moveLock)
        {
            long now = NowMs;
            var (curX, curY) = EstimateCellLocked(now);
            _isWalking = false;
            _pendingWalkAck = false;
            Character = Character with { X = curX, Y = curY };
            _hitlockUntilMs = Math.Max(_hitlockUntilMs, now + Math.Min(act.DmgSpeed, _walkSpeedMs));
        }
    }

    /// <summary>Updates the walk speed (ms/cell) from ZC_PAR_CHANGE SP_SPEED (0).</summary>
    private void SetWalkSpeed(int msPerCell)
    {
        if (msPerCell <= 0) return;
        lock (_moveLock) _walkSpeedMs = Math.Clamp(msPerCell, 50, 1000);
    }

    private bool IsAlreadyHeadingTo(int x, int y, long now)
    {
        lock (_moveLock)
        {
            var (curX, curY) = EstimateCellLocked(now);
            if (_isWalking && _walkToX == x && _walkToY == y) return true;
            if (!_isWalking && curX == x && curY == y) return true;
            return _pendingWalkAck && _pendingTargetX == x && _pendingTargetY == y && now - _pendingWalkSentMs < WalkAckTimeoutMs;
        }
    }

    /// <summary>Sends a safe stepped 0x035F hop toward (targetX, targetY), advancing spiral fallback after unacked timeouts.</summary>
    private bool SendSteppedWalk(int targetX, int targetY, bool updateLastWalk)
    {
        int stepX, stepY;
        long now = NowMs;
        lock (_moveLock)
        {
            var (curX, curY) = EstimateCellLocked(now);
            if (_pendingWalkAck && Math.Max(Math.Abs(targetX - _pendingTargetX), Math.Abs(targetY - _pendingTargetY)) > 2)
            {
                _rejectedAttempts = 0;
                _stuckSinceMs = 0;
            }
            else if (_pendingWalkAck && now - _pendingWalkSentMs >= WalkAckTimeoutMs)
            {
                _rejectedAttempts++;
                if (_stuckSinceMs == 0) _stuckSinceMs = _pendingWalkSentMs;
            }
            (stepX, stepY) = ChooseWalkCell(curX, curY, targetX, targetY, _rejectedAttempts);
            if (stepX == curX && stepY == curY) return false;
            _pendingWalkAck = true;
            _pendingWalkSentMs = now;
            _pendingTargetX = targetX;
            _pendingTargetY = targetY;
        }
        if (updateLastWalk)
        {
            Interlocked.Exchange(ref _lastWalk, PackCell(stepX, stepY));
            Interlocked.Exchange(ref _lastWalkMs, now);
        }
        var mv = Pkt.Make(5, 0x035F); // CZ_REQUEST_MOVE2
        Pkt.WritePos(mv, 2, stepX, stepY, 0);
        Send(mv);
        return true;
    }

    /// <summary>
    /// Proactive periodic sync called from HybridSync.Tick: chains multi-hop walks (&gt; 12 cells), resumes walking
    /// after hitlock/rejected cells, and returns true with <paramref name="rubberbandCell"/> only when rAthena has
    /// repeatedly failed to reach a far RO3 cell so the client can be snapped back to rAthena's authoritative spot.
    /// </summary>
    public bool TickFollow(int targetX, int targetY, out (int X, int Y) rubberbandCell)
    {
        rubberbandCell = default;
        if (!Alive) return false;
        long now = NowMs;
        if (now < Interlocked.Read(ref _portalHoldUntilMs) || PickupHolds(now)) return false;
        if (IsAttackHolding(now)) return false;

        bool shouldStep;
        lock (_moveLock)
        {
            if (now - _lastTickFollowMs < TickFollowIntervalMs) return false;
            _lastTickFollowMs = now;
            var (curX, curY) = EstimateCellLocked(now);
            int apart = Math.Max(Math.Abs(targetX - curX), Math.Abs(targetY - curY));
            if (_hasConfirmedMove && apart >= StuckRubberbandCells && _rejectedAttempts >= StuckRejectedAttempts
                && _stuckSinceMs > 0 && now - _stuckSinceMs >= StuckDurationMs)
            {
                _rejectedAttempts = 0;
                _stuckSinceMs = 0;
                _pendingWalkAck = false;
                rubberbandCell = (curX, curY);
                return true;
            }
            shouldStep = ShouldStepInTickLocked(curX, curY, targetX, targetY, apart, now);
        }
        if (shouldStep) SendSteppedWalk(targetX, targetY, updateLastWalk: true);
        return false;
    }

    /// <summary>What the follow is doing, for the timing log: rAthena's walk, the hit stop, an unanswered walk, the attack hold.</summary>
    internal string FollowState()
    {
        long now = NowMs;
        bool holding = IsAttackHolding(now);
        lock (_moveLock)
            return $"rathenaWalk={(_isWalking ? $"{_walkToX},{_walkToY}" : "none")} hitStop={Math.Max(0, _hitlockUntilMs - now)}ms "
                + $"unanswered={(_pendingWalkAck ? $"{_pendingTargetX},{_pendingTargetY}" : "none")} rejected={_rejectedAttempts} attack={holding}";
    }

    /// <summary>The cell an attacked unit is heading to (destination while walking, current cell when stopped).</summary>
    internal static (int X, int Y) TargetCell(RathenaUnit unit) => unit.IsWalking ? (unit.ToX, unit.ToY) : (unit.X, unit.Y);

    /// <summary>
    /// When the actively attacked target moves (0x09FD/0x0086/0x0088) out of attack range, redirect rAthena's walk
    /// toward its new destination immediately instead of walking to its old cell and waiting for 0x0139.
    /// </summary>
    private void OnAttackTargetMoved(uint aid, int destX, int destY)
    {
        if (!Alive || (uint)Interlocked.Read(ref _attackTarget) != aid) return;
        if (CellsFrom(destX, destY) <= _attackRange) return;
        ChaseTarget(aid, destX, destY);
    }

    /// <summary>
    /// While an attack or approach on a living target is active, periodic TickFollow must never pull the rAthena
    /// character back to a standing RO3 player (which would send 0x035F and cancel rAthena's chase/attack).
    /// Only a deliberate RO3 walk away in FollowRo3 clears the attack hold.
    /// </summary>
    private bool IsAttackHolding(long now)
    {
        uint target = (uint)Interlocked.Read(ref _attackTarget);
        if (target == 0 && now < Interlocked.Read(ref _approachUntilMs)) target = (uint)Interlocked.Read(ref _approachTarget);
        return target != 0 && Units.TryGetValue(target, out var t) && !t.Dead;
    }

    private bool ShouldStepInTickLocked(int curX, int curY, int targetX, int targetY, int apart, long now)
    {
        if (apart == 0) return false;
        if (_isWalking)
        {
            if (_walkToX == targetX && _walkToY == targetY) return false;
            int legLeft = Math.Max(Math.Abs(_walkToX - curX), Math.Abs(_walkToY - curY));
            return legLeft <= MidWalkAdvanceCells;
        }
        if (now < _hitlockUntilMs) return false;
        if (_pendingWalkAck && now - _pendingWalkSentMs < WalkAckTimeoutMs) return false;
        return _hasConfirmedMove || apart > RathenaLink.ApartCells;
    }
}
