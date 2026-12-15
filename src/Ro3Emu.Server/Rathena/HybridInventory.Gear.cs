using Romsg;
using Ro3Emu.Server.Game;

namespace Ro3Emu.Server.Rathena;

/// <summary>Wearing, taking off and dropping rAthena items from RO3's equipment and bag windows.</summary>
public sealed partial class HybridInventory
{
    /// <summary>An equip request (31400) sent to rAthena, answered when its 0x0999 / 0x099A comes.</summary>
    private sealed record PendingEquip(ushort Index, long Guid, EquipItemOprType Opr, EquipGridType Pos);

    private readonly Dictionary<string, PendingEquip> _pendingEquips = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The equip_pos bit of an RO3 grid, the inverse of <see cref="GridOf"/>.</summary>
    internal static uint BitOf(int grid) => grid switch
    {
        1 => 0x02,
        2 => 0x20,
        3 => 0x10,
        4 => 0x04,
        5 => 0x40,
        6 => 0x80,
        7 => 0x08,
        _ => 0,
    };

    private Slot? SlotOf(string account, long guid) =>
        HybridUid.IsItemGuid(guid) && _states.TryGetValue(account, out var st)
        && st.Slots.TryGetValue(HybridUid.ItemGuidIndex(guid), out var slot) && HybridUid.MakeItemGuid(slot.Index, slot.ItemId) == guid
            ? slot : null;

    /// <summary>
    /// 31400: CZ_REQ_WEAR_EQUIP 0x0998 at the grid's bit when the piece allows it (an accessory side, the left hand), else
    /// at the piece's own location; CZ_REQ_TAKEOFF_EQUIP 0x00AB to take it off. The reply waits for rAthena's answer.
    /// </summary>
    public async Task<bool> TryEquipAsync(GameSession s, EquipItemOprReq req)
    {
        if (!OwnsInventory(s) || s.Account is not { } account || link.Player(account) is not { } player) return false;
        var slot = SlotOf(account, req.ItemGUID);
        bool equip = req.Opr == EquipItemOprType.EquipOprTypeEquip;
        int result = slot == null ? ErrorCodes.ItemMissing
            : !slot.Equip ? ErrorCodes.NotEquipment
            : s.Dead ? ErrorCodes.UseWhileDead
            : equip == (slot.WearState != 0) ? ErrorCodes.Parameter : 0;
        if (result != 0)
        {
            await s.SendGameAsync(CharacterService.EquipItemOpr, new EquipItemOprResp
            {
                Result = result, Opr = req.Opr, Pos = req.Pos, ItemGUID = req.ItemGUID,
            });
            return true;
        }
        _pendingEquips[account] = new PendingEquip(slot!.Index, req.ItemGUID, req.Opr, req.Pos);
        if (equip)
        {
            uint bit = BitOf((int)req.Pos);
            player.EquipItem(slot.Index, (slot.Location & bit) != 0 ? bit : slot.Location);
        }
        else player.UnequipItem(slot.Index);
        Trace(account, $"31400 {(equip ? "equip" : "unequip")} index {slot.Index} item {slot.ItemId} grid {(int)req.Pos}");
        return true;
    }

    /// <summary>0x0999: the piece is worn where rAthena put it (the one it replaced came off with a 0x099A first).</summary>
    public void ApplyEquipAck(string account, EquipAckEvent ev, InventoryChange change)
    {
        Trace(account, $"0x0999 index {ev.Index} location 0x{ev.Location:X} result {ev.Result}");
        var slots = State(account).Slots;
        bool ok = false;
        if (ev.Result == EquipAckEvent.Ok && slots.TryGetValue(ev.Index, out var slot))
        {
            slot.WearState = ev.Location;
            change.Items = change.Equip = ok = true;
        }
        // FAILLEVEL is the base level; FAIL the job or anything else pc_equipitem refuses (inferred: job is the usual one)
        AnswerEquip(account, ev.Index, ok ? 0 : ev.Result == EquipAckEvent.FailLevel ? CharacterService.ErrLevelNeed : CharacterService.ErrJobNeed,
            change);
    }

    /// <summary>0x099A: the piece is back in the bag.</summary>
    public void ApplyUnequipAck(string account, UnequipAckEvent ev, InventoryChange change)
    {
        Trace(account, $"0x099A index {ev.Index} location 0x{ev.Location:X} ok {ev.Ok}");
        var slots = State(account).Slots;
        if (ev.Ok && slots.TryGetValue(ev.Index, out var slot))
        {
            slot.WearState = 0;
            change.Items = change.Equip = true;
        }
        // a 0x099A for the piece an equip replaced belongs to that equip, not to an unequip request
        if (_pendingEquips.GetValueOrDefault(account)?.Opr == EquipItemOprType.EquipOprTypeUnEquip)
            AnswerEquip(account, ev.Index, ev.Ok ? 0 : ErrorCodes.Parameter, change);
    }

    private void AnswerEquip(string account, ushort index, int result, InventoryChange change)
    {
        if (!_pendingEquips.TryGetValue(account, out var pending) || pending.Index != index) return;
        _pendingEquips.Remove(account);
        var reply = new EquipItemOprResp { Result = result, Opr = pending.Opr, Pos = pending.Pos, ItemGUID = pending.Guid };
        if (result == 0 && State(account).Slots.TryGetValue(index, out var slot) && ToRo3Item(slot) is { } item)
        {
            reply.Item = character.ItemInfoOf(item);
            if (item.Grid > 0) reply.Pos = (EquipGridType)item.Grid;
        }
        change.EquipReplies.Add(reply);
    }

    /// <summary>
    /// 31327 dismantle: RO1 has no dismantling, so each stack goes on the ground (CZ_ITEM_THROW 0x0363), as RO1's drop does,
    /// and can be picked up again. Worn pieces stay. (inferred)
    /// </summary>
    public int? TryDropItems(GameSession s, IEnumerable<KeyValuePair<long, int>> items)
    {
        if (!OwnsInventory(s) || s.Account is not { } account || link.Player(account) is not { } player) return null;
        if (s.Dead) return ErrorCodes.UseWhileDead;
        var drops = new List<(Slot Slot, ushort Amount)>();
        foreach (var (guid, count) in items)
        {
            if (SlotOf(account, guid) is not { } slot || slot.WearState != 0) return ErrorCodes.ItemMissing;
            if (count <= 0) return ErrorCodes.Parameter;
            drops.Add((slot, (ushort)Math.Min(Math.Min(count, slot.Count), ushort.MaxValue)));
        }
        if (drops.Count == 0) return ErrorCodes.NothingToDismantle;
        foreach (var (slot, amount) in drops)
        {
            player.DropItem(slot.Index, amount);
            Trace(account, $"31327 drop index {slot.Index} item {slot.ItemId} x{amount}");
        }
        return 0;
    }
}
