namespace Ro3Emu.Server.Rathena;

/// <summary>
/// The objecttype byte of the rAthena unit packets (clif.cpp clif_bl_type). Mobs with a player sprite and NPCs with a
/// player sprite that walk are sent as <see cref="Pc"/>; NPCs with a mob sprite as <see cref="NpcMobSprite"/>.
/// </summary>
public enum RathenaUnitKind : byte
{
    Pc = 0x0,
    DisguisedPc = 0x1,
    Item = 0x2,
    Skill = 0x3,
    Chat = 0x4,
    Mob = 0x5,
    Npc = 0x6,
    Pet = 0x7,
    Homunculus = 0x8,
    Mercenary = 0x9,
    Elemental = 0xA,
    NpcMobSprite = 0xC,
    MobAbr = 0xD,
    MobBionic = 0xE,
}

/// <summary>
/// A unit the rAthena map server shows around the player, as packet_spawn_unit (0x09FE), packet_idle_unit (0x09FF) or
/// packet_unit_walking (0x09FD) of PACKETVER 20200401 carry it. <see cref="Dir"/> is rAthena's path.hpp
/// <c>enum directions</c>: 0 north, then counter-clockwise (1 north-west, 2 west ... 7 north-east). Speed is ms per
/// cell. MaxHp/Hp are -1 while the mob is unhurt (clif.cpp: sent only with monster_hp_bars_info and HP below max).
/// </summary>
public sealed record RathenaUnit(
    uint Aid, RathenaUnitKind Kind, int Job, string Name, int X, int Y, int Dir, int Speed, int Level, int Hp, int MaxHp,
    bool IsBoss, bool IsWalking, int ToX, int ToY, byte State)
{
    /// <summary>packet_idle_unit state: 1 dead.</summary>
    public bool Dead => State == 1;

    public bool IsMob => Kind is RathenaUnitKind.Mob or RathenaUnitKind.MobAbr or RathenaUnitKind.MobBionic;

    public bool IsNpc => Kind is RathenaUnitKind.Npc or RathenaUnitKind.NpcMobSprite;
}

/// <summary>What a <see cref="RathenaPlayer"/> reader saw, queued for the game loop (Rathena.HybridSync drains it).</summary>
public abstract record RathenaEvent;

/// <summary>A unit came into sight (0x09FE, 0x09FF) or started walking (0x09FD, also for a unit already seen) on <paramref name="Map"/>.</summary>
public sealed record UnitEnteredEvent(string Map, RathenaUnit Unit) : RathenaEvent;

/// <summary>ZC_NOTIFY_MOVE 0x0086: AID, MoveData[6], moveStartTime. Commented out in rAthena's packets.hpp (walks go as 0x09FD).</summary>
public sealed record UnitMovedEvent(string Map, uint Aid, int FromX, int FromY, int ToX, int ToY, uint MoveStartTime) : RathenaEvent;

/// <summary>ZC_STOPMOVE 0x0088 of another unit: AID, xPos, yPos.</summary>
public sealed record UnitStoppedEvent(string Map, uint Aid, int X, int Y) : RathenaEvent;

/// <summary>ZC_NOTIFY_VANISH 0x0080: 0 out of sight, 1 died, 2 logged out, 3 teleported, 4 trick dead.</summary>
public sealed record UnitVanishedEvent(uint Aid, byte VanishType) : RathenaEvent;

/// <summary>A name answer: 0x0095, 0x0195, 0x0A30 or 0x0ADF.</summary>
public sealed record UnitNameUpdatedEvent(uint Aid, string Name) : RathenaEvent;

/// <summary>ZC_NPCACK_MAPMOVE 0x0091: rAthena moved the character (portal, @warp, Kafra).</summary>
public sealed record PlayerWarpedEvent(RathenaChar Character) : RathenaEvent;

/// <summary>The map server connection ended (EOF, broken framing, socket error, or disposal).</summary>
public sealed record PlayerDisconnectedEvent(string Reason) : RathenaEvent;
