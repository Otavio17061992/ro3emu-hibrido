# Phase 4: RO1 Items & Drops - Research

**Researched:** 2026-12-14
**Domain:** rAthena `PACKETVER 20200401` floor drops, inventory, weight/zeny, and consumables bridged into RO3Emu (`5009`, `5007`, `31037`, `32700`, `31323`, `31336`, `31337`, `31322`)
**Confidence:** HIGH (packet wire layouts verified from preprocessed rAthena headers in `pp_out.txt` and `packet_lengths_20200401.txt`; RO3 bag/interaction/item tables verified in `src/Ro3Emu.Server` and `ro3emu-hibrido-data/config/*.json`; 6 small runtime/client checks explicitly flagged in Assumptions Log for Claude)

## Summary

Phase 4 completes the core `prt_fild08` RO1 hunting loop (`ITEM-01`, `ITEM-02`, `ITEM-03`): killing monsters in rAthena drops items onto the 3D ground (`0x0ADD`), players pick them up (`32700` → `0x0362`, removed on `0x00A1`), rAthena's authoritative inventory, worn gear, zeny, and weight synchronize into the RO3 bag UI (`0x0B08`–`0x0B0B`, `0x0A37`, `0x07FA`, `0x00AF`, `0x00B0`/`0x00B1` → `5009`/`5007` + `31322`), and drinking potions or using consumables from either the bag (`31323`) or the F1–F12 shortcut bar (`31337`) sends `CZ_USE_ITEM2` (`0x0439`) to rAthena without running native RO3 heal formulas or mutating SQLite `items`/`roles`.

Two high-impact protocol discoveries emerged from inspecting `pp_out.txt` (`PACKETVER 20200401`) against `packet_lengths_20200401.txt`:
1. **`0x01C8` (`ZC_USE_ITEM_ACK`) length mismatch**: `packet_lengths_20200401.txt:314` lists `0x01C8 13` (legacy `uint16 itemId`), whereas `PACKET_ZC_USE_ITEM_ACK` at `PACKETVER 20200401` (`pp_out.txt:24070-24082`) widens `itemId` to `uint32`, making the actual frame **15 bytes** (the exact same `packetdb` staleness already fixed for `0x01D7` in `RathenaProtocol.cs:58`). Overriding `0x01C8 => 15` in `RoPacketTable.Manual` prevents an immediate TCP stream desync on the first potion use.
2. **Inventory list opcodes and `invType` sharing**: `PACKETVER 20200401` uses `0x0B08` (`ZC_INVENTORY_START`), `0x0B09` (`NORMALITEM_INFO`, 34 bytes/item), `0x0B0A` (`EQUIPITEM_INFO`, 67 bytes/item), `0x0B0B` (`ZC_INVENTORY_END`), and `0x0A37` (`ZC_ITEM_PICKUP_ACK`, 69 bytes — **not** legacy `0x00A0`). Crucially, rAthena reuses `0x0B09`/`0x0B0A` for inventory (`invType == 0`), cart (`1`), and Kafra storage (`2`), so parsers MUST filter `invType == 0` now so Phase 5 Kafra storage cannot overwrite the bag.

On the RO3 side, every required architectural seam already exists cleanly: `HybridUid` (`HybridUid.cs:7-13`) explicitly reserved bits `32..39` for non-unit hybrid entity kinds (`kind = 1` gives `FromFloorItem(uint itemAid) = Base | (1L << 32) | itemAid`, still `< 2^53`), `FactionWorldService.World.cs:22-43,266-283` proves RO3 renders clickable ground drops as `EntityType = 2` (`UT_Npc`) entities handled via `INpcInteractionHandler` (`32700`), and `CharacterService.BuildItems` / `BuildEquip` (`CharacterService.Sync.cs:136,179`) plus `CharacterInventoryService.UseItemCoreAsync` (`CharacterInventoryService.Bag.cs:55`) mirror the exact `IHybridProgression` thin-boundary pattern established in Phase 3 while keeping `HybridSync` at **14 dependencies** (below `CodeShapeTests.ManyDependencies = 15`).

**Primary recommendation:** Split Phase 4 into 4 clean waves following `docs/hybrid/DIVISAO-IA.md`: **Plan 04-01 (Gemini)** creates the extensible `HybridItemMap` (RO1→RO3 item table + `<DataDir>/rathena/item_map.json` overrides + unit tests), **Plan 04-02 (Claude)** verifies `C:\Ragnarok\2_Server\src` assumptions (`A1`–`A6`) and implements the `PACKETVER 20200401` drop/inventory/use protocol & parsers, **Plan 04-03 (Claude)** implements `IHybridInventory`, `HybridInventory`, floor-drop mirroring (`31037`/`32700`), bag/zeny/weight sync (`5009`/`5007`/`31322`), consumable & shortcut bar bridging (`31323`/`31336`/`31337`), and live drop-click verification, and **Plan 04-04 (Gemini)** adds `FakeRathenaServer` item/drop builders, `RathenaProtocolTests` parser tests, `HybridInventoryTests` loopback suite, and full CI closure.

## Project Constraints (from `AGENTS.md` & `docs/hybrid/DIVISAO-IA.md`)

- **AI Work Split (`docs/hybrid/DIVISAO-IA.md`)**:
  - **Gemini**: planning, research, `HybridItemMap` data table + JSON overrides, loopback test fixtures, unit/integration tests, docs.
  - **Claude**: `PACKETVER 20200401` packet/struct confirmation against `C:\Ragnarok\2_Server\src`, `Rathena/` protocol/GameLoop/session state synchronization (`HybridInventory`, `HybridWorldMirror`, `HybridSync`), RO3 ground-drop client interaction verification (and `Ro3Emu.ClientHooks` only if native `NPCConfig` click proves insufficient).
- **Code quality & `CodeShapeTests` (`tests/Ro3Emu.Tests/CodeShapeTests.cs:14-41`)**:
  - `MaxMethodLines = 80` (`MethodsOver80Lines = 65`), `MaxClassDependencies = 20`, `ClassesWith15OrMoreDependencies = 25` (`ManyDependencies = 15`), `MaxGameClassLines = 2500`, `MaxLineLength = 200`, `NumericSendGameCalls = 0`, `NumericStatIndexers = 0`, `NumericRouteMaps = 0`.
  - Zero warnings in `Release` (`dotnet build -c Release`), no `#pragma warning disable` / `NoWarn` / `!` suppressions, `CA1707` (no underscores in public identifiers), `CA1848` (`[LoggerMessage]` source-generated logging).
  - Tests must NOT introduce `Task.Delay`, `ServerHost.Create`, or `ClearAllPools` (`CodeShapeTests` ratchets).
  - Synthetic test data only — never copy real client tables into tests.
  - `HookOrderTests` isolation: non-hybrid server (`RathenaLink.Enabled == false`) must leave `CharacterService.HybridItems == null` and never alter `Snapshots/hook-order.txt`.
- **Git & process safety**:
  - One AI edits at a time; short imperative English commits with **no tool attribution trailers**.
  - Never stop user-launched `Ro3Emu.Server`, Unity client, or rAthena processes; build with isolated `-p:OutDir` when the server exe is locked.

## Architectural Responsibility Map

| Capability | Primary Tier | Secondary Tier | Rationale |
|------------|-------------|----------------|-----------|
| Floor drop lifecycle (`0x0ADD`, `0x00A1`, `0x0362`) | `Rathena/` (`RathenaPlayer` + `HybridInventory` + `HybridWorldMirror`) | `Game/` (`INpcInteractionHandler` `32700`) | rAthena owns drop ownership, cell coordinates, and despawn; `HybridSync` drains events on `GameLoop` and emits per-session `31037` enter/leave without touching native `World` or `MonsterService`. |
| Inventory, worn gear, zeny & weight state (`0x0B08`–`0x0B0B`, `0x0A37`, `0x07FA`, `0x00AF`, `0x01C8`, `0x00B0`/`0x00B1`) | `Rathena/` (`HybridInventory`) | `Game/Character/` (`IHybridInventory` hook on `BuildItems`/`BuildEquip`) | rAthena is authoritative for every item stack, slot index, zeny, and weight; `HybridInventory` maintains a loop-owned per-account cache and projects `5009`/`5007` via `AutoSync` without mutating SQLite `items`/`roles`. |
| RO1→RO3 item ID & fallback mapping | `Rathena/` (`HybridItemMap`) | `<DataDir>/rathena/item_map.json` | Mirrors Phase 1 `HybridModelMap`: frozen built-in defaults for potions, wings, `prt_fild08` drops, cards, and beginner gear with operator JSON overrides and per-type safe fallbacks. |
| Consumable use & shortcut bar (`31323`, `31336`, `31337`, `31314`) | `Rathena/` (`HybridInventory`) | `Game/Character/` (`CharacterInventoryService.UseItemCoreAsync` + `RoleOperations`) | Intercepts bag and hotbar use before native `ApplyUseEffectsAsync` / SQLite commits, forwards `CZ_USE_ITEM2` (`0x0439`), and lets rAthena drive actual HP/SP recovery (`0x00B0`) and stack decrement (`0x01C8`). |
| Ground-drop 3D rendering & click UX | RO3 Client (`NPCConfig` + `NPCInteractConfig` `32700`) | `Ro3Emu.ClientHooks` (fallback only if needed) | Repurposing a zero-condition `EntityType = 2` box/chest `NPCConfig` (e.g. `400024` `model_npc_uibox0013d.prefab`) avoids client hooks if F/click sends `32700` cleanly; if direct 3D mouse click needs wiring, Claude can add a minimal `ClientHooks` patch. |

## Phase Requirements

| ID | Description | Research Support |
|----|-------------|------------------|
| **ITEM-01** | Parse rAthena floor item packets (`0x0ADD` enter, `0x00A1` disappear) and render clickable/interactable ground drops in RO3, forwarding pickup clicks to rAthena (`CZ_ITEM_PICKUP` `0x0362`). | `pp_out.txt:22090-22111` (`0x0ADD`, 24B), `pp_out.txt:27983-27987` (`0x00A1`, 6B), `packet_lengths_20200401.txt` (`0x0362`, 6B), `HybridUid` kind bit `1L << 32`, `FactionWorldService.World.cs:22-43` `EntityType=2` drop pattern, `INpcInteractionHandler` `32700`, `NPCConfig 400024` (`model_npc_uibox0013d.prefab`). |
| **ITEM-02** | Parse rAthena inventory, weight, and zeny packets (`PACKETVER 20200401` inventory lists, `0x0A37` add, `0x00AF`/`0x07FA` remove, parameter updates for weight/zeny) and sync mapped RO1 items into the RO3 bag UI (`5009`/`5007`). | `pp_out.txt:21903-22077,22680-22736,28190-28203` (`0x0B08`/`0x0B09` 34B entries/`0x0B0A` 67B entries/`0x0B0B` 4B/`0x0A37` 69B/`0x07FA` 8B/`0x00AF` 6B), `SpZeny=20` (`0x00B1`), `SpWeight=24`/`SpMaxWeight=25` (`0x00B0`), `CharacterService.Sync.cs:136-192` (`5009`/`5007` invariants), verified RO3 `ItemConfig` IDs for `HybridItemMap`. |
| **ITEM-03** | Bridge RO3 item usage (`31323` `ItemUse`) to rAthena (`CZ_USE_ITEM` `0x0439`) so RO1 potions/consumables heal HP/SP and decrement quantity via rAthena. | `packet_lengths_20200401.txt` (`0x0439`, 8B), `pp_out.txt:21805,24070-24082` (`0x01C8`, **15B** override required!), `CharacterInventoryService.Bag.cs:55-166` (`UseItemCoreAsync` covering `31323` & `31337`), `CharacterService.RoleOperations.cs:162,343-376` (`31314`, `31336`, `31337`), verified `lv=1, use=1` RO3 potion IDs (`1000000`–`1000003`, `1001000`, `1002001`). |

## Standard Stack

No new external NuGet packages are required; Phase 4 uses the existing .NET 10 / `Ro3Emu.Server` stack (`System.Buffers.Binary`, `System.Collections.Frozen`, `System.Text.Json`, `Google.Protobuf`, `Romsg`, `xUnit`).

### Key Existing Components Reused
| Component | Location | Role in Phase 4 |
|-----------|----------|-----------------|
| `RoPacketTable` / `Pkt` | `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs` | Add Phase 4 manual lengths (notably `0x01C8 => 15`!) so `RoPacketTable.Empty` and live connections frame every drop/inventory/use packet accurately. |
| `HybridUid` | `src/Ro3Emu.Server/Rathena/HybridUid.cs` | Extend with kind `1` (`FloorItemBit = 1L << 32`): `FromFloorItem(uint itemAid)`, `IsFloorItem(long uid)`, `ToItemAid(long uid)` (all `< 2^53`). |
| `HybridModelMap` (pattern) | `src/Ro3Emu.Server/Rathena/HybridModelMap.cs` | Template for `HybridItemMap` (`FrozenDictionary<int, int>`, `<DataDir>/rathena/item_map.json`, per-type safe fallbacks, `GameData` validation). |
| `HybridWorldMirror` & `HybridTickBatch` | `src/Ro3Emu.Server/Rathena/HybridWorldMirror.cs` | Reuse `HybridTickBatch.Enters`/`Leaves` (`31037`) and `SendBatchAsync` so floor drops coalesce into the exact same tick-batched AOI frame as monsters and NPCs. |
| `HybridSync` | `src/Ro3Emu.Server/Rathena/HybridSync.cs` | Dispatch new item/drop events on `GameLoop`, post one inventory publish per tick, clear on disconnect/account cleanup, replay floor drops on `Scene.Loaded`/`Scene.Resync`. |
| `IHybridProgression` (pattern) | `src/Ro3Emu.Server/Game/Character/IHybridProgression.cs` | Template for `Game/Character/IHybridInventory.cs` wired as nullable `CharacterService.HybridItems`. |
| `INpcInteractionHandler` | `src/Ro3Emu.Server/Game/Messaging/INpcInteractionHandler.cs` | Ordered `32700` handler registry (`CharacterMessages.cs:20,75-79`); register `HybridInventory` at `Order = -100` (gated on `link.Enabled`). |

## Exact `PACKETVER 20200401` rAthena Packet Layouts

All byte offsets below are little-endian and verified verbatim against `c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt` and `c:\Ragnarok3\ro3emu-hibrido-data\rathena\packet_lengths_20200401.txt`.

### 1. Floor Drops (`ITEM-01`)

#### `0x0ADD` `packet_dropflooritem` — **24 bytes** `[VERIFIED: pp_out.txt:21624,22090-22111 & packet_lengths_20200401.txt:1155]`
Verbatim struct from `pp_out.txt:22090-22111`:
```c
struct packet_dropflooritem {
    int16 PacketType;       // offset  0 (2B) = 0x0ADD
    uint32 ITAID;           // offset  2 (4B) = floor item object AID
    uint32 ITID;            // offset  6 (4B) = RO1 item ID (nameid)
    uint16 type;            // offset 10 (2B) = item type / view
    uint8 IsIdentified;     // offset 12 (1B)
    int16 xPos;             // offset 13 (2B) = RO1 cell X
    int16 yPos;             // offset 15 (2B) = RO1 cell Y
    uint8 subX;             // offset 17 (1B) = sub-cell jitter X (0..12)
    uint8 subY;             // offset 18 (1B) = sub-cell jitter Y (0..12)
    int16 count;            // offset 19 (2B) = stack count on ground
    int8 showdropeffect;    // offset 21 (1B)
    int16 dropeffectmode;   // offset 22 (2B)
}; // total = 24 bytes
```

#### `0x00A1` `PACKET_ZC_ITEM_DISAPPEAR` — **6 bytes** `[VERIFIED: pp_out.txt:27983-27987 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_ITEM_DISAPPEAR {
    int16 packetType;       // offset 0 (2B) = 0x00A1
    uint32 itemAid;         // offset 2 (4B) = ITAID removed from floor
}; // total = 6 bytes
```

#### `0x0362` `CZ_ITEM_PICKUP2` (C→S) — **6 bytes** `[VERIFIED: packet_lengths_20200401.txt]` (handler offset flagged as **A1**)
- `0..1`: `ushort 0x0362`
- `2..5`: `uint32 itemAid` (`ITAID` from `0x0ADD`)

### 2. Inventory Lists & Mutations (`ITEM-02`)

#### `0x0B08` `PACKET_ZC_INVENTORY_START` — **variable (`-1`)** `[VERIFIED: pp_out.txt:22711-22725 & packet_lengths_20200401.txt:1175]`
```c
struct PACKET_ZC_INVENTORY_START {
    int16 packetType;       // offset 0 (2B) = 0x0B08
    int16 packetLength;     // offset 2 (2B)
    uint8 invType;          // offset 4 (1B) — 0 = INVTYPE_INVENTORY (verify enum in A2)
    char name[];            // offset 5..
};
```

#### `0x0B09` `packet_itemlist_normal` — **variable (`-1`), 5B header + N × 34B entries** `[VERIFIED: pp_out.txt:21631,21903-21941,22680-22687]`
Header: `int16 PacketType` (0), `int16 PacketLength` (2), `uint8 invType` (4).
Each `struct NORMALITEM_INFO` (**34 bytes**):
```c
struct NORMALITEM_INFO {
    int16 index;                // +0  (2B) = rAthena wire inventory index (used in 0x0439/0x07FA/0x00AF/0x01C8)
    uint32 ITID;                // +2  (4B) = RO1 item ID
    uint8 type;                 // +6  (1B) = IT_* item type
    int16 count;                // +7  (2B) = stack count
    uint32 WearState;           // +9  (4B) = ammo/arrow wear bitmask
    struct EQUIPSLOTINFO slot;  // +13 (16B) = uint32 card[4]
    int32 HireExpireDate;       // +29 (4B)
    uint8 Flag;                 // +33 (1B) = bit0 IsIdentified, bit1 PlaceETCTab
}; // total = 34 bytes
```

#### `0x0B0A` `packet_itemlist_equip` — **variable (`-1`), 5B header + M × 67B entries** `[VERIFIED: pp_out.txt:21644,21943-22000,22689-22696]`
Header: `int16 PacketType` (0), `int16 PacketLength` (2), `uint8 invType` (4).
Each `struct EQUIPITEM_INFO` (**67 bytes**):
```c
struct EQUIPITEM_INFO {
    int16 index;                // +0  (2B)
    uint32 ITID;                // +2  (4B)
    uint8 type;                 // +6  (1B)
    uint32 location;            // +7  (4B) = equippable EQP_* mask
    uint32 WearState;           // +11 (4B) = currently worn EQP_* mask (0 = in bag, != 0 = equipped!)
    uint8 RefiningLevel;        // +15 (1B)
    struct EQUIPSLOTINFO slot;  // +16 (16B) = uint32 card[4]
    int32 HireExpireDate;       // +32 (4B)
    uint16 bindOnEquipType;     // +36 (2B)
    uint16 wItemSpriteNumber;   // +38 (2B)
    uint8 option_count;         // +40 (1B)
    struct ItemOptions option_data[5]; // +41 (25B = 5 * (int16 index, int16 value, uint8 param))
    uint8 Flag;                 // +66 (1B) = bit0 IsIdentified, bit1 IsDamaged, bit2 PlaceETCTab
}; // total = 67 bytes
```

#### `0x0B0B` `PACKET_ZC_INVENTORY_END` — **4 bytes** `[VERIFIED: pp_out.txt:22729-22736 & packet_lengths_20200401.txt:1178]`
```c
struct PACKET_ZC_INVENTORY_END {
    int16 packetType;       // offset 0 (2B) = 0x0B0B
    uint8 invType;          // offset 2 (1B)
    char flag;              // offset 3 (1B)
}; // total = 4 bytes
```

#### `0x0A37` `PACKET_ZC_ITEM_PICKUP_ACK` — **69 bytes** `[VERIFIED: pp_out.txt:22033-22077 & packet_lengths_20200401.txt:1085]`
```c
struct PACKET_ZC_ITEM_PICKUP_ACK {
    int16 PacketType;       // offset  0 (2B) = 0x0A37
    uint16 Index;           // offset  2 (2B) = inventory wire index
    uint16 count;           // offset  4 (2B) = delta count added (verify in A3)
    uint32 nameid;          // offset  6 (4B) = RO1 item ID
    uint8 IsIdentified;     // offset 10 (1B)
    uint8 IsDamaged;        // offset 11 (1B)
    uint8 refiningLevel;    // offset 12 (1B)
    struct EQUIPSLOTINFO slot; // offset 13 (16B)
    uint32 location;        // offset 29 (4B)
    uint8 type;             // offset 33 (1B)
    uint8 result;           // offset 34 (1B) — 0 = PICKUP_OK, non-zero = failed (weight/full)
    int32 HireExpireDate;   // offset 35 (4B)
    uint16 bindOnEquipType; // offset 39 (2B)
    struct ItemOptions option_data[5]; // offset 41 (25B)
    uint8 favorite;         // offset 66 (1B)
    uint16 look;            // offset 67 (2B)
}; // total = 69 bytes
```

#### `0x07FA` `PACKET_ZC_DELETE_ITEM_FROM_BODY` — **8 bytes** `[VERIFIED: pp_out.txt:28197-28203 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_DELETE_ITEM_FROM_BODY {
    int16 packetType;       // offset 0 (2B) = 0x07FA
    int16 deleteType;       // offset 2 (2B)
    uint16 index;           // offset 4 (2B)
    int16 count;            // offset 6 (2B) = delta count removed
}; // total = 8 bytes
```

#### `0x00AF` `PACKET_ZC_ITEM_THROW_ACK` — **6 bytes** `[VERIFIED: pp_out.txt:28190-28195 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_ITEM_THROW_ACK {
    int16 packetType;       // offset 0 (2B) = 0x00AF
    uint16 index;           // offset 2 (2B)
    uint16 count;           // offset 4 (2B) = delta count removed
}; // total = 6 bytes
```

#### Zeny & Weight Parameters (`0x00B1` / `0x00B0` / `0x099D`)
- `SP_ZENY = 20`: arrives via `0x00B1` (`ZC_LONGPAR_CHANGE`, 8B, `int32` value) `[VERIFIED: 03-01-SUMMARY.md:34]`, and initial value is also in `0x099D` `CHARACTER_INFO` at `o + 12` (`int32 money`) `[VERIFIED: 03-01-SUMMARY.md:26]`.
- `SP_WEIGHT = 24`, `SP_MAXWEIGHT = 25`: already defined in `RathenaEvents.cs:85`; arrive via `0x00B0` (`ZC_PAR_CHANGE`, 8B, in tenths of a weight unit, e.g., `20000` = `2000.0`). Add `SpZeny = 20` and include `SpZeny`, `SpWeight`, `SpMaxWeight` in tracked parameter routing!

### 3. Consumables & Item Use (`ITEM-03`)

#### `0x0439` `CZ_USE_ITEM2` (C→S) — **8 bytes** `[VERIFIED: packet_lengths_20200401.txt]` (handler offsets flagged as **A1**)
- `0..1`: `ushort 0x0439`
- `2..3`: `ushort index` (wire inventory index from `0x0B09`/`0x0A37`)
- `4..7`: `uint32 AID` (`player.Character.AccountId`)

#### `0x01C8` `PACKET_ZC_USE_ITEM_ACK` — **15 bytes (CRITICAL OVERRIDE!)** `[VERIFIED: pp_out.txt:21805,24070-24082]`
```c
struct PACKET_ZC_USE_ITEM_ACK {
    int16 packetType;       // offset  0 (2B) = 0x01C8
    int16 index;            // offset  2 (2B) = inventory wire index
    uint32 itemId;          // offset  4 (4B) = RO1 item ID (4B in PACKETVER >= 20181121!)
    uint32 AID;             // offset  8 (4B) = character AID
    int16 amount;           // offset 12 (2B) = remaining stack count after use (verify in A4)
    uint8 result;           // offset 14 (1B) = 1 success, 0 fail (verify in A4)
}; // total = 15 bytes (packet_lengths_20200401.txt:314 erroneously lists 13!)
```

### Required `RoPacketTable.Manual` Additions (`RathenaProtocol.cs`)
- `0x0ADD => 24` (`packet_dropflooritem`)
- `0x00A1 => 6` (`PACKET_ZC_ITEM_DISAPPEAR`)
- `0x0B08 => -1` (`PACKET_ZC_INVENTORY_START`)
- `0x0B09 => -1` (`packet_itemlist_normal`)
- `0x0B0A => -1` (`packet_itemlist_equip`)
- `0x0B0B => 4` (`PACKET_ZC_INVENTORY_END`)
- `0x0A37 => 69` (`PACKET_ZC_ITEM_PICKUP_ACK`)
- `0x07FA => 8` (`PACKET_ZC_DELETE_ITEM_FROM_BODY`)
- `0x00AF => 6` (`PACKET_ZC_ITEM_THROW_ACK`)
- `0x01C8 => 15` (`PACKET_ZC_USE_ITEM_ACK` — **overrides stale `13` in `packet_lengths_20200401.txt`!**)
- Optional (for future / clean framing if rAthena emits them on equip/unequip): `0x0999 => 11` (`ZC_REQ_WEAR_EQUIP_ACK`), `0x099A => 9` (`ZC_REQ_TAKEOFF_EQUIP_ACK`).

## Architecture Patterns

### System Architecture Diagram

```
rAthena Map Server (PACKETVER 20200401)
  │  0x0ADD (drop) / 0x00A1 (vanish)
  │  0x0B08..0x0B0B (inv list) / 0x0A37 (add) / 0x07FA,0x00AF (del) / 0x01C8 (use ack)
  │  0x00B1 (SP_ZENY) / 0x00B0 (SP_WEIGHT, SP_MAXWEIGHT)
  ▼
RathenaPlayer (reader thread, pure TryParse* -> ConcurrentQueue<RathenaEvent>)
  ▼ EventsWaiting / 20Hz GameLoop Tick
HybridSync.Drain (GameLoop thread)
  ├── FloorDropEntered/Vanished ──► HybridInventory.ApplyDrop* ──► HybridTickBatch (31037) ──► RO3 Client
  ├── InventoryStart/Normal/Equip/End, ItemAdded/Removed/Used, Zeny/Weight
  │                               ──► HybridInventory.Apply*     ──► InventoryChange (once/tick)
  │                                                                   ├── 5009 ItemsSync (AutoSync)
  │                                                                   ├── 5007 EquipSync (AutoSync)
  │                                                                   ├── 31322 GetRewardNotify (pickup toast)
  │                                                                   └── BroadCastNotify (50%/90% weight warn)
  ▼
RO3 Client Actions (GameLoop)
  ├── 32700 NpcInteractionReq (HybridUid.IsFloorItem) ──► HybridInventory (INpcInteractionHandler, Order=-100)
  │                                                         └── player.PickUpItem(itemAid) [0x0362] + 32700 Result=0
  ├── 31323 ItemUseReq / 31337 ShortcutBarUseReq ──────► CharacterInventoryService.UseItemCoreAsync
  │                                                         └── HybridItems.TryUseItemAsync -> player.UseItem(idx, aid) [0x0439]
  ├── 31336 ShortcutBarSaveReq / 31314 QuickUseSaveReq ─► HybridItems validates against cached RO1 bag (no session.Items lookup)
  └── 31301 Sort / 31400 Equip / 31335 Transfer ───────► HybridItems blocks SQLite mutation (Sort echoes + resyncs 5009; others FeatureUnavailable)
```

### Pattern 1: Deterministic Lua-Safe Hybrid Item GUIDs
**What:** Encode rAthena's `(ushort Index, uint Ro1ItemId)` into a positive `< 2^53` `long` GUID:
```csharp
// Bit 44 marks hybrid item GUIDs (disjoint from SQLite ItemStore auto-increment IDs and < 2^53 for Lua double tables).
public static long MakeItemGuid(ushort slotIndex, uint ro1ItemId) =>
    (1L << 44) | ((long)slotIndex << 24) | (ro1ItemId & 0xFF_FFFFL);
```
**Why:**
- Stable while a stack grows (`0x0A37`) or shrinks (`0x01C8`/`0x07FA`/`0x00AF`), so a Red Potion bound to F1 (`31336`) stays bound across pickups and potion drinking!
- Automatically changes if a slot empties and later holds a different RO1 item ID, preventing stale hotbar clicks from firing the wrong item!
- Always verified against the account's live `Dictionary<ushort, HybridInvSlot>` before sending `0x0439`, so forged or stale GUIDs return `ErrorCodes.ItemMissing`.

### Pattern 2: `HybridItemMap` (Verified RO3 `ItemConfig` IDs & Safe Fallbacks)
Mirrors `HybridModelMap.cs` (`FrozenDictionary<int, int>`, optional `<DataDir>/rathena/item_map.json`, `GameData` existence check).

**CRITICAL CLIENT RULES verified in `ItemConfig.json` (`c:\Ragnarok3\ro3emu-hibrido-data\config\ItemConfig.json`):**
1. **RO1 healing/usable items (`IT_HEALING=0`, `IT_USABLE=2`, `IT_DELAYCONSUME=11`, `IT_CASH=18`) MUST map to RO3 items with `_iType == 2`, `_iIsUse == 1`, `_iLevelNeed <= 1`!**
   - Do **NOT** map RO1 Red Potion (`501`) to RO3 `1001102` ("Red Potion"), because `1001102` has `_iLevelNeed = 40` (blocks Lv.1 Novices client-side!). Map `501` Red Potion and `569` Novice Potion to **`1000000`** (`Beginner Potion`, `_iType=2, _iSubType=202, _iIsUse=1, _iLevelNeed=1`)!
   - Do **NOT** map RO1 edible foods (`Apple 512`, `Milk 519`, `Grape 514`, `Meat 517`, `Honey 518`, `Royal Jelly 526`, `Strawberry 578`) to RO3 `_iType=9` materials (`use=0`), because the client hides the "Use" button on `_iIsUse == 0` items! Map RO1 healing foods to usable Lv.1 potions (`1000000` / `1000001` / `1001000` / `1001301`)!
2. **RO3 `Pack` MUST match `CharacterInventoryService.ConfigPack(data, row)`** (`CharacterInventoryService.Bag.cs:347-353`):
   - Pack 1: `_iType` in `[2, 3, 9]` (consumables, boxes, materials).
   - Pack 2: `_iType == 5` (equipment — `ItemBaseInfo` MUST set `itemInfos[3] = 1` appraised + `EquipmentRating.ScoreKey`, `Stack = 1`!).
   - Pack 3: `_iType == 4` (cards — `ItemBaseInfo` MUST set `itemInfos[501/502/530] = 0` or the client's card sort throws and drops the whole bag!).
3. **Zero-cooldown `31323` reply in hybrid mode**:
   - RO3 `1000000`/`1000001`/`1000002` have `_iCD = 30000` (30s) in `ItemConfig.json`. In hybrid `TryUseItemAsync`, reply `ItemUseResp { Result = 0, ItemGuid, ItemCount = 1, ItemId = entry, ItemCd = 0, ShareCd = 0 }` and omit `ItemsCdNotify` so RO1 potion spamming works (Claude verifies in **A5** whether the client ignores `ItemConfig._iCD` when `ItemUseResp.ItemCd == 0`).

**Verified RO3 `ItemConfig` Target IDs (`ro3emu-hibrido-data/config/ItemConfig.json` + `Localization_en.json`):**

| Category | Safe Fallback RO3 ID | Verified Built-in RO1 → RO3 Examples |
|----------|---------------------|--------------------------------------|
| Healing / Potions (`IT_HEALING=0`) | `1000000` (Beginner Potion, lv1, use=1) | `501` Red Potion → `1000000`, `569` Novice Potion → `1000000`, `502` Orange Potion → `1000001`, `503` Yellow Potion → `1000002`, `504` White Potion → `1000003`, `505` Blue Potion → `1001000`, `506` Green Potion → `1001301` (Panacea), `525` Panacea → `1001301`, `526` Royal Jelly → `1001301`, `518` Honey → `1001500`, `512`–`519`/`528`/`578` foods → `1000000`/`1000001`/`1001000` |
| Usables (`IT_USABLE=2`/`11`/`18`) | `1000000` (lv1, use=1) | `601` Fly Wing → `1002001` (`lv=1, use=1`, instant `31323`), `602` Butterfly Wing → `1002000` (or `1002001` if map popup blocks direct use — verify **A5**), `604` Dead Branch → `1002002`, `12103` Bloody Branch → `1002003`, `645`/`656`/`657` ASPD pots → `1000100` (lv1 buff potion) |
| Etc / `prt_fild08` Drops (`IT_ETC=3`) | `1251015` (Jellopy, type=9, stack=9999) | `909` Jellopy → `1251015`, `938` Sticky Mucus → `1251019`, `713` Empty Bottle → `1251007`, `705` Clover → `1251016`, `706` Four-Leaf Clover → `1253002`, `949` Feather → `1251017`, `914` Fluff → `1252008` (Soft Feather), `935` Shell → `1251012` (Solid Shell), `915` Chrysalis → `1251012`, `955` Worm Peeling → `1251010`, `910` Garlet → `1251009`, `911` Scell → `1251024`, `912` Zargon → `1251013`, `919` Animal Skin → `1251018`, `932` Skel-Bone → `1251011`, `7053` Cyfar → `1251008`, `7054` Brigan → `1251002`, `984` Oridecon → `1200000`, `985` Elunium → `1200002`, `1002` Iron Ore → `1291010`, `1003` Coal → `1291020`, `998` Iron → `1292010`, `999` Steel → `1243007`, `1019` Trunk → `1251006`, `730`–`732` Diamond → `1251000`/`1251022` |
| Ammo (`IT_AMMO=10`) | `1002010` (Arrow) | `1750` Arrow → `1002010` (or `1242001` stack=9999 if `1002010` `stack=0` causes issues in bag!) |
| Cards (`IT_CARD=6`) | `1420300` (Card: Poring, type=4, sub=400) | `4001` Poring → `1420300`, `4002` Fabre → `1420102`, `4003` Pupa → `1420303`, `4004` Drops → `1420103`, `4006` Lunatic → `1420100`, `4007` Picky → `1420301`, `4008` Chonchon → `1420500`, `4010` Willow → `1420700`, `4012` Roda Frog → `1420305`, `4013` Condor → `1420400`, `4014` Thief Bug → `1420306`, `4016` Rocker → `1420304`, `4019` Spore → `1420601`, `4022` Hornet → `1420108`, `4025` Poporing → `1420604`, `4029` Wolf → `1430107` |
| Weapons (`IT_WEAPON=5`) | `2010121` (Novice Dagger, type=5, lv=1) | `1201`/`13041` Knife/Novice Main-Gauche → `2010121`, `1204` Cutter → `2010220`, `1207` Main Gauche → `2010120`, `1101` Sword → `2020120`, `1107` Blade → `2020220`, `1501` Club → `2080130`, `1504` Mace → `2080230`, `1601` Rod → `2090120`, `1701` Bow → `2110120`, `1704` Composite Bow → `2110220` |
| Armor/Gear (`IT_ARMOR=4`) | `2550120` (Cotton Shirt, type=5, lv=1) | `2301`/`2393` Cotton Shirt/Novice Suit → `2550120`, `2305` Adventurer's Suit → `2550430`, `2309` Coat → `2550330`, `2101` Guard → `2500120`, `2103` Buckler → `2500220`, `2401` Sandals → `2650120`, `2403` Shoes → `2650220` |

### Pattern 3: Ground Drop Rendering & Click/Pickup (`ITEM-01`)
- **Entity representation (`HybridWorldMirror` / `HybridInventory`)**:
  - UID: `HybridUid.FromFloorItem(uint itemAid) => Base | (1L << 32) | itemAid`.
  - `EntityBase`: `EntityType = 2` (`UT_Npc`), `EntityTemplateID = dropNpcTemplateId`, `Name = FormatDropLabel(ro1ItemId, count)` (localized item name + `" xN"` when `count > 1`), `State = EntityState.Alive`, grounded `(X, Y, Z)` from `link.ToRo3` + `worldData.Map(scene).Nav.WalkHeight` plus small deterministic sub-cell offset from `(subX, subY)` so multiple drops on the same tile remain visually separable.
  - **Best zero-condition RO3 template candidate verified in `NPCConfig.json` + `NPCInteractConfig.json`**:
    - `NPCConfig 400024` (`_iNPCType = 2, _iNPCSubType = 12, _iUnitID = 100195 [model_npc_uibox0013d.prefab], _iInteractDistance = 4, _iNoSelected = 0, _kNpcShowCondition = 0, _iInteractID = [40002401]`).
    - `NPCInteractConfig 40002401` (`_iCondition = 0, _iNPCCondition = 0, _iButtenCond = 0, _iCheckOnlyClient = 0, _iEXECAction = [[""]], _iInteractionMode = [3], _kButtonIcon = "skill_icon_main_taskcollect.png"`).
    - Because `_iEXECAction` is empty and we do NOT send `32702` (`InteractChangeNtf` status 13), replying `32700` `NpcInteractionRsp { Result = 0, Req = req }` immediately triggers `player.PickUpItem(itemAid)` (`0x0362`) with zero cast bar and zero popup!
    - **Verification item for Claude (A6)**: Confirm in live client whether `400024` shows a clickable/F-key pickup button AND whether clicking directly on the 3D box also sends `32700` or `31029` (if `31029` `LockTarget` is sent on direct left-click of a floor drop `HybridUid.IsFloorItem`, `HybridCombat.TryLockTarget` can even treat clicking a drop as a pickup trigger too — giving instant click-to-pickup without requiring a `ClientHooks` patch!).

### Pattern 4: Worn Gear (`5007`) & Equipment Slot Bitmask
- `0x0B0A` carries `uint32 WearState` (`0` = unequipped in bag → Pack 2 of `5009`; `!= 0` = equipped → `5007` `DBEquipInfo`!).
- Map RO1 `EQP_*` bitmask (`WearState`) to RO3 grids `1..7` (`MainHand=1, ViceHand=2, Armor=3, Garment/Cloak=4, Shoes=5, Acc1=6, Acc2=7`):
  - `EQP_HAND_R (0x0002)` → grid `1`, `EQP_HAND_L (0x0020)` → grid `2`, `EQP_ARMOR (0x0010)` → grid `3`, `EQP_GARMENT (0x0004)` → grid `4`, `EQP_SHOES (0x0040)` → grid `5`, `EQP_ACC_L (0x0008)` → grid `6`, `EQP_ACC_R (0x0080)` → grid `7`, `EQP_HEAD_TOP (0x0100)` → grid `8`.
- Note: Native `CharacterService.BuildEquip` reads SQLite `session.Items`; adding `if (HybridItems?.BuildEquip(session) is { } hybrid) return hybrid;` ensures hybrid characters show only their real rAthena worn gear and never leak starter RO3 SQLite gear.

### Anti-Patterns to Avoid
- **Never mutate `session.Items` or SQLite `ItemStore`/`RoleStore` in hybrid mode**: Keep all rAthena slots, floor drops, zeny, and weight inside `HybridInventory`'s loop-owned per-account dictionary (just like `HybridProgression._states`).
- **Never emit `5009` with an empty `PackInfo` on login**: `CharacterService.Login.cs:255` warns `"has an empty bag; the client may not build it"`, and `CharacterService.Sync.cs:133-134` documents that a retained pack that becomes empty stays present in `PackInfo` (`BuildItems` keeps previously sent packs in `PackInfo`). Always include Pack `1` (even if empty, with `PackCapacity = character.PackCapacity(1)`) once `0x0B0B` arrives!
- **Never put a non-card item in Pack 3 or an unappraised equipment item in Pack 2**: Always resolve `pack = CharacterService.ConfigPack(data, row)` and build every `ItemBaseInfo` through `character.ItemInfoOf(...)` (or equivalent setting `ItemBindInfo`, `ItemInfos[10001]=0`, `ItemInfos[3]=1` for equip, `ItemInfos[501/502/530]=0` for cards)!
- **Never ignore `invType != 0` in `0x0B08`–`0x0B0B`**: Cart (`1`) and Kafra storage (`2`) share the exact same packet IDs `0x0B08`/`0x0B09`/`0x0B0A`/`0x0B0B`!
- **Never let `HybridSync` exceed 14 constructor parameters**: `HybridSync` is currently at 13 deps; adding `HybridInventory` brings it to **14**, staying strictly below `CodeShapeTests.ManyDependencies = 15`.

## Common Pitfalls

### Pitfall 1: `0x01C8` Frame Length Desync (`13` vs `15` bytes)
**What goes wrong:** Using `packet_lengths_20200401.txt` without a manual override reads only 13 bytes for `0x01C8`, leaving 2 trailing bytes in `RoConnection._buf` that corrupt the next packet ID and disconnect the rAthena session on the very first potion drink.
**How to avoid:** Add `0x01C8 => 15` to `RoPacketTable.Manual` in `RathenaProtocol.cs` and verify `sizeof(PACKET_ZC_USE_ITEM_ACK)` in `C:\Ragnarok\2_Server\src`.

### Pitfall 2: Shortcut Bar (`31336` / `31337` / `31314`) Rejecting Hybrid GUIDs
**What goes wrong:** `CharacterService.RoleOperations.cs:166,347` checks `session.Items.Any(i => i.Guid == req.ItemGuid && i.Grid == 0)` when dragging a potion onto the F1–F12 top bar (`31336`) or Quick Use (`31314`). Since hybrid items live in `HybridInventory` and not `session.Items`, binding potions to F1–F12 would fail with `ErrorCodes.ItemMissing`!
**How to avoid:** Add `TryValidateQuickItem(GameSession s, long guid, int entry)` (or `TrySaveShortcutAsync` / `TrySaveQuickUseAsync`) on `IHybridInventory` so `31336`/`31314` validate against the cached rAthena inventory and persist the binding in `BagState` (in-memory or via `5009` `ShortcutBarInfos`), allowing seamless F1–F12 potion drinking via `31337` → `UseItemCoreAsync` → `0x0439`!

### Pitfall 3: RO3 `ItemConfig._iLevelNeed` / `_iIsUse` Blocking Lv.1 Potions
**What goes wrong:** Mapping RO1 Red Potion (`501`) to RO3 `1001102` ("Red Potion", `_iLevelNeed = 40`) or RO1 Apple (`512`) to a `_iType = 9, _iIsUse = 0` material disables the "Use" button in the RO3 client for low-level players.
**How to avoid:** Every RO1 usable/healing item in `HybridItemMap` (and its fallback) MUST resolve to an RO3 `_iType = 2`, `_iIsUse = 1`, `_iLevelNeed <= 1` item (e.g. `1000000` Beginner Potion, `1000001`–`1000003`, `1001000`, `1001301`, `1002001`). Enforce this invariant in `HybridItemMapTests`!

### Pitfall 4: Duplicate/Missing `5009` Pack Grid Initialization
**What goes wrong:** `CharacterService.Sync.cs:87-101` (`ResendItemsWholeIfNeeded`): if a character logs in with only Pack 1 (consumables/etc) and later picks up their first equipment piece (Pack 2) or card (Pack 3), an incremental `5009` delta does not initialize the new pack's grid on the client.
**How to avoid:** Always publish hybrid bag changes via `character.SyncItemsAsync(session)` (which ALREADY calls `ResendItemsWholeIfNeeded` automatically before `AutoSync`!).

### Pitfall 5: `HybridCombat` vs Ground Drop Click Range / `AttackHold`
**What goes wrong:** If a player just killed a mob (`AttackTarget` or `FollowRo3` position slightly lagged by 1–2 cells) and clicks a drop, `pc_takeitem` in rAthena might walk the character to the drop cell, or reject if out of range while `FollowRo3` is throttled.
**How to avoid:** Clear attack hold on pickup (`ClearAttackHold()`), verify `clif_parse_TakeItem` range behavior in rAthena (**A1**), and if `pc_takeitem` requires being within 1–2 cells, walk to `(drop.X, drop.Y)` before/with `0x0362` (just like `Approach` in Phase 2!).

## Assumptions Log (for Claude to Confirm in `C:\Ragnarok\2_Server\src` & Live Client)

| # | Claim | Section | Risk if Wrong |
|---|-------|---------|---------------|
| **A1** | `[ASSUMED]` In `clif_packetdb.hpp` (`PACKETVER 20200401`): `0x0362` is `parseable_packet(0x0362,6,clif_parse_TakeItem,2)` (`uint32 itemAid` at offset 2), `0x0439` is `parseable_packet(0x0439,8,clif_parse_UseItem,2,4)` (`ushort index` at 2, `uint32 aid` at 4); verify whether `clif_parse_TakeItem` / `pc_takeitem` auto-walks to the floor item when >1 cell away. | Exact Packets / Pattern 3 | Wrong byte offset breaks pickup/use; if `pc_takeitem` does not auto-walk, `RathenaPlayer.PickUpItem` should send `0x035F` walk to drop cell first. |
| **A2** | `[ASSUMED]` In `packets.hpp` `enum inventory_type`: `INVTYPE_INVENTORY == 0`, `INVTYPE_CART == 1`, `INVTYPE_STORAGE == 2`, `INVTYPE_GUILDSTORAGE == 3`. | Exact Packets (`0x0B08`–`0x0B0B`) | Wrong `invType` filter would ignore the player's inventory or mix storage into bag. |
| **A3** | `[ASSUMED]` In `clif.cpp` `clif_additem` (`0x0A37`): `count` at offset 4 is the **delta added** (not total stack count), `result == 0` is success (`PICKUP_OK`), and `Index` at offset 2 matches the wire index used by `0x0B09`/`0x0B0A`/`0x0439`/`0x07FA`/`0x00AF`/`0x01C8`. | Exact Packets (`0x0A37`) | Stacking would double-count or overwrite stack totals if `count` were total instead of delta. |
| **A4** | `[ASSUMED]` In `clif.cpp` `clif_useitemack` (`0x01C8`): wire length is **15 bytes** (`uint32 itemId` at offset 4), `amount` at offset 12 is **remaining stack count**, and `result` at offset 14 is `1` on success (`0` on failure). | Exact Packets (`0x01C8`) | Framing desync if 13B instead of 15B; wrong stack math if `amount` were delta instead of remaining. |
| **A5** | `[ASSUMED]` In RO3 client: replying `31323` `ItemUseResp` with `ItemCd = 0, ShareCd = 0` allows immediate potion reuse (no client-side 30s lockout from `ItemConfig._iCD`), and `Butterfly Wing` (`1002000`) vs `Fly Wing` (`1002001`) usability on RO3 client needs live check. | Pattern 2 (`ITEM-03`) | Potions could appear locked for 30s in RO3 UI if client reads `_iCD` locally; Butterfly Wing may open RO3 map panel instead of sending `31323` directly. |
| **A6** | `[ASSUMED]` In RO3 client: spawning floor drops as `EntityType = 2` with `NPCConfig 400024` (`model_npc_uibox0013d.prefab`, `interact=40002401`, `mode=[3]`) renders cleanly, shows the pickup button (`F` / click) without entering collection status 13 when server sends `32700 Result=0` (and no `32702`), and optionally direct 3D left-click sends `31029` (`LockTarget`) or `32700`. | Pattern 3 (`ITEM-01`) | Drop might not show interact button or might require direct mouse-click forwarding (`31029` or minimal `ClientHooks`). |

## Validation Architecture

### Test Framework
| Property | Value |
|----------|-------|
| Framework | xUnit (`tests/Ro3Emu.Tests/Ro3Emu.Tests.csproj`, .NET 10) |
| Quick run command | `dotnet test --filter "FullyQualifiedName~HybridItemMapTests|FullyQualifiedName~RathenaProtocolTests|FullyQualifiedName~HybridInventoryTests|FullyQualifiedName~CodeShapeTests|FullyQualifiedName~HookOrderTests"` |
| Full suite command | `dotnet test --filter "Category!=Slow"` |

### Phase Requirements → Test Map
| Req ID | Behavior | Test Type | Automated Command | File Exists? |
|--------|----------|-----------|-------------------|--------------|
| ITEM-02 (table) | `HybridItemMap` resolves potions/drops/cards/gear, per-type fallbacks, usable Lv.1 invariant, and `item_map.json` overrides | unit | `dotnet test --filter FullyQualifiedName~HybridItemMapTests` | ❌ Plan 04-01 |
| ITEM-01/02/03 (wire) | `RoPacketTable.Empty` frames `0x0ADD`/`0x00A1`/`0x0B08`–`0x0B0B`/`0x0A37`/`0x07FA`/`0x00AF`/`0x01C8(15B)`; pure `TryParse*` decode valid frames and reject short/bad opcodes | unit | `dotnet test --filter FullyQualifiedName~RathenaProtocolTests` | ✅ Extend in 04-04 |
| ITEM-01 | `0x0ADD` spawns grounded `EntityType=2` drop (`HybridUid.IsFloorItem`) in `31037`; `32700` forwards `0x0362`; `0x00A1` removes drop; warp/resync replays/clears cleanly | integration (loopback) | `dotnet test --filter FullyQualifiedName~HybridInventoryTests` | ❌ Plan 04-04 |
| ITEM-02 | `0x0B08`–`0x0B0B` (ignoring `invType != 0`), `0x0A37`, `0x07FA`, `0x00AF`, `0x00B1` Zeny, `0x00B0` Weight (50%/90% notices) sync `5009`/`5007`/`31322` without mutating SQLite | integration (loopback) | `dotnet test --filter FullyQualifiedName~HybridInventoryTests` | ❌ Plan 04-04 |
| ITEM-03 | `31323` and `31336`+`31337` forward `0x0439 (index, aid)`, do not run RO3 native heal/SQLite, and decrement/remove on `0x01C8`; non-hybrid server leaves `HybridItems == null` | integration (loopback) | `dotnet test --filter FullyQualifiedName~HybridInventoryTests` | ❌ Plan 04-04 |

## Recommended Plan Breakdown (Gemini ↔ Claude Split per `DIVISAO-IA.md`)

| Plan | Wave | Executor | Scope |
|------|------|----------|-------|
| **`04-01-PLAN.md`** | 1 | **gemini** | `HybridItemMap` (RO1→RO3 item mapping table for potions, wings, `prt_fild08` drops, early cards & gear, per-type safe fallbacks, `<DataDir>/rathena/item_map.json` overrides) + `CoreComposition` singleton registration + `HybridItemMapTests`. |
| **`04-02-PLAN.md`** | 2 | **claude** | Verify assumptions `A1`–`A4` in `C:\Ragnarok\2_Server\src`; add Phase 4 manual lengths (`0x01C8 => 15` etc.) to `RathenaProtocol.cs`; add `SpZeny` & immutable floor-drop/inventory/use events to `RathenaEvents.cs`; add `Money` to `RathenaChar` (`0x099D`), `PickUpItem` (`0x0362`), `UseItem` (`0x0439`), and pure `TryParse*` parsers in `RathenaPlayer.cs`. |
| **`04-03-PLAN.md`** | 3 | **claude** | Verify `A5`–`A6` in RO3 client; extend `HybridUid` (`FromFloorItem`/`IsFloorItem`); add `IHybridInventory` + `HybridInventory` (`INpcInteractionHandler` `Order=-100`, floor-drop AOI mirroring, `0x0B08`–`0x0B0B`/`0x0A37`/`0x07FA`/`0x00AF`/`0x01C8`/Zeny/Weight cache & `5009`/`5007`/`31322` sync, `31323`/`31336`/`31337`/`31314`/`31301`/`31400` gating); wire `HybridSync` (14 deps, gated on `link.Enabled`) and thin `CharacterService`/`CharacterInventoryService` hooks. |
| **`04-04-PLAN.md`** | 4 | **gemini** | Extend `FakeRathenaServer` with `0x0362`/`0x0439` capture and `0x0ADD`/`0x00A1`/`0x0B08`–`0x0B0B`/`0x0A37`/`0x07FA`/`0x00AF`/`0x01C8` builders; add `RathenaProtocolTests` parser tests + `HybridInventoryTests` end-to-end loopback suite; run `CodeShapeTests`, `HookOrderTests`, `Category!=Slow`, format check, and close Phase 4. |

## Sources

### Primary (HIGH confidence)
- `c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt` — preprocessed `PACKETVER 20200401` rAthena structs (`EQUIPSLOTINFO`, `NORMALITEM_INFO`, `EQUIPITEM_INFO`, `PACKET_ZC_ITEM_PICKUP_ACK`, `packet_dropflooritem`, `packet_itemlist_normal`, `packet_itemlist_equip`, `PACKET_ZC_INVENTORY_START`, `PACKET_ZC_INVENTORY_END`, `PACKET_ZC_USE_ITEM_ACK`, `PACKET_ZC_ITEM_DISAPPEAR`, `PACKET_ZC_ITEM_THROW_ACK`, `PACKET_ZC_DELETE_ITEM_FROM_BODY`).
- `c:\Ragnarok3\ro3emu-hibrido-data\rathena\packet_lengths_20200401.txt` — generated `PACKETVER 20200401` opcode sizes (and confirmed `0x01C8 13` staleness vs `pp_out.txt`).
- `c:\Ragnarok3\ro3emu-hibrido\src\Ro3Emu.Server\Game\Character\` (`CharacterService.cs`, `CharacterService.Sync.cs`, `CharacterService.Login.cs`, `CharacterService.RoleOperations.cs`, `CharacterInventoryService.Bag.cs`, `CharacterInventoryService.Equipment.cs`, `ItemId.cs`) & `Game/Territory/FactionWorldService.World.cs` & `Rathena/` (`HybridSync.cs`, `HybridWorldMirror.cs`, `HybridUid.cs`, `HybridModelMap.cs`, `HybridProgression.cs`, `RathenaProtocol.cs`, `RathenaEvents.cs`, `RathenaPlayer.cs`).
- `c:\Ragnarok3\ro3emu-hibrido-data\config\` (`ItemConfig.json`, `BackpackConfig.json`, `NPCConfig.json`, `NPCInteractConfig.json`, `UnitConfig.json`, `GameplayStatusConfig.json`, `ActionConfig.json`, `Localization_en.json`).
- `c:\Ragnarok3\ro3emu-hibrido\src\Ro3Emu.Server\Protos\romsg\` (`MG_DB.proto`, `MG_Pack.proto`).

## Metadata

**Confidence breakdown:**
- Standard stack & RO3 bag/use hooks: HIGH — read directly from `src/Ro3Emu.Server` and `ro3emu-hibrido-data`.
- rAthena `PACKETVER 20200401` wire layouts: HIGH — verified field-by-field from `pp_out.txt` (with 4 runtime semantics checks `A1`–`A4` explicitly delegated to Claude against `C:\Ragnarok\2_Server\src`).
- Ground-drop click UX & RO3 potion cooldown behavior: MEDIUM — `NPCConfig 400024` and `ItemUseResp` verified in config/server, live client interaction behavior flagged as `A5`–`A6` for Claude.

**Research date:** 2026-12-14
**Valid until:** Stable for `PACKETVER 20200401` and current RO3 client export.
