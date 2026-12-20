namespace Ro3Emu.Server.Rathena;

/// <summary>
/// Entity ids of rAthena units mirrored to the RO3 client. Bit 50 | bit 49 (0x0006_0000_0000_0000) stays below 2^53,
/// which the client keeps exact (unit ids pass through a double array, LC_InteractManager m_kShareMemory), and is
/// outside every native RO3 id range (1L &lt;&lt; 40 .. 52: CompanionUnit has bit 50 with bit 49 clear, the war machines
/// and siege bags stay below 2^50, TowerPetUnit starts at 2^51). The low 32 bits hold the rAthena AID as it is; bits
/// 32..39 hold the hybrid kind (0 a unit, 1 a floor item, 2 a persistent ground skill unit).
/// </summary>
public static class HybridUid
{
    public const long Base = (1L << 50) | (1L << 49);
    public const long NamespaceMask = ~((1L << 40) - 1);

    public static long FromAid(uint aid) => Base | aid;

    public static bool IsHybrid(long uid) => (uid & NamespaceMask) == Base;

    public static uint ToAid(long uid) => (uint)(uid & 0xFFFF_FFFFL);

    /// <summary>Kind 1 of bits 32..39: an rAthena floor item (packet_dropflooritem 0x0ADD ITAID), not a unit.</summary>
    public const long FloorItemBit = 1L << 32;
    /// <summary>Kind 2 of bits 32..39: an rAthena persistent ground skill unit (packet_skill_entry 0x09CA AID).</summary>
    public const long SkillUnitBit = 2L << 32;
    public const long KindMask = 0xFFL << 32;

    public static long FromFloorItem(uint itemAid) => Base | FloorItemBit | itemAid;

    public static bool IsFloorItem(long uid) => IsHybrid(uid) && (uid & KindMask) == FloorItemBit;

    public static long FromSkillUnit(uint unitAid) => Base | SkillUnitBit | unitAid;

    public static bool IsSkillUnit(long uid) => IsHybrid(uid) && (uid & KindMask) == SkillUnitBit;

    public static uint ToSkillUnitAid(long uid) => ToAid(uid);

    /// <summary>A mirrored unit (kind 0): what combat may target.</summary>
    public static bool IsUnit(long uid) => IsHybrid(uid) && (uid & KindMask) == 0;

    public static uint ToItemAid(long uid) => ToAid(uid);

    /// <summary>
    /// The itemGuid of an rAthena inventory stack: bit 44, the client index (slot + 2, 20 bits) and the low 24 bits of the
    /// RO1 item id. Positive and below 2^53 (the client keeps it in a Lua number), apart from RO3's own item guids (the
    /// SQLite ids stay far below 2^44), stable while the stack grows or shrinks, and new when the slot holds another item,
    /// so a shortcut-bar binding follows the stack. (inferred)
    /// </summary>
    public static long MakeItemGuid(ushort slotIndex, uint ro1ItemId) => (1L << 44) | ((long)slotIndex << 24) | (ro1ItemId & 0xFF_FFFFL);

    /// <summary>Whether an itemGuid is one of <see cref="MakeItemGuid"/>.</summary>
    public static bool IsItemGuid(long guid) => (guid & ~((1L << 44) - 1)) == 1L << 44;

    /// <summary>The client index a <see cref="MakeItemGuid"/> guid holds.</summary>
    public static ushort ItemGuidIndex(long guid) => (ushort)((guid >> 24) & 0xF_FFFF);

    /// <summary>
    /// rAthena's facing (path.hpp enum directions: 0 north, 1 north-west, 2 west ... 7 north-east, counter-clockwise)
    /// as an RO3 facing in degrees (0 = +z, clockwise toward +x). RO1 +y is RO3 +z (<see cref="RathenaLink.ToRo3"/>).
    /// </summary>
    public static float Ro1DirToRo3Face(int ro1Dir) => ((8 - (ro1Dir & 7)) & 7) * 45f;
}
