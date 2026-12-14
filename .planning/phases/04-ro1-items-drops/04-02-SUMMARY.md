---
phase: 04-ro1-items-drops
plan: 02
executor: claude
status: complete
requirements: [ITEM-01, ITEM-02, ITEM-03]
commit: 51b6cd8
---

# 04-02 Summary — rAthena drop, inventory and item use protocol

## Assumptions A1–A4 checked in `C:\Ragnarok\2_Server\src`

| # | Result | Source |
|---|--------|--------|
| A1 | `0x0362` is `parseable_packet(0x0362,6,clif_parse_TakeItem,2)` and `0x0439` is `parseable_packet(0x0439,8,clif_parse_UseItem,2,4)`, both in the PACKETVER > 20180307 block, the same block as our `0x035F`/`0x0437`. **`pc_takeitem` does not walk**: it returns false when the item is more than 2 cells away (`check_distance_bl(fitem, sd, 2)`), and `clif_parse_TakeItem` then answers `clif_additem(sd,0,0,6)` (0x0A37, index 0, result 6). | `clif_shuffle.hpp:4732`, `clif_packetdb.hpp:1410`, `pc.cpp:6197`, `clif.cpp:12005-12033` |
| A2 | `enum e_inventory_type` lives in **clif.cpp** (not packets.hpp): INVENTORY 0, CART 1, STORAGE 2, GUILD_STORAGE 3. | `clif.cpp:98-103` |
| A3 | 0x0A37 `count` is the amount added (`clif_additem(sd, i, amount, 0)` in `pc_additem`), result 0 means ok, and `Index` is `client_index(n)` (slot + 2), the same index the lists, 0x0439 and 0x01C8 use. | `clif.cpp:2838-2890`, `pc.cpp:6033,6064` |
| A4 | 0x01C8 is **15 bytes**: uint32 itemId since 20181121, with `amount` = the stack left (`pc_useitem` passes `amount - 1`) and `result` 1 = ok. **A success goes to the whole AREA**, so other players' potions arrive too and are filtered by AID. | `packets_struct.hpp:2577-2589`, `clif.cpp:4468-4496`, `pc.cpp:6513-6539` |

Two further facts came up while checking:
- `SP_ZENY = 20` (`map.hpp:501`).
- The item types are in `common/mmo.hpp` `enum item_types`.
- The equip bits are in `common/mmo.hpp` `enum equip_pos`, where **EQP_ACC_R = 0x08 and EQP_ACC_L = 0x80** (the research had them the other way round).

## What was built

- `RathenaProtocol.cs`:
  - manual lengths `0x0ADD 24`, `0x00A1 6`, `0x0B08/0B09/0B0A -1`, `0x0B0B 4`, `0x0A37 69`, `0x07FA 8`, `0x00AF 6`;
  - `0x01C8 15`, overriding the stale 13 from packetdb;
  - `0x0999 11` and `0x099A 9` (the wear/takeoff acks).
- `RathenaEvents.cs`:
  - constants `SpZeny`, `InvTypeInventory`, `It*` (item types), `PickupFailed` and `IsTrackedInventoryParam`;
  - records `FloorItemEnteredEvent`, `FloorItemVanishedEvent`, `InventoryStartEvent`, `RathenaNormalItem`, `RathenaEquipItem`, `InventoryNormalListEvent`, `InventoryEquipListEvent`, `InventoryEndEvent`, `InventoryItemAddedEvent`, `InventoryItemRemovedEvent`, `ItemUsedAckEvent` and `InventoryParamChangedEvent`, as the plan named them.
- `RathenaLink.cs`: `RathenaChar(..., int JobLevel = 1, int Money = 0)`.
- `RathenaPlayer.cs`:
  - `CharEntry.Money` is read from `CHARACTER_INFO` at o + 12;
  - `HandleProgressionPacket` passes unknown ids to `HandleInventoryPacket`;
  - SP_ZENY, SP_WEIGHT and SP_MAXWEIGHT become `InventoryParamChangedEvent` (zeny also updates `Character.Money`);
  - `FollowRo3` holds RO3 position reports while a pickup walk runs.
- `RathenaPlayer.Items.cs` (new):
  - `PickUpItem(uint itemAid, int x, int y)`. Within 2 cells it sends 0x0362 at once. Farther away it walks there with 0x035F, sends 0x0362 after `(cells - 2) × 210 ms`, and asks again every 300 ms after a result-6 refusal, for up to 2 s. A success or 0x00A1 ends the pickup. These timings are marked `(inferred)`.
  - `UseItem(ushort index)` sends 0x0439 with the index and the AID.
  - `HandleInventoryPacket` drops 0x01C8 acks whose AID is someone else's.
  - Pure parsers: `TryParseFloorItemPacket`, `TryParseFloorItemDisappearPacket`, `TryParseInventoryStartPacket`, `TryParseInventoryNormalListPacket` (34-byte entries from offset 5, up to the length field), `TryParseInventoryEquipListPacket` (67-byte entries), `TryParseInventoryEndPacket`, `TryParseItemPickupAckPacket`, `TryParseItemDeletePacket`, `TryParseItemThrowAckPacket` (DeleteType -1) and `TryParseUseItemAckPacket`.

## Verification

- Release build: 0 warnings.
- Hybrid filter (CodeShape | HookOrder | RathenaProtocol | HybridItemMap | HybridBridge | HybridCombat | HybridProgression | HybridLink): 147 passed, 1 skipped (`[ClientDataFact]`).
- `dotnet format whitespace --verify-no-changes`: clean.

## Notes for 04-04

- `PickUpItem` takes **three arguments** (ITAID plus the drop's RO1 cell), not one.
  - The fake server should see 0x0362 at once when the character is within 2 cells.
  - When farther, it should see a 0x035F first. The delayed 0x0362 uses `Task.Delay` on the player's `TimeProvider`, so a `FakeTimeProvider` can advance it.
- A refused pickup is 0x0A37 with index 0 and result 6. The player then retries while its 2 s window lasts.
- Build 0x01C8 with the **player's own AID** at offset 8. Any other AID is dropped by design.
- The list parsers read up to `min(buffer, length field)`. A trailing partial entry is ignored.
- `InventoryItemRemovedEvent.DeleteType` is -1 for 0x00AF.
