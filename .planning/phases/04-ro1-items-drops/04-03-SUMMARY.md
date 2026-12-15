---
phase: 04-ro1-items-drops
plan: 03
executor: claude
status: complete
requirements: [ITEM-01, ITEM-02, ITEM-03]
commit: acf33e6
---

# 04-03 Summary — HybridInventory: floor drops, bag/zeny/weight sync and item use

## What was built

### `HybridUid`
New members:
- `FloorItemBit` (1L << 32) and `KindMask`;
- `FromFloorItem`, `IsFloorItem` and `ToItemAid`;
- `IsUnit` (kind 0);
- `MakeItemGuid(slotIndex, ro1ItemId)`, which is `(1L << 44) | (index << 24) | (id & 0xFFFFFF)`;
- `IsItemGuid` and `ItemGuidIndex`.

### `Game/Character/IHybridInventory.cs`
This is thinner than the plan; see "Deviations" below. Members: `OwnsInventory`, `ItemsOf`, `ZenyOf` and `TryUseItemAsync`.

### `Rathena/HybridInventory.cs` and `HybridInventory.Sync.cs`
The class has 7 dependencies and implements `INpcInteractionHandler` with `Order = -100`. It keeps loop-owned state per account: slots, a staging list, zeny, weight and floor drops.

**Floor drops**
- 0x0ADD becomes an `EntityType 2` box of `HybridItemMap.DropNpcTemplateId`.
- It is placed on the RO3 floor at `ToRo3` plus a sub-cell offset of `(sub - 6) × 0.1 m`, and named after the mapped RO3 item, with `xN` when stacked.
- 0x00A1 makes it leave.
- Drops are replayed on Scene.Loaded and Scene.Resync, forgotten on a warp or disconnect, and cleared per scene on Leaving.

**Picking up**
- A 32700 on a drop calls `player.PickUpItem` and replies `NpcInteractionRsp`: 0, or `NpcMissing` when the drop is unknown or on another scene.
- A 31029 lock on a drop does the same, through `HybridCombat.FloorItemLocked`.

**Inventory**
- 0x0B08..0x0B0B with invType 0 only. The list is staged and swapped in whole on 0x0B0B.
- 0x0A37 adds the delta and records a 31322 pickup toast. Results 2, 4, 5 and 7 show a "cannot carry" notice.
- 0x07FA and 0x00AF subtract.
- 0x01C8 sets the remaining count. A failure forces a full 5009.

**Zeny and weight**
- SP_ZENY feeds `Currency[Zeny]`. Before the first 0x00B1 the value comes from `RathenaChar.Money`.
- SP_WEIGHT and SP_MAXWEIGHT show a notice when the 50% or 90% band changes (as a `GmCommands.ReplyAsync` chat line).

**Projection to RO3**
`ItemsOf` builds RO3 `InvItem`s fresh on every call; they are never stored. Each item gets:
- its entry from `HybridItemMap.Resolve`;
- its pack from `CharacterInventoryService.ConfigPack` (via the `ItemConfig` view);
- for equipment: stack 1 and appraise = 1;
- for worn gear, its grid from the equip_pos bits: HAND_R→1, HAND_L→2, ARMOR→3, GARMENT→4, SHOES→5, ACC_L 0x80→6, ACC_R 0x08→7.

Worn headgear has no RO3 grid and is left out.

**Item use**
- `TryUseItemAsync` checks that the guid is a live slot whose guid still matches (otherwise `ItemMissing`), that the player is alive (`UseWhileDead`), and that the RO1 type is usable (otherwise `FeatureUnavailable`).
- It sends one 0x0439 per request and replies `ItemUseResp { Result 0, ItemCount 1, ItemId = mapped }` with no cooldown.

**Publishing**
- `PublishAsync` runs once per tick and sends `SyncItemsAsync`, `SyncEquipmentAsync`, the 31322 pickup toast (not while loading) and any notice.

### Wiring
- **`HybridSync`** (14 dependencies, below 15):
  - `Initialize` sets `characterService.HybridItems` and `combat.FloorItemLocked`;
  - `DispatchItem` routes the item events;
  - `SelfChange.Inventory` is published once per tick;
  - the warp, disconnect, cleanup and scene hooks call the matching inventory methods.
- **`CoreComposition`** registers `HybridInventory` as a singleton and as an `INpcInteractionHandler`.
- **`HybridCombat.OnLock`** handles a floor-item uid, and attacks only on `IsUnit` uids.

**Native hooks** (all of them do nothing when `HybridItems` is null):
- `CharacterService.BuildItems` uses `ItemsOf ?? session.Items`, always includes pack 1 in hybrid mode, and overrides zeny.
- `BuildEquip` returns the profile's plans plus rAthena's worn gear only.
- New `CharacterService.BagItems(session)`, used by `ShortcutBarSaveAsync` (31336) and `QuickUseSaveAsync` (31314) to validate against rAthena's bag. Their preferences still persist through `CommitBagAsync` (the `bag_state` blob only; no `items` rows).
- `UseItemCoreAsync` is now a small wrapper: the hybrid path first, then `UseOwnItemAsync` (the old body). It covers 31323, 31337 and auto-use.
- 31301 Sort in hybrid mode replies 0 and resyncs, with no SQLite write.
- These requests are refused with `FeatureUnavailable` in hybrid mode: 31400 Equip and 31335 cart transfer. The GM clear-bag command returns a message instead.

## Deviations from the plan

- **Synthetic items instead of a hybrid `BuildItems`/`BuildEquip`.**
  - The native builders keep doing the work (`FullPack`, `ItemInfo`, shortcut/quick-use/medicine preferences, `ResendItemsWholeIfNeeded`) over the list `ItemsOf` returns.
  - So `IHybridInventory` has 4 members instead of 10.
  - `TrySaveShortcutAsync`, `TrySaveQuickUseAsync`, `TrySortAsync`, `TryEquipAsync`, `TryTransferCartAsync` and `TryClearBagAsync` became `OwnsInventory`/`BagItems` checks inside the native handlers.
- **Accessory bits:** corrected to EQP_ACC_L 0x80 → grid 6 and EQP_ACC_R 0x08 → grid 7, as in rAthena `common/mmo.hpp`.
- **A5 / A6 were not verified live.** I could not run the RO3 client, so these need a live check:
  - ~~whether the `400024` box shows its F/click interaction and sends 32700~~: verified live, it does (a pickup reached rAthena, which answered 0x0A37 result 2, overweight). The box (a pile of crates) looked odd, so the default drop is now `400039` (`fx_collectlight_01`, a ground glow, same zero-condition collect interaction 40003901);
  - whether a click on it sends 31029, which is also handled;
  - whether the client honors `ItemCd = 0` for Beginner Potion (`_iCD` 30 s in `ItemConfig`);
  - whether Fly Wing and Butterfly Wing send 31323 directly.

## Verification

- Release build: 0 C# warnings (the only warnings on a full rebuild are protoc "unused import" lines, which were there before).
- Hybrid filter plus ConfigViewTests: 192 passed, 3 skipped.
- Full `Category!=Slow` run: ConfigViewTests failed once. That failure was mine, from reading `"_iType"` by name, and was fixed with the `ItemConfig` view. The other two failures, `DbWriterFaultTests.AGameWriteQueuedDuringUpkeep…` and `AuctionTests.ALotThatEndsWhileTheServerIsDown…`, passed when run alone. They are timing-dependent and unrelated.
- `dotnet format whitespace --verify-no-changes`: clean.

## Notes for 04-04

- **Loopback test flow:**
  1. Log in hybrid.
  2. The fake server sends 0x0B08, 0x0B09, 0x0B0A and 0x0B0B with invType 0.
  3. Expect 5009 with pack 1 holding the mapped entries, and `Currency[ZenyId]` = the `CHARACTER_INFO` money until a 0x00B1 SP_ZENY changes it.
- **Item guids:** use `HybridUid.MakeItemGuid(index, ro1Id)` for the guids in 31323/31336. The index is the **client index** (slot + 2) exactly as sent in the lists.
- **Use:** a 31323 should make the fake server receive 0x0439 `(index, AID)` and the client receive `ItemUseResp` result 0. Answering 0x01C8 (own AID, remaining N) then updates the stack in the next 5009, and remaining 0 removes it.
- **Invalid use:** a stale or forged guid gives `ItemMissing`; a non-usable RO1 type (for example IT_ETC 3) gives `FeatureUnavailable`.
- **Drops:**
  - 0x0ADD on a calibrated map gives a 31037 with uid `HybridUid.FromFloorItem(itaid)`, `EntityType 2` and template `DropNpcTemplateId`.
  - A 32700 with that `npc_uid` should make the fake server receive 0x0362, or a 0x035F first when the character is more than 2 cells away.
  - 0x00A1 gives a 31037 leave.
- **Cart and storage:** invType 1 or 2 lists must not change 5009.
- **Non-hybrid servers:** `CharacterService.HybridItems` stays null.
- **Native item use:** `UseOwnItemAsync` holds the old logic, so the native item-use tests cover it unchanged.

## Addendum (after live test): equip, unequip and dismantle bridged

Asked for by the user after a live test, in which the equipment window could not wear the dropped dagger or shirt.

**31400 equip / unequip** (`HybridInventory.Gear.cs`)
- Requests go to rAthena:
  - equip: `CZ_REQ_WEAR_EQUIP` 0x0998 (8 bytes: index, uint32 position). The position is the grid's equip bit when the piece allows it, else the piece's own location.
  - unequip: `CZ_REQ_TAKEOFF_EQUIP` 0x00AB (4 bytes: index).
- `EquipItemOprResp` is sent **after** rAthena answers, via the new events:
  - `EquipAckEvent` (0x0999, result 0 = ok; 1 is FAILLEVEL → `ErrLevelNeed`, 2 is FAIL → `ErrJobNeed`);
  - `UnequipAckEvent` (0x099A, flag 0 = ok).
- Each ack sets the slot's `WearState`, and 5009/5007 go out before the reply.
- Immediate refusals:
  - `ItemMissing` (stale guid);
  - `NotEquipment` (an RO1 non-equipment slot);
  - `Parameter` (equipping a worn piece or taking off one in the bag);
  - `UseWhileDead`.

**31327 dismantle**
- RO1 has no dismantling, so `EquipmentService.DecomposeAsync` asks `IHybridInventory.TryDropItems`, which sends `CZ_ITEM_THROW` 0x0363 (index, amount) for each stack.
- rAthena answers 0x00AF (the bag shrinks) and 0x0ADD (the item lies on the ground and can be picked up again).
- Worn pieces → `ItemMissing`; nothing to drop → `NothingToDismantle`.

**Other changes**
- `IHybridInventory` gained `TryEquipAsync` and `TryDropItems`.
- `RathenaPlayer` gained `EquipItem`, `UnequipItem` and `DropItem`, plus the parsers `TryParseEquipAckPacket` and `TryParseUnequipAckPacket`.

**For 04-04:** `HybridInventoryTests.PotionUseVia31323...` still expects 31400 to answer `FeatureUnavailable`. Equipping a Jellopy now answers `NotEquipment` (659); 31335 cart transfer still answers `FeatureUnavailable`. Please also add:
- an equip test: 31400 → fake server sees 0x0998; the fake server answers 0x0999 result 0 → client gets 5007 with the piece, then `EquipItemOprResp` result 0;
- an unequip test: 0x00AB / 0x099A;
- a dismantle test: 31327 → 0x0363.
