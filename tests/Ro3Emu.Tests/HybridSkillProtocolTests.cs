using System.Globalization;
using System.Text;
using Ro3Emu.ClientHooks;
using Xunit;

namespace Ro3Emu.Tests;

public sealed class HybridSkillProtocolTests
{
    [Fact]
    public void DownFramesRoundTripAllKindsByteForByte()
    {
        // CloseAll
        byte[] closeBytes = HybridSkillProtocol.EncodeCloseAll();
        Assert.True(HybridSkillProtocol.TryDecodeDown(closeBytes, out SkillDownMessage? closeMsg));
        Assert.NotNull(closeMsg);
        Assert.Equal(HybridSkillProtocol.DownCloseAll, closeMsg.Kind);
        Assert.Empty(closeMsg.Skills);
        Assert.Empty(closeMsg.Slots);
        Assert.Empty(closeMsg.WarpMaps);
        Assert.Equal("", closeMsg.NoticeMessage);

        // SkillListState
        SkillEntryDto[] skills =
        [
            new(1, HybridSkillProtocol.TargetPassive, 9, 0, 0, false, "Basic Skill", "NV_BASIC"),
            new(5, HybridSkillProtocol.TargetEnemy, 10, 15, 1, false, "Bash", "SM_BASH"),
            new(28, HybridSkillProtocol.TargetSupport, 5, 25, 9, true, "Heal", "AL_HEAL"),
            new(89, HybridSkillProtocol.TargetGround, 10, 78, 9, false, "Storm Gust", "WZ_STORMGUST"),
            new(142, HybridSkillProtocol.TargetSelf, 1, 3, 0, false, "First Aid", "NV_FIRSTAID"),
        ];
        SkillSlotDto[] slots =
        [
            new(2, 5, 10),
            new(3, 28, 3),
            new(6, 89, 10),
        ];

        byte[] listBytes = HybridSkillProtocol.EncodeSkillListState(skillPoints: 7, skills, slots);
        Assert.True(HybridSkillProtocol.TryDecodeDown(listBytes, out SkillDownMessage? listMsg));
        Assert.NotNull(listMsg);
        Assert.Equal(HybridSkillProtocol.DownSkillListState, listMsg.Kind);
        Assert.Equal(7, listMsg.SkillPoints);
        Assert.Equal(5, listMsg.Skills.Count);
        Assert.Equal((ushort)28, listMsg.Skills[2].Ro1SkillId);
        Assert.Equal(HybridSkillProtocol.TargetSupport, listMsg.Skills[2].TargetKind);
        Assert.Equal((ushort)5, listMsg.Skills[2].Level);
        Assert.Equal((ushort)25, listMsg.Skills[2].SpCost);
        Assert.Equal((ushort)9, listMsg.Skills[2].Range);
        Assert.True(listMsg.Skills[2].Upgradable);
        Assert.Equal("Heal", listMsg.Skills[2].DisplayName);
        Assert.Equal("AL_HEAL", listMsg.Skills[2].InternalName);
        Assert.Equal(3, listMsg.Slots.Count);
        Assert.Equal(((byte)3, (ushort)28, (ushort)3),
            (listMsg.Slots[1].SlotIndex, listMsg.Slots[1].Ro1SkillId, listMsg.Slots[1].CastLevel));

        // WarpMapPrompt
        string[] warpMaps = ["Random", "prontera.gat", "prt_fild08.gat", "geffen.gat"];
        byte[] warpBytes = HybridSkillProtocol.EncodeWarpMapPrompt(27, warpMaps);
        Assert.True(HybridSkillProtocol.TryDecodeDown(warpBytes, out SkillDownMessage? warpMsg));
        Assert.NotNull(warpMsg);
        Assert.Equal(HybridSkillProtocol.DownWarpMapPrompt, warpMsg.Kind);
        Assert.Equal((ushort)27, warpMsg.WarpSkillId);
        Assert.Equal(warpMaps, warpMsg.WarpMaps);

        // SkillNotice (including UTF-8 accents)
        byte[] noticeBytes = HybridSkillProtocol.EncodeSkillNotice("SP insuficiente — recupere mana!");
        Assert.True(HybridSkillProtocol.TryDecodeDown(noticeBytes, out SkillDownMessage? noticeMsg));
        Assert.NotNull(noticeMsg);
        Assert.Equal(HybridSkillProtocol.DownSkillNotice, noticeMsg.Kind);
        Assert.Equal("SP insuficiente — recupere mana!", noticeMsg.NoticeMessage);
    }

    [Fact]
    public void UpFramesRoundTripAllKindsByteForByte()
    {
        byte[] upgradeBytes = HybridSkillProtocol.EncodeUpgradeSkill(19);
        Assert.True(HybridSkillProtocol.TryDecodeUp(upgradeBytes, out SkillUpMessage? upgradeMsg));
        Assert.NotNull(upgradeMsg);
        Assert.Equal(HybridSkillProtocol.UpUpgradeSkill, upgradeMsg.Kind);
        Assert.Equal((ushort)19, upgradeMsg.Ro1SkillId);

        byte[] bindBytes = HybridSkillProtocol.EncodeBindSlot(slotIndex: 4, ro1SkillId: 89, castLevel: 10);
        Assert.True(HybridSkillProtocol.TryDecodeUp(bindBytes, out SkillUpMessage? bindMsg));
        Assert.NotNull(bindMsg);
        Assert.Equal(HybridSkillProtocol.UpBindSlot, bindMsg.Kind);
        Assert.Equal(((byte)4, (ushort)89, (ushort)10), (bindMsg.SlotIndex, bindMsg.Ro1SkillId, bindMsg.CastLevel));

        byte[] unbindBytes = HybridSkillProtocol.EncodeUnbindSlot(slotIndex: 6);
        Assert.True(HybridSkillProtocol.TryDecodeUp(unbindBytes, out SkillUpMessage? unbindMsg));
        Assert.NotNull(unbindMsg);
        Assert.Equal(HybridSkillProtocol.UpUnbindSlot, unbindMsg.Kind);
        Assert.Equal((byte)6, unbindMsg.SlotIndex);

        byte[] castLevelBytes = HybridSkillProtocol.EncodeSetCastLevel(slotIndex: 2, castLevel: 5);
        Assert.True(HybridSkillProtocol.TryDecodeUp(castLevelBytes, out SkillUpMessage? castLevelMsg));
        Assert.NotNull(castLevelMsg);
        Assert.Equal(HybridSkillProtocol.UpSetCastLevel, castLevelMsg.Kind);
        Assert.Equal(((byte)2, (ushort)5), (castLevelMsg.SlotIndex, castLevelMsg.CastLevel));

        byte[] directBytes = HybridSkillProtocol.EncodeCastDirect(ro1SkillId: 142, castLevel: 1);
        Assert.True(HybridSkillProtocol.TryDecodeUp(directBytes, out SkillUpMessage? directMsg));
        Assert.NotNull(directMsg);
        Assert.Equal(HybridSkillProtocol.UpCastDirect, directMsg.Kind);
        Assert.Equal(((ushort)142, (ushort)1), (directMsg.Ro1SkillId, directMsg.CastLevel));

        byte[] warpBytes = HybridSkillProtocol.EncodeSelectWarpMap(warpSkillId: 27, mapName: "prontera.gat");
        Assert.True(HybridSkillProtocol.TryDecodeUp(warpBytes, out SkillUpMessage? warpMsg));
        Assert.NotNull(warpMsg);
        Assert.Equal(HybridSkillProtocol.UpSelectWarpMap, warpMsg.Kind);
        Assert.Equal((ushort)27, warpMsg.Ro1SkillId);
        Assert.Equal("prontera.gat", warpMsg.MapName);

        byte[] cancelWarpBytes = HybridSkillProtocol.EncodeSelectWarpMap(warpSkillId: 26, mapName: null);
        Assert.True(HybridSkillProtocol.TryDecodeUp(cancelWarpBytes, out SkillUpMessage? cancelWarpMsg));
        Assert.NotNull(cancelWarpMsg);
        Assert.Equal("", cancelWarpMsg.MapName);
    }

    [Fact]
    public void EncodersClampOversizedCollectionsAndUtf8StringsSafely()
    {
        // Multi-byte UTF-8 boundary clamp ('é' = 2 bytes; 150 chars = 300 bytes -> must clamp <= 256 without splitting)
        string longText = new('é', 150);
        byte[] noticeBytes = HybridSkillProtocol.EncodeSkillNotice(longText);
        Assert.True(HybridSkillProtocol.TryDecodeDown(noticeBytes, out SkillDownMessage? noticeMsg));
        Assert.NotNull(noticeMsg);
        int byteCount = Encoding.UTF8.GetByteCount(noticeMsg.NoticeMessage);
        Assert.True(byteCount <= HybridSkillProtocol.MaxStringBytes);
        Assert.DoesNotContain('\uFFFD', noticeMsg.NoticeMessage);

        // Oversized skills (> MaxSkills) and slots (> MaxSlots) clamp cleanly
        var manySkills = new List<SkillEntryDto>(HybridSkillProtocol.MaxSkills + 5);
        for (int i = 0; i < HybridSkillProtocol.MaxSkills + 5; i++)
            manySkills.Add(new((ushort)(i + 1), HybridSkillProtocol.TargetEnemy, 1, 5, 1, false, "S", "S"));
        var manySlots = new List<SkillSlotDto>(HybridSkillProtocol.MaxSlots + 3);
        for (int i = 0; i < HybridSkillProtocol.MaxSlots + 3; i++)
            manySlots.Add(new((byte)((i % HybridSkillProtocol.MaxSlots) + 1), 5, 1));

        byte[] listBytes = HybridSkillProtocol.EncodeSkillListState(0, manySkills, manySlots);
        Assert.True(HybridSkillProtocol.TryDecodeDown(listBytes, out SkillDownMessage? listMsg));
        Assert.NotNull(listMsg);
        Assert.Equal(HybridSkillProtocol.MaxSkills, listMsg.Skills.Count);
        Assert.Equal(HybridSkillProtocol.MaxSlots, listMsg.Slots.Count);

        // Oversized warp maps (> MaxWarpMaps) clamp cleanly
        var manyMaps = new List<string>(HybridSkillProtocol.MaxWarpMaps + 4);
        for (int i = 0; i < HybridSkillProtocol.MaxWarpMaps + 4; i++)
            manyMaps.Add(string.Create(CultureInfo.InvariantCulture, $"map_{i}.gat"));
        byte[] warpBytes = HybridSkillProtocol.EncodeWarpMapPrompt(27, manyMaps);
        Assert.True(HybridSkillProtocol.TryDecodeDown(warpBytes, out SkillDownMessage? warpMsg));
        Assert.NotNull(warpMsg);
        Assert.Equal(HybridSkillProtocol.MaxWarpMaps, warpMsg.WarpMaps.Count);
    }

    [Fact]
    public void DecodersRejectNullEmptyUnknownTruncatedTrailingAndOutOfRangePayloads()
    {
        byte[] empty = [];
        Assert.False(HybridSkillProtocol.TryDecodeDown(null, out _));
        Assert.False(HybridSkillProtocol.TryDecodeDown(empty, out _));
        Assert.False(HybridSkillProtocol.TryDecodeUp(null, out _));
        Assert.False(HybridSkillProtocol.TryDecodeUp(empty, out _));

        // Unknown kinds
        byte[] unknownDown = [99];
        byte[] unknownUp = [99];
        Assert.False(HybridSkillProtocol.TryDecodeDown(unknownDown, out _));
        Assert.False(HybridSkillProtocol.TryDecodeUp(unknownUp, out _));

        // Trailing garbage on CloseAll and UpUpgradeSkill
        byte[] trailingDown = [HybridSkillProtocol.DownCloseAll, 0x00];
        byte[] trailingUp = [HybridSkillProtocol.UpUpgradeSkill, 0x05, 0x00, 0xFF];
        Assert.False(HybridSkillProtocol.TryDecodeDown(trailingDown, out _));
        Assert.False(HybridSkillProtocol.TryDecodeUp(trailingUp, out _));

        // Truncated DownSkillListState / DownWarpMapPrompt / UpBindSlot
        byte[] validList = HybridSkillProtocol.EncodeSkillListState(
            1,
            [new(5, HybridSkillProtocol.TargetEnemy, 1, 8, 1, true, "Bash", "SM_BASH")],
            [new(1, 5, 1)]);
        for (int len = 1; len < validList.Length; len++)
        {
            byte[] slice = new byte[len];
            Array.Copy(validList, slice, len);
            Assert.False(HybridSkillProtocol.TryDecodeDown(slice, out _));
        }

        byte[] validBind = HybridSkillProtocol.EncodeBindSlot(1, 5, 1);
        for (int len = 1; len < validBind.Length; len++)
        {
            byte[] slice = new byte[len];
            Array.Copy(validBind, slice, len);
            Assert.False(HybridSkillProtocol.TryDecodeUp(slice, out _));
        }

        // Invalid TargetKind (> TargetSupport = 4)
        byte[] badTargetKind = HybridSkillProtocol.EncodeSkillListState(
            0,
            [new(5, 5, 1, 8, 1, false, "Bash", "SM_BASH")],
            null);
        Assert.False(HybridSkillProtocol.TryDecodeDown(badTargetKind, out _));

        // Invalid boolean byte (> 1) in SkillEntryDto.Upgradable
        byte[] badBool = HybridSkillProtocol.EncodeSkillListState(
            0,
            [new(5, HybridSkillProtocol.TargetEnemy, 1, 8, 1, true, "Bash", "SM_BASH")],
            null);
        // Layout: [0]=kind, [1..4]=sp, [5..6]=count, [7..8]=id, [9]=target, [10..11]=lv, [12..13]=spCost, [14..15]=range, [16]=upgradable
        badBool[16] = 2;
        Assert.False(HybridSkillProtocol.TryDecodeDown(badBool, out _));

        // Invalid SlotIndex (0 or > MaxSlots) in DownSkillListState and Up frames
        byte[] badSlotZero = HybridSkillProtocol.EncodeSkillListState(0, null, [new(0, 5, 1)]);
        byte[] badSlotSeven = HybridSkillProtocol.EncodeSkillListState(0, null, [new(7, 5, 1)]);
        Assert.False(HybridSkillProtocol.TryDecodeDown(badSlotZero, out _));
        Assert.False(HybridSkillProtocol.TryDecodeDown(badSlotSeven, out _));

        Assert.False(HybridSkillProtocol.TryDecodeUp(HybridSkillProtocol.EncodeBindSlot(0, 5, 1), out _));
        Assert.False(HybridSkillProtocol.TryDecodeUp(HybridSkillProtocol.EncodeBindSlot(7, 5, 1), out _));
        Assert.False(HybridSkillProtocol.TryDecodeUp(HybridSkillProtocol.EncodeUnbindSlot(0), out _));
        Assert.False(HybridSkillProtocol.TryDecodeUp(HybridSkillProtocol.EncodeUnbindSlot(7), out _));
        Assert.False(HybridSkillProtocol.TryDecodeUp(HybridSkillProtocol.EncodeSetCastLevel(0, 1), out _));
        Assert.False(HybridSkillProtocol.TryDecodeUp(HybridSkillProtocol.EncodeSetCastLevel(7, 1), out _));

        // Oversized counts in raw frames (skillCount > MaxSkills, slotCount > MaxSlots, mapCount > MaxWarpMaps)
        byte[] overSkills = [HybridSkillProtocol.DownSkillListState, 0, 0, 0, 0, 0x01, 0x02]; // 513
        byte[] overSlots = [HybridSkillProtocol.DownSkillListState, 0, 0, 0, 0, 0, 0, 7];
        byte[] overMaps = [HybridSkillProtocol.DownWarpMapPrompt, 27, 0, 9];
        Assert.False(HybridSkillProtocol.TryDecodeDown(overSkills, out _));
        Assert.False(HybridSkillProtocol.TryDecodeDown(overSlots, out _));
        Assert.False(HybridSkillProtocol.TryDecodeDown(overMaps, out _));

        // Oversized string length (> MaxStringBytes = 256)
        byte[] overStr = new byte[1 + 2 + 257];
        overStr[0] = HybridSkillProtocol.DownSkillNotice;
        overStr[1] = 0x01;
        overStr[2] = 0x01; // 257 LE
        Assert.False(HybridSkillProtocol.TryDecodeDown(overStr, out _));

        byte[] overMapStr = new byte[1 + 2 + 2 + 257];
        overMapStr[0] = HybridSkillProtocol.UpSelectWarpMap;
        overMapStr[1] = 27;
        overMapStr[2] = 0;
        overMapStr[3] = 0x01;
        overMapStr[4] = 0x01; // 257 LE
        Assert.False(HybridSkillProtocol.TryDecodeUp(overMapStr, out _));
    }
}
