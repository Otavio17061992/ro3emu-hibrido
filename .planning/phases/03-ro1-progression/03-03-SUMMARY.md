---
phase: 03-ro1-progression
plan: 03
executor: gemini
status: complete
requirements: [PROG-01, PROG-02]
---

# 03-03 Summary — Loopback progression tests & Phase 3 verification

## What was built
- `tests/Ro3Emu.Tests/Fixtures/FakeRathenaServer.cs`:
  - Added `CharBaseLevel` and `CharJobLevel` to `0x099D` `CHARACTER_INFO` (`o + 72` uint16 and `o + 24` int32).
  - Registered Phase 3 and chat packet lengths in `CreateHybridDataDir` (`0x008E`, `0x00BB`, `0x00BC`, `0x00BD`, `0x00BE`, `0x00F3`, `0x0141`, `0x019B`, `0x02C1`, `0x0ACB`).
  - Added inbound capture channels and helpers for `0x00BB` (`WaitForStatusUpAsync` / `TryReadStatusUp`) and `0x00F3` (`WaitForChatAsync` / `TryReadChat`).
  - Added pure frame builders and `Send*Async` helpers for `0x00BD` (`FullStatus`), `0x0141` (`CoupleStatus`), `0x00BE` (`StatusUpgradeCost`), `0x00BC` (`StatusChangeAck`), `0x00B1` (`LongParChange`), `0x0ACB` (`LongLongParChange`), `0x019B` (`UnitEffect`), `0x008E` (`ChatReply`), and `0x02C1` (`ColoredChatReply`).
- `tests/Ro3Emu.Tests/RathenaProtocolTests.cs`:
  - Added `RoPacketTable.Empty` framing test for all Phase 3 progression and chat opcodes.
  - Added pure parser tests for `TryParseFullStatusPacket` (44B), `TryParseCoupleStatusPacket` (14B, including exact live bytes), `TryParseStatusUpgradeCostPacket`, `TryParseStatusChangeAckPacket`, `TryParseLongParChangePacket`, `TryParseLongLongParChangePacket` (including >32-bit 64-bit EXP), and `TryParseUnitEffectPacket`, plus short/wrong-opcode rejections.
  - Added `Ro1StatRules` unit tests covering `StepCost` pre-renewal tiers, cross-boundary `RaiseCost`, `TotalSpent`, overflow-safe `ScaleExp`, and `AmotionToAspd`.
- `tests/Ro3Emu.Tests/HybridProgressionTests.cs`:
  - `LoginSnapshotKillExpFloatAndLevelUpMirrorRathenaWithoutMutatingSqlite`: verifies login `0x00BD`/`0x0ACB` baseline suppresses fake `31322`, Phase 2 `0x00B0` vitals coexist with derived stats, kill EXP emits `31322` (items `100` BaseExp / `101` JobExp) and scaled `5066`, death EXP drop updates `5066` without `31322`, level-up wraparound updates `5066`/`5067`/`31008`/`31048` + `31322`, and SQLite `roles` row stays untouched.
  - `StatAllocationEnforcesRo1CostsAndCap99Forwards00BBAndRefusesResetAndPlanSwitch`: verifies `5067` `AllAttrPoints = StatusPoints + UsedAttrPoints` with custom synthetic `BasePointConfig.json`, RO1 cost check (24 > 20 RO3 flat cost → `StatPointsShort` + forced `5067`, zero `0x00BB`), cap 99 / decrease refusal (`Parameter`), valid raise forwarding a single `0x00BB` with full `amount = wanted - current`, `0x00BC`/`0x00B0`/`0x0141`/`0x00BE` reconciliation, raising another stat when an existing stat is >99 (`STR=105`), `0x00BC ok=0` forced `5067` resync, and `31501`/`31504` `FeatureUnavailable` refusals.
  - `AtCommandForwards00F3RelaysRepliesAndWeakCalibrationFollowsMapWithoutSuppressingSpawns`: covers live fixes (`@command` → `0x00F3`, `0x008E`/`0x02C1` → `BroadCastNotify`, and weak-calibrated `izlude` warp following without native spawn suppression).
  - `NonHybridServerLeavesProgressionHookUnwiredAndNativeAllocationWorks`: verifies `RathenaLink.Enabled == false` leaves `CharacterService.Hybrid == null`, `ChatService.HybridCommand == null`, and native `31500` intact.

## Verification
- Release build (`Ro3Emu.Server` + `Ro3Emu.Tests`, isolated `-p:OutDir`): **0 warnings, 0 errors**.
- Targeted suite (`RathenaProtocolTests|HybridProgressionTests|HybridCombatTests|HybridBridgeTests|HybridLinkTests|CodeShapeTests|HookOrderTests`): **116 passed, 0 failed, 0 skipped** (11 s).
- Full `Category!=Slow` suite: **1,904 passed, 1 failed, 1,732 skipped** (3 m 24 s). The single failure is `PrivateFilesTests.OnWindowsTheDataDirHasItsOwnAccessList` (pre-existing Windows sandbox DACL restriction on `DirectoryInfo.GetAccessControl().AreAccessRulesProtected`, unrelated to Phase 3).
- `dotnet format whitespace --folder --verify-no-changes` on all three modified/added test files: **clean (exit code 0)**.
- Zero `Task.Delay`, `ServerHost.Create`, `ClearAllPools`, or `#pragma warning disable` introduced.
