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

/// <summary>
/// Combat constants of rAthena PACKETVER 20200401. The status ids of ZC_PAR_CHANGE 0x00B0 come from map.hpp
/// <c>enum _sp</c> (SP_SPEED 0 ... SP_HP 5, SP_MAXHP 6, SP_SP 7, SP_MAXSP 8). The action types of ZC_NOTIFY_ACT 0x08C8
/// come from clif.hpp <c>enum e_damage_type</c>.
/// </summary>
public static class RathenaEvents
{
    public const ushort SpHp = 5;    // SP_HP
    public const ushort SpMaxHp = 6; // SP_MAXHP
    public const ushort SpSp = 7;    // SP_SP
    public const ushort SpMaxSp = 8; // SP_MAXSP

    // Progression ids of map.hpp enum _sp (verified in rAthena src/map/map.hpp, PACKETVER 20200401). rAthena names the
    // attack pair SP_ATK1/SP_ATK2. Levels, points and derived stats come as ZC_PAR_CHANGE 0x00B0, EXP as
    // ZC_LONGLONGPAR_CHANGE 0x0ACB (clif.cpp clif_updatestatus), STR..LUK as ZC_COUPLESTATUS 0x0141, the SP_U* costs
    // as ZC_STATUS_CHANGE 0x00BE.
    public const ushort SpBaseExp = 1, SpJobExp = 2, SpStatusPoint = 9, SpBaseLevel = 11, SpSkillPoint = 12;
    public const ushort SpStr = 13, SpAgi = 14, SpVit = 15, SpInt = 16, SpDex = 17, SpLuk = 18;
    public const ushort SpNextBaseExp = 22, SpNextJobExp = 23, SpWeight = 24, SpMaxWeight = 25;
    public const ushort SpUStr = 32, SpUAgi = 33, SpUVit = 34, SpUInt = 35, SpUDex = 36, SpULuk = 37;
    public const ushort SpAttack1 = 41, SpAttack2 = 42, SpMatk1 = 43, SpMatk2 = 44, SpDef1 = 45, SpDef2 = 46;
    public const ushort SpMdef1 = 47, SpMdef2 = 48, SpHit = 49, SpFlee1 = 50, SpFlee2 = 51, SpCritical = 52, SpAspd = 53;
    public const ushort SpJobLevel = 55;

    /// <summary>ZC_NOTIFY_EFFECT 0x019B effect ids (clif.hpp e_notify_effect NOTIFYEFFECT_BASE_LEVEL_UP 0,
    /// NOTIFYEFFECT_JOB_LEVEL_UP 1; pc.cpp pc_checkbaselevelup / pc_checkjoblevelup).</summary>
    public const uint EffectBaseLevelUp = 0, EffectJobLevelUp = 1;

    /// <summary>Whether a 0x00B0/0x00B1/0x0ACB status id is a progression value the bridge mirrors. SP_HP..SP_MAXSP stay
    /// with <see cref="PlayerVitalsChangedEvent"/>.</summary>
    public static bool IsTrackedProgressionParam(ushort varId) => varId is SpBaseExp or SpJobExp or SpStatusPoint or SpBaseLevel
        or SpSkillPoint or (>= SpStr and <= SpLuk) or SpNextBaseExp or SpNextJobExp or (>= SpAttack1 and <= SpAspd) or SpJobLevel;

    /// <summary>CZ_REQUEST_ACT2 0x0437 action byte (clif.cpp clif_parse_ActionRequest_sub): DMG_NORMAL hits once,
    /// DMG_REPEAT keeps attacking.</summary>
    public const byte ActAttackOnce = 0, ActAttackRepeat = 7;

    /// <summary>e_damage_type DMG_CRITICAL, DMG_LUCY_DODGE and DMG_MULTI_HIT_CRITICAL.</summary>
    public const byte DmgCritical = 10, DmgLuckyDodge = 11, DmgMultiHitCritical = 13;

    /// <summary>
    /// Whether a 0x08C8 action type is a hit. DMG_PICKUP_ITEM 1, DMG_SIT_DOWN 2 and DMG_STAND_UP 3 travel in the same
    /// packet but are not combat. DMG_TOUCH 12 is a skill touch, also not a hit. A miss is DMG_NORMAL with damage 0
    /// (battle.cpp leaves the type alone and zeroes the damage).
    /// </summary>
    public static bool IsCombatAction(byte actionType) => actionType is 0 or 4 or 5 or 6 or 7 or 8 or 9 or 10 or 11 or 13 or 14;
}

/// <summary>
/// ZC_NOTIFY_ACT 0x08C8, 34 bytes (packets.hpp PACKET_ZC_NOTIFY_ACT, PACKETVER >= 20131223): srcID 2, targetID 6,
/// serverTick 10, srcSpeed 14, dmgSpeed 18, damage 22, isSPDamage 26, div 27 (uint16), type 29, damage2 30. Damage2 is
/// the left hand of a dual-wielding assassin; div is the number of hits.
/// </summary>
public sealed record ActionPerformedEvent(uint SrcId, uint TargetId, uint ServerTick, int SrcSpeed, int DmgSpeed, int Damage,
    bool IsSpDamage, short Div, byte ActionType, int Damage2) : RathenaEvent;

/// <summary>ZC_HP_INFO 0x0977, 14 bytes (clif.cpp clif_monster_hp_bar): id, hp, maxHp of a mob the player hit or targets.</summary>
public sealed record MonsterHpUpdatedEvent(uint Aid, int Hp, int MaxHp) : RathenaEvent;

/// <summary>ZC_PAR_CHANGE 0x00B0, 8 bytes: varID, count. Only <see cref="RathenaEvents.SpHp"/> .. <see cref="RathenaEvents.SpMaxSp"/> are queued.</summary>
public sealed record PlayerVitalsChangedEvent(ushort VarId, int Value) : RathenaEvent;

/// <summary>ZC_RESURRECTION 0x0148, 8 bytes: gid, type. Sent by status_revive and by pc_respawn when its warp fails.</summary>
public sealed record UnitResurrectedEvent(uint Aid, short Type) : RathenaEvent;

/// <summary>ZC_ATTACK_FAILURE_FOR_DISTANCE 0x0139, 16 bytes: targetAID, target x/y, own x/y, current attack range.</summary>
public sealed record AttackFailedDistanceEvent(uint TargetAid, short TargetX, short TargetY, short PlayerX, short PlayerY,
    short AttackRange) : RathenaEvent;

/// <summary>
/// ZC_STATUS 0x00BD, 44 bytes (packets.hpp PACKET_ZC_STATUS, clif.cpp clif_initialstatus): point 2, str..luk with the
/// cost of their next point 4..15, attPower 16, refiningPower 18, max_mattPower 20, min_mattPower 22, itemdefPower 24,
/// plusdefPower 26, mdefPower 28, plusmdefPower 30, hit 32, flee 34, plusflee 36, critical 38, ASPD 40 (amotion).
/// </summary>
public sealed record FullStatusLoadedEvent(ushort StatusPoints, byte Str, byte NeededStr, byte Agi, byte NeededAgi, byte Vit, byte NeededVit,
    byte Int, byte NeededInt, byte Dex, byte NeededDex, byte Luk, byte NeededLuk, short Atk1, short Atk2, short Matk1, short Matk2,
    short Def1, short Def2, short Mdef1, short Mdef2, short Hit, short Flee1, short Flee2, short Crit, short Aspd) : RathenaEvent;

/// <summary>ZC_COUPLESTATUS 0x0141, 14 bytes: statusType (SP_STR..SP_LUK), base value, bonus from equipment and status.</summary>
public sealed record CoupleStatusChangedEvent(uint StatusType, int BaseValue, int BonusValue) : RathenaEvent;

/// <summary>ZC_STATUS_CHANGE 0x00BE, 5 bytes: SP_USTR..SP_ULUK, points the next raise of that stat costs.</summary>
public sealed record StatusUpgradeCostChangedEvent(ushort StatusId, byte NeededPoints) : RathenaEvent;

/// <summary>ZC_STATUS_CHANGE_ACK 0x00BC, 6 bytes: the answer to CZ_STATUS_CHANGE 0x00BB (pc.cpp pc_statusup).</summary>
public sealed record StatusChangeAckEvent(ushort StatusId, bool Ok, byte Value) : RathenaEvent;

/// <summary>A progression value of ZC_PAR_CHANGE 0x00B0, ZC_LONGPAR_CHANGE 0x00B1 or ZC_LONGLONGPAR_CHANGE 0x0ACB.</summary>
public sealed record StatParamChangedEvent(ushort VarId, long Value) : RathenaEvent;

/// <summary>ZC_NOTIFY_EFFECT 0x019B, 10 bytes: aid, effectId (see <see cref="RathenaEvents.EffectBaseLevelUp"/>).</summary>
public sealed record UnitEffectEvent(uint Aid, uint EffectId) : RathenaEvent;

/// <summary>
/// A line rAthena shows the player itself: ZC_NOTIFY_PLAYERCHAT 0x008E (clif.cpp clif_displaymessage, the answers of
/// an @command, and the echo of the player's own chat) or ZC_NPC_CHAT 0x02C1 (clif_messagecolor).
/// </summary>
public sealed record ChatReplyEvent(string Text) : RathenaEvent;
