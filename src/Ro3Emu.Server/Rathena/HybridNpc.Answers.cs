using Ro3Emu.ClientHooks;

namespace Ro3Emu.Server.Rathena;

/// <summary>The client's answers (77021) checked against the window rAthena has open, then sent to rAthena.</summary>
public sealed partial class HybridNpc
{
    private static bool AnswerDialog(NpcState st, RathenaPlayer player, NpcUpMessage msg, NpcChange change)
    {
        if (!st.DialogOpen || msg.NpcId != st.ActiveNpcId) return false;
        switch (msg.Kind)
        {
            case HybridNpcProtocol.UpDialogNext when st.Mode == HybridNpcProtocol.DialogModeNext:
                player.NpcNext(msg.NpcId);
                break;
            case HybridNpcProtocol.UpDialogClose:
                return CloseDialog(st, player, msg.NpcId, change);
            case HybridNpcProtocol.UpDialogMenu when st.Mode == HybridNpcProtocol.DialogModeMenu:
                if (msg.Choice == HybridNpcProtocol.MenuCancelChoice) return CloseDialog(st, player, msg.NpcId, change);
                if (!st.Menu.Any(o => o.Index == msg.Choice)) return false; // anything else gets the player kicked
                player.NpcSelectMenu(msg.NpcId, msg.Choice);
                break;
            case HybridNpcProtocol.UpDialogInputInt when st.Mode == HybridNpcProtocol.DialogModeInputInt:
                player.NpcInputInt(msg.NpcId, msg.IntValue);
                break;
            case HybridNpcProtocol.UpDialogInputStr when st.Mode == HybridNpcProtocol.DialogModeInputStr:
                player.NpcInputStr(msg.NpcId, msg.TextValue);
                break;
            default:
                return false;
        }
        st.ClearOnNextSay = true; // the RO1 client clears the page on the next mes after an answer (clif.cpp clif_scriptnext)
        st.Mode = HybridNpcProtocol.DialogModeNone;
        st.Menu = [];
        return true;
    }

    /// <summary>
    /// Leaves a dialog so rAthena's <c>sd->npc_id</c> clears (an open one blocks every other NPC): a menu with its cancel
    /// choice 255, a close or an input with CZ_CLOSE_DIALOG 0x0146 (npc_scriptcont closing ends them). A Next page has no
    /// cancel: 0x0146 would run the script on (state STOP), and the RO1 window has only Next.
    /// </summary>
    private static bool CloseDialog(NpcState st, RathenaPlayer player, uint npcId, NpcChange change)
    {
        switch (st.Mode)
        {
            case HybridNpcProtocol.DialogModeMenu: player.NpcSelectMenu(npcId, RathenaPlayer.MenuCancel); break;
            case HybridNpcProtocol.DialogModeClose or HybridNpcProtocol.DialogModeInputInt or HybridNpcProtocol.DialogModeInputStr:
                player.NpcClose(npcId);
                break;
            default: return false;
        }
        st.EndDialog();
        change.CloseAll = true;
        return true;
    }

    private static bool AnswerShop(NpcState st, RathenaPlayer player, NpcUpMessage msg, NpcChange change)
    {
        switch (msg.Kind)
        {
            case HybridNpcProtocol.UpShopSelectMode when msg.Mode == HybridNpcProtocol.ShopCancelMode:
                if (st.Shop == ShopStage.None || msg.NpcId != st.ShopNpcId) return false;
                st.EndShop(); // rAthena needs nothing: the next shop overwrites npc_shopid
                change.CloseAll = true;
                return true;
            case HybridNpcProtocol.UpShopSelectMode when msg.Mode <= 1 && st.Shop == ShopStage.Prompt && msg.NpcId == st.ShopNpcId:
                player.ShopSelectDeal(msg.NpcId, msg.Mode);
                return true;
            case HybridNpcProtocol.UpShopBuy when st.Shop == ShopStage.Buy && msg.BuyOrders.Count > 0
                && msg.BuyOrders.All(o => o.Amount > 0 && st.BuyList.Exists(i => i.ItemId == o.ItemId)):
                player.ShopBuy([.. msg.BuyOrders.Select(o => (o.ItemId, o.Amount))]);
                return true;
            case HybridNpcProtocol.UpShopSell when st.Shop == ShopStage.Sell && msg.SellOrders.Count > 0
                && msg.SellOrders.All(o => o.Amount > 0 && st.SellList.Exists(i => i.InvIndex == o.InvIndex && o.Amount <= i.MaxCount)):
                player.ShopSell([.. msg.SellOrders.Select(o => (o.InvIndex, o.Amount))]);
                return true;
            default:
                return false;
        }
    }

    private bool AnswerStorage(string account, NpcState st, RathenaPlayer player, NpcUpMessage msg, NpcChange change)
    {
        if (!st.StorageOpen) return false;
        switch (msg.Kind)
        {
            case HybridNpcProtocol.UpStorageDeposit when msg.Amount > 0 && inventory.GetBagSlotsSnapshot(account)
                .Any(b => b.Index == msg.SlotIndex && !b.Equipped && b.Count >= msg.Amount):
                player.StorageDeposit(msg.SlotIndex, msg.Amount);
                return true;
            case HybridNpcProtocol.UpStorageWithdraw when msg.Amount > 0 && st.Storage.TryGetValue(msg.SlotIndex, out var slot)
                && slot.Count >= msg.Amount:
                player.StorageWithdraw(msg.SlotIndex, msg.Amount);
                return true;
            case HybridNpcProtocol.UpStorageClose:
                player.StorageClose();
                st.EndStorage();
                change.CloseAll = true;
                return true;
            default:
                return false;
        }
    }
}
