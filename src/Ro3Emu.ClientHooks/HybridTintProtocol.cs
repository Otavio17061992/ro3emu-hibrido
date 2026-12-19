#nullable enable
using System;
using System.Collections.Generic;

namespace Ro3Emu.ClientHooks
{
    /// <summary>The RO1 hair and clothes colors of one player unit (rAthena hair_color / clothes_color, the Stylist's dyes).</summary>
    public readonly struct HybridTintEntry
    {
        public HybridTintEntry(long unitId, byte hairColor, byte clothesColor)
        {
            UnitId = unitId;
            HairColor = hairColor;
            ClothesColor = clothesColor;
        }

        public long UnitId { get; }
        public byte HairColor { get; }
        public byte ClothesColor { get; }
    }

    /// <summary>
    /// Game message 77022 (server → client), shared by the hybrid server and Ro3Emu.ClientHooks ColorTint: the colors of
    /// every player of the receiver's scene, the whole set each time (a unit missing from it wears its own colors).
    /// Frame: u16 LE count, then per unit i64 LE unit id, u8 hair color, u8 clothes color.
    /// </summary>
    public static class HybridTintProtocol
    {
        public const uint DownMsgId = 77022;
        public const int MaxEntries = 512;
        private const int EntryBytes = 10;

        public static byte[] Encode(IReadOnlyList<HybridTintEntry> entries)
        {
            int count = Math.Min(entries.Count, MaxEntries);
            var data = new byte[2 + count * EntryBytes];
            data[0] = (byte)count;
            data[1] = (byte)(count >> 8);
            for (int i = 0; i < count; i++)
            {
                int at = 2 + i * EntryBytes;
                long id = entries[i].UnitId;
                for (int b = 0; b < 8; b++) data[at + b] = (byte)(id >> (8 * b));
                data[at + 8] = entries[i].HairColor;
                data[at + 9] = entries[i].ClothesColor;
            }
            return data;
        }

        public static bool TryDecode(byte[]? data, out List<HybridTintEntry> entries)
        {
            entries = new List<HybridTintEntry>();
            if (data == null || data.Length < 2) return false;
            int count = data[0] | (data[1] << 8);
            if (count > MaxEntries || data.Length != 2 + count * EntryBytes) return false;
            for (int i = 0; i < count; i++)
            {
                int at = 2 + i * EntryBytes;
                long id = 0;
                for (int b = 0; b < 8; b++) id |= (long)data[at + b] << (8 * b);
                entries.Add(new HybridTintEntry(id, data[at + 8], data[at + 9]));
            }
            return true;
        }
    }
}
