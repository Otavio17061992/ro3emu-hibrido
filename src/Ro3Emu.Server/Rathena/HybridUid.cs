namespace Ro3Emu.Server.Rathena;

/// <summary>
/// Entity ids of rAthena units mirrored to the RO3 client. Bit 50 | bit 49 (0x0006_0000_0000_0000) stays below 2^53,
/// which the client keeps exact (unit ids pass through a double array, LC_InteractManager m_kShareMemory), and is
/// outside every native RO3 id range (1L &lt;&lt; 40 .. 52: CompanionUnit has bit 50 with bit 49 clear, the war machines
/// and siege bags stay below 2^50, TowerPetUnit starts at 2^51). The low 32 bits hold the rAthena AID as it is; bits
/// 32..39 are left for later hybrid kinds (0 is a unit).
/// </summary>
public static class HybridUid
{
    public const long Base = (1L << 50) | (1L << 49);
    public const long NamespaceMask = ~((1L << 40) - 1);

    public static long FromAid(uint aid) => Base | aid;

    public static bool IsHybrid(long uid) => (uid & NamespaceMask) == Base;

    public static uint ToAid(long uid) => (uint)(uid & 0xFFFF_FFFFL);

    /// <summary>
    /// rAthena's facing (path.hpp enum directions: 0 north, 1 north-west, 2 west ... 7 north-east, counter-clockwise)
    /// as an RO3 facing in degrees (0 = +z, clockwise toward +x). RO1 +y is RO3 +z (<see cref="RathenaLink.ToRo3"/>).
    /// </summary>
    public static float Ro1DirToRo3Face(int ro1Dir) => ((8 - (ro1Dir & 7)) & 7) * 45f;
}
