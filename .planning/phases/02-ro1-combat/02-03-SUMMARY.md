# Plan 02-03 Summary: FakeRathenaServer Combat Extensions & Automated Combat Test Suite

**Executor:** gemini
**Completed:** 2026-12-14
**Requirements Satisfied:** `COMB-01`, `COMB-02`, `COMB-03` (full Phase 2 verification)

## What Was Built

- [`tests/Ro3Emu.Tests/Fixtures/FakeRathenaServer.cs`](../../../tests/Ro3Emu.Tests/Fixtures/FakeRathenaServer.cs):
  - Added synthetic `packet_lengths_20200401.txt` entries for all Phase 2 opcodes (`0x00B0`, `0x00B1`, `0x00B2`, `0x00B3`, `0x0139`, `0x013A`, `0x0148`, `0x0437`, `0x08C8`, `0x0977`).
  - Added client readers for `0x0437` (`CZ_REQUEST_ACT2`, 7 B) and `0x00B2` (`CZ_RESTART`, 3 B) with `WaitForAttackAsync`, `WaitForRestartAsync`, and non-blocking `TryReadWalk`.
  - Added builders and async senders for `0x08C8` (`BuildCombatAction`), `0x0977` (`BuildMonsterHp`), `0x00B0` (`BuildParChange`), `0x00B3` (`BuildRestartAck`), `0x0148` (`BuildResurrection`), `0x0139` (`BuildAttackRangeFail`), and `0x013A` (`BuildAttackRange`).
- [`tests/Ro3Emu.Tests/RathenaProtocolTests.cs`](../../../tests/Ro3Emu.Tests/RathenaProtocolTests.cs):
  - Added unit tests for `RoPacketTable.Empty` Phase 2 manual lengths, `TryParseActionPacket` (`0x08C8` dual-wield, critical, truncated, wrong opcode), `RathenaEvents.IsCombatAction` filtering (`1/2/3/12` excluded), `TryParseMonsterHpPacket` (`0x0977`), `TryParseParChangePacket` (`0x00B0`), and `RathenaPlayer.ShouldSuppressWalkForAttack`.
- [`tests/Ro3Emu.Tests/HybridCombatTests.cs`](../../../tests/Ro3Emu.Tests/HybridCombatTests.cs):
  - `COMB-01`: `31029` Lock + `31102` normal attack (`Result = 0`, `0x0437` continuous `ActAttackRepeat`, no native `AttackLoop`), arrival `WalkReq { BStop = true }` / nearby steps held back while far walk cancels attack, `0x0139` out-of-reach chase (`0x035F` + `0x0437`), non-normal skill (`FeatureUnavailable`) and NPC target (`SkillTargetInvalid`) refusals, and `31124` `SkillInterruptResp` + `NxtSkill` target switch.
  - `COMB-02`: `0x08C8` normal/critical/miss/lucky-dodge/dual-wield (`31100` + `31101`, ignoring sit/stand/pickup `1/2/3`), `0x0977` mob HP bar (`31048` with `101` MaxHp + `2000` Hp), and `0x0080` type 1 death (`31048` Hp=0 + `31049` Dead, corpse target refusal, delayed `31037` `LeaveAoi` driven by `FakeTimeProvider`).
  - `COMB-03`: `0x00B0` player HP/MaxHP/SP/MaxSP without Lv1 clamping, native `RegenAsync` skipped, mob damage + `0x00B0 SpHp=0` dead state (`31024` + `31049` + `30112 BDead=true`), `31019` refused (`FeatureUnavailable`), `31013` → `0x00B2` type 0, `0x00B0 SpHp=1250` + `0x0091` respawn warp to `prontera` (`30112 BDead=false`), same-map `0x0148` resurrection, and non-hybrid regression (`CombatService.Hybrid == null`, `CharacterService.HybridVitals == null`).
  - Zero `Task.Delay`, `ServerHost.Create`, or `SqliteConnection.ClearAllPools()` additions.

## Verification

- `dotnet test ... --filter "FullyQualifiedName~RathenaProtocolTests|FullyQualifiedName~HybridCombatTests|FullyQualifiedName~HybridBridgeTests|FullyQualifiedName~CodeShapeTests|FullyQualifiedName~HookOrderTests"`: **78 passed, 0 failed** (including `NoGameClassExceeds2500Lines` and `MethodsOver80LinesOnlyGoDown`).
- `dotnet format whitespace Ro3Emu.NoClient.slnf --include ... --verify-no-changes`: **0 diffs**.
- Full `Category!=Slow` suite: **1,866 passed** (1,732 `[ClientDataFact]` skipped); 1 unrelated wall-clock rate-limit test (`AntiCheatTests.ARoleSelectOverItsBudgetIsAnswered`) re-verified standalone.
