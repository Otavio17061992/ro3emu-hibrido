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

    /// <summary>SP_ZENY 20 of map.hpp enum _sp, sent as ZC_LONGPAR_CHANGE 0x00B1 (clif_updatestatus).</summary>
    public const ushort SpZeny = 20;

    /// <summary>clif.cpp enum e_inventory_type: INVTYPE_INVENTORY 0 (CART 1, STORAGE 2 and GUILD_STORAGE 3 reuse the same
    /// 0x0B08..0x0B0B packets).</summary>
    public const byte InvTypeInventory = 0;

    /// <summary>common/mmo.hpp enum item_types: IT_HEALING 0, IT_USABLE 2, IT_ETC 3, IT_ARMOR 4, IT_WEAPON 5, IT_CARD 6,
    /// IT_PETEGG 7, IT_PETARMOR 8, IT_AMMO 10, IT_DELAYCONSUME 11, IT_SHADOWGEAR 12, IT_CASH 18.</summary>
    public const byte ItHealing = 0, ItUsable = 2, ItEtc = 3, ItArmor = 4, ItWeapon = 5, ItCard = 6, ItPetEgg = 7, ItPetArmor = 8;
    public const byte ItAmmo = 10, ItDelayConsume = 11, ItShadowGear = 12, ItCash = 18;

    /// <summary>clif.cpp clif_parse_TakeItem answers a refused pickup with clif_additem(sd, 0, 0, 6): result 6, index 0.</summary>
    public const byte PickupFailed = 6;

    /// <summary>Whether a 0x00B0/0x00B1 status id belongs to the bag: zeny, weight and weight limit.</summary>
    public static bool IsTrackedInventoryParam(ushort varId) => varId is SpZeny or SpWeight or SpMaxWeight;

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

/// <summary>
/// packet_dropflooritem 0x0ADD, 24 bytes (clif.cpp clif_dropflooritem): ITAID 2, ITID 6, type 10, IsIdentified 12, xPos 13,
/// yPos 15, subX 17, subY 18, count 19, showdropeffect 21, dropeffectmode 22. Cells are RO1 cells of <paramref name="Map"/>.
/// </summary>
public sealed record FloorItemEnteredEvent(string Map, uint ItemAid, uint ItemId, ushort ViewType, bool Identified, short X, short Y,
    byte SubX, byte SubY, short Count) : RathenaEvent;

/// <summary>ZC_ITEM_DISAPPEAR 0x00A1, 6 bytes: ITAID (picked up by anyone, expired, or out of sight).</summary>
public sealed record FloorItemVanishedEvent(uint ItemAid) : RathenaEvent;

/// <summary>ZC_INVENTORY_START 0x0B08: a list of <see cref="InvType"/> follows (clif.cpp clif_inventoryStart).</summary>
public sealed record InventoryStartEvent(byte InvType) : RathenaEvent;

/// <summary>
/// NORMALITEM_INFO, 34 bytes: index 0 (client index, inventory slot + 2: clif.cpp client_index), ITID 2, type 6, count 7,
/// WearState 9 (ammo), slot 13 (4 cards), HireExpireDate 29, Flag 33 (bit 0 identified).
/// </summary>
public sealed record RathenaNormalItem(ushort Index, uint ItemId, byte ItemType, short Count, uint WearState, bool Identified);

/// <summary>
/// EQUIPITEM_INFO, 67 bytes: index 0, ITID 2, type 6, location 7, WearState 11 (0 = in the bag), RefiningLevel 15, slot 16,
/// HireExpireDate 32, bindOnEquipType 36, wItemSpriteNumber 38, option_count 40, option_data 41, Flag 66 (bit 0
/// identified, bit 1 damaged).
/// </summary>
public sealed record RathenaEquipItem(ushort Index, uint ItemId, byte ItemType, uint Location, uint WearState, byte Refine, bool Identified,
    bool Damaged);

/// <summary>packet_itemlist_normal 0x0B09: len 2, invType 4, then NORMALITEM_INFO entries from 5.</summary>
public sealed record InventoryNormalListEvent(byte InvType, IReadOnlyList<RathenaNormalItem> Items) : RathenaEvent;

/// <summary>packet_itemlist_equip 0x0B0A: len 2, invType 4, then EQUIPITEM_INFO entries from 5.</summary>
public sealed record InventoryEquipListEvent(byte InvType, IReadOnlyList<RathenaEquipItem> Items) : RathenaEvent;

/// <summary>ZC_INVENTORY_END 0x0B0B, 4 bytes: invType 2, flag 3. The list of that type is complete.</summary>
public sealed record InventoryEndEvent(byte InvType, byte Flag) : RathenaEvent;

/// <summary>
/// ZC_ITEM_PICKUP_ACK 0x0A37, 69 bytes (clif.cpp clif_additem): Index 2, count 4 (the amount added, not the stack:
/// pc.cpp pc_additem passes its <c>amount</c>), nameid 6, IsIdentified 10, IsDamaged 11, refiningLevel 12, slot 13,
/// location 29, type 33, result 34 (0 ok; <see cref="RathenaEvents.PickupFailed"/> for a refused pickup).
/// </summary>
public sealed record InventoryItemAddedEvent(ushort Index, ushort Count, uint ItemId, byte ItemType, uint Location, byte Refine, byte Result,
    bool Identified, bool Damaged) : RathenaEvent;

/// <summary>ZC_DELETE_ITEM_FROM_BODY 0x07FA (deleteType 2, index 4, count 6) or ZC_ITEM_THROW_ACK 0x00AF (index 2, count 4,
/// DeleteType -1): <see cref="Count"/> left the stack at <see cref="Index"/>.</summary>
public sealed record InventoryItemRemovedEvent(ushort Index, short Count, short DeleteType) : RathenaEvent;

/// <summary>
/// ZC_USE_ITEM_ACK 0x01C8, 15 bytes (clif.cpp clif_useitemack): index 2, itemId 4, AID 8, amount 12 (the stack left:
/// pc.cpp pc_useitem passes amount - 1), result 14 (1 ok). A success goes to the whole area, so <see cref="Aid"/> may be
/// another player's.
/// </summary>
public sealed record ItemUsedAckEvent(ushort Index, uint ItemId, uint Aid, short RemainingCount, bool Ok) : RathenaEvent;

/// <summary>Zeny (0x00B1 SP_ZENY), weight or weight limit (0x00B0 SP_WEIGHT / SP_MAXWEIGHT, in tenths).</summary>
public sealed record InventoryParamChangedEvent(ushort VarId, int Value) : RathenaEvent;

/// <summary>
/// ZC_REQ_WEAR_EQUIP_ACK 0x0999, 11 bytes (clif.cpp clif_equipitemack): index 2, wearLocation 4 (uint32), wItemSpriteNumber 8,
/// result 10. Result 0 is ITEM_EQUIP_ACK_OK since PACKETVER 20121205 (clif.hpp clif_equipitemack_flag: FAILLEVEL 1, FAIL 2).
/// </summary>
public sealed record EquipAckEvent(ushort Index, uint Location, byte Result) : RathenaEvent
{
    public const byte Ok = 0, FailLevel = 1, Fail = 2;
}

/// <summary>ZC_REQ_TAKEOFF_EQUIP_ACK 0x099A, 9 bytes (clif.cpp clif_unequipitemack): index 2, wearLocation 4 (uint32), flag 8,
/// which is 0 on success since PACKETVER 20110824 (the function inverts it).</summary>
public sealed record UnequipAckEvent(ushort Index, uint Location, bool Ok) : RathenaEvent;
