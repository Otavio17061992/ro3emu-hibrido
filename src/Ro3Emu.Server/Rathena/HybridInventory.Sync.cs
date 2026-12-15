using Romsg;
using Ro3Emu.Server.Accounts;
using Ro3Emu.Server.Data;
using Ro3Emu.Server.Game;

namespace Ro3Emu.Server.Rathena;

public sealed partial class HybridInventory
{
    /// <summary>pc.hpp e_additem_result of a refused 0x0A37: ADDITEM_OVERWEIGHT 2, ADDITEM_OVERITEM 4 (no free slot),
    /// ADDITEM_OVERAMOUNT 5 and ADDITEM_STACKLIMIT 7 (too many of it).</summary>
    private const byte AddItemOverweight = 2, AddItemOverItem = 4, AddItemOverAmount = 5, AddItemStackLimit = 7;

    /// <summary>RO1 weight thresholds in percent of the limit: from 50 HP and SP stop recovering naturally, from 90 the
    /// character cannot attack or use skills (pc.cpp pc_updateweightstatus: SC_WEIGHT50 / SC_WEIGHT90).</summary>
    private const int Weight50 = 50, Weight90 = 90;

    // ---- inventory events (game loop) ----

    /// <summary>0x0B08: a new inventory list; it replaces the cache whole on 0x0B0B. Cart and storage lists are ignored.</summary>
    public void ApplyInventoryStart(string account, InventoryStartEvent ev)
    {
        if (ev.InvType == RathenaEvents.InvTypeInventory) State(account).Staging = [];
    }

    /// <summary>0x0B09: stackable and usable items of the list.</summary>
    public void ApplyInventoryNormalList(string account, InventoryNormalListEvent ev, InventoryChange change)
    {
        if (ev.InvType != RathenaEvents.InvTypeInventory) return;
        var st = State(account);
        var target = st.Staging ?? st.Slots;
        foreach (var i in ev.Items)
            target[i.Index] = new Slot { Index = i.Index, ItemId = i.ItemId, Type = i.ItemType, Count = i.Count, WearState = i.WearState };
        if (st.Staging == null) change.Items = true;
    }

    /// <summary>0x0B0A: equipment of the list, worn (WearState) or in the bag.</summary>
    public void ApplyInventoryEquipList(string account, InventoryEquipListEvent ev, InventoryChange change)
    {
        if (ev.InvType != RathenaEvents.InvTypeInventory) return;
        var st = State(account);
        var target = st.Staging ?? st.Slots;
        foreach (var i in ev.Items)
            target[i.Index] = new Slot
            {
                Index = i.Index, ItemId = i.ItemId, Type = i.ItemType, Count = 1, Location = i.Location, WearState = i.WearState,
                Refine = i.Refine, Equip = true,
            };
        if (st.Staging == null) change.Items = change.Equip = true;
    }

    /// <summary>0x0B0B: the list is complete and becomes the bag.</summary>
    public void ApplyInventoryEnd(string account, InventoryEndEvent ev, InventoryChange change)
    {
        if (ev.InvType != RathenaEvents.InvTypeInventory) return;
        var st = State(account);
        if (st.Staging != null) (st.Slots, st.Staging) = (st.Staging, null);
        st.Loaded = true;
        change.Items = change.Equip = true;
    }

    /// <summary>0x0A37: <see cref="InventoryItemAddedEvent.Count"/> more of an item (a pickup, a purchase, a quest reward).</summary>
    public void ApplyItemAdded(string account, InventoryItemAddedEvent ev, InventoryChange change)
    {
        Trace(account, $"0x0A37 index {ev.Index} item {ev.ItemId} +{ev.Count} result {ev.Result}");
        if (ev.Result != 0 || ev.Count == 0)
        {
            change.Notice = ev.Result switch
            {
                AddItemOverweight => "Too heavy to carry more.",
                AddItemOverItem or AddItemOverAmount or AddItemStackLimit => "You cannot carry more items.",
                _ => change.Notice,
            };
            return;
        }
        var slots = State(account).Slots;
        if (slots.TryGetValue(ev.Index, out var slot) && slot.ItemId == ev.ItemId) slot.Count += ev.Count;
        else
            slots[ev.Index] = new Slot
            {
                Index = ev.Index, ItemId = ev.ItemId, Type = ev.ItemType, Count = ev.Count, Location = ev.Location, Refine = ev.Refine,
                Equip = ev.Location != 0,
            };
        change.Pickups.Add((itemMap.Resolve((int)ev.ItemId, ev.ItemType, data), ev.Count));
        change.Items = true;
    }

    /// <summary>0x07FA / 0x00AF: <see cref="InventoryItemRemovedEvent.Count"/> left a stack.</summary>
    public void ApplyItemRemoved(string account, InventoryItemRemovedEvent ev, InventoryChange change)
    {
        var slots = State(account).Slots;
        if (!slots.TryGetValue(ev.Index, out var slot)) return;
        slot.Count -= Math.Max((short)0, ev.Count);
        if (slot.Count <= 0) slots.Remove(ev.Index);
        change.Items = true;
        change.Equip |= slot.WearState != 0 && slot.Equip;
    }

    /// <summary>0x01C8: the stack left after a use, or a refusal (the bag is sent again whole).</summary>
    public void ApplyItemUsed(string account, ItemUsedAckEvent ev, InventoryChange change)
    {
        var slots = State(account).Slots;
        change.Items = true;
        if (!ev.Ok)
        {
            change.ForceItemsResync = true;
            return;
        }
        if (!slots.TryGetValue(ev.Index, out var slot)) return;
        if (ev.RemainingCount <= 0) slots.Remove(ev.Index);
        else slot.Count = ev.RemainingCount;
    }

    /// <summary>SP_ZENY (0x00B1), SP_WEIGHT and SP_MAXWEIGHT (0x00B0): zeny goes into 5009, a weight threshold crossed is told.</summary>
    public void ApplyInventoryParam(string account, InventoryParamChangedEvent ev, InventoryChange change)
    {
        var st = State(account);
        switch (ev.VarId)
        {
            case RathenaEvents.SpZeny:
                st.Zeny = Math.Max(0, ev.Value);
                change.Items = true;
                return;
            case RathenaEvents.SpWeight: st.Weight = ev.Value; break;
            case RathenaEvents.SpMaxWeight: st.MaxWeight = ev.Value; break;
            default: return;
        }
        if (st.MaxWeight <= 0) return;
        long percent = (long)st.Weight * 100 / st.MaxWeight;
        int band = percent >= Weight90 ? 2 : percent >= Weight50 ? 1 : 0;
        if (band == st.WeightBand) return;
        st.WeightBand = band;
        change.Notice = band switch
        {
            2 => "Weight 90% or more: you cannot attack or use skills.",
            1 => "Weight 50% or more: HP and SP no longer recover naturally.",
            _ => "Weight below 50%: HP and SP recover again.",
        };
    }

    // ---- RO3 projection ----

    public IReadOnlyList<InvItem>? ItemsOf(GameSession s)
    {
        if (!OwnsInventory(s) || s.Account is not { } account) return null;
        if (!_states.TryGetValue(account, out var st)) return [];
        var items = new List<InvItem>(st.Slots.Count);
        foreach (var slot in st.Slots.Values.OrderBy(i => i.Index))
            if (ToRo3Item(slot) is { } item) items.Add(item);
        return items;
    }

    /// <summary>A bag slot as the NPC windows read it (Phase 5): client index, item, count, refine, and whether it is worn.</summary>
    public readonly record struct BagSlotSnapshot(ushort Index, uint ItemId, byte Type, int Count, byte Refine, bool Equipped);

    /// <summary>The account's bag in index order: the sell list's names and counts, the storage's deposit pane.</summary>
    public IReadOnlyList<BagSlotSnapshot> GetBagSlotsSnapshot(string account) =>
        _states.TryGetValue(account, out var st)
            ? [.. st.Slots.Values.OrderBy(i => i.Index).Select(i => new BagSlotSnapshot(i.Index, i.ItemId, i.Type, i.Count, i.Refine, i.WearState != 0))]
            : [];

    /// <summary>The account's zeny: the last SP_ZENY rAthena sent, else the character list's.</summary>
    public long GetZeny(string account) => _states.GetValueOrDefault(account)?.Zeny ?? link.Player(account)?.Character.Money ?? 0;

    public long? ZenyOf(GameSession s)
    {
        if (!OwnsInventory(s) || s.Account is not { } account) return null;
        return _states.GetValueOrDefault(account)?.Zeny ?? link.Player(account)?.Character.Money ?? 0;
    }

    /// <summary>
    /// An rAthena stack as an RO3 item: the mapped ItemConfig entry (HybridItemMap), its bag pack (ConfigPack), and for
    /// equipment one appraised piece (an unappraised one cannot be worn). Worn gear goes to its EquipGridType grid; worn
    /// gear RO3 has no grid for (headgear) is left out. (inferred)
    /// </summary>
    private InvItem? ToRo3Item(Slot slot)
    {
        int entry = itemMap.Resolve((int)slot.ItemId, slot.Type, data);
        if (slot.Equip) entry = FitPart(entry, slot.WearState != 0 ? slot.WearState : slot.Location, slot.Type);
        var config = Data.Config.ItemConfig.Get(data, entry);
        bool equip = config is { Type: CharacterService.ItemTypeEquip };
        int grid = equip && slot.Equip && slot.WearState != 0 ? GridOf(slot.WearState) : 0;
        if (slot.Equip && slot.WearState != 0 && grid == 0) return null;
        return new InvItem
        {
            Guid = HybridUid.MakeItemGuid(slot.Index, slot.ItemId), Entry = entry, Stack = equip ? 1 : Math.Max(1, slot.Count),
            Pack = config is { } c ? CharacterInventoryService.ConfigPack(data, c.Row) : 1, Sort = slot.Index, Grid = grid,
            Attrs = equip ? new Dictionary<int, long> { [CharacterService.AttrAppraise] = 1 } : null,
        };
    }

    /// <summary>Stand-in RO3 pieces of each ItemConfig._iEquipPart, the lowest of their part (inferred): Novice Dagger (2, one
    /// hand), Guard (3, off hand; no RO3 shield takes Novices or Thieves, so the bag cannot wear it), Cotton Shirt (4),
    /// Hooded Pauldrons (5, cloak), Sandals (6), Ring (7, accessory).</summary>
    private const int StandInWeapon = 2010121, StandInShield = 2500120, StandInArmor = 2550120, StandInCloak = 2600120,
        StandInShoes = 2650120, StandInAccessory = 2700120;

    /// <summary>
    /// The RO3 piece drawn for an RO1 piece worn (or wearable) at equip_pos <paramref name="where"/>: the mapped entry when
    /// its _iEquipPart fits that place, else the stand-in of the place. The client draws a 5007 piece only in a grid its
    /// part allows (CharacterInventoryService.GridsFor), so an RO1 accessory mapped to the shirt fallback vanished when
    /// worn. Headgear has no RO3 part and keeps the mapped entry.
    /// </summary>
    private int FitPart(int entry, uint where, byte ro1Type)
    {
        // (part a weapon may also have, part, stand-in): a right-hand weapon may be one- or two-handed
        (int Alt, int Part, int StandIn) place =
            (where & 0x02) != 0 ? (1, 2, StandInWeapon)
            : (where & 0x20) != 0 ? ro1Type == RathenaEvents.ItWeapon ? (2, 2, StandInWeapon) : (3, 3, StandInShield)
            : (where & 0x10) != 0 ? (4, 4, StandInArmor)
            : (where & 0x04) != 0 ? (5, 5, StandInCloak)
            : (where & 0x40) != 0 ? (6, 6, StandInShoes)
            : (where & 0x88) != 0 ? (7, 7, StandInAccessory)
            : (0, 0, 0);
        if (place.StandIn == 0 || Data.Config.ItemConfig.Get(data, place.StandIn) is null) return entry;
        return Data.Config.ItemConfig.Get(data, entry) is { } c && (c.EquipPart == place.Part || c.EquipPart == place.Alt) ? entry : place.StandIn;
    }

    /// <summary>
    /// The RO3 grid of a worn piece (MG_Common.proto EquipGridType) from rAthena's equip_pos bits (common/mmo.hpp):
    /// EQP_HAND_R 0x02 MainHand 1 (a two-handed weapon also holds EQP_HAND_L), EQP_HAND_L 0x20 ViceHand 2, EQP_ARMOR 0x10
    /// Armor 3, EQP_GARMENT 0x04 Cloak 4, EQP_SHOES 0x40 Shoes 5, EQP_ACC_L 0x80 LeftAccessory 6, EQP_ACC_R 0x08
    /// RightAccessory 7; 0 for headgear.
    /// </summary>
    internal static int GridOf(uint wear) =>
        (wear & 0x02) != 0 ? 1 : (wear & 0x20) != 0 ? 2 : (wear & 0x10) != 0 ? 3 : (wear & 0x04) != 0 ? 4
        : (wear & 0x40) != 0 ? 5 : (wear & 0x80) != 0 ? 6 : (wear & 0x08) != 0 ? 7 : 0;

    // ---- RO3 requests ----

    /// <summary>
    /// 31323 / 31337: one use of an rAthena stack, sent as CZ_USE_ITEM2 0x0439 (rAthena checks its own delays and heals;
    /// 0x01C8 then sets the stack). The reply carries no cooldown: RO1 potions have none of RO3's ItemConfig._iCD. Only
    /// the RO1 usable types (IT_HEALING, IT_USABLE, IT_DELAYCONSUME, IT_CASH) are used.
    /// </summary>
    public async Task<int?> TryUseItemAsync(GameSession s, ItemUseReq req, bool reply)
    {
        if (!OwnsInventory(s) || s.Account is not { } account || link.Player(account) is not { } player) return null;
        Slot? slot = HybridUid.IsItemGuid(req.ItemGuid) && _states.TryGetValue(account, out var st)
            && st.Slots.TryGetValue(HybridUid.ItemGuidIndex(req.ItemGuid), out var found)
            && HybridUid.MakeItemGuid(found.Index, found.ItemId) == req.ItemGuid ? found : null;
        int result = req.ItemCount <= 0 ? ErrorCodes.Parameter
            : slot == null ? ErrorCodes.ItemMissing
            : s.Dead ? ErrorCodes.UseWhileDead
            : !HybridItemMap.IsUsableRo1Type(slot.Type) ? ErrorCodes.FeatureUnavailable : 0;
        if (result != 0)
        {
            if (reply) await s.SendGameAsync(CharacterService.ItemUse, new ItemUseResp { Result = result, ItemGuid = req.ItemGuid });
            return result;
        }
        player.UseItem(slot!.Index);
        if (reply)
            await s.SendGameAsync(CharacterService.ItemUse, new ItemUseResp
            {
                Result = 0, ItemGuid = req.ItemGuid, ItemCount = 1, ItemId = itemMap.Resolve((int)slot.ItemId, slot.Type, data),
            });
        return 0;
    }

    /// <summary>One tick's item changes: 5009 and 5007 again, the pickups as 31322, a notice as a chat line.</summary>
    public async Task PublishAsync(GameSession s, InventoryChange change)
    {
        if (s.Role == null || !s.ReceivesMessages) return;
        if (change.ForceItemsResync) s.Synced.Remove(CharacterService.ItemsSync);
        if (change.Items || change.ForceItemsResync) await character.SyncItemsAsync(s);
        if (change.Equip) await character.SyncEquipmentAsync(s);
        foreach (var reply in change.EquipReplies) await s.SendGameAsync(CharacterService.EquipItemOpr, reply); // after the 5007 change
        if (s.SceneLoading) return;
        if (change.Pickups.Count > 0)
        {
            var notify = new GetRewardNotify { TargetUid = s.Role.Id, RewardType = { 1 } };
            foreach (var (entry, count) in change.Pickups) character.AddVirtualReward(notify, entry, count);
            await s.SendGameAsync(CharacterService.GetRewardNotify, notify);
        }
        if (change.Notice != null) await GmCommands.ReplyAsync(s, change.Notice);
    }

    /// <summary>The bag and worn gear again once the client has a scene (the lists may have come while it loaded).</summary>
    public async Task OnSceneLoadedAsync(GameSession s)
    {
        if (s.Account is not { } account || !OwnsInventory(s) || !_states.TryGetValue(account, out var st) || !st.Loaded) return;
        await character.SyncItemsAsync(s);
        await character.SyncEquipmentAsync(s);
    }
}
