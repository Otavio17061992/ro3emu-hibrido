#nullable enable
using System;
using System.Collections.Generic;
using System.Text;

namespace Ro3Emu.ClientHooks
{
    public sealed class NpcMenuOption
    {
        public NpcMenuOption(byte index, string label)
        {
            Index = index;
            Label = label ?? "";
        }

        public byte Index { get; }
        public string Label { get; }
    }

    public sealed class NpcShopBuyEntry
    {
        public NpcShopBuyEntry(uint itemId, byte itemType, uint price, uint discountPrice, string name)
        {
            ItemId = itemId;
            ItemType = itemType;
            Price = price;
            DiscountPrice = discountPrice;
            Name = name ?? "";
        }

        public uint ItemId { get; }
        public byte ItemType { get; }
        public uint Price { get; }
        public uint DiscountPrice { get; }
        public string Name { get; }
    }

    public sealed class NpcShopSellEntry
    {
        public NpcShopSellEntry(ushort invIndex, uint itemId, ushort maxCount, uint price, uint overchargePrice, string name)
        {
            InvIndex = invIndex;
            ItemId = itemId;
            MaxCount = maxCount;
            Price = price;
            OverchargePrice = overchargePrice;
            Name = name ?? "";
        }

        public ushort InvIndex { get; }
        public uint ItemId { get; }
        public ushort MaxCount { get; }
        public uint Price { get; }
        public uint OverchargePrice { get; }
        public string Name { get; }
    }

    public sealed class NpcStorageEntry
    {
        public NpcStorageEntry(ushort storeIndex, uint itemId, byte itemType, int count, byte refine, string name)
        {
            StoreIndex = storeIndex;
            ItemId = itemId;
            ItemType = itemType;
            Count = count;
            Refine = refine;
            Name = name ?? "";
        }

        public ushort StoreIndex { get; }
        public uint ItemId { get; }
        public byte ItemType { get; }
        public int Count { get; }
        public byte Refine { get; }
        public string Name { get; }
    }

    public sealed class NpcBagDepositEntry
    {
        public NpcBagDepositEntry(ushort invIndex, uint itemId, byte itemType, int count, byte refine, bool equipped, string name)
        {
            InvIndex = invIndex;
            ItemId = itemId;
            ItemType = itemType;
            Count = count;
            Refine = refine;
            Equipped = equipped;
            Name = name ?? "";
        }

        public ushort InvIndex { get; }
        public uint ItemId { get; }
        public byte ItemType { get; }
        public int Count { get; }
        public byte Refine { get; }
        public bool Equipped { get; }
        public string Name { get; }
    }

    public sealed class NpcShopBuyOrder
    {
        public NpcShopBuyOrder(uint itemId, ushort amount)
        {
            ItemId = itemId;
            Amount = amount;
        }

        public uint ItemId { get; }
        public ushort Amount { get; }
    }

    public sealed class NpcShopSellOrder
    {
        public NpcShopSellOrder(ushort invIndex, ushort amount)
        {
            InvIndex = invIndex;
            Amount = amount;
        }

        public ushort InvIndex { get; }
        public ushort Amount { get; }
    }

    public sealed class NpcDownMessage
    {
        public NpcDownMessage(
            byte kind,
            uint npcId = 0,
            string? title = null,
            string? bodyRichText = null,
            byte dialogMode = 0,
            IReadOnlyList<NpcMenuOption>? menuOptions = null,
            long zeny = 0,
            IReadOnlyList<NpcShopBuyEntry>? buyItems = null,
            IReadOnlyList<NpcShopSellEntry>? sellItems = null,
            bool isSell = false,
            byte resultCode = 0,
            string? statusMessage = null,
            ushort usedSlots = 0,
            ushort maxSlots = 0,
            IReadOnlyList<NpcStorageEntry>? storageItems = null,
            IReadOnlyList<NpcBagDepositEntry>? bagItems = null)
        {
            Kind = kind;
            NpcId = npcId;
            Title = title ?? "";
            BodyRichText = bodyRichText ?? "";
            DialogMode = dialogMode;
            MenuOptions = menuOptions ?? Array.Empty<NpcMenuOption>();
            Zeny = zeny;
            BuyItems = buyItems ?? Array.Empty<NpcShopBuyEntry>();
            SellItems = sellItems ?? Array.Empty<NpcShopSellEntry>();
            IsSell = isSell;
            ResultCode = resultCode;
            StatusMessage = statusMessage ?? "";
            UsedSlots = usedSlots;
            MaxSlots = maxSlots;
            StorageItems = storageItems ?? Array.Empty<NpcStorageEntry>();
            BagItems = bagItems ?? Array.Empty<NpcBagDepositEntry>();
        }

        public byte Kind { get; }
        public uint NpcId { get; }
        public string Title { get; }
        public string BodyRichText { get; }
        public byte DialogMode { get; }
        public IReadOnlyList<NpcMenuOption> MenuOptions { get; }
        public long Zeny { get; }
        public IReadOnlyList<NpcShopBuyEntry> BuyItems { get; }
        public IReadOnlyList<NpcShopSellEntry> SellItems { get; }
        public bool IsSell { get; }
        public byte ResultCode { get; }
        public string StatusMessage { get; }
        public ushort UsedSlots { get; }
        public ushort MaxSlots { get; }
        public IReadOnlyList<NpcStorageEntry> StorageItems { get; }
        public IReadOnlyList<NpcBagDepositEntry> BagItems { get; }
    }

    public sealed class NpcUpMessage
    {
        public NpcUpMessage(
            byte kind,
            uint npcId = 0,
            byte choice = 0,
            int intValue = 0,
            string? textValue = null,
            byte mode = 0,
            IReadOnlyList<NpcShopBuyOrder>? buyOrders = null,
            IReadOnlyList<NpcShopSellOrder>? sellOrders = null,
            ushort slotIndex = 0,
            int amount = 0)
        {
            Kind = kind;
            NpcId = npcId;
            Choice = choice;
            IntValue = intValue;
            TextValue = textValue ?? "";
            Mode = mode;
            BuyOrders = buyOrders ?? Array.Empty<NpcShopBuyOrder>();
            SellOrders = sellOrders ?? Array.Empty<NpcShopSellOrder>();
            SlotIndex = slotIndex;
            Amount = amount;
        }

        public byte Kind { get; }
        public uint NpcId { get; }
        public byte Choice { get; }
        public int IntValue { get; }
        public string TextValue { get; }
        public byte Mode { get; }
        public IReadOnlyList<NpcShopBuyOrder> BuyOrders { get; }
        public IReadOnlyList<NpcShopSellOrder> SellOrders { get; }
        public ushort SlotIndex { get; }
        public int Amount { get; }
    }

    /// <summary>
    /// Shared binary wire protocol for RO1 NPC dialogues, shops, and Kafra storage over custom RO3 game messages
    /// 77020 (server to client) and 77021 (client to server). Linked into both Ro3Emu.ClientHooks (Unity Mono
    /// netstandard2.1, NoStdLib) and Ro3Emu.Server (.NET 10), so it uses no Unity, server, or System.Text.Json types.
    /// </summary>
    public static class HybridNpcProtocol
    {
        public const uint DownMsgId = 77020;
        public const uint UpMsgId = 77021;

        public const byte DownCloseAll = 0;
        public const byte DownDialogState = 1;
        public const byte DownShopPrompt = 2;
        public const byte DownShopBuyList = 3;
        public const byte DownShopSellList = 4;
        public const byte DownShopResult = 5;
        public const byte DownStorageState = 6;

        public const byte DialogModeNone = 0;
        public const byte DialogModeNext = 1;
        public const byte DialogModeClose = 2;
        public const byte DialogModeMenu = 3;
        public const byte DialogModeInputInt = 4;
        public const byte DialogModeInputStr = 5;

        public const byte UpDialogNext = 1;
        public const byte UpDialogClose = 2;
        public const byte UpDialogMenu = 3;
        public const byte UpDialogInputInt = 4;
        public const byte UpDialogInputStr = 5;
        public const byte UpShopSelectMode = 6;
        public const byte UpShopBuy = 7;
        public const byte UpShopSell = 8;
        public const byte UpStorageDeposit = 9;
        public const byte UpStorageWithdraw = 10;
        public const byte UpStorageClose = 11;

        public const int MaxStringBytes = 4096;
        public const int MaxInputStringBytes = 255;
        public const int MaxMenuOptions = 64;
        public const int MaxShopEntries = 100;
        public const int MaxStorageEntries = 1000;
        public const byte MenuCancelChoice = 255;
        public const byte ShopCancelMode = 255;

        // ---- Down encoders (77020: server -> client) ----

        public static byte[] EncodeCloseAll() => new byte[] { DownCloseAll };

        public static byte[] EncodeDialogState(uint npcId, string? title, string? bodyRichText, byte dialogMode,
            IReadOnlyList<NpcMenuOption>? menuOptions = null)
        {
            var buf = new List<byte>(128);
            buf.Add(DownDialogState);
            WriteU32(buf, npcId);
            WriteString(buf, title, MaxStringBytes);
            WriteString(buf, bodyRichText, MaxStringBytes);
            buf.Add(dialogMode);
            int count = menuOptions == null ? 0 : Math.Min(menuOptions.Count, MaxMenuOptions);
            WriteU16(buf, (ushort)count);
            for (int i = 0; i < count; i++)
            {
                var opt = menuOptions![i];
                buf.Add(opt.Index);
                WriteString(buf, opt.Label, MaxStringBytes);
            }
            return buf.ToArray();
        }

        public static byte[] EncodeShopPrompt(uint npcId, string? title)
        {
            var buf = new List<byte>(48);
            buf.Add(DownShopPrompt);
            WriteU32(buf, npcId);
            WriteString(buf, title, MaxStringBytes);
            return buf.ToArray();
        }

        public static byte[] EncodeShopBuyList(uint npcId, string? title, long zeny, IReadOnlyList<NpcShopBuyEntry>? items)
        {
            var buf = new List<byte>(128);
            buf.Add(DownShopBuyList);
            WriteU32(buf, npcId);
            WriteString(buf, title, MaxStringBytes);
            WriteI64(buf, zeny);
            int count = items == null ? 0 : Math.Min(items.Count, MaxShopEntries);
            WriteU16(buf, (ushort)count);
            for (int i = 0; i < count; i++)
            {
                var item = items![i];
                WriteU32(buf, item.ItemId);
                buf.Add(item.ItemType);
                WriteU32(buf, item.Price);
                WriteU32(buf, item.DiscountPrice);
                WriteString(buf, item.Name, MaxStringBytes);
            }
            return buf.ToArray();
        }

        public static byte[] EncodeShopSellList(uint npcId, string? title, long zeny, IReadOnlyList<NpcShopSellEntry>? items)
        {
            var buf = new List<byte>(128);
            buf.Add(DownShopSellList);
            WriteU32(buf, npcId);
            WriteString(buf, title, MaxStringBytes);
            WriteI64(buf, zeny);
            int count = items == null ? 0 : Math.Min(items.Count, MaxShopEntries);
            WriteU16(buf, (ushort)count);
            for (int i = 0; i < count; i++)
            {
                var item = items![i];
                WriteU16(buf, item.InvIndex);
                WriteU32(buf, item.ItemId);
                WriteU16(buf, item.MaxCount);
                WriteU32(buf, item.Price);
                WriteU32(buf, item.OverchargePrice);
                WriteString(buf, item.Name, MaxStringBytes);
            }
            return buf.ToArray();
        }

        public static byte[] EncodeShopResult(bool isSell, byte resultCode, string? statusMessage)
        {
            var buf = new List<byte>(48);
            buf.Add(DownShopResult);
            buf.Add((byte)(isSell ? 1 : 0));
            buf.Add(resultCode);
            WriteString(buf, statusMessage, MaxStringBytes);
            return buf.ToArray();
        }

        public static byte[] EncodeStorageState(ushort usedSlots, ushort maxSlots, IReadOnlyList<NpcStorageEntry>? storageItems,
            IReadOnlyList<NpcBagDepositEntry>? bagItems)
        {
            var buf = new List<byte>(256);
            buf.Add(DownStorageState);
            WriteU16(buf, usedSlots);
            WriteU16(buf, maxSlots);
            int storeCount = storageItems == null ? 0 : Math.Min(storageItems.Count, MaxStorageEntries);
            WriteU16(buf, (ushort)storeCount);
            for (int i = 0; i < storeCount; i++)
            {
                var item = storageItems![i];
                WriteU16(buf, item.StoreIndex);
                WriteU32(buf, item.ItemId);
                buf.Add(item.ItemType);
                WriteI32(buf, item.Count);
                buf.Add(item.Refine);
                WriteString(buf, item.Name, MaxStringBytes);
            }
            int bagCount = bagItems == null ? 0 : Math.Min(bagItems.Count, MaxStorageEntries);
            WriteU16(buf, (ushort)bagCount);
            for (int i = 0; i < bagCount; i++)
            {
                var item = bagItems![i];
                WriteU16(buf, item.InvIndex);
                WriteU32(buf, item.ItemId);
                buf.Add(item.ItemType);
                WriteI32(buf, item.Count);
                buf.Add(item.Refine);
                buf.Add((byte)(item.Equipped ? 1 : 0));
                WriteString(buf, item.Name, MaxStringBytes);
            }
            return buf.ToArray();
        }

        // ---- Up encoders (77021: client -> server) ----

        public static byte[] EncodeDialogNext(uint npcId)
        {
            var buf = new List<byte>(5);
            buf.Add(UpDialogNext);
            WriteU32(buf, npcId);
            return buf.ToArray();
        }

        public static byte[] EncodeDialogClose(uint npcId)
        {
            var buf = new List<byte>(5);
            buf.Add(UpDialogClose);
            WriteU32(buf, npcId);
            return buf.ToArray();
        }

        public static byte[] EncodeDialogMenu(uint npcId, byte choice)
        {
            var buf = new List<byte>(6);
            buf.Add(UpDialogMenu);
            WriteU32(buf, npcId);
            buf.Add(choice);
            return buf.ToArray();
        }

        public static byte[] EncodeDialogInputInt(uint npcId, int intValue)
        {
            var buf = new List<byte>(9);
            buf.Add(UpDialogInputInt);
            WriteU32(buf, npcId);
            WriteI32(buf, intValue);
            return buf.ToArray();
        }

        public static byte[] EncodeDialogInputStr(uint npcId, string? textValue)
        {
            var buf = new List<byte>(64);
            buf.Add(UpDialogInputStr);
            WriteU32(buf, npcId);
            WriteString(buf, textValue, MaxInputStringBytes);
            return buf.ToArray();
        }

        public static byte[] EncodeShopSelectMode(uint npcId, byte mode)
        {
            var buf = new List<byte>(6);
            buf.Add(UpShopSelectMode);
            WriteU32(buf, npcId);
            buf.Add(mode);
            return buf.ToArray();
        }

        public static byte[] EncodeShopBuy(IReadOnlyList<NpcShopBuyOrder>? orders)
        {
            var buf = new List<byte>(32);
            buf.Add(UpShopBuy);
            int count = orders == null ? 0 : Math.Min(orders.Count, MaxShopEntries);
            WriteU16(buf, (ushort)count);
            for (int i = 0; i < count; i++)
            {
                var order = orders![i];
                WriteU32(buf, order.ItemId);
                WriteU16(buf, order.Amount);
            }
            return buf.ToArray();
        }

        public static byte[] EncodeShopSell(IReadOnlyList<NpcShopSellOrder>? orders)
        {
            var buf = new List<byte>(32);
            buf.Add(UpShopSell);
            int count = orders == null ? 0 : Math.Min(orders.Count, MaxShopEntries);
            WriteU16(buf, (ushort)count);
            for (int i = 0; i < count; i++)
            {
                var order = orders![i];
                WriteU16(buf, order.InvIndex);
                WriteU16(buf, order.Amount);
            }
            return buf.ToArray();
        }

        public static byte[] EncodeStorageDeposit(ushort slotIndex, int amount)
        {
            var buf = new List<byte>(7);
            buf.Add(UpStorageDeposit);
            WriteU16(buf, slotIndex);
            WriteI32(buf, amount);
            return buf.ToArray();
        }

        public static byte[] EncodeStorageWithdraw(ushort slotIndex, int amount)
        {
            var buf = new List<byte>(7);
            buf.Add(UpStorageWithdraw);
            WriteU16(buf, slotIndex);
            WriteI32(buf, amount);
            return buf.ToArray();
        }

        public static byte[] EncodeStorageClose() => new byte[] { UpStorageClose };

        // ---- Decoders ----

        public static bool TryDecodeDown(byte[]? data, out NpcDownMessage? message)
        {
            message = null;
            if (data == null || data.Length < 1) return false;
            int at = 1;
            byte kind = data[0];
            bool ok = kind switch
            {
                DownCloseAll => TryDecodeCloseAll(out message),
                DownDialogState => TryDecodeDialogState(data, ref at, out message),
                DownShopPrompt => TryDecodeShopPrompt(data, ref at, out message),
                DownShopBuyList => TryDecodeShopBuyList(data, ref at, out message),
                DownShopSellList => TryDecodeShopSellList(data, ref at, out message),
                DownShopResult => TryDecodeShopResult(data, ref at, out message),
                DownStorageState => TryDecodeStorageState(data, ref at, out message),
                _ => false,
            };
            if (!ok || at != data.Length)
            {
                message = null;
                return false;
            }
            return true;
        }

        public static bool TryDecodeUp(byte[]? data, out NpcUpMessage? message)
        {
            message = null;
            if (data == null || data.Length < 1) return false;
            int at = 1;
            byte kind = data[0];
            bool ok = kind switch
            {
                UpDialogNext => TryDecodeUpNpcOnly(data, ref at, UpDialogNext, out message),
                UpDialogClose => TryDecodeUpNpcOnly(data, ref at, UpDialogClose, out message),
                UpDialogMenu => TryDecodeUpDialogMenu(data, ref at, out message),
                UpDialogInputInt => TryDecodeUpDialogInputInt(data, ref at, out message),
                UpDialogInputStr => TryDecodeUpDialogInputStr(data, ref at, out message),
                UpShopSelectMode => TryDecodeUpShopSelectMode(data, ref at, out message),
                UpShopBuy => TryDecodeUpShopBuy(data, ref at, out message),
                UpShopSell => TryDecodeUpShopSell(data, ref at, out message),
                UpStorageDeposit => TryDecodeUpStorageMove(data, ref at, UpStorageDeposit, out message),
                UpStorageWithdraw => TryDecodeUpStorageMove(data, ref at, UpStorageWithdraw, out message),
                UpStorageClose => TryDecodeUpStorageClose(out message),
                _ => false,
            };
            if (!ok || at != data.Length)
            {
                message = null;
                return false;
            }
            return true;
        }

        // ---- RO1 text & menu helpers ----

        /// <summary>
        /// Neutralizes literal angle brackets (replacing '&lt;' with '\u2039' and '&gt;' with '\u203A' so Unity IMGUI/TMP
        /// cannot parse injected rich-text tags or show raw HTML entities) and converts RO1 ^RRGGBB color codes into
        /// Unity &lt;color=#RRGGBB&gt; tags (^000000 resets, unclosed tags are closed at the end).
        /// </summary>
        public static string ConvertRo1ColorTags(string? raw)
        {
            if (raw == null || raw.Length == 0) return "";
            var sb = new StringBuilder(raw.Length + 16);
            bool open = false;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c == '<') { sb.Append('\u2039'); continue; }
                if (c == '>') { sb.Append('\u203A'); continue; }
                if (c == '^' && i + 6 < raw.Length && IsSixHexDigits(raw, i + 1))
                {
                    if (open) { sb.Append("</color>"); open = false; }
                    if (!IsAllZeroHex(raw, i + 1))
                    {
                        sb.Append("<color=#");
                        for (int k = 1; k <= 6; k++) sb.Append(ToUpperAsciiHex(raw[i + k]));
                        sb.Append('>');
                        open = true;
                    }
                    i += 6;
                    continue;
                }
                sb.Append(c);
            }
            if (open) sb.Append("</color>");
            return sb.ToString();
        }

        /// <summary>
        /// Splits an rAthena colon-delimited menu string into 1-based choices. Drops the single trailing empty segment
        /// after a final ':' and skips empty middle segments while preserving exact 1-based RO1 indices.
        /// </summary>
        public static IReadOnlyList<NpcMenuOption> ParseMenuOptions(string? rawMenu)
        {
            if (rawMenu == null || rawMenu.Length == 0) return Array.Empty<NpcMenuOption>();
            string[] parts = rawMenu.Split(':');
            int count = rawMenu[rawMenu.Length - 1] == ':' ? parts.Length - 1 : parts.Length;
            var options = new List<NpcMenuOption>();
            for (int i = 0; i < count; i++)
            {
                if (i + 1 >= MenuCancelChoice || options.Count >= MaxMenuOptions) break;
                if (parts[i].Length == 0) continue;
                options.Add(new NpcMenuOption((byte)(i + 1), parts[i]));
            }
            return options;
        }

        // ---- Down decode helpers ----

        private static bool TryDecodeCloseAll(out NpcDownMessage? message)
        {
            message = new NpcDownMessage(DownCloseAll);
            return true;
        }

        private static bool TryDecodeDialogState(byte[] data, ref int at, out NpcDownMessage? message)
        {
            message = null;
            if (!TryReadU32(data, ref at, out uint npcId)
                || !TryReadString(data, ref at, MaxStringBytes, out string title)
                || !TryReadString(data, ref at, MaxStringBytes, out string body)
                || !TryReadByte(data, ref at, out byte mode)
                || mode > DialogModeInputStr
                || !TryReadU16(data, ref at, out ushort count)
                || count > MaxMenuOptions) return false;
            var options = new List<NpcMenuOption>(count);
            for (int i = 0; i < count; i++)
            {
                if (!TryReadByte(data, ref at, out byte idx) || !TryReadString(data, ref at, MaxStringBytes, out string label))
                    return false;
                options.Add(new NpcMenuOption(idx, label));
            }
            message = new NpcDownMessage(DownDialogState, npcId: npcId, title: title, bodyRichText: body, dialogMode: mode,
                menuOptions: options);
            return true;
        }

        private static bool TryDecodeShopPrompt(byte[] data, ref int at, out NpcDownMessage? message)
        {
            message = null;
            if (!TryReadU32(data, ref at, out uint npcId) || !TryReadString(data, ref at, MaxStringBytes, out string title))
                return false;
            message = new NpcDownMessage(DownShopPrompt, npcId: npcId, title: title);
            return true;
        }

        private static bool TryDecodeShopBuyList(byte[] data, ref int at, out NpcDownMessage? message)
        {
            message = null;
            if (!TryReadU32(data, ref at, out uint npcId)
                || !TryReadString(data, ref at, MaxStringBytes, out string title)
                || !TryReadI64(data, ref at, out long zeny)
                || !TryReadU16(data, ref at, out ushort count)
                || count > MaxShopEntries) return false;
            var items = new List<NpcShopBuyEntry>(count);
            for (int i = 0; i < count; i++)
            {
                if (!TryReadU32(data, ref at, out uint itemId)
                    || !TryReadByte(data, ref at, out byte itemType)
                    || !TryReadU32(data, ref at, out uint price)
                    || !TryReadU32(data, ref at, out uint discount)
                    || !TryReadString(data, ref at, MaxStringBytes, out string name)) return false;
                items.Add(new NpcShopBuyEntry(itemId, itemType, price, discount, name));
            }
            message = new NpcDownMessage(DownShopBuyList, npcId: npcId, title: title, zeny: zeny, buyItems: items);
            return true;
        }

        private static bool TryDecodeShopSellList(byte[] data, ref int at, out NpcDownMessage? message)
        {
            message = null;
            if (!TryReadU32(data, ref at, out uint npcId)
                || !TryReadString(data, ref at, MaxStringBytes, out string title)
                || !TryReadI64(data, ref at, out long zeny)
                || !TryReadU16(data, ref at, out ushort count)
                || count > MaxShopEntries) return false;
            var items = new List<NpcShopSellEntry>(count);
            for (int i = 0; i < count; i++)
            {
                if (!TryReadU16(data, ref at, out ushort invIndex)
                    || !TryReadU32(data, ref at, out uint itemId)
                    || !TryReadU16(data, ref at, out ushort maxCount)
                    || !TryReadU32(data, ref at, out uint price)
                    || !TryReadU32(data, ref at, out uint overcharge)
                    || !TryReadString(data, ref at, MaxStringBytes, out string name)) return false;
                items.Add(new NpcShopSellEntry(invIndex, itemId, maxCount, price, overcharge, name));
            }
            message = new NpcDownMessage(DownShopSellList, npcId: npcId, title: title, zeny: zeny, sellItems: items);
            return true;
        }

        private static bool TryDecodeShopResult(byte[] data, ref int at, out NpcDownMessage? message)
        {
            message = null;
            if (!TryReadByte(data, ref at, out byte isSell)
                || isSell > 1
                || !TryReadByte(data, ref at, out byte resultCode)
                || !TryReadString(data, ref at, MaxStringBytes, out string status)) return false;
            message = new NpcDownMessage(DownShopResult, isSell: isSell == 1, resultCode: resultCode, statusMessage: status);
            return true;
        }

        private static bool TryDecodeStorageState(byte[] data, ref int at, out NpcDownMessage? message)
        {
            message = null;
            if (!TryReadU16(data, ref at, out ushort used)
                || !TryReadU16(data, ref at, out ushort max)
                || !TryReadU16(data, ref at, out ushort storeCount)
                || storeCount > MaxStorageEntries) return false;
            var storageItems = new List<NpcStorageEntry>(storeCount);
            for (int i = 0; i < storeCount; i++)
            {
                if (!TryReadU16(data, ref at, out ushort storeIndex)
                    || !TryReadU32(data, ref at, out uint itemId)
                    || !TryReadByte(data, ref at, out byte itemType)
                    || !TryReadI32(data, ref at, out int count)
                    || !TryReadByte(data, ref at, out byte refine)
                    || !TryReadString(data, ref at, MaxStringBytes, out string name)) return false;
                storageItems.Add(new NpcStorageEntry(storeIndex, itemId, itemType, count, refine, name));
            }
            if (!TryReadU16(data, ref at, out ushort bagCount) || bagCount > MaxStorageEntries) return false;
            var bagItems = new List<NpcBagDepositEntry>(bagCount);
            for (int i = 0; i < bagCount; i++)
            {
                if (!TryReadU16(data, ref at, out ushort invIndex)
                    || !TryReadU32(data, ref at, out uint itemId)
                    || !TryReadByte(data, ref at, out byte itemType)
                    || !TryReadI32(data, ref at, out int count)
                    || !TryReadByte(data, ref at, out byte refine)
                    || !TryReadByte(data, ref at, out byte equipped)
                    || equipped > 1
                    || !TryReadString(data, ref at, MaxStringBytes, out string name)) return false;
                bagItems.Add(new NpcBagDepositEntry(invIndex, itemId, itemType, count, refine, equipped == 1, name));
            }
            message = new NpcDownMessage(DownStorageState, usedSlots: used, maxSlots: max, storageItems: storageItems, bagItems: bagItems);
            return true;
        }

        // ---- Up decode helpers ----

        private static bool TryDecodeUpNpcOnly(byte[] data, ref int at, byte kind, out NpcUpMessage? message)
        {
            message = null;
            if (!TryReadU32(data, ref at, out uint npcId)) return false;
            message = new NpcUpMessage(kind, npcId: npcId);
            return true;
        }

        private static bool TryDecodeUpDialogMenu(byte[] data, ref int at, out NpcUpMessage? message)
        {
            message = null;
            if (!TryReadU32(data, ref at, out uint npcId) || !TryReadByte(data, ref at, out byte choice)) return false;
            message = new NpcUpMessage(UpDialogMenu, npcId: npcId, choice: choice);
            return true;
        }

        private static bool TryDecodeUpDialogInputInt(byte[] data, ref int at, out NpcUpMessage? message)
        {
            message = null;
            if (!TryReadU32(data, ref at, out uint npcId) || !TryReadI32(data, ref at, out int intValue)) return false;
            message = new NpcUpMessage(UpDialogInputInt, npcId: npcId, intValue: intValue);
            return true;
        }

        private static bool TryDecodeUpDialogInputStr(byte[] data, ref int at, out NpcUpMessage? message)
        {
            message = null;
            if (!TryReadU32(data, ref at, out uint npcId) || !TryReadString(data, ref at, MaxInputStringBytes, out string text))
                return false;
            message = new NpcUpMessage(UpDialogInputStr, npcId: npcId, textValue: text);
            return true;
        }

        private static bool TryDecodeUpShopSelectMode(byte[] data, ref int at, out NpcUpMessage? message)
        {
            message = null;
            if (!TryReadU32(data, ref at, out uint npcId) || !TryReadByte(data, ref at, out byte mode)) return false;
            message = new NpcUpMessage(UpShopSelectMode, npcId: npcId, mode: mode);
            return true;
        }

        private static bool TryDecodeUpShopBuy(byte[] data, ref int at, out NpcUpMessage? message)
        {
            message = null;
            if (!TryReadU16(data, ref at, out ushort count) || count > MaxShopEntries) return false;
            var orders = new List<NpcShopBuyOrder>(count);
            for (int i = 0; i < count; i++)
            {
                if (!TryReadU32(data, ref at, out uint itemId) || !TryReadU16(data, ref at, out ushort amount)) return false;
                orders.Add(new NpcShopBuyOrder(itemId, amount));
            }
            message = new NpcUpMessage(UpShopBuy, buyOrders: orders);
            return true;
        }

        private static bool TryDecodeUpShopSell(byte[] data, ref int at, out NpcUpMessage? message)
        {
            message = null;
            if (!TryReadU16(data, ref at, out ushort count) || count > MaxShopEntries) return false;
            var orders = new List<NpcShopSellOrder>(count);
            for (int i = 0; i < count; i++)
            {
                if (!TryReadU16(data, ref at, out ushort invIndex) || !TryReadU16(data, ref at, out ushort amount)) return false;
                orders.Add(new NpcShopSellOrder(invIndex, amount));
            }
            message = new NpcUpMessage(UpShopSell, sellOrders: orders);
            return true;
        }

        private static bool TryDecodeUpStorageMove(byte[] data, ref int at, byte kind, out NpcUpMessage? message)
        {
            message = null;
            if (!TryReadU16(data, ref at, out ushort slotIndex) || !TryReadI32(data, ref at, out int amount)) return false;
            message = new NpcUpMessage(kind, slotIndex: slotIndex, amount: amount);
            return true;
        }

        private static bool TryDecodeUpStorageClose(out NpcUpMessage? message)
        {
            message = new NpcUpMessage(UpStorageClose);
            return true;
        }

        // ---- Primitive LE readers/writers ----

        private static void WriteU16(List<byte> buf, ushort value)
        {
            buf.Add((byte)value);
            buf.Add((byte)(value >> 8));
        }

        private static void WriteU32(List<byte> buf, uint value)
        {
            buf.Add((byte)value);
            buf.Add((byte)(value >> 8));
            buf.Add((byte)(value >> 16));
            buf.Add((byte)(value >> 24));
        }

        private static void WriteI32(List<byte> buf, int value) => WriteU32(buf, (uint)value);

        private static void WriteI64(List<byte> buf, long value)
        {
            ulong u = (ulong)value;
            for (int i = 0; i < 8; i++) buf.Add((byte)(u >> (8 * i)));
        }

        private static void WriteString(List<byte> buf, string? value, int maxBytes)
        {
            if (value == null || value.Length == 0)
            {
                WriteU16(buf, 0);
                return;
            }
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            int len = bytes.Length <= maxBytes ? bytes.Length : ClampUtf8Length(bytes, maxBytes);
            WriteU16(buf, (ushort)len);
            for (int i = 0; i < len; i++) buf.Add(bytes[i]);
        }

        private static int ClampUtf8Length(byte[] bytes, int maxBytes)
        {
            int len = maxBytes;
            while (len > 0 && (bytes[len] & 0xC0) == 0x80) len--;
            return len;
        }

        private static bool TryReadByte(byte[] data, ref int at, out byte value)
        {
            if (at >= data.Length) { value = 0; return false; }
            value = data[at++];
            return true;
        }

        private static bool TryReadU16(byte[] data, ref int at, out ushort value)
        {
            if (data.Length - at < 2) { value = 0; return false; }
            value = (ushort)(data[at] | (data[at + 1] << 8));
            at += 2;
            return true;
        }

        private static bool TryReadU32(byte[] data, ref int at, out uint value)
        {
            if (data.Length - at < 4) { value = 0; return false; }
            value = (uint)(data[at] | (data[at + 1] << 8) | (data[at + 2] << 16) | (data[at + 3] << 24));
            at += 4;
            return true;
        }

        private static bool TryReadI32(byte[] data, ref int at, out int value)
        {
            if (!TryReadU32(data, ref at, out uint u)) { value = 0; return false; }
            value = (int)u;
            return true;
        }

        private static bool TryReadI64(byte[] data, ref int at, out long value)
        {
            if (data.Length - at < 8) { value = 0; return false; }
            ulong u = 0;
            for (int i = 0; i < 8; i++) u |= (ulong)data[at + i] << (8 * i);
            at += 8;
            value = (long)u;
            return true;
        }

        private static bool TryReadString(byte[] data, ref int at, int maxBytes, out string value)
        {
            value = "";
            if (!TryReadU16(data, ref at, out ushort len) || len > maxBytes || data.Length - at < len) return false;
            value = len == 0 ? "" : Encoding.UTF8.GetString(data, at, len);
            at += len;
            return true;
        }

        private static bool IsSixHexDigits(string s, int start)
        {
            for (int i = 0; i < 6; i++)
            {
                char c = s[start + i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f');
                if (!hex) return false;
            }
            return true;
        }

        private static bool IsAllZeroHex(string s, int start)
        {
            for (int i = 0; i < 6; i++) if (s[start + i] != '0') return false;
            return true;
        }

        private static char ToUpperAsciiHex(char c) => c >= 'a' && c <= 'f' ? (char)(c - 32) : c;
    }
}
