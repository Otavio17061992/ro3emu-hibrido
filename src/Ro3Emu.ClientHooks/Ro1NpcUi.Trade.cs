using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>The shop (deal prompt, buy list, sell list) and Kafra storage windows.</summary>
    internal static partial class Ro1NpcUi
    {
        private const float QtyW = 110, PriceW = 90;

        // ---- Shop ----

        private static void DrawShop(float vw)
        {
            switch (_shop.Kind)
            {
                case HybridNpcProtocol.DownShopPrompt: DrawShopPrompt(vw); break;
                case HybridNpcProtocol.DownShopBuyList: DrawShopList(vw, true); break;
                case HybridNpcProtocol.DownShopSellList: DrawShopList(vw, false); break;
            }
        }

        /// <summary>clif_npcbuysell (0x00C4): Buy / Sell / Cancel; 0x00C5 type 0 buys, 1 sells.</summary>
        private static void DrawShopPrompt(float vw)
        {
            var inner = Frame(new Rect(vw - 300 - 40, 140, 300, TitleH + 2 * Pad + Row), _shop.Title);
            bool enabled = GUI.enabled;
            GUI.enabled = !Busy;
            float w = (inner.width - 2 * Pad) / 3;
            if (GUI.Button(new Rect(inner.x, inner.y, w, Row - 4), "Buy")) Send(HybridNpcProtocol.EncodeShopSelectMode(_shop.NpcId, 0));
            if (GUI.Button(new Rect(inner.x + w + Pad, inner.y, w, Row - 4), "Sell")) Send(HybridNpcProtocol.EncodeShopSelectMode(_shop.NpcId, 1));
            GUI.enabled = enabled;
            if (GUI.Button(new Rect(inner.x + 2 * (w + Pad), inner.y, w, Row - 4), "Cancel")) ShopCancel();
        }

        private static void DrawShopList(float vw, bool buy)
        {
            var inner = Frame(new Rect(vw - ShopW - 40, 120, ShopW, ShopH), (_shop.Title ?? "Shop") + (buy ? " - Buy" : " - Sell"));
            int count = buy ? _shop.BuyItems.Count : _shop.SellItems.Count;
            float listH = inner.height - 3 * Row;
            _shopScroll = GUI.BeginScrollView(new Rect(inner.x, inner.y, inner.width, listH), _shopScroll, new Rect(0, 0, inner.width - 20, count * Row));
            for (int i = 0; i < count; i++) DrawShopRow(new Rect(0, i * Row, inner.width - 20, Row - 2), buy, i);
            GUI.EndScrollView();
            long total = buy ? BuyTotal() : SellTotal();
            float y = inner.y + listH + 4;
            GUI.Label(new Rect(inner.x, y, inner.width, Row), "Zeny: " + _shop.Zeny.ToString("N0"), _label);
            GUI.Label(new Rect(inner.x, y, inner.width, Row), "Total: " + total.ToString("N0") + " z", _right);
            y += Row + 4;
            bool enabled = GUI.enabled;
            GUI.enabled = !Busy && total > 0 && (!buy || total <= _shop.Zeny);
            if (GUI.Button(new Rect(inner.x + inner.width - 186, y, 90, Row - 4), buy ? "Buy" : "Sell")) { if (buy) ShopBuy(); else ShopSell(); }
            GUI.enabled = enabled;
            if (GUI.Button(new Rect(inner.x + inner.width - 90, y, 90, Row - 4), "Close")) ShopCancel();
        }

        private static void DrawShopRow(Rect r, bool buy, int i)
        {
            string name;
            uint price;
            int max;
            if (buy) { var e = _shop.BuyItems[i]; name = e.Name; price = e.DiscountPrice; max = MaxAmount; }
            else { var e = _shop.SellItems[i]; name = e.Name; price = e.OverchargePrice; max = e.MaxCount; }
            var qty = buy ? BuyQty : SellQty;
            float nameW = r.width - PriceW - QtyW - 8;
            GUI.Label(new Rect(r.x, r.y, nameW, r.height), Display(name, buy ? _shop.BuyItems[i].ItemId : _shop.SellItems[i].ItemId)
                + (buy ? "" : " x" + max), _label);
            GUI.Label(new Rect(r.x + nameW, r.y, PriceW, r.height), price.ToString("N0") + " z", _right);
            Stepper(new Rect(r.x + r.width - QtyW, r.y + 1, QtyW, r.height - 2), qty, i, max);
        }

        /// <summary>[-] n [+]; Shift steps by 10.</summary>
        private static void Stepper(Rect r, Dictionary<int, int> qty, int key, int max)
        {
            qty.TryGetValue(key, out int n);
            int step = Event.current.shift ? 10 : 1;
            if (GUI.Button(new Rect(r.x, r.y, 26, r.height), "-")) n = Math.Max(0, n - step);
            GUI.Label(new Rect(r.x + 28, r.y, r.width - 56, r.height), n.ToString(), _center);
            if (GUI.Button(new Rect(r.x + r.width - 26, r.y, 26, r.height), "+")) n = Math.Min(max, n + step);
            if (n > 0) qty[key] = n;
            else qty.Remove(key);
        }

        // ---- Storage ----

        /// <summary>Kafra storage: stored items (withdraw, 0x0365) beside the bag (deposit, 0x0364); Close sends 0x0193.</summary>
        private static void DrawStorage(float vw)
        {
            var inner = Frame(new Rect(Math.Max(20, vw / 2 - StorageW - 20), 100, StorageW, StorageH),
                "Storage (" + _storage.UsedSlots + " / " + _storage.MaxSlots + ")");
            float half = (inner.width - Pad) / 2, listH = inner.height - 2 * Row;
            GUI.Label(new Rect(inner.x, inner.y, half, Row), "<b>Storage</b>", _label);
            GUI.Label(new Rect(inner.x + half + Pad, inner.y, half, Row), "<b>Inventory</b>", _label);
            var stored = _storage.StorageItems;
            _storeScroll = GUI.BeginScrollView(new Rect(inner.x, inner.y + Row, half, listH), _storeScroll, new Rect(0, 0, half - 20, stored.Count * Row));
            for (int i = 0; i < stored.Count; i++)
                StorageRow(new Rect(0, i * Row, half - 20, Row - 2), stored[i].Name, stored[i].ItemId, stored[i].Refine, stored[i].Count, false,
                    amount => Send(HybridNpcProtocol.EncodeStorageWithdraw(stored[i].StoreIndex, amount), false));
            GUI.EndScrollView();
            var bag = _storage.BagItems;
            _bagScroll = GUI.BeginScrollView(new Rect(inner.x + half + Pad, inner.y + Row, half, listH), _bagScroll, new Rect(0, 0, half - 20, bag.Count * Row));
            for (int i = 0; i < bag.Count; i++)
                StorageRow(new Rect(0, i * Row, half - 20, Row - 2), bag[i].Name, bag[i].ItemId, bag[i].Refine, bag[i].Count, bag[i].Equipped,
                    amount => Send(HybridNpcProtocol.EncodeStorageDeposit(bag[i].InvIndex, amount), false));
            GUI.EndScrollView();
            if (GUI.Button(new Rect(inner.x + inner.width - 90, inner.y + inner.height - Row + 4, 90, Row - 4), "Close"))
                Send(HybridNpcProtocol.EncodeStorageClose(), false);
        }

        /// <summary>A row with "1" and "All" (all of a stack); an equipped bag item cannot be stored (pc_isequipped).</summary>
        private static void StorageRow(Rect r, string name, uint itemId, byte refine, int count, bool equipped, Action<int> move)
        {
            string text = (refine > 0 ? "+" + refine + " " : "") + Display(name, itemId) + (count > 1 ? " x" + count : "") + (equipped ? " (E)" : "");
            GUI.Label(new Rect(r.x, r.y, r.width - 84, r.height), text, _label);
            bool enabled = GUI.enabled;
            GUI.enabled = !equipped && count > 0;
            if (GUI.Button(new Rect(r.x + r.width - 82, r.y + 1, 38, r.height - 2), "1")) move(1);
            if (count > 1 && GUI.Button(new Rect(r.x + r.width - 42, r.y + 1, 42, r.height - 2), "All")) move(count);
            GUI.enabled = enabled;
        }

        private static string Display(string name, uint itemId) => string.IsNullOrEmpty(name) ? "Item " + itemId : name;
    }
}
