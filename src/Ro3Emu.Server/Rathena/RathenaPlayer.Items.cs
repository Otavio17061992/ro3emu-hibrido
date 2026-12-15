namespace Ro3Emu.Server.Rathena;

/// <summary>
/// The item packets of the map server (Phase 4): floor drops, the inventory lists and their changes, item use, zeny and
/// weight, and the two requests the RO3 player makes of them, pickup (0x0362) and use (0x0439). Layouts are
/// packets_struct.hpp / packets.hpp at PACKETVER 20200401.
/// </summary>
public sealed partial class RathenaPlayer
{
    /// <summary>pc.cpp pc_takeitem refuses a floor item farther than 2 cells (check_distance_bl(fitem, sd, 2)) and does not
    /// walk there: the RO1 client walks first. So does <see cref="PickUpItem"/>.</summary>
    internal const int PickupRangeCells = 2;

    /// <summary>How long a pickup holds back the RO3 player's position reports (the walk to the item) and keeps retrying.
    /// (inferred: as long as an approach, <see cref="ApproachHoldMs"/>)</summary>
    internal const long PickupHoldMs = 2000;

    /// <summary>Gap before asking again after a refused pickup while the walk runs. (inferred)</summary>
    internal const long PickupRetryMs = 300;

    /// <summary>Time per cell of a walk at rAthena's DEFAULT_WALK_SPEED 150 ms, diagonal steps 14/10 of that (unit.cpp
    /// unit_walktoxy_timer), so a pickup sent after this many ms per cell finds the character there. (inferred: worst case)</summary>
    internal const long WalkMsPerCell = 210;

    private long _pickupTarget; // ITAID of the pickup in progress, 0 none
    private long _pickupUntilMs;

    /// <summary>
    /// Picks up a floor item standing at RO1 cell (x, y): CZ_ITEM_PICKUP2 0x0362, 6 bytes, ITAID at 2 (clif_shuffle.hpp,
    /// PACKETVER > 20180307: <c>parseable_packet(0x0362,6,clif_parse_TakeItem,2)</c>). Within
    /// <see cref="PickupRangeCells"/> it goes at once; farther, the character walks there (0x035F) and the request follows
    /// the walk. rAthena answers ZC_ITEM_PICKUP_ACK 0x0A37 (result 0, or 6 when refused) and ZC_ITEM_DISAPPEAR 0x00A1.
    /// </summary>
    public void PickUpItem(uint itemAid, int x, int y)
    {
        if (!Alive || itemAid == 0) return;
        ClearAttackHold();
        Interlocked.Exchange(ref _pickupTarget, itemAid);
        Interlocked.Exchange(ref _pickupUntilMs, NowMs + PickupHoldMs);
        int cells = Cells(PackCell(Character.X, Character.Y), PackCell(x, y));
        if (cells <= PickupRangeCells)
        {
            SendPickup(itemAid);
            return;
        }
        WalkTo(x, y);
        Interlocked.Exchange(ref _lastWalk, PackCell(x, y));
        _ = PickUpLaterAsync(itemAid, (cells - PickupRangeCells) * WalkMsPerCell);
    }

    /// <summary>The floor item a pickup is under way for, 0 when none.</summary>
    public uint PickupTarget => (uint)Interlocked.Read(ref _pickupTarget);

    /// <summary>
    /// Uses an inventory item: CZ_USE_ITEM2 0x0439, 8 bytes, index 2 (the client index of the lists), AID 4
    /// (<c>parseable_packet(0x0439,8,clif_parse_UseItem,2,4)</c>). rAthena heals or applies the item and answers
    /// ZC_USE_ITEM_ACK 0x01C8 with the stack left.
    /// </summary>
    public void UseItem(ushort index)
    {
        if (!Alive) return;
        var p = Pkt.Make(8, 0x0439);
        Pkt.W16(p, 2, index);
        Pkt.W32(p, 4, Character.AccountId);
        Send(p);
    }

    /// <summary>
    /// Wears an inventory item: CZ_REQ_WEAR_EQUIP 0x0998, 8 bytes, index 2, position 4 (packets.hpp PACKET_CZ_REQ_WEAR_EQUIP,
    /// PACKETVER >= 20120925). pc_equipitem keeps the bits of <paramref name="position"/> the item allows (one hand or
    /// accessory side). rAthena answers 0x0999, after a 0x099A for whatever it took off.
    /// </summary>
    public void EquipItem(ushort index, uint position)
    {
        if (!Alive) return;
        var p = Pkt.Make(8, 0x0998);
        Pkt.W16(p, 2, index);
        Pkt.W32(p, 4, position);
        Send(p);
    }

    /// <summary>Takes off a worn item: CZ_REQ_TAKEOFF_EQUIP 0x00AB, 4 bytes, index 2 (<c>parseable_packet(0x00ab,4,clif_parse_UnequipItem,2)</c>).
    /// rAthena answers 0x099A.</summary>
    public void UnequipItem(ushort index)
    {
        if (!Alive) return;
        var p = Pkt.Make(4, 0x00AB);
        Pkt.W16(p, 2, index);
        Send(p);
    }

    /// <summary>Drops items on the ground: CZ_ITEM_THROW 0x0363, 6 bytes, index 2, amount 4
    /// (<c>parseable_packet(0x0363,6,clif_parse_DropItem,2,4)</c>). rAthena answers ZC_ITEM_THROW_ACK 0x00AF and the floor item 0x0ADD.</summary>
    public void DropItem(ushort index, ushort amount)
    {
        if (!Alive || amount == 0) return;
        var p = Pkt.Make(6, 0x0363);
        Pkt.W16(p, 2, index);
        Pkt.W16(p, 4, amount);
        Send(p);
    }

    private void SendPickup(uint itemAid)
    {
        var p = Pkt.Make(6, 0x0362); // CZ_ITEM_PICKUP2
        Pkt.W32(p, 2, itemAid);
        Send(p);
    }

    private async Task PickUpLaterAsync(uint itemAid, long delayMs)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(delayMs, 1)), _clock, _stop.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (PickupTarget == itemAid && NowMs < Interlocked.Read(ref _pickupUntilMs)) SendPickup(itemAid);
    }

    /// <summary>Whether a pickup's walk still holds back the RO3 player's position reports.</summary>
    private bool PickupHolds(long now) => Interlocked.Read(ref _pickupTarget) != 0 && now < Interlocked.Read(ref _pickupUntilMs);

    private void EndPickup(uint itemAid) => Interlocked.CompareExchange(ref _pickupTarget, 0, itemAid);

    /// <summary>The item packets; other ids are ignored.</summary>
    private void HandleInventoryPacket(ushort id, byte[] d)
    {
        RathenaEvent? ev = id switch
        {
            0x0ADD => TryParseFloorItemPacket(d, Character.Map),
            0x00A1 => TryParseFloorItemDisappearPacket(d),
            0x0B08 => TryParseInventoryStartPacket(d),
            0x0B09 => TryParseInventoryNormalListPacket(d),
            0x0B0A => TryParseInventoryEquipListPacket(d),
            0x0B0B => TryParseInventoryEndPacket(d),
            0x0A37 => TryParseItemPickupAckPacket(d),
            0x07FA => TryParseItemDeletePacket(d),
            0x00AF => TryParseItemThrowAckPacket(d),
            0x01C8 => TryParseUseItemAckPacket(d),
            0x0999 => TryParseEquipAckPacket(d),
            0x099A => TryParseUnequipAckPacket(d),
            _ => null,
        };
        switch (ev)
        {
            case null:
                HandleNpcPacket(id, d);
                return;
            case ItemUsedAckEvent use when use.Aid != Character.AccountId:
                return; // clif_useitemack sends a success to the area
            case FloorItemVanishedEvent gone:
                EndPickup(gone.ItemAid);
                break;
            case InventoryItemAddedEvent added:
                PickupAnswered(added);
                break;
        }
        Enqueue(ev);
    }

    /// <summary>A refused pickup is asked again while its walk runs; a success ends it (0x00A1 follows).</summary>
    private void PickupAnswered(InventoryItemAddedEvent added)
    {
        uint target = PickupTarget;
        if (target == 0) return;
        if (added.Result == 0 && added.Count > 0) EndPickup(target);
        else if (added.Result == RathenaEvents.PickupFailed && NowMs + PickupRetryMs < Interlocked.Read(ref _pickupUntilMs))
            _ = PickUpLaterAsync(target, PickupRetryMs);
        else EndPickup(target);
    }

    private void InventoryParamChanged(ushort varId, int value)
    {
        if (varId == RathenaEvents.SpZeny) Character = Character with { Money = value };
        Enqueue(new InventoryParamChangedEvent(varId, value));
    }

    /// <summary>packet_dropflooritem 0x0ADD (see <see cref="FloorItemEnteredEvent"/>); null when short or another packet.</summary>
    internal static FloorItemEnteredEvent? TryParseFloorItemPacket(byte[] d, string map)
    {
        if (d.Length < 24 || Pkt.U16(d, 0) != 0x0ADD) return null;
        return new FloorItemEnteredEvent(map, Pkt.U32(d, 2), Pkt.U32(d, 6), Pkt.U16(d, 10), d[12] != 0, Pkt.I16(d, 13), Pkt.I16(d, 15),
            d[17], d[18], Pkt.I16(d, 19));
    }

    /// <summary>ZC_ITEM_DISAPPEAR 0x00A1: ITAID 2.</summary>
    internal static FloorItemVanishedEvent? TryParseFloorItemDisappearPacket(byte[] d) =>
        d.Length < 6 || Pkt.U16(d, 0) != 0x00A1 ? null : new FloorItemVanishedEvent(Pkt.U32(d, 2));

    /// <summary>ZC_INVENTORY_START 0x0B08: len 2, invType 4, name 5.</summary>
    internal static InventoryStartEvent? TryParseInventoryStartPacket(byte[] d) =>
        d.Length < 5 || Pkt.U16(d, 0) != 0x0B08 ? null : new InventoryStartEvent(d[4]);

    /// <summary>packet_itemlist_normal 0x0B09: invType 4, NORMALITEM_INFO (34 bytes) from 5 up to the packet's length.</summary>
    internal static InventoryNormalListEvent? TryParseInventoryNormalListPacket(byte[] d)
    {
        const int Stride = 34;
        if (d.Length < 5 || Pkt.U16(d, 0) != 0x0B09) return null;
        int end = Math.Min(d.Length, Pkt.U16(d, 2));
        var items = new List<RathenaNormalItem>();
        for (int o = 5; o + Stride <= end; o += Stride)
            items.Add(new RathenaNormalItem(Pkt.U16(d, o), Pkt.U32(d, o + 2), d[o + 6], Pkt.I16(d, o + 7), Pkt.U32(d, o + 9), (d[o + 33] & 1) != 0));
        return new InventoryNormalListEvent(d[4], items);
    }

    /// <summary>packet_itemlist_equip 0x0B0A: invType 4, EQUIPITEM_INFO (67 bytes) from 5 up to the packet's length.</summary>
    internal static InventoryEquipListEvent? TryParseInventoryEquipListPacket(byte[] d)
    {
        const int Stride = 67;
        if (d.Length < 5 || Pkt.U16(d, 0) != 0x0B0A) return null;
        int end = Math.Min(d.Length, Pkt.U16(d, 2));
        var items = new List<RathenaEquipItem>();
        for (int o = 5; o + Stride <= end; o += Stride)
        {
            byte flag = d[o + 66];
            items.Add(new RathenaEquipItem(Pkt.U16(d, o), Pkt.U32(d, o + 2), d[o + 6], Pkt.U32(d, o + 7), Pkt.U32(d, o + 11), d[o + 15],
                (flag & 1) != 0, (flag & 2) != 0));
        }
        return new InventoryEquipListEvent(d[4], items);
    }

    /// <summary>ZC_INVENTORY_END 0x0B0B: invType 2, flag 3.</summary>
    internal static InventoryEndEvent? TryParseInventoryEndPacket(byte[] d) =>
        d.Length < 4 || Pkt.U16(d, 0) != 0x0B0B ? null : new InventoryEndEvent(d[2], d[3]);

    /// <summary>ZC_ITEM_PICKUP_ACK 0x0A37 (see <see cref="InventoryItemAddedEvent"/>).</summary>
    internal static InventoryItemAddedEvent? TryParseItemPickupAckPacket(byte[] d)
    {
        if (d.Length < 69 || Pkt.U16(d, 0) != 0x0A37) return null;
        return new InventoryItemAddedEvent(Pkt.U16(d, 2), Pkt.U16(d, 4), Pkt.U32(d, 6), d[33], Pkt.U32(d, 29), d[12], d[34], d[10] != 0,
            d[11] != 0);
    }

    /// <summary>ZC_DELETE_ITEM_FROM_BODY 0x07FA: deleteType 2, index 4, count 6.</summary>
    internal static InventoryItemRemovedEvent? TryParseItemDeletePacket(byte[] d) =>
        d.Length < 8 || Pkt.U16(d, 0) != 0x07FA ? null : new InventoryItemRemovedEvent(Pkt.U16(d, 4), Pkt.I16(d, 6), Pkt.I16(d, 2));

    /// <summary>ZC_ITEM_THROW_ACK 0x00AF: index 2, count 4 (DeleteType -1: not a 0x07FA reason).</summary>
    internal static InventoryItemRemovedEvent? TryParseItemThrowAckPacket(byte[] d) =>
        d.Length < 6 || Pkt.U16(d, 0) != 0x00AF ? null : new InventoryItemRemovedEvent(Pkt.U16(d, 2), Pkt.I16(d, 4), -1);

    /// <summary>ZC_USE_ITEM_ACK 0x01C8: index 2, itemId 4, AID 8, amount 12, result 14.</summary>
    internal static ItemUsedAckEvent? TryParseUseItemAckPacket(byte[] d) =>
        d.Length < 15 || Pkt.U16(d, 0) != 0x01C8 ? null
            : new ItemUsedAckEvent(Pkt.U16(d, 2), Pkt.U32(d, 4), Pkt.U32(d, 8), Pkt.I16(d, 12), d[14] != 0);

    /// <summary>ZC_REQ_WEAR_EQUIP_ACK 0x0999: index 2, wearLocation 4, sprite 8, result 10.</summary>
    internal static EquipAckEvent? TryParseEquipAckPacket(byte[] d) =>
        d.Length < 11 || Pkt.U16(d, 0) != 0x0999 ? null : new EquipAckEvent(Pkt.U16(d, 2), Pkt.U32(d, 4), d[10]);

    /// <summary>ZC_REQ_TAKEOFF_EQUIP_ACK 0x099A: index 2, wearLocation 4, flag 8 (0 = ok).</summary>
    internal static UnequipAckEvent? TryParseUnequipAckPacket(byte[] d) =>
        d.Length < 9 || Pkt.U16(d, 0) != 0x099A ? null : new UnequipAckEvent(Pkt.U16(d, 2), Pkt.U32(d, 4), d[8] == 0);
}
