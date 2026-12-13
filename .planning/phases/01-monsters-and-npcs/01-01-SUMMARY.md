# Plan 01-01 Summary: Protocol Framing Hardening & PACKETVER 20200401 Unit Parsing

**Executor:** claude
**Completed:** 2026-12-13
**Commit:** `d8da8c6` (Harden rAthena framing and parse PACKETVER 20200401 unit packets)
**Requirements Satisfied:** `BRDG-01`, `UNIT-01`

## What Was Built

- `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`
  - `internal sealed class RoPacketTable(IReadOnlyDictionary<ushort,int>)`: `Load(path)`, `Empty`, `Length(id)` (hand-checked `Manual` first, then the generated table). Added `0x0088 => 10`, `0x0095 => 30`, `0x0195 => 102`, `0x0A30 => 106`, `0x0ADF => 58` (`0x0086 => 16` kept). No static table left on `RoConnection`.
  - `RoConnection`: `ConnectAsync(host, port, RoPacketTable, ct)` plus `internal RoConnection(Stream, RoPacketTable, TcpClient?)` for tests. Byte buffer with head/tail indices (compacts, grows up to `MaxPacketBytes = 65536`).
    - `FillAsync` throws `EndOfStreamException` when the socket returns 0 bytes, and returns `false` only on timeout.
    - `ReadPacketAsync` throws `InvalidDataException` on an unknown id (`len == 0`) or a variable length `< 4`, and `TimeoutException` when a started frame doesn't complete. `ReadRawAsync` throws `TimeoutException` instead of returning short data.
  - `Pkt`: `MoveData` (WBUFPOS2), `I32`, `I16`, and a bounds-safe `Str` (empty past the end).
- `src/Ro3Emu.Server/Rathena/RathenaEvents.cs` (new)
  - `RathenaUnitKind` and `RathenaUnit` (AID, kind, job, name, X/Y/Dir, speed, level, HP/MaxHP, boss, walking + destination, state).
  - The `RathenaEvent` records: `UnitEntered`, `UnitMoved`, `UnitStopped`, `UnitVanished`, `UnitNameUpdated`, `PlayerWarped`, `PlayerDisconnected`.
- `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`
  - `ConnectAsync` is split into `LoginServerAsync`, `CharServerAsync`, `ReadCharListAsync`, `CreateCharAsync`, `SelectCharAsync` and `MapServerAsync`. None is over ~35 lines, and it is gone from `MethodsOver80Lines`.
  - A lock-free `ConcurrentQueue<RathenaEvent>` with `TryDequeueEvent`, capped at `MaxQueuedEvents = 4096`: past the cap it drops new events and warns once.
  - Every outbound packet (`0x035F` walk, `0x0360` keep-alive, `0x0368` name request, `0x007D` after a warp) goes through a bounded `Channel<byte[]>` with a single `WriteLoopAsync`.
  - `Character` and `Alive` are volatile, and `_lastWalk` uses `Interlocked`.
  - `HandlePacket` parses `0x0087`, `0x0088` (own unit and other units), `0x0086`, `0x0091`, `0x09FD`/`0x09FE`/`0x09FF`, `0x0080`, and the name answers `0x0095`/`0x0195`/`0x0A30`/`0x0ADF`.
  - `internal static TryParseUnitPacket(id, bytes)` is exposed for the 01-05 tests.
  - `ReadLoopAsync` stops at EOF or a framing error, logs once and queues `PlayerDisconnectedEvent`.
  - All logging uses `[LoggerMessage]`.
- `src/Ro3Emu.Server/Rathena/RathenaLink.cs`
  - `internal RoPacketTable PacketTable`.
  - `CultureInfo.InvariantCulture` on `LoginPort`.
  - `[LoggerMessage]` logging.
  - `EnterAsync` and `CheckLoginAsync` also catch `InvalidDataException` and `TimeoutException`.

## Verified in rAthena (`C:\Ragnarok\2_Server\src\map\`)

- **`path.hpp` `enum directions`:**
  - `0` = north, then counter-clockwise: `1` NW, `2` W, `3` SW, `4` S, `5` SE, `6` E, `7` NE.
  - RO3 facing is therefore `((8 - dir) & 7) * 45` (`HybridUid.Ro1DirToRo3Face`).
- **`clif.cpp` `clif_bl_type`:**
  - PC = `0x0`, mob = `0x5` (AI_ABR `0xD`, AI_BIONIC `0xE`), NPC = `0x6`, NPC with a mob sprite = `0xC` (PACKETVER ≥ 20170726).
  - Mobs with a player sprite, and walking NPCs with a player sprite, arrive as `0x0`. They are not mirrored in Phase 1.
- **`0x0086` `ZC_NOTIFY_MOVE`:**
  - It is **commented out** in `packets.hpp` ("Unused packet (alpha?)"). `clif_move` sends `clif_set_unit_walking`, which is **`0x09FD`**.
  - The handler and length stay in case it ever arrives, but in practice an already-known unit's walk arrives as `0x09FD`.
- **`clif_set_unit_walking`:**
  - `maxHP`/`HP` = `-1` unless the mob is hurt (`monster_hp_bars_info`), so 01-03 uses a positive fallback.
  - `MoveData` is `WBUFPOS2(x0, y0, x1, y1, sx, sy)`.
- **`packets_struct.hpp`:**
  - `0x0A30` and `0x0195`: gid at 2, name at 6.
  - `0x0ADF`: gid at 2, groupId at 6, name at 10.
  - `0x0095` is the old `ZC_ACK_REQNAMEALL_NPC`: gid at 2, name at 6.

## Verification

- `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release`: **0 warnings, 0 errors**.
- `HookOrderTests` + `HybridModelMapTests`: **35 passed** (1 `[ClientDataFact]` skipped).
- `CodeShapeTests.MethodsOver80LinesOnlyGoDown`: the count dropped 67 → 66, and `RathenaPlayer.ConnectAsync` is no longer listed.
  - The remaining extra is `SdkEndpoints.Map` (90 lines), which is Plan 01-04's job.
- `dotnet format whitespace --folder`: no content change in the Rathena files.
  - In this working copy the command rewrites the line endings of about 20 unrelated files without changing their content (`git diff` is empty), which is pre-existing.
