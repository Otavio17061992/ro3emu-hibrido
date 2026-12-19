---
phase: 05-ro1-npcs-dialogues
plan: 05
subsystem: tests
tags: [rathena, hybrid, loopback-tests, npc, dialog, shop, storage, verification]
requires:
  - phase: 05-ro1-npcs-dialogues
    provides: HybridNpcProtocol & HybridBridges (05-01), rAthena PACKETVER 20200401 NPC/shop/storage protocol (05-02), HybridNpc server state machine (05-03), and Ro1NpcUi ClientHooks overlay (05-04)
provides:
  - FakeRathenaServer Phase 5 lengths, 12 C->S capture channels (0x0090, 0x00B8, 0x00B9, 0x0146, 0x0143, 0x01D5, 0x00C5, 0x00C8, 0x00C9, 0x0364, 0x0365, 0x0193), and 17 S->C frame builders/senders
  - RathenaProtocolTests unit coverage for all 17 Phase 5 S->C opcodes and pure TryParse* decoders (including Latin-1 accents, Math.Min(d.Length, Pkt.U16(d, 2)) length clamping, 13B 0x00C6, 10B 0x00C7, 57B 0x0A0A, 67B 0x01B3)
  - HybridNpcTests end-to-end loopback suite covering NPC-01, NPC-02, NPC-03, and non-hybrid isolation with zero SQLite mutation
affects: [phase-5-closure, phase-6-planning, phase-7-planning]
tech-stack:
  added: []
  patterns:
    - End-to-end 77020/77021 raw message assertions over BotClient.SendGameBytesAsync + HybridNpcProtocol.TryDecodeDown
    - Explicit verification of same-tick warp CloseAll suppression, CloseAll + dialog redraw after storage close (05-04), and zero SQLite mutation across storage/shop flows
key-files:
  created:
    - tests/Ro3Emu.Tests/HybridNpcTests.cs
  modified:
    - tests/Ro3Emu.Tests/Fixtures/FakeRathenaServer.cs
    - tests/Ro3Emu.Tests/RathenaProtocolTests.cs
key-decisions:
  - "Verified ErrorCodes.Silent (167) on hybrid 32700 NPC clicks (suppressing native RO3 actions) vs Result 0 on floor drops and ErrorCodes.NpcMissing (801) on unknown UIDs."
  - "Verified both client-initiated storage close (77021 -> 0x0193 -> immediate CloseAll + open Kafra dialog redraw) and server-initiated 0x00F8 close."
patterns-established:
  - "Loopback tests keep all array/tuple assertion arguments in local variables to stay strictly zero-violation under CA1861."
requirements-completed: [NPC-01, NPC-02, NPC-03]
completed: 2026-12-19
---

# Phase 5 Plan 05: Loopback NPC/Dialog/Shop/Storage Tests & Phase 5 CI Closure Summary

**Extended `FakeRathenaServer` and `RathenaProtocolTests` for every verified Phase 5 packet, built the `HybridNpcTests` loopback suite covering `NPC-01`..`NPC-03` and non-hybrid isolation, and verified 2,018/2,018 `Category!=Slow` tests green with 0 warnings.**

## Accomplishments

1. **Extended `tests/Ro3Emu.Tests/Fixtures/FakeRathenaServer.cs`:**
   - Added all Phase 5 packet lengths to `CreateHybridDataDir` (`0x0090`, `0x00B4`–`0x00B9`, `0x00C4`–`0x00CB`, `0x00F2`, `0x00F6`, `0x00F8`, `0x0142`–`0x0143`, `0x0146`, `0x0193`, `0x01B3`, `0x01D4`–`0x01D5`, `0x0364`–`0x0365`, `0x08D6`, `0x0A0A`).
   - Added inbound capture channels & `WaitFor*Async`/`TryRead*` helpers for `0x0090`, `0x00B9`, `0x0146`, `0x00B8`, `0x0143`, `0x01D5`, `0x00C5`, `0x00C8` (6B entries), `0x00C9` (4B entries), `0x0364` (deposit), `0x0365` (withdraw), and `0x0193` (close storage).
   - Added all 17 S→C `Build*` and `Send*Async` helpers for dialog, cutin, shop, and Kafra storage frames.
2. **Extended `tests/Ro3Emu.Tests/RathenaProtocolTests.cs`:**
   - Verified `RoPacketTable.Empty` lengths for all 17 Phase 5 S→C opcodes.
   - Verified every `TryParse*` method in `RathenaPlayer.Npc.cs` on valid frames (including Latin-1 Portuguese accents, `Math.Min(d.Length, Pkt.U16(d, 2))` declared-length clamping on `0x00B4`/`0x00B7`/`0x00C6`/`0x00C7`, 13B `0x00C6`, 10B `0x00C7`, 57B `0x0A0A`, 67B `0x01B3`) and rejected truncated or wrong-opcode buffers.
3. **Created `tests/Ro3Emu.Tests/HybridNpcTests.cs`:**
   - `NpcClickForwards0090WithoutBreakingNativeNpcsOrFloorDrops` (`NPC-01`): `32700` on mirrored NPC returns `ErrorCodes.Silent` (`167`) and forwards `0x0090`; floor drop remains `HybridInventory` (`Result == 0` + `0x0362`); unknown native/hybrid UIDs return `ErrorCodes.NpcMissing` (`801`).
   - `MultiPageDialogClearMenuWithEmptyMiddleSlotInputsAndCloseRoundTrip` (`NPC-02`): coalesced `0x00B4`+`0x00B5` with `CleanNpcName` title and Unity-safe rich text, `A2` refusal of `DialogClose` on `Next`, `0x00B9`, `0x08D6` clear, `"Save::Teleport:"` preserving 1-based indices `1` & `3`, `0x00B8` choice `3` and cancel `255`, `0x0142`→`0x0143`, `0x01D4`→`0x01D5`, `DialogClose` cancelling `InputInt` via `0x0146`, and `0x00B6`→`0x0146`.
   - `HealerRestoreSameTickWarpAutoCloseAndSceneLeaveClose` (`NPC-03`): Healer `0x00B0` restore + bare `0x00B6` ignored cleanly, same-tick `0x00B4` + `0x0091` Kafra warp emits ONLY `DownCloseAll`, and `CloseAndPublishAsync` on scene leave emits `DownCloseAll`.
   - `KafraStorageSyncsInvType2IsolatedFromBagForwardsDepositWithdrawCloseWithoutSqliteMutation` (`NPC-03`): `invType == 2` storage isolated from `5009`, `Equipped == (WearState != 0)` refusing worn deposit, `0x0364`/`0x0365`/`0x0193`, `0x0A0A`/`0x00F6` (including amount-0 refused echo), client close + `0x00F8` redrawing still-open Kafra dialog (`05-04`), and zero SQLite mutation.
   - `NpcShopBuySellDirectCallshopAndCancelAcrossModesWorkEndToEnd` (`NPC-03`): `0x00C4`–`0x00CB` full buy/sell flow (`0x00C6` 13B + RO1 names, `0x00C7` joined with bag snapshot, `0x00C8` 6B, `0x00C9` 4B), direct `callshop` (`npcId == 0`), and `ShopCancelMode 255` across `Prompt`, `BuyList`, and `SellList`.
   - `NonHybridServerLeavesHybridNpcInertAndNative32700Unchanged`: verifies `77021` is inert and native `32700` unchanged when `RathenaLink.Enabled == false`.

## Verification Results

- **Release compile (`Ro3Emu.Server` + `Ro3Emu.Tests`, isolated `-p:OutputPath=bin\Verify0505\` while user `Ro3Emu.Server.exe` remained running):** 0 warnings, 0 errors.
- **Targeted suite (`HybridNpcProtocolTests`, `HybridItemMapTests`, `RathenaProtocolTests`, `HybridBridgeTests`, `HybridCombatTests`, `HybridProgressionTests`, `HybridInventoryTests`, `HybridNpcTests`, `CodeShapeTests`, `HookOrderTests`):** 227 passed, 0 failed, 1 skipped (`ClientDataFact`).
- **Full `Category!=Slow` suite:** 2,018 passed, 0 failed, 1,733 skipped (`ClientDataFact`).
- **Formatting (`dotnet format whitespace Ro3Emu.NoClient.slnf --include ... --verify-no-changes`):** exit 0.

## Live Client Check Pending with User

- **A6 / A7 / A8 in Prontera**: server + `Ro3Emu.ClientHooks` (`Ro1NpcUi` + `HybridNpcGuard`) are built and verified in loopback tests; live playtest of Kafra (save, teleport, storage), Healer, and Tool Dealer in Prontera remains to be observed in-game.
