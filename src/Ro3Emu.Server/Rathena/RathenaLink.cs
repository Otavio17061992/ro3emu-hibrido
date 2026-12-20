using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Ro3Emu.Server.Rathena;

/// <summary>A character as rAthena has it, and where it stands.</summary>
public sealed record RathenaChar(uint AccountId, uint CharId, string Name, int Job, int Level, string Map, int X, int Y, int JobLevel = 1,
    int Money = 0, int HairColor = 0, int ClothesColor = 0);

/// <summary>What picks an RO3 role's rAthena character (<see cref="RathenaPlayer.PickChar"/>): the role's name, the char it
/// is linked to, the chars other roles play and the names of the account's other roles.</summary>
public sealed record CharChoice(string Name, uint? LinkedCid, IReadOnlySet<uint> TakenByOthers, IReadOnlySet<string> OtherRoleNames);

/// <summary>
/// Hybrid mode: rAthena (RO1 pre-renewal) is the authority for accounts, characters and positions; the RO3 client only
/// draws them. Each signed-in RO3 account keeps one rAthena player connection open (login -> char -> map server) and
/// follows what the map server says about it. Configuration section "Rathena" (Enabled, Host, LoginPort, Pin).
/// </summary>
public sealed partial class RathenaLink : IDisposable
{
    private readonly ILogger<RathenaLink> _log;
    private readonly ConcurrentDictionary<string, (string User, string Pass)> _credentials = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, RathenaPlayer> _players = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MapCalibration> _maps = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<long, string> _rathenaMapOfScene = [];
    private readonly RathenaCredentialStore? _credentialStore;
    private readonly RathenaCharLinks? _charLinks;

    public bool Enabled { get; }
    public string Host { get; }
    public int LoginPort { get; }
    public string Pin { get; }

    /// <summary>The PACKETVER 20200401 packet sizes every connection of this link frames with.</summary>
    internal RoPacketTable PacketTable { get; } = RoPacketTable.Empty;

    /// <summary>
    /// A map's place in RO3. <see cref="Ok"/> is the calibration's match test; a map that failed it but has a scene
    /// (izlude, match 0.45) is still followed (<see cref="Follows"/>): the character on the right map with its cells a
    /// few metres off beats the two sides staying on different maps (inferred). Only a passed calibration suppresses
    /// RO3's own spawns and NPCs (<see cref="IsCalibratedScene"/>).
    /// </summary>
    private sealed record MapCalibration(long SceneEntry, int OffsetX, int OffsetZ, bool Ok)
    {
        public bool Follows => SceneEntry != 0;
    }

    /// <summary>The host's clock: every player's hold windows (portal, attack) read it, so tests drive them with a fake one.</summary>
    internal TimeProvider Clock { get; }

    public RathenaLink(IConfiguration configuration, IOptions<ServerOptions> options, ILogger<RathenaLink> log, TimeProvider? clock = null)
    {
        _log = log;
        Clock = clock ?? TimeProvider.System;
        var section = configuration.GetSection("Rathena");
        Host = section["Host"] ?? "127.0.0.1";
        LoginPort = int.TryParse(section["LoginPort"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) ? port : 6900;
        Pin = section["Pin"] ?? "1234";
        string dir = Path.Combine(options.Value.DataDir, "rathena");
        string table = Path.Combine(dir, "packet_lengths_20200401.txt");
        string calibration = Path.Combine(dir, "map_calibration.json");
        Enabled = !string.Equals(section["Enabled"], "false", StringComparison.OrdinalIgnoreCase) && File.Exists(table) && File.Exists(calibration);
        if (!Enabled)
        {
            LogOff(_log, dir);
            return;
        }
        PacketTable = RoPacketTable.Load(table);
        _credentialStore = new RathenaCredentialStore(dir);
        _charLinks = new RathenaCharLinks(dir);
        foreach (var (account, cred) in _credentialStore.Load()) _credentials[account] = cred;
        using var doc = JsonDocument.Parse(File.ReadAllBytes(calibration));
        foreach (var m in doc.RootElement.GetProperty("maps").EnumerateObject())
        {
            var v = m.Value;
            long scene = v.TryGetProperty("sceneEntry", out var s) ? s.GetInt64() : 0;
            var cal = new MapCalibration(scene, v.GetProperty("offsetX").GetInt32(), v.GetProperty("offsetZ").GetInt32(), v.GetProperty("ok").GetBoolean());
            _maps[m.Name] = cal;
            if (scene != 0 && cal.Ok) _rathenaMapOfScene.TryAdd(scene, m.Name);
        }
        LogOn(_log, Host, LoginPort, _maps.Count(m => m.Value.Ok && m.Value.SceneEntry != 0));
    }

    /// <summary>rAthena's answer to a user name and password: true accepted, false refused, null when the login server is unreachable.</summary>
    public async Task<bool?> CheckLoginAsync(string user, string pass)
    {
        try
        {
            using var login = await RoConnection.ConnectAsync(Host, LoginPort, PacketTable);
            await login.SendAsync(LoginPacket(user, pass));
            var reply = await login.ReadPacketAsync();
            return reply?.Id == 0x0AC4;
        }
        catch (Exception e) when (e is System.Net.Sockets.SocketException or IOException or InvalidDataException or TimeoutException)
        {
            LogLoginUnreachable(_log, Host, LoginPort, e.Message);
            return null;
        }
    }

    /// <summary>
    /// The rAthena login of an account, to open its rAthena player when it selects a role. Also kept on disk
    /// (<see cref="RathenaCredentialStore"/>): after a restart the client signs in with its saved token and no password.
    /// </summary>
    public void Remember(string account, string user, string pass)
    {
        if (_credentials.TryGetValue(account, out var known) && known == (user, pass)) return;
        _credentials[account] = (user, pass);
        if (_credentialStore?.Save(_credentials) == false) LogCredentialsNotSaved(_log, account);
    }

    /// <summary>An account's rAthena player has events waiting (called on its reader thread; HybridSync drains it at once).</summary>
    public Action<string>? EventsWaiting { get; set; }

    public bool Knows(string account) => Enabled && _credentials.ContainsKey(account);

    public RathenaPlayer? Player(string account) => _players.TryGetValue(account, out var p) && p.Alive ? p : null;

    /// <summary>The account's rAthena player even after its connection ended, so the game loop can drain what it queued last.</summary>
    public bool TryGetPlayer(string account, out RathenaPlayer player)
    {
        bool found = _players.TryGetValue(account, out var p);
        player = p!;
        return found;
    }

    /// <summary>Whether a scene is the RO3 side of a calibrated rAthena map.</summary>
    public bool IsCalibratedScene(long scene) => Enabled && _rathenaMapOfScene.ContainsKey(scene);

    /// <summary>
    /// Opens (or reopens) the account's rAthena player and enters the map server with the RO3 role's own character
    /// (<see cref="RathenaPlayer.PickChar"/>: the one it is linked to, else the one of its name, else one no role plays,
    /// else a new one of its name), and keeps the link (<see cref="RathenaCharLinks"/>). <paramref name="otherRoleNames"/>
    /// are the account's other RO3 roles: a character of one of their names is theirs.
    /// </summary>
    public async Task<RathenaChar?> EnterAsync(string account, long roleId, string roleName, IReadOnlyCollection<string> otherRoleNames)
    {
        if (!_credentials.TryGetValue(account, out var cred)) return null;
        Leave(account);
        try
        {
            var choice = new CharChoice(roleName, _charLinks?.Of(roleId), _charLinks?.TakenByOthers(roleId) ?? [],
                new HashSet<string>(otherRoleNames, StringComparer.OrdinalIgnoreCase));
            var player = await RathenaPlayer.ConnectAsync(this, cred.User, cred.Pass, choice, _log);
            if (player == null) return null;
            if (_charLinks?.Set(roleId, player.Character.CharId) == false) LogLinkNotSaved(_log, roleId, player.Character.Name);
            player.EventsWaiting = () => EventsWaiting?.Invoke(account);
            _players[account] = player;
            return player.Character;
        }
        catch (Exception e) when (e is System.Net.Sockets.SocketException or IOException or InvalidOperationException
                                       or InvalidDataException or TimeoutException)
        {
            LogEnterFailed(_log, account, e.Message);
            return null;
        }
    }

    /// <summary>
    /// The RO3 player of an account walked: the rAthena character follows when the RO3 scene is the one its rAthena map
    /// is calibrated to. The map comes from the character, not from the scene: several rAthena maps can share a scene.
    /// </summary>
    /// <summary>The RO3 player may stand this many cells from the rAthena character before a hit pulls the character over. (inferred)</summary>
    public const int ApartCells = 2;

    /// <summary>
    /// A hit or miss involving the player arrived: when the RO3 player stands more than <see cref="ApartCells"/> from the
    /// rAthena character (rAthena fights where the character is), the character walks to the RO3 player
    /// (<see cref="RathenaPlayer.ForceFollow"/>), so a mob has to come near the player that is seen before it strikes again.
    /// True when it was pulled; the cells apart come out for the log.
    /// </summary>
    public bool PullToRo3(string account, long scene, float x, float z, out int apart)
    {
        apart = 0;
        if (Player(account) is not { } player) return false;
        if (!_maps.TryGetValue(player.Character.Map, out var cal) || !cal.Follows || cal.SceneEntry != scene) return false;
        int cx = (int)MathF.Floor(x - cal.OffsetX), cy = (int)MathF.Floor(z - cal.OffsetZ);
        apart = player.CellsFrom(cx, cy);
        return apart > ApartCells && player.ForceFollow(cx, cy);
    }

    public void Ro3Walked(string account, long scene, float x, float z, bool stop)
    {
        if (Player(account) is not { } player) return;
        if (!_maps.TryGetValue(player.Character.Map, out var cal) || !cal.Follows || cal.SceneEntry != scene) return;
        player.FollowRo3((int)MathF.Floor(x - cal.OffsetX), (int)MathF.Floor(z - cal.OffsetZ), stop);
    }

    /// <summary>
    /// Periodic catch-up from HybridSync.Tick: chains multi-hop walks (&gt; 12 cells), resumes walking after hitlock or
    /// rejected .gat cells, and returns true with the authoritative rAthena cell when RO3 must be snapped back.
    /// </summary>
    public bool TickPositionSync(string account, long scene, float x, float z, out (string Map, int X, int Y) rubberband)
    {
        rubberband = default;
        if (Player(account) is not { } player) return false;
        if (!_maps.TryGetValue(player.Character.Map, out var cal) || !cal.Follows || cal.SceneEntry != scene) return false;
        int cx = (int)MathF.Floor(x - cal.OffsetX), cy = (int)MathF.Floor(z - cal.OffsetZ);
        if (!player.TickFollow(cx, cy, out var cell)) return false;
        rubberband = (player.Character.Map, cell.X, cell.Y);
        return true;
    }

    /// <summary>How far (cells) from where the RO3 player touched its client's portal an RO1 warp may stand: RO3 portal
    /// triggers reach 2 m plus the interaction range of 4 m (SceneService.Near), RO1 warps span up to 3 cells. (inferred)</summary>
    public const int PortalReachCells = 8;

    /// <summary>
    /// The RO3 player of an account touched a portal of its client: the rAthena character walks onto the RO1 warp next to
    /// it, and rAthena decides where it leads (0x0091, then HybridSync). False when the scene is not the character's
    /// calibrated map or no RO1 warp is near.
    /// </summary>
    public bool Ro3TouchedPortal(string account, long scene, float x, float z)
    {
        if (Player(account) is not { } player) return false;
        if (!_maps.TryGetValue(player.Character.Map, out var cal) || !cal.Follows || cal.SceneEntry != scene) return false;
        return player.WalkOntoNearestWarp((int)MathF.Floor(x - cal.OffsetX), (int)MathF.Floor(z - cal.OffsetZ), PortalReachCells);
    }

    public void Leave(string account)
    {
        if (_players.TryRemove(account, out var old)) old.Dispose();
    }

    /// <summary>An rAthena cell in RO3 world metres: one cell is one metre (bridge Calibration), cell centre.</summary>
    public (long Scene, float X, float Z)? ToRo3(string map, int x, int y) =>
        _maps.TryGetValue(map, out var c) && c.Follows
            ? (c.SceneEntry, x + 0.5f + c.OffsetX, y + 0.5f + c.OffsetZ)
            : null;

    /// <summary>The rAthena cell under an RO3 position of a calibrated scene.</summary>
    public (string Map, int X, int Y)? ToRathena(long scene, float x, float z) =>
        _rathenaMapOfScene.TryGetValue(scene, out var map) && _maps[map] is var c
            ? (map, (int)MathF.Floor(x - c.OffsetX), (int)MathF.Floor(z - c.OffsetZ))
            : null;

    internal static byte[] LoginPacket(string user, string pass)
    {
        var p = Pkt.Make(55, 0x0064);
        Pkt.W32(p, 2, 55);
        Pkt.Str(p, 6, user, 23);
        Pkt.Str(p, 30, pass, 23);
        return p;
    }

    public void Dispose()
    {
        foreach (var p in _players.Values) p.Dispose();
        _players.Clear();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rathena hybrid mode OFF (missing {Dir} files or Rathena:Enabled=false)")]
    private static partial void LogOff(ILogger log, string dir);

    [LoggerMessage(Level = LogLevel.Information, Message = "Rathena hybrid mode ON: {Host}:{Port}, {Maps} calibrated maps")]
    private static partial void LogOn(ILogger log, string host, int port, int maps);

    [LoggerMessage(Level = LogLevel.Warning, Message = "rAthena login server {Host}:{Port} unreachable: {Error}")]
    private static partial void LogLoginUnreachable(ILogger log, string host, int port, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "rAthena login of {Account} could not be saved: it lasts until the server stops")]
    private static partial void LogCredentialsNotSaved(ILogger log, string account);

    [LoggerMessage(Level = LogLevel.Warning, Message = "rAthena character {Name} of role {Role} could not be saved as its own: the link lasts until the server stops")]
    private static partial void LogLinkNotSaved(ILogger log, long role, string name);

    [LoggerMessage(Level = LogLevel.Warning, Message = "rAthena enter for {Account} failed: {Error}")]
    private static partial void LogEnterFailed(ILogger log, string account, string error);
}
