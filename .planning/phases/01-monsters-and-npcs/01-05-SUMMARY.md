# Plan 01-05 Summary: Fake Loopback rAthena Fixture & Automated Phase 1 Test Suite

**Executor:** gemini
**Completed:** 2026-12-13
**Requirements Satisfied:** `BRDG-04` (and full regression verification of `BRDG-01..03`, `UNIT-01..04`)

## What Was Built

- [`tests/Ro3Emu.Tests/Fixtures/FakeRathenaServer.cs`](../../../tests/Ro3Emu.Tests/Fixtures/FakeRathenaServer.cs):
  - In-process loopback TCP Login + Char + Map server on ephemeral ports (`IPAddress.Loopback:0`) speaking `PACKETVER 20200401`.
  - Builders and push helpers for `0x09FE` (83B header), `0x09FF` (84B header), `0x09FD` (90B header), `0x0086`, `0x0088`, `0x0080`, `0x0091`, raw injection, abrupt EOF (`DropMapConnection`), and synthetic `rathena/` data dir generator (`prontera` → `10111`, `prt_fild08` → `10112`).
  - Uses `Channel` / `TaskCompletionSource` / `CancellationTokenSource` exclusively (zero `Task.Delay`, `ServerHost.Create`, or `ClearAllPools`).
- [`tests/Ro3Emu.Tests/RathenaProtocolTests.cs`](../../../tests/Ro3Emu.Tests/RathenaProtocolTests.cs):
  - Verifies immediate `EndOfStreamException` on socket EOF, `InvalidDataException` on variable-length `< 4` and unknown packet IDs, 1-byte split-write reassembly, isolated `RoPacketTable` instances, `TryParseUnitPacket` for `0x09FE`/`0x09FF`/`0x09FD` with empty/short/24-char names, `HybridUid` `< 2^53` round-trip & disjointness against all native RO3 UID bit ranges (`1L << 40..52` + Rift), and `Ro1DirToRo3Face`.
- [`tests/Ro3Emu.Tests/HybridBridgeTests.cs`](../../../tests/Ro3Emu.Tests/HybridBridgeTests.cs):
  - End-to-end integration tests on `TestServer.StartSyntheticAsync` + `FakeTimeProvider` + `FakeRathenaServer` verifying:
    - Login placement, pre-`30005` unit buffering + `Scene.Loaded` snapshot flush, hidden NPC filtering (`45`), live walk (`0x0086` → `31081`), stop (`0x0088` → `31081`), reconnect `ResyncAsync` replay, and vanish (`0x0080` → `31037 LeaveAoi`).
    - Walk forwarding (`0x035F`), unbridged travel refusals (`30012`, `30131`, `30016`), cross-map warp (`0x0091` to `prt_fild08` / `10112`), post-warp destination-unit buffering before `30005`, native field monster suppression on calibrated `10112`, and clean EOF disconnect (`Alive == false`).
    - Same-map warp during `SceneLoading` queued and applied on `SceneLoaded` (`31081 ForceTeleport`).
    - Non-hybrid baseline (`RathenaLink.Enabled == false`, `FunctionService.HybridMode == false`, native field monsters spawn on `10112`).

## Verification

- `dotnet test tests/Ro3Emu.Tests/Ro3Emu.Tests.csproj -c Release --no-restore --filter "FullyQualifiedName~RathenaProtocolTests|FullyQualifiedName~HybridBridgeTests"`: **22 passed, 0 failed**.
- `dotnet format whitespace Ro3Emu.NoClient.slnf --include ... --verify-no-changes`: **0 diffs**.
- Full `dotnet test tests/Ro3Emu.Tests/Ro3Emu.Tests.csproj -c Release --no-build --filter "Category!=Slow"`: **1,839 passed, 0 failed** (1,732 `[ClientDataFact]` skipped), including all `CodeShapeTests` and `HookOrderTests`.
