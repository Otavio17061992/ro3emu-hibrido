---
phase: 04-ro1-items-drops
plan: 04
subsystem: tests
tags: [rathena, hybrid, loopback-tests, inventory, drops, potions, verification]
requires:
  - phase: 04-ro1-items-drops
    provides: HybridItemMap (04-01), rAthena PACKETVER 20200401 item protocol (04-02), and HybridInventory/HybridSync integration (04-03)
provides:
  - FakeRathenaServer Phase 4 drop/inventory/use frame builders, CharMoney in 0x099D, and 0x0362/0x0439 capture channels
  - RathenaProtocolTests unit coverage for all Phase 4 opcodes (including stale 0x01C8 13 -> 15 manual override), TryParse* decoders, HybridUid floor-item/item-GUID invariants, and HybridInventory.GridOf bit mapping
  - HybridInventoryTests end-to-end loopback suite covering ITEM-01, ITEM-02, ITEM-03, and non-hybrid isolation without SQLite mutation
affects: [phase-4-closure, phase-5-planning]
tech-stack:
  added: []
  patterns:
    - Deterministic loopback verification using FakeRathenaServer + FakeTimeProvider (zero Task.Delay, zero ServerHost.Create, zero ClearAllPools)
    - Synthetic ItemConfig copy fixture enabling real RO3 use-effect validation (100 RecoverFixed) and localized item labels
key-files:
  created:
    - tests/Ro3Emu.Tests/HybridInventoryTests.cs
  modified:
    - tests/Ro3Emu.Tests/Fixtures/FakeRathenaServer.cs
    - tests/Ro3Emu.Tests/RathenaProtocolTests.cs
key-decisions:
  - "Test method names avoid underscores (CA1707) and all timing-dependent pickup walk/retry assertions advance FakeTimeProvider rather than sleeping."
  - "Verified both EQP_ACC_L (0x80 -> Grid 6) and EQP_ACC_R (0x08 -> Grid 7) plus headgear omission (0x0100 -> Grid 0) in unit and loopback integration tests."
patterns-established:
  - "Loopback hybrid tests snapshot ItemStore and RoleStore before and after rAthena bursts to assert zero SQLite mutation."
requirements-completed: [ITEM-01, ITEM-02, ITEM-03]
completed: 2026-12-14
---

# Phase 4 Plan 04: Loopback Item/Drop/Use Tests & Phase 4 CI Verification Summary

**Extended the loopback rAthena test harness with all Phase 4 drop, inventory, and consumable frames, added protocol/UID/grid unit tests, and verified end-to-end ITEM-01, ITEM-02, ITEM-03, and non-hybrid isolation with zero warnings and zero SQLite mutations.**

## Accomplishments

1. **Extended `tests/Ro3Emu.Tests/Fixtures/FakeRathenaServer.cs`:**
   - Added `CharMoney` encoded into `0x099D` `CHARACTER_INFO` at offset `4 + 12`.
   - Added all Phase 4 packet lengths to `CreateHybridDataDir` (`0x00A1`, `0x00AF`, `0x01C8` 15B, `0x0362`, `0x0439`, `0x07FA`, `0x0999`, `0x099A`, `0x0A37`, `0x0ADD`, `0x0B08`–`0x0B0B`) and deduplicated existing length entries.
   - Added inbound capture channels for `0x0362` (`WaitForPickupAsync` / `TryReadPickup`), `0x0439` (`WaitForUseItemAsync` / `TryReadUseItem`), and `TryReadAttack`.
   - Added `Build*` and `Send*Async` helpers for `0x0ADD`, `0x00A1`, `0x0B08`, `0x0B09` (34B/entry), `0x0B0A` (67B/entry), `0x0B0B`, `0x0A37` (69B), `0x07FA` (8B), `0x00AF` (6B), and `0x01C8` (15B).
2. **Extended `tests/Ro3Emu.Tests/RathenaProtocolTests.cs`:**
   - Verified `RoPacketTable.Empty` lengths for all 12 Phase 4 opcodes and verified `RoPacketTable` manual override forces `0x01C8 == 15` even when a generated table supplies stale `13`.
   - Verified every Phase 4 `TryParse*` method (`0x0ADD`, `0x00A1`, `0x0B08`, `0x0B09`, `0x0B0A`, `0x0B0B`, `0x0A37`, `0x07FA`, `0x00AF` with `DeleteType == -1`, `0x01C8`) on valid frames, trailing partial entries, and short/wrong-opcode buffers.
   - Verified `HybridUid` floor-item and item-GUID bit-range invariants (`< 2^53`, disjoint from units and native RO3 IDs) and `HybridInventory.GridOf` mapping across all RO1 `equip_pos` bits.
3. **Created `tests/Ro3Emu.Tests/HybridInventoryTests.cs`:**
   - `FloorDropSpawnsIn31037Forwards0362On32700And31029AndVanishesOn00A1` (`ITEM-01`): `0x0ADD` → `31037` pickup box (`EntityType == 2`, `DropNpcTemplateId`, localized stack label, sub-cell offset), immediate `0x0362` via `32700` and `31029` (no `0x0437`), out-of-range walk (`0x035F`) + `FakeTimeProvider` delayed `0x0362` + `0x0A37 result=6` retry, `Scene.Resync` replay, `0x00A1` vanish, and `0x0091` warp cleanup.
   - `InventoryListAddRemoveZenyAndWeightSync5009And5007WithoutMutatingSqlite` (`ITEM-02`): `0x0B08`–`0x0B0B` bag + worn gear (`EQP_ACC_L`→Grid 6, `EQP_ACC_R`→Grid 7, headgear omitted) + `CharMoney`, storage (`invType=2`) and cart (`invType=1`) ignored, `0x0A37` + `31322` `GetRewardNotify`, `0x07FA` + `0x00AF` decrement/delete, `0x00B1` `SP_ZENY`, `0x00B0` 50%/90%/below-50% weight `BroadCastNotify` notices, and unchanged SQLite `items`/`roles`.
   - `PotionUseVia31323AndShortcutBar31336And31337Forwards0439AndReconcilesOn01C8` (`ITEM-03`): `31323` → `ItemUseResp { Result = 0, ItemCd = 0 }` + `0x0439` without native heal, `0x01C8` other-AID ignored vs own-AID stack update + `0x00B0` HP update, missing-GUID and non-usable `IT_ETC` refusals, `31336` + `31337` shortcut bar forwarding, `31301` Sort without SQLite mutation, and `31400` / `31335` `FeatureUnavailable` refusals.
   - `NonHybridServerLeavesInventoryHookUnwiredAndNativeUseWorks`: verifies `RathenaLink.Enabled == false`, `CharacterService.HybridItems == null`, and native `31323` decrements SQLite stack.

## Verification Results

- **Release compile (`Ro3Emu.Tests`, `-p:BuildProjectReferences=false` while user `Ro3Emu.Server.exe` remained running):** 0 warnings, 0 errors.
- **Targeted suite (`RathenaProtocolTests`, `HybridInventoryTests`, `HybridItemMapTests`, `HybridBridgeTests`, `HybridCombatTests`, `HybridProgressionTests`, `HybridLinkTests`, `CodeShapeTests`, `HookOrderTests`):** 182 passed, 0 failed, 1 skipped (`ClientDataFact`).
- **Full `Category!=Slow` suite:** 1,970 passed, 1,733 skipped (`ClientDataFact`), 1 known parallel timing flake (`DbWriterFaultTests.AGameWriteQueuedDuringUpkeepCommitsInItsOwnGroupAndAFailingHoldCallbackIsNoWriterFault`, verified 1/1 passed standalone in 345 ms).
- **Formatting (`dotnet format whitespace Ro3Emu.NoClient.slnf --include ... --verify-no-changes`):** exit 0.

## Live Client Check Deferred to User

- **A5 (`400024` pickup box click → `32700` vs `31029`)** and **A6 (item shortcut bar & `31323` potion use with `ItemCd = 0`)**: server-side handling for both paths is verified in loopback tests; live Unity client verification in `prt_fild08` remains to be observed on the next live play session.
