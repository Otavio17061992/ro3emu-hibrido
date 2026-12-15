using Ro3Emu.ClientHooks;
using Ro3Emu.Server.Game;
using Ro3Emu.Server.Game.Messaging;

namespace Ro3Emu.Server.Rathena;

/// <summary>Shops, storage, and the 77020 / 77021 transport of <see cref="HybridNpc"/>.</summary>
public sealed partial class HybridNpc : IMessageModule
{
    private bool ApplyShopOrStorage(string account, RathenaEvent ev, NpcChange change)
    {
        switch (ev)
        {
            case ShopDealTypePromptEvent e: ApplyShopPrompt(account, e, change); break;
            case ShopBuyListEvent e: ApplyShopBuyList(account, e, change); break;
            case ShopSellListEvent e: ApplyShopSellList(account, e, change); break;
            case ShopBuyResultEvent e: ApplyShopResult(account, false, e.Result, change); break;
            case ShopSellResultEvent e: ApplyShopResult(account, true, e.Result, change); break;
            case InventoryStartEvent { InvType: RathenaEvents.InvTypeStorage }: State(account).StorageStaging = []; break;
            case InventoryNormalListEvent { InvType: RathenaEvents.InvTypeStorage } e:
                foreach (var i in e.Items) StageStorage(account, i.Index, i.ItemId, i.ItemType, i.Count, 0);
                break;
            case InventoryEquipListEvent { InvType: RathenaEvents.InvTypeStorage } e:
                foreach (var i in e.Items) StageStorage(account, i.Index, i.ItemId, i.ItemType, 1, i.Refine);
                break;
            case InventoryEndEvent { InvType: RathenaEvents.InvTypeStorage }: ApplyStorageEnd(account, change); break;
            case StorageCountEvent e: ApplyStorageCount(account, e, change); break;
            case StorageItemAddedEvent e: ApplyStorageAdded(account, e, change); break;
            case StorageItemRemovedEvent e: ApplyStorageRemoved(account, e, change); break;
            case StorageClosedEvent: ApplyStorageClosed(account, change); break;
            default: return false;
        }
        return true;
    }

    /// <summary>0x00C4: a shop NPC asks Buy / Sell. It replaces the dialog that led to it.</summary>
    private void ApplyShopPrompt(string account, ShopDealTypePromptEvent e, NpcChange change)
    {
        var st = State(account);
        string title = TitleOf(account, e.NpcId, st.Title);
        st.EndDialog();
        st.EndShop();
        st.ShopNpcId = e.NpcId;
        st.ShopTitle = title;
        st.Shop = ShopStage.Prompt;
        change.ShopPromptDirty = true;
    }

    /// <summary>0x00C6, after a Buy choice or straight from a script's callshop (no 0x00C4: the shop id stays 0).</summary>
    private void ApplyShopBuyList(string account, ShopBuyListEvent e, NpcChange change)
    {
        var st = BeginList(account, ShopStage.Buy);
        st.BuyList = [.. e.Items.Take(HybridNpcProtocol.MaxShopEntries)
            .Select(i => new NpcShopBuyEntry(i.ItemId, i.ItemType, i.Price, i.DiscountPrice, itemMap.ResolveName((int)i.ItemId, data)))];
        change.ShopBuyDirty = true;
    }

    /// <summary>0x00C7: what rAthena buys, by bag index; names and counts come from the bag.</summary>
    private void ApplyShopSellList(string account, ShopSellListEvent e, NpcChange change)
    {
        var st = BeginList(account, ShopStage.Sell);
        var bag = inventory.GetBagSlotsSnapshot(account).ToDictionary(b => b.Index);
        st.SellList = [.. e.Items.Where(i => bag.ContainsKey(i.Index)).Take(HybridNpcProtocol.MaxShopEntries).Select(i => SellEntry(i, bag[i.Index]))];
        change.ShopSellDirty = true;
    }

    private NpcShopSellEntry SellEntry(RathenaShopSellEntry offer, HybridInventory.BagSlotSnapshot slot) =>
        new(offer.Index, slot.ItemId, (ushort)Math.Clamp(slot.Count, 0, ushort.MaxValue), offer.Price, offer.OverchargePrice,
            itemMap.ResolveName((int)slot.ItemId, data));

    private NpcState BeginList(string account, ShopStage stage)
    {
        var st = State(account);
        if (st.Shop == ShopStage.None)
        {
            st.ShopNpcId = 0; // callshop: no 0x00C4 came first
            st.ShopTitle = st.Title;
        }
        st.EndDialog();
        st.Shop = stage;
        return st;
    }

    /// <summary>0x00CA / 0x00CB: rAthena clears the shop either way (clif_parse_NpcBuyListSend: npc_shopid = 0), so it closes.</summary>
    private void ApplyShopResult(string account, bool isSell, byte result, NpcChange change)
    {
        State(account).EndShop();
        change.ShopResult = (isSell, result);
    }

    private void StageStorage(string account, ushort index, uint itemId, byte type, int count, byte refine)
    {
        var st = State(account);
        (st.StorageStaging ??= [])[index] = new StorageSlot { Index = index, ItemId = itemId, Type = type, Count = count, Refine = refine };
    }

    /// <summary>0x0B0B invType 2: the storage list is complete; storage_storageopen sends 0x00F2 next.</summary>
    private void ApplyStorageEnd(string account, NpcChange change)
    {
        var st = State(account);
        st.Storage = st.StorageStaging ?? [];
        st.StorageStaging = null;
        st.StorageOpen = true;
        change.StorageDirty = true;
    }

    private void ApplyStorageCount(string account, StorageCountEvent e, NpcChange change)
    {
        var st = State(account);
        (st.Used, st.Max) = (e.Used, e.Max);
        change.StorageDirty |= st.StorageOpen;
    }

    /// <summary>0x0A0A: <see cref="StorageItemAddedEvent.Amount"/> more at that index (a new slot or a stack).</summary>
    private void ApplyStorageAdded(string account, StorageItemAddedEvent e, NpcChange change)
    {
        var st = State(account);
        if (!st.StorageOpen || e.Amount <= 0) return;
        if (st.Storage.TryGetValue(e.Index, out var slot) && slot.ItemId == e.ItemId) slot.Count += e.Amount;
        else st.Storage[e.Index] = new StorageSlot { Index = e.Index, ItemId = e.ItemId, Type = e.ItemType, Count = e.Amount, Refine = e.Refine };
        change.StorageDirty = true;
    }

    /// <summary>0x00F6: that many fewer; amount 0 is a refused deposit and changes nothing (storage.cpp storage_storageadd).</summary>
    private void ApplyStorageRemoved(string account, StorageItemRemovedEvent e, NpcChange change)
    {
        var st = State(account);
        if (!st.StorageOpen || e.Amount == 0 || !st.Storage.TryGetValue(e.Index, out var slot)) return;
        slot.Count -= (int)Math.Min(e.Amount, int.MaxValue);
        if (slot.Count <= 0) st.Storage.Remove(e.Index);
        change.StorageDirty = true;
    }

    private void ApplyStorageClosed(string account, NpcChange change)
    {
        var st = State(account);
        if (!st.StorageOpen) return;
        st.EndStorage();
        change.StorageDirty = false;
        change.CloseAll = true;
    }

    /// <summary>What the tick changed, to the client: the close first, then each window that changed.</summary>
    public async Task PublishAsync(GameSession s, NpcChange change)
    {
        if (s.Account is not { } account || !s.ReceivesMessages) return;
        var st = State(account);
        if (change.CloseAll)
        {
            await Send(s, HybridNpcProtocol.EncodeCloseAll());
            // The close takes every window down on the client: the ones still open here (the Kafra dialog that waits
            // for its close after the storage shut) are drawn again, or the player could not answer them.
            change.DialogDirty = change.ShopPromptDirty = change.ShopBuyDirty = change.ShopSellDirty = change.StorageDirty = true;
        }
        if (change.DialogDirty && st.DialogOpen)
            await Send(s, HybridNpcProtocol.EncodeDialogState(st.ActiveNpcId, st.Title,
                HybridNpcProtocol.ConvertRo1ColorTags(string.Join("\n", st.Lines)), st.Mode, st.Menu));
        if (change.ShopPromptDirty && st.Shop == ShopStage.Prompt) await Send(s, HybridNpcProtocol.EncodeShopPrompt(st.ShopNpcId, st.ShopTitle));
        long zeny = inventory.GetZeny(account);
        if (change.ShopBuyDirty && st.Shop == ShopStage.Buy)
            await Send(s, HybridNpcProtocol.EncodeShopBuyList(st.ShopNpcId, st.ShopTitle, zeny, st.BuyList));
        if (change.ShopSellDirty && st.Shop == ShopStage.Sell)
            await Send(s, HybridNpcProtocol.EncodeShopSellList(st.ShopNpcId, st.ShopTitle, zeny, st.SellList));
        if (change.ShopResult is { } r) await Send(s, HybridNpcProtocol.EncodeShopResult(r.IsSell, r.Result, ResultText(r.IsSell, r.Result)));
        if (change.StorageDirty && st.StorageOpen) await Send(s, StorageState(account, st));
    }

    private static Task Send(GameSession s, byte[] body) => s.SendGameRawAsync(HybridNpcProtocol.DownMsgId, body);

    private byte[] StorageState(string account, NpcState st)
    {
        var stored = st.Storage.Values.OrderBy(i => i.Index)
            .Select(i => new NpcStorageEntry(i.Index, i.ItemId, i.Type, i.Count, i.Refine, itemMap.ResolveName((int)i.ItemId, data))).ToList();
        var bag = inventory.GetBagSlotsSnapshot(account)
            .Select(b => new NpcBagDepositEntry(b.Index, b.ItemId, b.Type, b.Count, b.Refine, b.Equipped, itemMap.ResolveName((int)b.ItemId, data))).ToList();
        return HybridNpcProtocol.EncodeStorageState(st.Used, st.Max, stored, bag);
    }

    /// <summary>The text of a shop result (clif.hpp e_purchase_result; 0x00CB: 0 ok, 1 failed). (inferred: the RO1 client draws
    /// its own msgstringtable lines; English, like the rAthena scripts)</summary>
    private static string ResultText(bool isSell, byte result) => (isSell, result) switch
    {
        (_, 0) => "The deal has successfully completed.",
        (true, _) => "The deal has failed.",
        (false, ShopBuyResultEvent.FailMoney) => "You do not have enough zeny.",
        (false, ShopBuyResultEvent.FailWeight) => "You are over your Weight Limit.",
        (false, ShopBuyResultEvent.FailCount) => "You cannot carry more items.",
        _ => "The deal has failed.",
    };

    public void Map(MessageRoutes routes)
    {
        routes.AdmitRole(id => id == HybridNpcProtocol.UpMsgId);
        routes.Map(HybridNpcProtocol.UpMsgId, "hybrid-npc", HandleClientMessageAsync);
    }

    /// <summary>
    /// 77021 from <c>Ro1NpcUi</c>: each answer must fit the window rAthena has open (the same npc, mode and menu), else it
    /// is dropped, as rAthena would drop or punish it (a bad menu choice gets the player kicked: clif_parse_NpcSelectMenu).
    /// </summary>
    private async Task HandleClientMessageAsync(GameSession session, uint msgId, ReadOnlyMemory<byte> body)
    {
        if (!link.Enabled || session.Account is not { } account || session.Role == null || session.Dead || session.SceneLoading
            || link.Player(account) is not { } player || !HybridNpcProtocol.TryDecodeUp(body.ToArray(), out var msg) || msg == null) return;
        var change = new NpcChange();
        bool ok = msg.Kind switch
        {
            <= HybridNpcProtocol.UpDialogInputStr => AnswerDialog(State(account), player, msg, change),
            <= HybridNpcProtocol.UpShopSell => AnswerShop(State(account), player, msg, change),
            _ => AnswerStorage(account, State(account), player, msg, change),
        };
        if (!ok) LogRefusedAnswer(log, session.Role.Name, msg.Kind, msg.NpcId);
        if (change.Any) await PublishAsync(session, change);
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Hybrid: {Name} sent an NPC answer {Kind} for {NpcId} that fits no open window")]
    private static partial void LogRefusedAnswer(ILogger log, string name, byte kind, uint npcId);
}
