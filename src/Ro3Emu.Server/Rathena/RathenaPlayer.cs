using System.Collections.Concurrent;

namespace Ro3Emu.Server.Rathena;

/// <summary>A unit the rAthena map server shows around the player (NPC, monster, other player, portal).</summary>
public sealed record RathenaUnit(uint Id, int Type, int Job, string Name, int X, int Y);

/// <summary>
/// One live rAthena player connection: logged in, character selected, inside the map server. A background reader
/// follows the map server (own position, map changes, units around) and a keep-alive stops rAthena's stall timeout.
/// </summary>
public sealed class RathenaPlayer : IDisposable
{
    private readonly RoConnection _map;
    private readonly CancellationTokenSource _stop = new();
    private readonly ILogger _log;

    public RathenaChar Character { get; private set; }
    public bool Alive { get; private set; } = true;
    public ConcurrentDictionary<uint, RathenaUnit> Units { get; } = new();

    /// <summary>Raised from the reader thread when rAthena moves the character to a map or cell (portal, @warp, Kafra).</summary>
    public event Action<RathenaChar>? Warped;

    private (int X, int Y) _lastWalk = (-1, -1);
    private long _lastWalkMs;

    /// <summary>
    /// The RO3 player stands on this cell: ask rAthena to walk there. At most every 150 ms while walking (the RO3 client
    /// reports every 100 ms), always on a stop; rAthena paths the gap itself. Never blocks the caller.
    /// </summary>
    public void FollowRo3(int x, int y, bool stop)
    {
        if (!Alive || (x, y) == _lastWalk) return;
        long now = Environment.TickCount64;
        if (!stop && now - _lastWalkMs < 150) return;
        _lastWalk = (x, y);
        _lastWalkMs = now;
        _ = WalkSafeAsync(x, y);
    }

    private async Task WalkSafeAsync(int x, int y)
    {
        try { await WalkToAsync(x, y); }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
    }

    private RathenaPlayer(RoConnection map, RathenaChar character, ILogger log)
    {
        _map = map;
        Character = character;
        _log = log;
    }

    internal static async Task<RathenaPlayer?> ConnectAsync(RathenaLink link, string user, string pass, string preferredName, ILogger log)
    {
        // ---- login server ----
        uint loginId1, aid, loginId2; byte sex; int charPort; string charHost;
        using (var login = await RoConnection.ConnectAsync(link.Host, link.LoginPort))
        {
            await login.SendAsync(RathenaLink.LoginPacket(user, pass));
            var lr = await login.ReadPacketAsync();
            if (lr?.Id != 0x0AC4) { log.LogWarning("rAthena refused login of {User}: 0x{Id:X4}", user, lr?.Id ?? 0); return null; }
            var a = lr.Value.Data;
            loginId1 = Pkt.U32(a, 4); aid = Pkt.U32(a, 8); loginId2 = Pkt.U32(a, 12); sex = a[46];
            charHost = link.Host; // a home server answers its LAN address; the bridge runs next to it
            charPort = Pkt.U16(a, 68);
        }

        // ---- char server ----
        string mapName; uint cid; int mapPort; var chosen = default((uint Cid, string Name, int Slot, int Job, int Level));
        using (var chr = await RoConnection.ConnectAsync(charHost, charPort))
        {
            var p = Pkt.Make(17, 0x0065);
            Pkt.W32(p, 2, aid); Pkt.W32(p, 6, loginId1); Pkt.W32(p, 10, loginId2); p[16] = sex;
            await chr.SendAsync(p);
            await chr.ReadRawAsync(4);
            var chars = new List<(uint Cid, string Name, int Slot, int Job, int Level)>();
            bool pinOk = false, listDone = false, requested = false;
            for (int guard = 0; guard < 40 && !(pinOk && listDone); guard++)
            {
                var pk = await chr.ReadPacketAsync(4000);
                if (pk is null)
                {
                    if (!requested) { await chr.SendAsync(Pkt.Make(2, 0x09A1)); requested = true; continue; }
                    break;
                }
                var (id, d) = pk.Value;
                switch (id)
                {
                    case 0x09A0:
                        if (!requested) { await chr.SendAsync(Pkt.Make(2, 0x09A1)); requested = true; }
                        break;
                    case 0x099D or 0x0B72:
                        if (d.Length <= 4) { listDone = true; break; }
                        for (int o = 4; o + 155 <= d.Length; o += 155) // CHARACTER_INFO, PACKETVER 20200401
                            chars.Add((Pkt.U32(d, o), Pkt.Str(d, o + 88, 24), d[o + 118], Pkt.U16(d, o + 64), Pkt.U16(d, o + 72)));
                        break;
                    case 0x08B9:
                    {
                        uint seed = Pkt.U32(d, 2); int state = Pkt.U16(d, 10);
                        if (state == 0) { pinOk = true; break; }
                        var pp = Pkt.Make(10, (ushort)(state == 1 ? 0x08B8 : 0x08BA));
                        Pkt.W32(pp, 2, aid); Pkt.Str(pp, 6, Pkt.EncryptPin(seed, link.Pin), 4);
                        await chr.SendAsync(pp);
                        break;
                    }
                }
            }
            chosen = chars.FirstOrDefault(c => string.Equals(c.Name, preferredName, StringComparison.OrdinalIgnoreCase));
            if (chosen.Name == null && chars.Count > 0) chosen = chars.OrderBy(c => c.Slot).First();
            if (chosen.Name == null)
            {
                string name = preferredName.Length is >= 4 and <= 23 ? preferredName : user;
                var mk = Pkt.Make(36, 0x0A39);
                Pkt.Str(mk, 2, name, 23); mk[26] = 0; Pkt.W16(mk, 27, 0); Pkt.W16(mk, 29, 1); Pkt.W32(mk, 31, 0); mk[35] = sex;
                await chr.SendAsync(mk);
                var made = await chr.ReadPacketAsync(5000);
                if (made?.Id is not (0x006D or 0x0B6F)) { log.LogWarning("rAthena refused to create {Name}: 0x{Id:X4}", name, made?.Id ?? 0); return null; }
                chosen = (Pkt.U32(made.Value.Data, 2), name, 0, 0, 1);
                log.LogInformation("rAthena character {Name} created for {User}", name, user);
            }
            var sel = Pkt.Make(3, 0x0066); sel[2] = (byte)chosen.Slot;
            await chr.SendAsync(sel);
            (ushort Id, byte[] Data)? zone = null;
            for (int i = 0; i < 6 && zone?.Id != 0x0AC5; i++)
            {
                zone = await chr.ReadPacketAsync(5000);
                if (zone is null) break;
            }
            if (zone?.Id != 0x0AC5) { log.LogWarning("rAthena char server gave no map for {Name}", chosen.Name); return null; }
            var z = zone.Value.Data;
            cid = Pkt.U32(z, 2);
            mapName = StripExt(Pkt.Str(z, 6, 16));
            mapPort = Pkt.U16(z, 26);
        }

        // ---- map server ----
        var map = await RoConnection.ConnectAsync(link.Host, mapPort);
        try
        {
            var w = Pkt.Make(19, 0x0436);
            Pkt.W32(w, 2, aid); Pkt.W32(w, 6, cid); Pkt.W32(w, 10, loginId1); Pkt.W32(w, 14, (uint)Environment.TickCount); w[18] = sex;
            await map.SendAsync(w);
            for (int i = 0; i < 40; i++)
            {
                var pk = await map.ReadPacketAsync(5000);
                if (pk is null) break;
                var (id, d) = pk.Value;
                if (id == 0x0074) { log.LogWarning("rAthena map server refused {Name}", chosen.Name); break; }
                if (id is 0x02EB or 0x0A18)
                {
                    var (x, y, _) = Pkt.PosDir(d, 6);
                    await map.SendAsync(Pkt.Make(2, 0x007D)); // LoadEndAck: the server starts sending the world
                    var player = new RathenaPlayer(map, new RathenaChar(aid, cid, chosen.Name, chosen.Job, chosen.Level, mapName, x, y), log);
                    player.Start();
                    log.LogInformation("rAthena: {Name} (job {Job}, lv {Level}) is in {Map} at {X},{Y}", chosen.Name, chosen.Job, chosen.Level, mapName, x, y);
                    return player;
                }
            }
        }
        catch { map.Dispose(); throw; }
        map.Dispose();
        return null;
    }

    private static string StripExt(string map) => map.EndsWith(".gat", StringComparison.OrdinalIgnoreCase) ? map[..^4] : map;

    private void Start()
    {
        _ = Task.Run(ReadLoopAsync);
        _ = Task.Run(KeepAliveAsync);
    }

    /// <summary>Asks rAthena to walk to a cell (CZ_REQUEST_MOVE2 0x035F).</summary>
    public Task WalkToAsync(int x, int y)
    {
        var mv = Pkt.Make(5, 0x035F);
        Pkt.WritePos(mv, 2, x, y, 0);
        return _map.SendAsync(mv);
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
                await _map.SendAsync(t);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException) { }
    }

    private async Task ReadLoopAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var pk = await _map.ReadPacketAsync(30000);
                if (pk is null) { if (_stop.IsCancellationRequested) break; continue; }
                var (id, d) = pk.Value;
                switch (id)
                {
                    case 0x0087: // ZC_NOTIFY_PLAYERMOVE: own walk accepted, destination
                    {
                        int x1 = ((d[8] & 0x0F) << 6) | (d[9] >> 2), y1 = ((d[9] & 0x03) << 8) | d[10];
                        Character = Character with { X = x1, Y = y1 };
                        break;
                    }
                    case 0x0088 when d.Length >= 10 && Pkt.U32(d, 2) == Character.AccountId: // ZC_STOPMOVE
                        Character = Character with { X = Pkt.U16(d, 6), Y = Pkt.U16(d, 8) };
                        break;
                    case 0x0091: // ZC_NPCACK_MAPMOVE: warped
                        Character = Character with { Map = StripExt(Pkt.Str(d, 2, 16)), X = Pkt.U16(d, 18), Y = Pkt.U16(d, 20) };
                        Units.Clear();
                        await _map.SendAsync(Pkt.Make(2, 0x007D));
                        _lastWalk = (Character.X, Character.Y);
                        _log.LogInformation("rAthena: {Name} moved to {Map} {X},{Y}", Character.Name, Character.Map, Character.X, Character.Y);
                        try { Warped?.Invoke(Character); } catch (Exception e) { _log.LogWarning(e, "hybrid warp handler failed"); }
                        break;
                    case 0x09FF or 0x09FE when d.Length > 90:
                    {
                        uint uid = Pkt.U32(d, 5);
                        var (x, y, _) = Pkt.PosDir(d, 63);
                        Units[uid] = new RathenaUnit(uid, d[4], Pkt.U16(d, 23), Pkt.Str(d, d.Length - 24, 24), x, y);
                        break;
                    }
                    case 0x09FD when d.Length > 96:
                    {
                        uint uid = Pkt.U32(d, 5);
                        // ZC_NOTIFY_MOVEENTRY: MoveData (6 bytes: from, to) instead of PosDir; destination cell
                        int o = 67;
                        int x1 = ((d[o + 2] & 0x0F) << 6) | (d[o + 3] >> 2), y1 = ((d[o + 3] & 0x03) << 8) | d[o + 4];
                        Units[uid] = new RathenaUnit(uid, d[4], Pkt.U16(d, 23), Pkt.Str(d, d.Length - 24, 24), x1, y1);
                        break;
                    }
                    case 0x0080: Units.TryRemove(Pkt.U32(d, 2), out _); break; // ZC_NOTIFY_VANISH
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
        finally
        {
            Alive = false;
            _log.LogInformation("rAthena connection of {Name} closed", Character.Name);
        }
    }

    public void Dispose()
    {
        Alive = false;
        _stop.Cancel();
        _map.Dispose();
        _stop.Dispose();
    }
}
