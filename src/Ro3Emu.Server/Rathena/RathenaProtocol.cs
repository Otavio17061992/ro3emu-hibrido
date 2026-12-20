using System.Buffers.Binary;
using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// Packet sizes of rAthena PACKETVER 20200401 for one <see cref="RathenaLink"/>: hand-checked ones first, then the table
/// generated from the rAthena structs (bridge PacketTable/gen.exe, data/rathena/packet_lengths_20200401.txt).
/// -1 is variable (length at offset 2), 0 unknown.
/// </summary>
internal sealed class RoPacketTable(IReadOnlyDictionary<ushort, int> generated)
{
    public static RoPacketTable Empty { get; } = new(new Dictionary<ushort, int>());

    public static RoPacketTable Load(string path)
    {
        var table = new Dictionary<ushort, int>();
        foreach (var line in File.ReadLines(path))
        {
            var parts = line.Split(' ');
            if (parts.Length >= 2)
                table[ushort.Parse(parts[0].Replace("0x", "", StringComparison.OrdinalIgnoreCase), NumberStyles.HexNumber, CultureInfo.InvariantCulture)] =
                    int.Parse(parts[1], CultureInfo.InvariantCulture);
        }
        return new RoPacketTable(table);
    }

    public int Length(ushort id) => Manual(id) is var m && m != 0 ? m : generated.GetValueOrDefault(id, 0);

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
        0x09FD or 0x09FE or 0x09FF => -1, // packet_unit_walking, packet_spawn_unit, packet_idle_unit
        0x0080 => 7,  // ZC_NOTIFY_VANISH
        0x01D7 => 15, // ZC_SPRITE_CHANGE2: id, GID, type, val (4), val2 (4); packetdb still says 11
        0x0087 => 12, // ZC_NOTIFY_PLAYERMOVE
        0x0086 => 16, // ZC_NOTIFY_MOVE (commented out in packets.hpp: unit walks come as 0x09FD)
        0x0088 => 10, // ZC_STOPMOVE: AID, xPos, yPos
        0x0095 => 30, // ZC_ACK_REQNAMEALL_NPC (old): gid, name[24]
        0x0195 => 102, // ZC_ACK_REQNAMEALL (old): gid, name, party, guild, position
        0x0A30 => 106, // ZC_ACK_REQNAMEALL: gid, name, party, guild, position, title_id
        0x0ADF => 58, // ZC_ACK_REQNAMEALL_NPC: gid, groupId, name[24], title[24]
        0x007F => 6,  // ZC_NOTIFY_TIME
        0x008E => -1, // ZC_NOTIFY_PLAYERCHAT
        0x009A => -1, // ZC_BROADCAST
        0x08C8 => 34, // ZC_NOTIFY_ACT (packets.hpp PACKET_ZC_NOTIFY_ACT, PACKETVER >= 20131223)
        0x0977 => 14, // ZC_HP_INFO: id, hp, maxHp (clif_monster_hp_bar)
        0x00B0 => 8,  // ZC_PAR_CHANGE: varID, count
        0x00B1 => 8,  // ZC_LONGPAR_CHANGE: varID, amount
        0x00B3 => 3,  // ZC_RESTART_ACK: type
        0x0139 => 16, // ZC_ATTACK_FAILURE_FOR_DISTANCE: targetAID, target x/y, x/y, currentAttRange
        0x013A => 4,  // ZC_ATTACK_RANGE: currentAttRange
        0x0148 => 8,  // ZC_RESURRECTION: gid, type
        0x00BD => 44, // ZC_STATUS (packets.hpp PACKET_ZC_STATUS): point, str..luk with their costs, atk..aspd
        0x00BE => 5,  // ZC_STATUS_CHANGE: statusID, value (cost of the next SP_USTR..SP_ULUK point)
        0x00BC => 6,  // ZC_STATUS_CHANGE_ACK: sp, ok, value
        0x0141 => 14, // ZC_COUPLESTATUS: statusType (uint32), defaultStatus, plusStatus
        0x0ACB => 12, // ZC_LONGLONGPAR_CHANGE: varID, amount (int64; EXP since PACKETVER 20170830)
        0x019B => 10, // ZC_NOTIFY_EFFECT: aid, effectId
        0x02C1 => -1, // ZC_NPC_CHAT: len, accountID, color, message (clif_messagecolor, colored atcommand answers)
        // Phase 4, items (packets_struct.hpp, PACKETVER 20200401)
        0x0ADD => 24, // packet_dropflooritem: ITAID, ITID, type, identified, x, y, subX, subY, count, effect
        0x00A1 => 6,  // ZC_ITEM_DISAPPEAR: ITAID
        0x0B08 => -1, // ZC_INVENTORY_START: len, invType, name
        0x0B09 => -1, // packet_itemlist_normal: len, invType, NORMALITEM_INFO[34]
        0x0B0A => -1, // packet_itemlist_equip: len, invType, EQUIPITEM_INFO[67]
        0x0B0B => 4,  // ZC_INVENTORY_END: invType, flag
        0x0A37 => 69, // ZC_ITEM_PICKUP_ACK (clif_additem)
        0x07FA => 8,  // ZC_DELETE_ITEM_FROM_BODY: deleteType, index, count
        0x00AF => 6,  // ZC_ITEM_THROW_ACK: index, count
        0x01C8 => 15, // ZC_USE_ITEM_ACK: index, itemId (uint32 since 20181121), AID, amount, result; packetdb still says 13
        0x0999 => 11, // ZC_REQ_WEAR_EQUIP_ACK: index, wearLocation (uint32), wItemSpriteNumber, result
        0x099A => 9,  // ZC_REQ_TAKEOFF_EQUIP_ACK: index, wearLocation (uint32), flag
        _ => ManualNpc(id),
    };

    /// <summary>Phase 5 (NPCs, shops, Kafra storage): the same values as the generated table, pinned (packets.hpp /
    /// packets_struct.hpp).</summary>
    private static int ManualNpc(ushort id) => id switch
    {
        0x00B4 => -1, // ZC_SAY_DIALOG: len, npcId, message (clif_scriptmes)
        0x00B5 => 6,  // ZC_WAIT_DIALOG: npcId (next)
        0x00B6 => 6,  // ZC_CLOSE_DIALOG: npcId (close, end)
        0x00B7 => -1, // ZC_MENU_LIST: len, npcId, menu ("a:b:c")
        0x0142 => 6,  // ZC_OPEN_EDITDLG: npcId (input number)
        0x01D4 => 6,  // ZC_OPEN_EDITDLGSTR: npcId (input string)
        0x08D6 => 6,  // ZC_CLEAR_DIALOG: npcId (clear)
        0x01B3 => 67, // ZC_SHOW_IMAGE2: image[64], type (cutin)
        0x00C4 => 6,  // ZC_SELECT_DEALTYPE: npcId (buy/sell/cancel)
        0x00C6 => -1, // ZC_PC_PURCHASE_ITEMLIST: len, {price, discountPrice, itemType, itemId uint32}[13]
        0x00C7 => -1, // ZC_PC_SELL_ITEMLIST: len, {index, price, overcharge}[10]
        0x00CA => 3,  // ZC_PC_PURCHASE_RESULT: result
        0x00CB => 3,  // ZC_PC_SELL_RESULT: result
        0x00F2 => 6,  // ZC_NOTIFY_STOREITEM_COUNTINFO: amount, max_amount
        0x0A0A => 57, // ZC_ADD_ITEM_TO_STORE3: index, amount, itemId uint32, type, identified, damaged, refine, cards, options
        0x00F6 => 8,  // ZC_DELETE_ITEM_FROM_STORE: index, amount
        0x00F8 => 2,  // ZC_CLOSE_STORE
        _ => ManualEnumHeaders(id),
    };

    /// <summary>
    /// Packets whose id rAthena gives in packets_struct.hpp's <c>enum packet_headers</c> instead of DEFINE_PACKET_HEADER,
    /// which the generated table left out (the ids active for PACKETVER 20200401). An unknown id ends the connection:
    /// a mob casting a ground skill (clif_skill_scale) broke it after <c>@monster 1039</c>.
    /// </summary>
    private static int ManualEnumHeaders(ushort id) => id switch
    {
        0x01DE => 33, // ZC_NOTIFY_SKILL (DEFINE_PACKET_HEADER; pinned: its hits are drawn, RathenaPlayer.TryParseSkillDamagePacket)
        0x0A41 => 18, // skillscale, PACKET_ZC_SKILL_SCALE: AID, skill_id, skill_lv, x, y, casttime
        0x0AE4 => 89, // partymemberinfo, PACKET_ZC_ADD_MEMBER_TO_GROUP (GID, class_ and baseLevel since 20171207)
        0x0AE5 => -1, // partyinfo, PACKET_ZC_GROUP_LIST: len, partyName, members[]
        0x0AC2 => -1, // rodexmailList (PACKETVER >= 20170419): len, ...
        0x0A82 => 46, // guildExpulsion, PACKET_ZC_ACK_BAN_GUILD3: reason[40], GID
        0x0A83 => 46, // guildLeave, PACKET_ZC_ACK_LEAVE_GUILD2: GID, reason[40]
        _ => 0,
    };
}

/// <summary>One rAthena connection: little-endian packets, a 2-byte id, fixed or length-prefixed size.</summary>
internal sealed class RoConnection : IDisposable
{
    /// <summary>Largest frame accepted: the 2-byte length field of a variable packet cannot say more.</summary>
    public const int MaxPacketBytes = 65536;

    private readonly TcpClient? _tcp;
    private readonly Stream _stream;
    private readonly RoPacketTable _table;
    private readonly SemaphoreSlim _send = new(1, 1);
    private byte[] _buf = new byte[8192];
    private int _head, _tail;

    internal RoConnection(Stream stream, RoPacketTable table, TcpClient? tcp = null)
    {
        _stream = stream;
        _table = table;
        _tcp = tcp;
    }

    public static async Task<RoConnection> ConnectAsync(string host, int port, RoPacketTable table, CancellationToken ct = default)
    {
        var tcp = new TcpClient { NoDelay = true };
        try
        {
            await tcp.ConnectAsync(host, port, ct);
            return new RoConnection(tcp.GetStream(), table, tcp);
        }
        catch
        {
            tcp.Dispose();
            throw;
        }
    }

    private int Buffered => _tail - _head;

    public async Task SendAsync(byte[] packet, CancellationToken ct = default)
    {
        await _send.WaitAsync(ct);
        try { await _stream.WriteAsync(packet, ct); }
        finally { _send.Release(); }
    }

    /// <summary>Raw bytes not framed as a packet (the char and map servers answer the enter packet with the account id).</summary>
    public async Task<byte[]> ReadRawAsync(int count, int timeoutMs = 5000, CancellationToken ct = default)
    {
        if (!await FillAsync(count, timeoutMs, ct)) throw new TimeoutException($"rAthena sent fewer than {count} bytes in {timeoutMs} ms");
        return Take(count);
    }

    /// <summary>The next packet, or null when nothing starts arriving in time. EOF and broken framing throw.</summary>
    public async Task<(ushort Id, byte[] Data)?> ReadPacketAsync(int timeoutMs = 5000, CancellationToken ct = default)
    {
        if (!await FillAsync(2, timeoutMs, ct)) return null;
        ushort id = BinaryPrimitives.ReadUInt16LittleEndian(_buf.AsSpan(_head, 2));
        int len = _table.Length(id);
        if (len == 0)
            throw new InvalidDataException($"Unknown rAthena packet 0x{id:X4} (prefix {Convert.ToHexString(_buf, _head, Math.Min(Buffered, 16))})");
        if (len == -1)
        {
            if (!await FillAsync(4, timeoutMs, ct)) throw Timeout(id);
            len = BinaryPrimitives.ReadUInt16LittleEndian(_buf.AsSpan(_head + 2, 2));
            if (len < 4) throw new InvalidDataException($"rAthena variable packet 0x{id:X4} has invalid length {len}");
        }
        if (!await FillAsync(len, timeoutMs, ct)) throw Timeout(id);
        return (id, Take(len));
    }

    private static TimeoutException Timeout(ushort id) => new($"rAthena packet 0x{id:X4} arrived incomplete");

    private byte[] Take(int count)
    {
        var r = _buf.AsSpan(_head, count).ToArray();
        _head += count;
        if (_head == _tail) _head = _tail = 0;
        return r;
    }

    /// <summary>True once <paramref name="count"/> bytes are buffered; false on timeout. A closed socket throws.</summary>
    private async Task<bool> FillAsync(int count, int timeoutMs, CancellationToken ct)
    {
        if (count > MaxPacketBytes) throw new InvalidDataException($"rAthena frame of {count} bytes is over {MaxPacketBytes}");
        if (Buffered >= count) return true;
        Reserve(count);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(timeoutMs);
        while (Buffered < count)
        {
            int n;
            try { n = await _stream.ReadAsync(_buf.AsMemory(_tail), timeout.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return false; }
            if (n == 0) throw new EndOfStreamException("rAthena peer closed connection");
            _tail += n;
        }
        return true;
    }

    /// <summary>Room for <paramref name="count"/> bytes from the head: compacts, then grows up to the frame cap.</summary>
    private void Reserve(int count)
    {
        if (_head > 0)
        {
            Buffer.BlockCopy(_buf, _head, _buf, 0, Buffered);
            _tail -= _head;
            _head = 0;
        }
        if (_buf.Length < count) Array.Resize(ref _buf, Math.Min(MaxPacketBytes, Math.Max(count, _buf.Length * 2)));
        else if (_tail == _buf.Length) Array.Resize(ref _buf, Math.Min(MaxPacketBytes, _buf.Length * 2));
    }

    public void Dispose()
    {
        _stream.Dispose();
        _tcp?.Dispose();
        _send.Dispose();
    }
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

    /// <summary>A NUL-terminated string of at most <paramref name="max"/> bytes; empty past the end of the packet.</summary>
    public static string Str(byte[] b, int offset, int max)
    {
        int count = Math.Min(max, b.Length - offset);
        if (offset < 0 || count <= 0) return "";
        int end = Array.IndexOf(b, (byte)0, offset, count);
        return Encoding.ASCII.GetString(b, offset, end < 0 ? count : end - offset);
    }

    public static long I64(byte[] b, int o) => BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(o));
    public static void W64(byte[] b, int o, long v) => BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(o), v);
    public static uint U32(byte[] b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(o));
    public static int I32(byte[] b, int o) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(o));
    public static ushort U16(byte[] b, int o) => BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(o));
    public static short I16(byte[] b, int o) => BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(o));
    public static void W32(byte[] b, int o, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(o), v);
    public static void W16(byte[] b, int o, ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(o), v);

    /// <summary>The 3-byte packed position of rAthena (clif.cpp WBUFPOS): x 10 bits, y 10 bits, direction 4 bits.</summary>
    public static (int X, int Y, int Dir) PosDir(byte[] b, int o) =>
        ((b[o] << 2) | (b[o + 1] >> 6), ((b[o + 1] & 0x3F) << 4) | (b[o + 2] >> 4), b[o + 2] & 0x0F);

    /// <summary>The 6-byte packed walk of rAthena (clif.cpp WBUFPOS2): from x/y, to x/y (10 bits each), then sub-cell sx/sy.</summary>
    public static (int FromX, int FromY, int ToX, int ToY) MoveData(byte[] b, int o) =>
        ((b[o] << 2) | (b[o + 1] >> 6),
         ((b[o + 1] & 0x3F) << 4) | (b[o + 2] >> 4),
         ((b[o + 2] & 0x0F) << 6) | (b[o + 3] >> 2),
         ((b[o + 3] & 0x03) << 8) | b[o + 4]);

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
