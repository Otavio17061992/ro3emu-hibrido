using Ro3Emu.ClientHooks;
using Xunit;

namespace Ro3Emu.Tests;

public sealed class HybridNpcProtocolTests
{
    [Fact]
    public void DownMessagesRoundTripAllSevenKindsLosslessly()
    {
        // CloseAll
        byte[] closeBytes = HybridNpcProtocol.EncodeCloseAll();
        Assert.True(HybridNpcProtocol.TryDecodeDown(closeBytes, out var closeMsg));
        Assert.NotNull(closeMsg);
        Assert.Equal(HybridNpcProtocol.DownCloseAll, closeMsg.Kind);

        // DialogState with options across modes
        NpcMenuOption[] options = [new(1, "Save"), new(2, "Use Storage"), new(4, "Cancel")];
        byte[] dialogBytes = HybridNpcProtocol.EncodeDialogState(110_000_001, "Kafra Employee", "<color=#FF0000>Welcome!</color>",
            HybridNpcProtocol.DialogModeMenu, options);
        Assert.True(HybridNpcProtocol.TryDecodeDown(dialogBytes, out var dialogMsg));
        Assert.NotNull(dialogMsg);
        Assert.Equal(HybridNpcProtocol.DownDialogState, dialogMsg.Kind);
        Assert.Equal(110_000_001u, dialogMsg.NpcId);
        Assert.Equal("Kafra Employee", dialogMsg.Title);
        Assert.Equal("<color=#FF0000>Welcome!</color>", dialogMsg.BodyRichText);
        Assert.Equal(HybridNpcProtocol.DialogModeMenu, dialogMsg.DialogMode);
        Assert.Equal(3, dialogMsg.MenuOptions.Count);
        Assert.Equal((byte)4, dialogMsg.MenuOptions[2].Index);
        Assert.Equal("Cancel", dialogMsg.MenuOptions[2].Label);

        // ShopPrompt
        byte[] promptBytes = HybridNpcProtocol.EncodeShopPrompt(110_000_002, "Tool Dealer");
        Assert.True(HybridNpcProtocol.TryDecodeDown(promptBytes, out var promptMsg));
        Assert.NotNull(promptMsg);
        Assert.Equal(HybridNpcProtocol.DownShopPrompt, promptMsg.Kind);
        Assert.Equal(110_000_002u, promptMsg.NpcId);
        Assert.Equal("Tool Dealer", promptMsg.Title);

        // ShopBuyList with 64-bit Zeny > int.MaxValue
        long richZeny = 3_500_000_000L;
        NpcShopBuyEntry[] buyEntries =
        [
            new(501, 0, 50, 38, "Red Potion"),
            new(601, 2, 60, 45, "Fly Wing"),
        ];
        byte[] buyBytes = HybridNpcProtocol.EncodeShopBuyList(110_000_002, "Tool Dealer", richZeny, buyEntries);
        Assert.True(HybridNpcProtocol.TryDecodeDown(buyBytes, out var buyMsg));
        Assert.NotNull(buyMsg);
        Assert.Equal(HybridNpcProtocol.DownShopBuyList, buyMsg.Kind);
        Assert.Equal(richZeny, buyMsg.Zeny);
        Assert.Equal(2, buyMsg.BuyItems.Count);
        Assert.Equal(501u, buyMsg.BuyItems[0].ItemId);
        Assert.Equal(38u, buyMsg.BuyItems[0].DiscountPrice);
        Assert.Equal("Fly Wing", buyMsg.BuyItems[1].Name);

        // ShopSellList with 64-bit Zeny
        NpcShopSellEntry[] sellEntries =
        [
            new(3, 909, 25, 3, 4, "Jellopy"),
        ];
        byte[] sellBytes = HybridNpcProtocol.EncodeShopSellList(110_000_002, "Tool Dealer", richZeny, sellEntries);
        Assert.True(HybridNpcProtocol.TryDecodeDown(sellBytes, out var sellMsg));
        Assert.NotNull(sellMsg);
        Assert.Equal(HybridNpcProtocol.DownShopSellList, sellMsg.Kind);
        Assert.Equal(richZeny, sellMsg.Zeny);
        var sellItem = Assert.Single(sellMsg.SellItems);
        Assert.Equal((ushort)3, sellItem.InvIndex);
        Assert.Equal(909u, sellItem.ItemId);
        Assert.Equal((ushort)25, sellItem.MaxCount);
        Assert.Equal(4u, sellItem.OverchargePrice);
        Assert.Equal("Jellopy", sellItem.Name);

        // ShopResult
        byte[] resultBytes = HybridNpcProtocol.EncodeShopResult(isSell: true, resultCode: 0, statusMessage: "Sold successfully.");
        Assert.True(HybridNpcProtocol.TryDecodeDown(resultBytes, out var resultMsg));
        Assert.NotNull(resultMsg);
        Assert.Equal(HybridNpcProtocol.DownShopResult, resultMsg.Kind);
        Assert.True(resultMsg.IsSell);
        Assert.Equal((byte)0, resultMsg.ResultCode);
        Assert.Equal("Sold successfully.", resultMsg.StatusMessage);

        // StorageState
        NpcStorageEntry[] storeItems = [new(1, 501, 0, 120, 0, "Red Potion")];
        NpcBagDepositEntry[] bagItems =
        [
            new(2, 909, 3, 15, 0, false, "Jellopy"),
            new(4, 1201, 5, 1, 7, true, "Knife"),
        ];
        byte[] storageBytes = HybridNpcProtocol.EncodeStorageState(usedSlots: 1, maxSlots: 600, storeItems, bagItems);
        Assert.True(HybridNpcProtocol.TryDecodeDown(storageBytes, out var storageMsg));
        Assert.NotNull(storageMsg);
        Assert.Equal(HybridNpcProtocol.DownStorageState, storageMsg.Kind);
        Assert.Equal((ushort)1, storageMsg.UsedSlots);
        Assert.Equal((ushort)600, storageMsg.MaxSlots);
        var stItem = Assert.Single(storageMsg.StorageItems);
        Assert.Equal((ushort)1, stItem.StoreIndex);
        Assert.Equal(120, stItem.Count);
        Assert.Equal(2, storageMsg.BagItems.Count);
        Assert.False(storageMsg.BagItems[0].Equipped);
        Assert.True(storageMsg.BagItems[1].Equipped);
        Assert.Equal((byte)7, storageMsg.BagItems[1].Refine);
    }

    [Fact]
    public void UpMessagesRoundTripAllElevenKindsLosslessly()
    {
        Assert.True(HybridNpcProtocol.TryDecodeUp(HybridNpcProtocol.EncodeDialogNext(1001), out var next));
        Assert.Equal((HybridNpcProtocol.UpDialogNext, 1001u), (next!.Kind, next.NpcId));

        Assert.True(HybridNpcProtocol.TryDecodeUp(HybridNpcProtocol.EncodeDialogClose(1002), out var close));
        Assert.Equal((HybridNpcProtocol.UpDialogClose, 1002u), (close!.Kind, close.NpcId));

        Assert.True(HybridNpcProtocol.TryDecodeUp(HybridNpcProtocol.EncodeDialogMenu(1003, 255), out var menu));
        Assert.Equal((HybridNpcProtocol.UpDialogMenu, 1003u, (byte)255), (menu!.Kind, menu.NpcId, menu.Choice));

        Assert.True(HybridNpcProtocol.TryDecodeUp(HybridNpcProtocol.EncodeDialogInputInt(1004, -42), out var inputInt));
        Assert.Equal((HybridNpcProtocol.UpDialogInputInt, 1004u, -42), (inputInt!.Kind, inputInt.NpcId, inputInt.IntValue));

        Assert.True(HybridNpcProtocol.TryDecodeUp(HybridNpcProtocol.EncodeDialogInputStr(1005, "Prontera Café"), out var inputStr));
        Assert.Equal((HybridNpcProtocol.UpDialogInputStr, 1005u, "Prontera Café"), (inputStr!.Kind, inputStr.NpcId, inputStr.TextValue));

        Assert.True(HybridNpcProtocol.TryDecodeUp(HybridNpcProtocol.EncodeShopSelectMode(1006, 1), out var shopMode));
        Assert.Equal((HybridNpcProtocol.UpShopSelectMode, 1006u, (byte)1), (shopMode!.Kind, shopMode.NpcId, shopMode.Mode));

        NpcShopBuyOrder[] buyOrders = [new(501, 10), new(601, 5)];
        Assert.True(HybridNpcProtocol.TryDecodeUp(HybridNpcProtocol.EncodeShopBuy(buyOrders), out var buy));
        Assert.Equal(HybridNpcProtocol.UpShopBuy, buy!.Kind);
        Assert.Equal(2, buy.BuyOrders.Count);
        Assert.Equal((501u, (ushort)10), (buy.BuyOrders[0].ItemId, buy.BuyOrders[0].Amount));
        Assert.Equal((601u, (ushort)5), (buy.BuyOrders[1].ItemId, buy.BuyOrders[1].Amount));

        NpcShopSellOrder[] sellOrders = [new(3, 4)];
        Assert.True(HybridNpcProtocol.TryDecodeUp(HybridNpcProtocol.EncodeShopSell(sellOrders), out var sell));
        Assert.Equal(HybridNpcProtocol.UpShopSell, sell!.Kind);
        var sellOrder = Assert.Single(sell.SellOrders);
        Assert.Equal(((ushort)3, (ushort)4), (sellOrder.InvIndex, sellOrder.Amount));

        Assert.True(HybridNpcProtocol.TryDecodeUp(HybridNpcProtocol.EncodeStorageDeposit(7, 50), out var dep));
        Assert.Equal((HybridNpcProtocol.UpStorageDeposit, (ushort)7, 50), (dep!.Kind, dep.SlotIndex, dep.Amount));

        Assert.True(HybridNpcProtocol.TryDecodeUp(HybridNpcProtocol.EncodeStorageWithdraw(12, 20), out var wdr));
        Assert.Equal((HybridNpcProtocol.UpStorageWithdraw, (ushort)12, 20), (wdr!.Kind, wdr.SlotIndex, wdr.Amount));

        Assert.True(HybridNpcProtocol.TryDecodeUp(HybridNpcProtocol.EncodeStorageClose(), out var stClose));
        Assert.Equal(HybridNpcProtocol.UpStorageClose, stClose!.Kind);
    }

    [Fact]
    public void TryDecodeRejectsNullEmptyUnknownTruncatedTrailingAndOversizedPayloadsWithoutThrowing()
    {
        byte[] unknownKind = [99];
        byte[] trailingCloseAll = [HybridNpcProtocol.DownCloseAll, 0xFF];
        Assert.False(HybridNpcProtocol.TryDecodeDown(null, out _));
        Assert.False(HybridNpcProtocol.TryDecodeDown([], out _));
        Assert.False(HybridNpcProtocol.TryDecodeDown(unknownKind, out _));
        Assert.False(HybridNpcProtocol.TryDecodeDown(trailingCloseAll, out _));

        byte[] validDialog = HybridNpcProtocol.EncodeDialogState(10, "A", "B", HybridNpcProtocol.DialogModeNext);
        for (int len = 1; len < validDialog.Length; len++)
            Assert.False(HybridNpcProtocol.TryDecodeDown(validDialog[..len], out _));
        byte[] trailingDialog = [.. validDialog, 0x00];
        Assert.False(HybridNpcProtocol.TryDecodeDown(trailingDialog, out _));

        // Oversized menu count in DownDialogState (> MaxMenuOptions)
        byte[] badMenuCount = [HybridNpcProtocol.DownDialogState, 1, 0, 0, 0, 0, 0, 0, 0, HybridNpcProtocol.DialogModeMenu, 65, 0];
        Assert.False(HybridNpcProtocol.TryDecodeDown(badMenuCount, out _));

        // Invalid DialogMode > 5
        byte[] badMode = [HybridNpcProtocol.DownDialogState, 1, 0, 0, 0, 0, 0, 0, 0, 9, 0, 0];
        Assert.False(HybridNpcProtocol.TryDecodeDown(badMode, out _));

        byte[] trailingStorageClose = [HybridNpcProtocol.UpStorageClose, 1];
        Assert.False(HybridNpcProtocol.TryDecodeUp(null, out _));
        Assert.False(HybridNpcProtocol.TryDecodeUp([], out _));
        Assert.False(HybridNpcProtocol.TryDecodeUp(unknownKind, out _));
        Assert.False(HybridNpcProtocol.TryDecodeUp(trailingStorageClose, out _));

        byte[] validDeposit = HybridNpcProtocol.EncodeStorageDeposit(2, 5);
        for (int len = 1; len < validDeposit.Length; len++)
            Assert.False(HybridNpcProtocol.TryDecodeUp(validDeposit[..len], out _));

        // Oversized shop buy count (> MaxShopEntries)
        byte[] overShopCount = [HybridNpcProtocol.UpShopBuy, 101, 0];
        Assert.False(HybridNpcProtocol.TryDecodeUp(overShopCount, out _));

        // Oversized UpDialogInputStr (> MaxInputStringBytes = 255)
        byte[] overStr = [HybridNpcProtocol.UpDialogInputStr, 1, 0, 0, 0, 0x00, 0x01, .. new byte[256]];
        Assert.False(HybridNpcProtocol.TryDecodeUp(overStr, out _));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("Hello adventurer!", "Hello adventurer!")]
    [InlineData("^FF0000Red^000000 plain", "<color=#FF0000>Red</color> plain")]
    [InlineData("^00aaFFBlue^ff00aaPink", "<color=#00AAFF>Blue</color><color=#FF00AA>Pink</color>")]
    [InlineData("Unclosed ^112233text", "Unclosed <color=#112233>text</color>")]
    [InlineData("^000000No open tag", "No open tag")]
    [InlineData("Bad ^ZZZZZZ and short ^123", "Bad ^ZZZZZZ and short ^123")]
    [InlineData("<Kafra Corp> <size=99>^FF0000Hi^000000", "\u2039Kafra Corp\u203A \u2039size=99\u203A<color=#FF0000>Hi</color>")]
    public void ConvertRo1ColorTagsNeutralizesAngleBracketsAndExpandsValidHexCodes(string? input, string expected) =>
        Assert.Equal(expected, HybridNpcProtocol.ConvertRo1ColorTags(input));

    [Fact]
    public void ParseMenuOptionsPreservesOneBasedIndicesAcrossEmptyMiddleSlotsAndTrailingColons()
    {
        var opts = HybridNpcProtocol.ParseMenuOptions("Save:Use Storage::Cancel:");
        Assert.Equal(3, opts.Count);
        Assert.Equal(((byte)1, "Save"), (opts[0].Index, opts[0].Label));
        Assert.Equal(((byte)2, "Use Storage"), (opts[1].Index, opts[1].Label));
        Assert.Equal(((byte)4, "Cancel"), (opts[2].Index, opts[2].Label));

        var noTrailing = HybridNpcProtocol.ParseMenuOptions("Buy:Sell");
        Assert.Equal(2, noTrailing.Count);
        Assert.Equal(((byte)1, "Buy"), (noTrailing[0].Index, noTrailing[0].Label));
        Assert.Equal(((byte)2, "Sell"), (noTrailing[1].Index, noTrailing[1].Label));

        Assert.Empty(HybridNpcProtocol.ParseMenuOptions(null));
        Assert.Empty(HybridNpcProtocol.ParseMenuOptions(""));
        Assert.Empty(HybridNpcProtocol.ParseMenuOptions(":::"));

        string many = string.Join(':', Enumerable.Range(1, 80).Select(i => $"Opt{i}"));
        var capped = HybridNpcProtocol.ParseMenuOptions(many);
        Assert.Equal(HybridNpcProtocol.MaxMenuOptions, capped.Count);
        Assert.Equal((byte)1, capped[0].Index);
        Assert.Equal((byte)HybridNpcProtocol.MaxMenuOptions, capped[^1].Index);
    }
}
