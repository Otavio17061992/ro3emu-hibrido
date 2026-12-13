using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;

namespace Ro3Emu.Server.Rathena;

/// <summary>One rAthena connection: little-endian packets, a 2-byte id, fixed or length-prefixed size.</summary>
internal sealed class RoConnection : IDisposable
{
    private readonly TcpClient _tcp = new();
    private NetworkStream _stream = null!;
    private readonly List<byte> _buffer = [];

    public static async Task<RoConnection> ConnectAsync(string host, int port)
    {
        var c = new RoConnection();
        await c._tcp.ConnectAsync(host, port);
        c._stream = c._tcp.GetStream();
        return c;
    }

    private readonly SemaphoreSlim _send = new(1, 1);

    public async Task SendAsync(byte[] packet)
    {
        await _send.WaitAsync();
        try { await _stream.WriteAsync(packet); }
        finally { _send.Release(); }
    }

    /// <summary>Raw bytes not framed as a packet (the char and map servers answer the enter packet with the account id).</summary>
    public async Task<byte[]> ReadRawAsync(int count, int timeoutMs = 5000)
    {
        await FillAsync(count, timeoutMs);
        var r = _buffer.GetRange(0, count).ToArray();
        _buffer.RemoveRange(0, count);
        return r;
    }

    /// <summary>The next packet, or null when nothing arrives in time. Unknown ids return the rest of what was received.</summary>
    public async Task<(ushort Id, byte[] Data)?> ReadPacketAsync(int timeoutMs = 5000)
    {
        if (!await FillAsync(2, timeoutMs)) return null;
        ushort id = BinaryPrimitives.ReadUInt16LittleEndian(_buffer.ToArray().AsSpan(0, 2));
        int len = PacketLength(id);
        if (len == -1)
        {
            if (!await FillAsync(4, timeoutMs)) return null;
            len = BinaryPrimitives.ReadUInt16LittleEndian(_buffer.ToArray().AsSpan(2, 2));
        }
        else if (len == 0)
        {
            await Task.Delay(300);
            await FillAsync(1, 10);
            len = _buffer.Count;
        }
        if (!await FillAsync(len, timeoutMs)) return null;
        var data = _buffer.GetRange(0, len).ToArray();
        _buffer.RemoveRange(0, len);
        return (id, data);
    }

    private async Task<bool> FillAsync(int count, int timeoutMs)
    {
        using var cts = new CancellationTokenSource(timeoutMs);
        var chunk = new byte[8192];
        while (_buffer.Count < count)
        {
            int n;
            try { n = await _stream.ReadAsync(chunk, cts.Token); }
            catch (OperationCanceledException) { return false; }
            if (n == 0) return false;
            _buffer.AddRange(chunk.AsSpan(0, n).ToArray());
        }
        return true;
    }

    /// <summary>Map packet sizes generated from the rAthena structs (bridge PacketTable/gen.exe): -1 variable.
    /// Loaded once by <see cref="RathenaLink"/> from data/rathena/packet_lengths_20200401.txt.</summary>
    internal static Dictionary<ushort, int> Generated = [];

    public static void LoadTable(string path)
    {
        var table = new Dictionary<ushort, int>();
        foreach (var line in File.ReadLines(path))
        {
            var parts = line.Split(' ');
            if (parts.Length >= 2) table[Convert.ToUInt16(parts[0], 16)] = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
        }
        Generated = table;
    }

    /// <summary>Sizes for PACKETVER 20200401: hand-checked ones first, then the generated table. -1 variable, 0 unknown.</summary>
    private static int PacketLength(ushort id) => Manual(id) is var m && m != 0 ? m : Generated.GetValueOrDefault(id, 0);

    private static int Manual(ushort id) => id switch
    {
        0x0AC4 => -1, // AC_ACCEPT_LOGIN
        0x006A => 26, // AC_REFUSE_LOGIN (old)
        0x083E => 26, // AC_REFUSE_LOGIN
        0x0081 => 3,  // SC_NOTIFY_BAN
        0x082D => -1, // HC_ACCEPT_ENTER2
        0x09A0 => 6,  // HC_CHARLIST_NOTIFY
        0x0091 => 22, // ZC_NPCACK_MAPMOVE: mapName[16], x, y
        0x0092 => 28, // ZC_NPCACK_SERVERMOVE
        0x099D => -1, // HC_ACK_CHARINFO_PER_PAGE
        0x006B => -1, // HC_ACCEPT_ENTER
        0x020D => -1, // HC_BLOCK_CHARACTER
        0x08B9 => 12, // HC_SECOND_PASSWD_LOGIN
        0x0AC5 => 156, // HC_NOTIFY_ZONESVR
        0x006C => 3,  // HC_REFUSE_ENTER
        0x006D => 157, // HC_ACCEPT_MAKECHAR: id + CHARACTER_INFO (155)
        0x0B6F => 157,
        0x006E => 3,
        0x02EB => 13, // ZC_ACCEPT_ENTER2
        0x0A18 => 14, // ZC_ACCEPT_ENTER3
        0x0283 => 6,  // ZC_AID
        0x0073 => 11,
        0x0074 => 3,  // ZC_REFUSE_ENTER
        0x09FD or 0x09FE or 0x09FF => -1, // unit entries
        0x0080 => 7,  // ZC_NOTIFY_VANISH
        0x01D7 => 15, // ZC_SPRITE_CHANGE2: id, GID, type, val (4), val2 (4); packetdb still says 11
        0x0087 => 12, // ZC_NOTIFY_PLAYERMOVE
        0x0086 => 16, // ZC_NOTIFY_MOVE
        0x007F => 6,  // ZC_NOTIFY_TIME
        0x008E => -1, // ZC_NOTIFY_PLAYERCHAT
        0x009A => -1, // ZC_BROADCAST
        _ => 0,
    };

    public void Dispose() { _tcp.Dispose(); _send.Dispose(); }
}

internal static class Pkt
{
    public static byte[] Make(int size, ushort id)
    {
        var b = new byte[size];
        BinaryPrimitives.WriteUInt16LittleEndian(b, id);
        return b;
    }

    public static void Str(byte[] b, int offset, string s, int max)
    {
        var bytes = Encoding.ASCII.GetBytes(s);
        Array.Copy(bytes, 0, b, offset, Math.Min(bytes.Length, max));
    }

    public static string Str(byte[] b, int offset, int max)
    {
        int end = Array.IndexOf(b, (byte)0, offset, Math.Min(max, b.Length - offset));
        return Encoding.ASCII.GetString(b, offset, (end < 0 ? Math.Min(max, b.Length - offset) : end - offset));
    }

    public static uint U32(byte[] b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o));
    public static ushort U16(byte[] b, int o) => BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(o));
    public static void W32(byte[] b, int o, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(o), v);
    public static void W16(byte[] b, int o, ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(o), v);

    /// <summary>The 3-byte packed position of rAthena: x 10 bits, y 10 bits, direction 4 bits.</summary>
    public static (int X, int Y, int Dir) PosDir(byte[] b, int o) =>
        ((b[o] << 2) | (b[o + 1] >> 6), ((b[o + 1] & 0x3F) << 4) | (b[o + 2] >> 4), b[o + 2] & 0x0F);

    public static void WritePos(byte[] b, int o, int x, int y, int dir)
    {
        b[o] = (byte)(x >> 2);
        b[o + 1] = (byte)(((x & 3) << 6) | ((y >> 4) & 0x3F));
        b[o + 2] = (byte)(((y & 0x0F) << 4) | (dir & 0x0F));
    }

    public static string Hex(byte[] b, int max = 48) => Convert.ToHexString(b.AsSpan(0, Math.Min(max, b.Length)));

    /// <summary>The digit permutation of char_pincode_decrypt (char.cpp); a pin is sent as the digits that map to it.</summary>
    public static string EncryptPin(uint seed, string pin)
    {
        int[] tab = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9];
        for (int i = 1; i < 10; i++)
        {
            seed = 0x881234 + seed * 0x3498;
            int pos = (int)(seed % (uint)(i + 1));
            if (i != pos) (tab[i], tab[pos]) = (tab[pos], tab[i]);
        }
        var sb = new StringBuilder();
        foreach (char c in pin) sb.Append(Array.IndexOf(tab, c - '0'));
        return sb.ToString();
    }
}
