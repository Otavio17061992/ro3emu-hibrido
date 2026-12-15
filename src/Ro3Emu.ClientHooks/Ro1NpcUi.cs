using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;

namespace Ro3Emu.ClientHooks
{
    /// <summary>
    /// The RO1 NPC windows of the hybrid server: the rAthena script dialog (text, next, close, menu, number and text
    /// input), the NPC shop (buy/sell prompt, buy and sell lists) and the Kafra storage. The server sends each window's
    /// whole state on game message 77020 (HybridNpcProtocol down frames) and gets the answers on 77021; this class only
    /// draws what it was sent and sends what the player picked. The server checks every answer against the open window.
    /// State lives here, drawing in Ro1NpcUi.Draw, the Unity host (click blocker, keyboard) in Ro1NpcUi.Host.
    /// </summary>
    internal static partial class Ro1NpcUi
    {
        private const int MaxPerFrame = 20;
        /// <summary>An answer waits this long for the server's next state before the buttons come back (inferred).</summary>
        private const float BusySeconds = 3f;
        private const float ToastSeconds = 4f;
        /// <summary>rAthena MAX_AMOUNT: the most of one item a deal may move.</summary>
        private const int MaxAmount = 30000;

        private static readonly ConcurrentQueue<byte[]> Inbound = new ConcurrentQueue<byte[]>();
        private static readonly Dictionary<int, int> BuyQty = new Dictionary<int, int>();
        private static readonly Dictionary<int, int> SellQty = new Dictionary<int, int>();

        private static NpcDownMessage _dialog, _shop, _storage;
        private static string _input = "";
        private static float _busyUntil;
        private static string _toast;
        private static float _toastUntil;

        private static bool Busy => Time.unscaledTime < _busyUntil;
        private static bool AnyOpen => _dialog != null || _shop != null || _storage != null;
        private static bool Typing => _dialog != null && (_dialog.DialogMode == HybridNpcProtocol.DialogModeInputInt
            || _dialog.DialogMode == HybridNpcProtocol.DialogModeInputStr);

        /// <summary>A 77020 frame, from the network thread.</summary>
        public static void OnServerMessage(byte[] data) => Inbound.Enqueue(data);

        /// <summary>From ServerImAdapter's per-frame pump (main thread).</summary>
        public static void Pump()
        {
            int n = 0;
            while (n++ < MaxPerFrame && Inbound.TryDequeue(out var data))
            {
                if (HybridNpcProtocol.TryDecodeDown(data, out var msg) && msg != null) Apply(msg);
                else Debug.LogWarning("[Ro3Emu.Ro1Npc] bad 77020 frame (" + (data?.Length ?? 0) + " bytes)");
            }
            if (AnyOpen || _toast != null) EnsureHost();
        }

        /// <summary>Logout, server change or disconnect: no window survives its server.</summary>
        public static void ResetSession()
        {
            while (Inbound.TryDequeue(out _)) { }
            CloseLocal();
            _toast = null;
            HideHost();
        }

        private static void Apply(NpcDownMessage msg)
        {
            switch (msg.Kind)
            {
                case HybridNpcProtocol.DownCloseAll:
                    CloseLocal();
                    break;
                case HybridNpcProtocol.DownDialogState:
                    if (_dialog == null || _dialog.NpcId != msg.NpcId || _dialog.DialogMode != msg.DialogMode) _input = "";
                    _dialog = msg;
                    _busyUntil = 0;
                    _scrollToEnd = true;
                    break;
                case HybridNpcProtocol.DownShopPrompt:
                case HybridNpcProtocol.DownShopBuyList:
                case HybridNpcProtocol.DownShopSellList:
                    if (_shop == null || _shop.Kind != msg.Kind) { BuyQty.Clear(); SellQty.Clear(); }
                    _shop = msg;
                    _busyUntil = 0;
                    break;
                case HybridNpcProtocol.DownShopResult:
                    _shop = null; // 0x00CA / 0x00CB end the deal either way (clif_npc_buy_result / clif_npc_sell_result)
                    _busyUntil = 0;
                    Toast(msg.StatusMessage);
                    break;
                case HybridNpcProtocol.DownStorageState:
                    _storage = msg;
                    break;
            }
        }

        private static void CloseLocal()
        {
            _dialog = _shop = _storage = null;
            BuyQty.Clear();
            SellQty.Clear();
            _input = "";
            _busyUntil = 0;
        }

        private static void Toast(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            _toast = text;
            _toastUntil = Time.unscaledTime + ToastSeconds;
        }

        private static void Send(byte[] payload, bool waits = true)
        {
            ServerImAdapter.SendHybridNpc(payload);
            if (waits) _busyUntil = Time.unscaledTime + BusySeconds;
        }

        // ---- Answers ----

        private static void DialogNext() => Send(HybridNpcProtocol.EncodeDialogNext(_dialog.NpcId));

        private static void DialogClose() => Send(HybridNpcProtocol.EncodeDialogClose(_dialog.NpcId));

        private static void DialogMenu(byte index) => Send(HybridNpcProtocol.EncodeDialogMenu(_dialog.NpcId, index));

        private static void SubmitInput()
        {
            if (_dialog.DialogMode == HybridNpcProtocol.DialogModeInputStr)
            {
                Send(HybridNpcProtocol.EncodeDialogInputStr(_dialog.NpcId, _input ?? ""));
                return;
            }
            // script.cpp buildin_input clamps an out-of-range number itself; an unparsable one is sent as 0 (inferred).
            if (!int.TryParse((_input ?? "").Trim(), out int value)) value = 0;
            Send(HybridNpcProtocol.EncodeDialogInputInt(_dialog.NpcId, value));
        }

        /// <summary>Escape: the exact rAthena cancel of the topmost window (storage, then shop, then dialog).</summary>
        private static void Cancel()
        {
            if (_storage != null) { Send(HybridNpcProtocol.EncodeStorageClose(), false); return; }
            if (_shop != null) { ShopCancel(); return; }
            if (_dialog == null || Busy) return;
            // Next / None: rAthena has no cancel while the script waits for next (clif_parse_NpcCloseClicked ends the
            // script with a console error), so the page stays.
            switch (_dialog.DialogMode)
            {
                case HybridNpcProtocol.DialogModeMenu: DialogMenu(HybridNpcProtocol.MenuCancelChoice); break;
                case HybridNpcProtocol.DialogModeClose:
                case HybridNpcProtocol.DialogModeInputInt:
                case HybridNpcProtocol.DialogModeInputStr: DialogClose(); break;
            }
        }

        /// <summary>Enter / Space: the default button of the dialog.</summary>
        private static void Confirm(bool enter)
        {
            if (_dialog == null || Busy || _shop != null || _storage != null) return;
            switch (_dialog.DialogMode)
            {
                case HybridNpcProtocol.DialogModeNext: DialogNext(); break;
                case HybridNpcProtocol.DialogModeClose: DialogClose(); break;
                case HybridNpcProtocol.DialogModeInputInt:
                case HybridNpcProtocol.DialogModeInputStr: if (enter) SubmitInput(); break;
            }
        }

        private static void ShopCancel() => Send(HybridNpcProtocol.EncodeShopSelectMode(_shop.NpcId, HybridNpcProtocol.ShopCancelMode), false);

        private static void ShopBuy()
        {
            var orders = new List<NpcShopBuyOrder>();
            for (int i = 0; i < _shop.BuyItems.Count; i++)
                if (BuyQty.TryGetValue(i, out int q) && q > 0) orders.Add(new NpcShopBuyOrder(_shop.BuyItems[i].ItemId, (ushort)q));
            if (orders.Count > 0) Send(HybridNpcProtocol.EncodeShopBuy(orders));
        }

        private static void ShopSell()
        {
            var orders = new List<NpcShopSellOrder>();
            for (int i = 0; i < _shop.SellItems.Count; i++)
                if (SellQty.TryGetValue(i, out int q) && q > 0) orders.Add(new NpcShopSellOrder(_shop.SellItems[i].InvIndex, (ushort)q));
            if (orders.Count > 0) Send(HybridNpcProtocol.EncodeShopSell(orders));
        }

        private static long BuyTotal()
        {
            long total = 0;
            for (int i = 0; i < _shop.BuyItems.Count; i++)
                if (BuyQty.TryGetValue(i, out int q)) total += (long)q * _shop.BuyItems[i].DiscountPrice;
            return total;
        }

        private static long SellTotal()
        {
            long total = 0;
            for (int i = 0; i < _shop.SellItems.Count; i++)
                if (SellQty.TryGetValue(i, out int q)) total += (long)q * _shop.SellItems[i].OverchargePrice;
            return total;
        }
    }
}
