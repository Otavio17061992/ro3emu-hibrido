using System.Text;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// The NPC packets of the map server (Phase 5): talking to an NPC and its script dialog (mes, next, close, menu, input),
/// NPC shops (buy and sell) and the Kafra storage. Layouts are packets.hpp / packets_struct.hpp / clif_packetdb.hpp /
/// clif_shuffle.hpp at PACKETVER 20200401. Script text is Latin-1 (the npc/ scripts are ASCII; the chat uses Latin-1 too).
/// </summary>
public sealed partial class RathenaPlayer
{
    /// <summary>CZ_MOVE_ITEM_FROM_BODY_TO_STORE2 0x0364, 8 bytes: index 2 (bag client index, slot + 2), amount 4
    /// (clif_shuffle.hpp, PACKETVER > 20180307: <c>parseable_packet(0x0364,8,clif_parse_MoveToKafra,2,4)</c>).</summary>
    internal const ushort StorageDepositOpcode = 0x0364;

    /// <summary>CZ_MOVE_ITEM_FROM_STORE_TO_BODY2 0x0365, 8 bytes: index 2 (storage client index, slot + 1), amount 4
    /// (clif_shuffle.hpp: <c>parseable_packet(0x0365,8,clif_parse_MoveFromKafra,2,4)</c>).</summary>
    internal const ushort StorageWithdrawOpcode = 0x0365;

    /// <summary>CZ_CLOSE_STORE 0x0193, 2 bytes: clif_packetdb.hpp PACKETVER >= 20050110
    /// <c>parseable_packet(0x0193,2,clif_parse_CloseKafra,0)</c>, never redefined after it (0x00F7 became MoveFromKafra 17
    /// bytes at 20080827).</summary>
    internal const ushort StorageCloseOpcode = 0x0193;

    /// <summary>clif.cpp clif_parse_NpcSelectMenu: 0xFF is the cancel choice (buildin_menu / select end the script).</summary>
    internal const byte MenuCancel = 0xFF;

    /// <summary>Largest shop list sent at once. (inferred: a client list fits far fewer)</summary>
    internal const int MaxShopLines = 100;

    /// <summary>clif.cpp clif_parse_NpcStringInput copies at most CHATBOX_SIZE (70) bytes with the NUL. (inferred cap: 255)</summary>
    internal const int MaxInputBytes = 255;

    /// <summary>
    /// Talks to an NPC: CZ_CONTACTNPC 0x0090, 7 bytes, AID 2, type 6 (packets_struct.hpp PACKET_CZ_CONTACTNPC). npc.cpp
    /// npc_checknear accepts AREA_SIZE + 1 cells, the whole view, so no walk is needed. rAthena ignores it while a dialog
    /// is open (clif_parse_NpcClicked: <c>sd->npc_id</c>).
    /// </summary>
    public void TalkToNpc(uint npcAid)
    {
        if (!Alive || npcAid == 0) return;
        ClearAttackHold();
        var p = Pkt.Make(7, 0x0090);
        Pkt.W32(p, 2, npcAid);
        Send(p);
    }

    /// <summary>CZ_REQ_NEXT_SCRIPT 0x00B9, 6 bytes: npcId 2 (<c>parseable_packet(0x00b9,6,clif_parse_NpcNextClicked,2)</c>).</summary>
    public void NpcNext(uint npcId) => SendNpcId(0x00B9, npcId);

    /// <summary>
    /// CZ_CLOSE_DIALOG 0x0146, 6 bytes: npcId 2. npc.cpp npc_scriptcont(closing): a <c>close</c> ends the script, a
    /// <c>close2</c> or <c>next</c> (state STOP) runs on, any other wait ends it (with a console error).
    /// </summary>
    public void NpcClose(uint npcId) => SendNpcId(0x0146, npcId);

    /// <summary>
    /// CZ_CHOOSE_MENU 0x00B8, 7 bytes: npcId 2, choice 6 (<c>parseable_packet(0x00b8,7,clif_parse_NpcSelectMenu,2,6)</c>).
    /// A choice of 0 or above the option count gets the player kicked (clif_GM_kick); <see cref="MenuCancel"/> cancels.
    /// </summary>
    public void NpcSelectMenu(uint npcId, byte choice)
    {
        if (!Alive || choice == 0) return;
        var p = Pkt.Make(7, 0x00B8);
        Pkt.W32(p, 2, npcId);
        p[6] = choice;
        Send(p);
    }

    /// <summary>CZ_INPUT_EDITDLG 0x0143, 10 bytes: GID 2, value 6 (packets.hpp PACKET_CZ_INPUT_EDITDLG).</summary>
    public void NpcInputInt(uint npcId, int value)
    {
        if (!Alive) return;
        var p = Pkt.Make(10, 0x0143);
        Pkt.W32(p, 2, npcId);
        Pkt.W32(p, 6, unchecked((uint)value));
        Send(p);
    }

    /// <summary>
    /// CZ_INPUT_EDITDLGSTR 0x01D5: len 2, GID 4, text from 8 (packets.hpp PACKET_CZ_INPUT_EDITDLGSTR). An empty text is
    /// dropped by rAthena (message_len &lt;= 0), so a NUL is always sent; since PACKETVER 20151001 the text needs none.
    /// </summary>
    public void NpcInputStr(uint npcId, string value)
    {
        if (!Alive) return;
        byte[] text = Encoding.Latin1.GetBytes(value ?? "");
        int n = Math.Min(text.Length, MaxInputBytes);
        var p = Pkt.Make(8 + n + 1, 0x01D5);
        Pkt.W16(p, 2, (ushort)p.Length);
        Pkt.W32(p, 4, npcId);
        Array.Copy(text, 0, p, 8, n);
        Send(p);
    }

    /// <summary>CZ_ACK_SELECT_DEALTYPE 0x00C5, 7 bytes: GID 2, type 6 (0 buy, 1 sell; npc.cpp npc_buysellsel). Cancelling the
    /// Buy/Sell choice sends nothing: the official client just closes it.</summary>
    public void ShopSelectDeal(uint npcId, byte dealType)
    {
        if (!Alive || dealType > 1) return;
        var p = Pkt.Make(7, 0x00C5);
        Pkt.W32(p, 2, npcId);
        p[6] = dealType;
        Send(p);
    }

    /// <summary>
    /// CZ_PC_PURCHASE_ITEMLIST 0x00C8: len 2, {amount uint16, itemId uint32} from 4 (packets_struct.hpp
    /// PACKET_CZ_PC_PURCHASE_ITEMLIST_sub, itemId uint32 since 20181121). rAthena answers 0x00CA and clears the shop.
    /// </summary>
    public void ShopBuy(IReadOnlyList<(uint ItemId, ushort Amount)> items)
    {
        var lines = items.Where(i => i.Amount > 0 && i.ItemId != 0).Take(MaxShopLines).ToList();
        if (!Alive || lines.Count == 0) return;
        var p = Pkt.Make(4 + lines.Count * 6, 0x00C8);
        Pkt.W16(p, 2, (ushort)p.Length);
        for (int i = 0; i < lines.Count; i++)
        {
            Pkt.W16(p, 4 + i * 6, lines[i].Amount);
            Pkt.W32(p, 6 + i * 6, lines[i].ItemId);
        }
        Send(p);
    }

    /// <summary>CZ_PC_SELL_ITEMLIST 0x00C9: len 2, {index, amount} from 4 (packets.hpp PACKET_CZ_PC_SELL_ITEMLIST_sub). rAthena
    /// answers 0x00CB and clears the shop.</summary>
    public void ShopSell(IReadOnlyList<(ushort Index, ushort Amount)> items)
    {
        var lines = items.Where(i => i.Amount > 0).Take(MaxShopLines).ToList();
        if (!Alive || lines.Count == 0) return;
        var p = Pkt.Make(4 + lines.Count * 4, 0x00C9);
        Pkt.W16(p, 2, (ushort)p.Length);
        for (int i = 0; i < lines.Count; i++)
        {
            Pkt.W16(p, 4 + i * 4, lines[i].Index);
            Pkt.W16(p, 6 + i * 4, lines[i].Amount);
        }
        Send(p);
    }

    /// <summary>Puts a bag item (client index) into the open storage: <see cref="StorageDepositOpcode"/>. clif_parse_MoveToKafra
    /// takes index - 2 and refuses amount &lt; 1.</summary>
    public void StorageDeposit(ushort bagIndex, int amount) => SendStorageMove(StorageDepositOpcode, bagIndex, amount);

    /// <summary>Takes a storage item (client index) out: <see cref="StorageWithdrawOpcode"/>. clif_parse_MoveFromKafra takes index - 1.</summary>
    public void StorageWithdraw(ushort storageIndex, int amount) => SendStorageMove(StorageWithdrawOpcode, storageIndex, amount);

    /// <summary>Closes the storage: <see cref="StorageCloseOpcode"/>. rAthena saves it and answers 0x00F8.</summary>
    public void StorageClose()
    {
        if (!Alive) return;
        Send(Pkt.Make(2, StorageCloseOpcode));
    }

    private void SendStorageMove(ushort opcode, ushort index, int amount)
    {
        if (!Alive || amount <= 0) return;
        var p = Pkt.Make(8, opcode);
        Pkt.W16(p, 2, index);
        Pkt.W32(p, 4, (uint)amount);
        Send(p);
    }

    private void SendNpcId(ushort opcode, uint npcId)
    {
        if (!Alive) return;
        var p = Pkt.Make(6, opcode);
        Pkt.W32(p, 2, npcId);
        Send(p);
    }

    /// <summary>The Phase 5 packets, after the inventory ones (<see cref="HandleInventoryPacket"/>).</summary>
    private void HandleNpcPacket(ushort id, byte[] d)
    {
        RathenaEvent? ev = id switch
        {
            0x00B4 => TryParseNpcSayPacket(d),
            0x00B5 => TryParseNpcWaitNextPacket(d),
            0x00B6 => TryParseNpcClosePromptPacket(d),
            0x00B7 => TryParseNpcMenuListPacket(d),
            0x0142 => TryParseNpcInputIntPacket(d),
            0x01D4 => TryParseNpcInputStrPacket(d),
            0x08D6 => TryParseNpcClearDialogPacket(d),
            0x01B3 => TryParseNpcCutinPacket(d),
            _ => TryParseShopOrStoragePacket(id, d),
        };
        if (ev != null) Enqueue(ev);
    }

    private static RathenaEvent? TryParseShopOrStoragePacket(ushort id, byte[] d) => id switch
    {
        0x00C4 => TryParseShopDealTypePacket(d),
        0x00C6 => TryParseShopBuyListPacket(d),
        0x00C7 => TryParseShopSellListPacket(d),
        0x00CA => TryParseShopBuyResultPacket(d),
        0x00CB => TryParseShopSellResultPacket(d),
        0x00F2 => TryParseStorageCountPacket(d),
        0x0A0A => TryParseStorageItemAddedPacket(d),
        0x00F6 => TryParseStorageItemRemovedPacket(d),
        0x00F8 => TryParseStorageClosedPacket(d),
        _ => null,
    };

    /// <summary>The npcId at 2 of a fixed 6-byte packet <paramref name="id"/>, or null.</summary>
    private static uint? NpcIdOf(byte[] d, ushort id) => d.Length < 6 || Pkt.U16(d, 0) != id ? null : Pkt.U32(d, 2);

    /// <summary>Latin-1 text of [start, end) up to the first NUL.</summary>
    private static string Latin1Text(byte[] d, int start, int end)
    {
        int nul = Array.IndexOf(d, (byte)0, start, end - start);
        return Encoding.Latin1.GetString(d, start, (nul < 0 ? end : nul) - start);
    }

    internal static NpcSayEvent? TryParseNpcSayPacket(byte[] d)
    {
        if (d.Length < 8 || Pkt.U16(d, 0) != 0x00B4) return null;
        int end = Math.Min(d.Length, Pkt.U16(d, 2));
        return end < 8 ? null : new NpcSayEvent(Pkt.U32(d, 4), Latin1Text(d, 8, end));
    }

    internal static NpcWaitNextEvent? TryParseNpcWaitNextPacket(byte[] d) =>
        NpcIdOf(d, 0x00B5) is { } id ? new NpcWaitNextEvent(id) : null;

    internal static NpcClosePromptEvent? TryParseNpcClosePromptPacket(byte[] d) =>
        NpcIdOf(d, 0x00B6) is { } id ? new NpcClosePromptEvent(id) : null;

    internal static NpcMenuListEvent? TryParseNpcMenuListPacket(byte[] d)
    {
        if (d.Length < 8 || Pkt.U16(d, 0) != 0x00B7) return null;
        int end = Math.Min(d.Length, Pkt.U16(d, 2));
        return end < 8 ? null : new NpcMenuListEvent(Pkt.U32(d, 4), Latin1Text(d, 8, end));
    }

    internal static NpcInputIntPromptEvent? TryParseNpcInputIntPacket(byte[] d) =>
        NpcIdOf(d, 0x0142) is { } id ? new NpcInputIntPromptEvent(id) : null;

    internal static NpcInputStrPromptEvent? TryParseNpcInputStrPacket(byte[] d) =>
        NpcIdOf(d, 0x01D4) is { } id ? new NpcInputStrPromptEvent(id) : null;

    internal static NpcClearDialogEvent? TryParseNpcClearDialogPacket(byte[] d) =>
        NpcIdOf(d, 0x08D6) is { } id ? new NpcClearDialogEvent(id) : null;

    internal static NpcCutinEvent? TryParseNpcCutinPacket(byte[] d) =>
        d.Length < 67 || Pkt.U16(d, 0) != 0x01B3 ? null : new NpcCutinEvent(Latin1Text(d, 2, 66), d[66]);

    internal static ShopDealTypePromptEvent? TryParseShopDealTypePacket(byte[] d) =>
        NpcIdOf(d, 0x00C4) is { } id ? new ShopDealTypePromptEvent(id) : null;

    internal static ShopBuyListEvent? TryParseShopBuyListPacket(byte[] d)
    {
        if (d.Length < 4 || Pkt.U16(d, 0) != 0x00C6) return null;
        int end = Math.Min(d.Length, Pkt.U16(d, 2));
        if (end < 4) return null;
        var items = new List<RathenaShopBuyEntry>();
        for (int o = 4; o + 13 <= end; o += 13)
            items.Add(new RathenaShopBuyEntry(Pkt.U32(d, o), Pkt.U32(d, o + 4), d[o + 8], Pkt.U32(d, o + 9)));
        return new ShopBuyListEvent(items);
    }

    internal static ShopSellListEvent? TryParseShopSellListPacket(byte[] d)
    {
        if (d.Length < 4 || Pkt.U16(d, 0) != 0x00C7) return null;
        int end = Math.Min(d.Length, Pkt.U16(d, 2));
        if (end < 4) return null;
        var items = new List<RathenaShopSellEntry>();
        for (int o = 4; o + 10 <= end; o += 10)
            items.Add(new RathenaShopSellEntry(Pkt.U16(d, o), Pkt.U32(d, o + 2), Pkt.U32(d, o + 6)));
        return new ShopSellListEvent(items);
    }

    internal static ShopBuyResultEvent? TryParseShopBuyResultPacket(byte[] d) =>
        d.Length < 3 || Pkt.U16(d, 0) != 0x00CA ? null : new ShopBuyResultEvent(d[2]);

    internal static ShopSellResultEvent? TryParseShopSellResultPacket(byte[] d) =>
        d.Length < 3 || Pkt.U16(d, 0) != 0x00CB ? null : new ShopSellResultEvent(d[2]);

    internal static StorageCountEvent? TryParseStorageCountPacket(byte[] d) =>
        d.Length < 6 || Pkt.U16(d, 0) != 0x00F2 ? null : new StorageCountEvent(Pkt.U16(d, 2), Pkt.U16(d, 4));

    internal static StorageItemAddedEvent? TryParseStorageItemAddedPacket(byte[] d) =>
        d.Length < 57 || Pkt.U16(d, 0) != 0x0A0A ? null
            : new StorageItemAddedEvent(Pkt.U16(d, 2), unchecked((int)Pkt.U32(d, 4)), Pkt.U32(d, 8), d[12], d[15], d[13] != 0, d[14] != 0);

    internal static StorageItemRemovedEvent? TryParseStorageItemRemovedPacket(byte[] d) =>
        d.Length < 8 || Pkt.U16(d, 0) != 0x00F6 ? null : new StorageItemRemovedEvent(Pkt.U16(d, 2), Pkt.U32(d, 4));

    internal static StorageClosedEvent? TryParseStorageClosedPacket(byte[] d) =>
        d.Length < 2 || Pkt.U16(d, 0) != 0x00F8 ? null : new StorageClosedEvent();
}
