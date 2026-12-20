#nullable enable
using System;
using System.Collections.Generic;
using System.Text;

namespace Ro3Emu.ClientHooks
{
    public sealed class SkillEntryDto
    {
        public SkillEntryDto(
            ushort ro1SkillId,
            byte targetKind,
            ushort level,
            ushort spCost,
            ushort range,
            bool upgradable,
            string? displayName,
            string? internalName)
        {
            Ro1SkillId = ro1SkillId;
            TargetKind = targetKind;
            Level = level;
            SpCost = spCost;
            Range = range;
            Upgradable = upgradable;
            DisplayName = displayName ?? "";
            InternalName = internalName ?? "";
        }

        public ushort Ro1SkillId { get; }
        public byte TargetKind { get; }
        public ushort Level { get; }
        public ushort SpCost { get; }
        public ushort Range { get; }
        public bool Upgradable { get; }
        public string DisplayName { get; }
        public string InternalName { get; }
    }

    public sealed class SkillSlotDto
    {
        public SkillSlotDto(byte slotIndex, ushort ro1SkillId, ushort castLevel)
        {
            SlotIndex = slotIndex;
            Ro1SkillId = ro1SkillId;
            CastLevel = castLevel;
        }

        public byte SlotIndex { get; }
        public ushort Ro1SkillId { get; }
        public ushort CastLevel { get; }
    }

    public sealed class SkillDownMessage
    {
        public SkillDownMessage(
            byte kind,
            int skillPoints = 0,
            IReadOnlyList<SkillEntryDto>? skills = null,
            IReadOnlyList<SkillSlotDto>? slots = null,
            ushort warpSkillId = 0,
            IReadOnlyList<string>? warpMaps = null,
            string? noticeMessage = null)
        {
            Kind = kind;
            SkillPoints = skillPoints;
            Skills = skills ?? Array.Empty<SkillEntryDto>();
            Slots = slots ?? Array.Empty<SkillSlotDto>();
            WarpSkillId = warpSkillId;
            WarpMaps = warpMaps ?? Array.Empty<string>();
            NoticeMessage = noticeMessage ?? "";
        }

        public byte Kind { get; }
        public int SkillPoints { get; }
        public IReadOnlyList<SkillEntryDto> Skills { get; }
        public IReadOnlyList<SkillSlotDto> Slots { get; }
        public ushort WarpSkillId { get; }
        public IReadOnlyList<string> WarpMaps { get; }
        public string NoticeMessage { get; }
    }

    public sealed class SkillUpMessage
    {
        public SkillUpMessage(
            byte kind,
            ushort ro1SkillId = 0,
            byte slotIndex = 0,
            ushort castLevel = 0,
            string? mapName = null)
        {
            Kind = kind;
            Ro1SkillId = ro1SkillId;
            SlotIndex = slotIndex;
            CastLevel = castLevel;
            MapName = mapName ?? "";
        }

        public byte Kind { get; }
        public ushort Ro1SkillId { get; }
        public byte SlotIndex { get; }
        public ushort CastLevel { get; }
        public string MapName { get; }
    }

    /// <summary>
    /// Shared binary wire protocol for RO1 skill window, hotbar bindings, direct casts, and Warp Portal/Teleport
    /// map selection over custom RO3 game messages 77023 (server to client) and 77024 (client to server).
    /// Linked into both Ro3Emu.ClientHooks (Unity Mono netstandard2.1, NoStdLib) and Ro3Emu.Server (.NET 10),
    /// so it uses no Unity, server, or System.Text.Json types.
    /// </summary>
    public static class HybridSkillProtocol
    {
        public const uint DownMsgId = 77023;
        public const uint UpMsgId = 77024;

        public const byte TargetPassive = 0;
        public const byte TargetEnemy = 1;
        public const byte TargetGround = 2;
        public const byte TargetSelf = 3;
        public const byte TargetSupport = 4;

        public const byte DownCloseAll = 0;
        public const byte DownSkillListState = 1;
        public const byte DownWarpMapPrompt = 2;
        public const byte DownSkillNotice = 3;

        public const byte UpUpgradeSkill = 1;
        public const byte UpBindSlot = 2;
        public const byte UpUnbindSlot = 3;
        public const byte UpSetCastLevel = 4;
        public const byte UpCastDirect = 5;
        public const byte UpSelectWarpMap = 6;

        public const int MaxStringBytes = 256;
        public const int MaxSkills = 512;
        public const int MaxSlots = 6;
        public const int MaxWarpMaps = 8;

        // ---- Down encoders (77023: server -> client) ----

        public static byte[] EncodeCloseAll() => new byte[] { DownCloseAll };

        public static byte[] EncodeSkillListState(
            int skillPoints,
            IReadOnlyList<SkillEntryDto>? skills,
            IReadOnlyList<SkillSlotDto>? slots)
        {
            var buf = new List<byte>(128);
            buf.Add(DownSkillListState);
            WriteI32(buf, skillPoints);

            int skillCount = skills == null ? 0 : Math.Min(skills.Count, MaxSkills);
            WriteU16(buf, (ushort)skillCount);
            if (skills != null)
            {
                for (int i = 0; i < skillCount; i++)
                {
                    SkillEntryDto entry = skills[i];
                    WriteU16(buf, entry.Ro1SkillId);
                    buf.Add(entry.TargetKind);
                    WriteU16(buf, entry.Level);
                    WriteU16(buf, entry.SpCost);
                    WriteU16(buf, entry.Range);
                    buf.Add((byte)(entry.Upgradable ? 1 : 0));
                    WriteString(buf, entry.DisplayName, MaxStringBytes);
                    WriteString(buf, entry.InternalName, MaxStringBytes);
                }
            }

            int slotCount = slots == null ? 0 : Math.Min(slots.Count, MaxSlots);
            buf.Add((byte)slotCount);
            if (slots != null)
            {
                for (int i = 0; i < slotCount; i++)
                {
                    SkillSlotDto slot = slots[i];
                    buf.Add(slot.SlotIndex);
                    WriteU16(buf, slot.Ro1SkillId);
                    WriteU16(buf, slot.CastLevel);
                }
            }

            return buf.ToArray();
        }

        public static byte[] EncodeWarpMapPrompt(ushort warpSkillId, IReadOnlyList<string>? warpMaps)
        {
            var buf = new List<byte>(64);
            buf.Add(DownWarpMapPrompt);
            WriteU16(buf, warpSkillId);

            int mapCount = warpMaps == null ? 0 : Math.Min(warpMaps.Count, MaxWarpMaps);
            buf.Add((byte)mapCount);
            if (warpMaps != null)
            {
                for (int i = 0; i < mapCount; i++)
                {
                    WriteString(buf, warpMaps[i], MaxStringBytes);
                }
            }

            return buf.ToArray();
        }

        public static byte[] EncodeSkillNotice(string? noticeMessage)
        {
            var buf = new List<byte>(48);
            buf.Add(DownSkillNotice);
            WriteString(buf, noticeMessage, MaxStringBytes);
            return buf.ToArray();
        }

        // ---- Up encoders (77024: client -> server) ----

        public static byte[] EncodeUpgradeSkill(ushort ro1SkillId)
        {
            var buf = new List<byte>(3);
            buf.Add(UpUpgradeSkill);
            WriteU16(buf, ro1SkillId);
            return buf.ToArray();
        }

        public static byte[] EncodeBindSlot(byte slotIndex, ushort ro1SkillId, ushort castLevel)
        {
            var buf = new List<byte>(6);
            buf.Add(UpBindSlot);
            buf.Add(slotIndex);
            WriteU16(buf, ro1SkillId);
            WriteU16(buf, castLevel);
            return buf.ToArray();
        }

        public static byte[] EncodeUnbindSlot(byte slotIndex)
        {
            var buf = new List<byte>(2);
            buf.Add(UpUnbindSlot);
            buf.Add(slotIndex);
            return buf.ToArray();
        }

        public static byte[] EncodeSetCastLevel(byte slotIndex, ushort castLevel)
        {
            var buf = new List<byte>(4);
            buf.Add(UpSetCastLevel);
            buf.Add(slotIndex);
            WriteU16(buf, castLevel);
            return buf.ToArray();
        }

        public static byte[] EncodeCastDirect(ushort ro1SkillId, ushort castLevel)
        {
            var buf = new List<byte>(5);
            buf.Add(UpCastDirect);
            WriteU16(buf, ro1SkillId);
            WriteU16(buf, castLevel);
            return buf.ToArray();
        }

        public static byte[] EncodeSelectWarpMap(ushort warpSkillId, string? mapName)
        {
            var buf = new List<byte>(32);
            buf.Add(UpSelectWarpMap);
            WriteU16(buf, warpSkillId);
            WriteString(buf, mapName, MaxStringBytes);
            return buf.ToArray();
        }

        // ---- Decoders ----

        public static bool TryDecodeDown(byte[]? data, out SkillDownMessage? message)
        {
            message = null;
            if (data == null || data.Length < 1) return false;
            int at = 1;
            byte kind = data[0];
            bool ok = kind switch
            {
                DownCloseAll => TryDecodeCloseAll(out message),
                DownSkillListState => TryDecodeSkillListState(data, ref at, out message),
                DownWarpMapPrompt => TryDecodeWarpMapPrompt(data, ref at, out message),
                DownSkillNotice => TryDecodeSkillNotice(data, ref at, out message),
                _ => false,
            };
            if (!ok || at != data.Length)
            {
                message = null;
                return false;
            }
            return true;
        }

        public static bool TryDecodeUp(byte[]? data, out SkillUpMessage? message)
        {
            message = null;
            if (data == null || data.Length < 1) return false;
            int at = 1;
            byte kind = data[0];
            bool ok = kind switch
            {
                UpUpgradeSkill => TryDecodeUpUpgradeSkill(data, ref at, out message),
                UpBindSlot => TryDecodeUpBindSlot(data, ref at, out message),
                UpUnbindSlot => TryDecodeUpUnbindSlot(data, ref at, out message),
                UpSetCastLevel => TryDecodeUpSetCastLevel(data, ref at, out message),
                UpCastDirect => TryDecodeUpCastDirect(data, ref at, out message),
                UpSelectWarpMap => TryDecodeUpSelectWarpMap(data, ref at, out message),
                _ => false,
            };
            if (!ok || at != data.Length)
            {
                message = null;
                return false;
            }
            return true;
        }

        // ---- Down decode helpers ----

        private static bool TryDecodeCloseAll(out SkillDownMessage? message)
        {
            message = new SkillDownMessage(DownCloseAll);
            return true;
        }

        private static bool TryDecodeSkillListState(byte[] data, ref int at, out SkillDownMessage? message)
        {
            message = null;
            if (!TryReadI32(data, ref at, out int skillPoints)
                || !TryReadU16(data, ref at, out ushort skillCount)
                || skillCount > MaxSkills)
            {
                return false;
            }

            var skills = new List<SkillEntryDto>(skillCount);
            for (int i = 0; i < skillCount; i++)
            {
                if (!TryReadU16(data, ref at, out ushort ro1SkillId)
                    || !TryReadByte(data, ref at, out byte targetKind)
                    || targetKind > TargetSupport
                    || !TryReadU16(data, ref at, out ushort level)
                    || !TryReadU16(data, ref at, out ushort spCost)
                    || !TryReadU16(data, ref at, out ushort range)
                    || !TryReadByte(data, ref at, out byte upgradable)
                    || upgradable > 1
                    || !TryReadString(data, ref at, MaxStringBytes, out string displayName)
                    || !TryReadString(data, ref at, MaxStringBytes, out string internalName))
                {
                    return false;
                }

                skills.Add(new SkillEntryDto(
                    ro1SkillId,
                    targetKind,
                    level,
                    spCost,
                    range,
                    upgradable == 1,
                    displayName,
                    internalName));
            }

            if (!TryReadByte(data, ref at, out byte slotCount) || slotCount > MaxSlots)
            {
                return false;
            }

            var slots = new List<SkillSlotDto>(slotCount);
            for (int i = 0; i < slotCount; i++)
            {
                if (!TryReadByte(data, ref at, out byte slotIndex)
                    || slotIndex < 1
                    || slotIndex > MaxSlots
                    || !TryReadU16(data, ref at, out ushort slotSkillId)
                    || !TryReadU16(data, ref at, out ushort castLevel))
                {
                    return false;
                }

                slots.Add(new SkillSlotDto(slotIndex, slotSkillId, castLevel));
            }

            message = new SkillDownMessage(DownSkillListState, skillPoints: skillPoints, skills: skills, slots: slots);
            return true;
        }

        private static bool TryDecodeWarpMapPrompt(byte[] data, ref int at, out SkillDownMessage? message)
        {
            message = null;
            if (!TryReadU16(data, ref at, out ushort warpSkillId)
                || !TryReadByte(data, ref at, out byte mapCount)
                || mapCount > MaxWarpMaps)
            {
                return false;
            }

            var maps = new List<string>(mapCount);
            for (int i = 0; i < mapCount; i++)
            {
                if (!TryReadString(data, ref at, MaxStringBytes, out string mapName))
                {
                    return false;
                }

                maps.Add(mapName);
            }

            message = new SkillDownMessage(DownWarpMapPrompt, warpSkillId: warpSkillId, warpMaps: maps);
            return true;
        }

        private static bool TryDecodeSkillNotice(byte[] data, ref int at, out SkillDownMessage? message)
        {
            message = null;
            if (!TryReadString(data, ref at, MaxStringBytes, out string notice))
            {
                return false;
            }

            message = new SkillDownMessage(DownSkillNotice, noticeMessage: notice);
            return true;
        }

        // ---- Up decode helpers ----

        private static bool TryDecodeUpUpgradeSkill(byte[] data, ref int at, out SkillUpMessage? message)
        {
            message = null;
            if (!TryReadU16(data, ref at, out ushort ro1SkillId)) return false;
            message = new SkillUpMessage(UpUpgradeSkill, ro1SkillId: ro1SkillId);
            return true;
        }

        private static bool TryDecodeUpBindSlot(byte[] data, ref int at, out SkillUpMessage? message)
        {
            message = null;
            if (!TryReadByte(data, ref at, out byte slotIndex)
                || slotIndex < 1
                || slotIndex > MaxSlots
                || !TryReadU16(data, ref at, out ushort ro1SkillId)
                || !TryReadU16(data, ref at, out ushort castLevel))
            {
                return false;
            }

            message = new SkillUpMessage(UpBindSlot, ro1SkillId: ro1SkillId, slotIndex: slotIndex, castLevel: castLevel);
            return true;
        }

        private static bool TryDecodeUpUnbindSlot(byte[] data, ref int at, out SkillUpMessage? message)
        {
            message = null;
            if (!TryReadByte(data, ref at, out byte slotIndex) || slotIndex < 1 || slotIndex > MaxSlots)
            {
                return false;
            }

            message = new SkillUpMessage(UpUnbindSlot, slotIndex: slotIndex);
            return true;
        }

        private static bool TryDecodeUpSetCastLevel(byte[] data, ref int at, out SkillUpMessage? message)
        {
            message = null;
            if (!TryReadByte(data, ref at, out byte slotIndex)
                || slotIndex < 1
                || slotIndex > MaxSlots
                || !TryReadU16(data, ref at, out ushort castLevel))
            {
                return false;
            }

            message = new SkillUpMessage(UpSetCastLevel, slotIndex: slotIndex, castLevel: castLevel);
            return true;
        }

        private static bool TryDecodeUpCastDirect(byte[] data, ref int at, out SkillUpMessage? message)
        {
            message = null;
            if (!TryReadU16(data, ref at, out ushort ro1SkillId) || !TryReadU16(data, ref at, out ushort castLevel))
            {
                return false;
            }

            message = new SkillUpMessage(UpCastDirect, ro1SkillId: ro1SkillId, castLevel: castLevel);
            return true;
        }

        private static bool TryDecodeUpSelectWarpMap(byte[] data, ref int at, out SkillUpMessage? message)
        {
            message = null;
            if (!TryReadU16(data, ref at, out ushort warpSkillId)
                || !TryReadString(data, ref at, MaxStringBytes, out string mapName))
            {
                return false;
            }

            message = new SkillUpMessage(UpSelectWarpMap, ro1SkillId: warpSkillId, mapName: mapName);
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
            if (at >= data.Length)
            {
                value = 0;
                return false;
            }

            value = data[at++];
            return true;
        }

        private static bool TryReadU16(byte[] data, ref int at, out ushort value)
        {
            if (data.Length - at < 2)
            {
                value = 0;
                return false;
            }

            value = (ushort)(data[at] | (data[at + 1] << 8));
            at += 2;
            return true;
        }

        private static bool TryReadU32(byte[] data, ref int at, out uint value)
        {
            if (data.Length - at < 4)
            {
                value = 0;
                return false;
            }

            value = (uint)(data[at] | (data[at + 1] << 8) | (data[at + 2] << 16) | (data[at + 3] << 24));
            at += 4;
            return true;
        }

        private static bool TryReadI32(byte[] data, ref int at, out int value)
        {
            if (!TryReadU32(data, ref at, out uint u))
            {
                value = 0;
                return false;
            }

            value = (int)u;
            return true;
        }

        private static bool TryReadString(byte[] data, ref int at, int maxBytes, out string value)
        {
            value = "";
            if (!TryReadU16(data, ref at, out ushort len) || len > maxBytes || data.Length - at < len)
            {
                return false;
            }

            value = len == 0 ? "" : Encoding.UTF8.GetString(data, at, len);
            at += len;
            return true;
        }
    }
}
