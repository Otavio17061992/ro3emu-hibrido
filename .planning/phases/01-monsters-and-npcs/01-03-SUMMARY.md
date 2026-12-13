# Plan 01-03 Summary: GameLoop Tick Sync, Hybrid UIDs & Per-Session AOI Mirroring

**Executor:** claude
**Completed:** 2026-12-13
**Commit:** `a3261b9` (Mirror rAthena monsters and NPCs on the game loop)
**Requirements Satisfied:** `BRDG-02`, `BRDG-03`, `UNIT-02`

## What Was Built

- `src/Ro3Emu.Server/Rathena/HybridUid.cs` (new)
  - `Base = (1L << 50) | (1L << 49)` and `NamespaceMask = ~((1L << 40) - 1)`.
  - `FromAid`, `IsHybrid`, `ToAid`.
  - `Ro1DirToRo3Face(dir) = ((8 - (dir & 7)) & 7) * 45f`, verified against `path.hpp`.
- `src/Ro3Emu.Server/Game/Core/SessionRegistry.cs`
  - `AccountGone` is now an instance property.
  - `Unregister` remembers the account under `lock (_sync)` and calls `AccountGone` after releasing the lock.
- `src/Ro3Emu.Server/Rathena/RathenaLink.cs`
  - Removed the `SessionRegistry.AccountGone = Leave` wiring, the `OnWarp` callback and its `Warped` subscription. `RathenaPlayer.Warped` is also gone; every warp now arrives as a `PlayerWarpedEvent`.
  - `Ro3Walked` takes the calibration from `player.Character.Map` (`cal.SceneEntry == scene`) instead of going back through the scene with `ToRathena`.
  - Added `TryGetPlayer`, which also returns a closed player so the loop can drain its last events.
  - Added `IsCalibratedScene(scene)`.
- `src/Ro3Emu.Server/Rathena/HybridWorldMirror.cs` (new)
  - Per account it keeps `Dictionary<uint AID, MirroredUnit>`, touched only on the loop. Every unit is stored under the scene of its rAthena map even when that scene isn't the session's yet (units that arrive after `0x0091`/`0x007D`, before `ApplyWarpAsync`).
  - It sends live only when `scene == session.SceneEntry && !SceneLoading && ReceivesMessages`.
  - Only mobs (`0x5`/`0xD`/`0xE`) and NPCs (`0x6`/`0xC`) are mirrored. `IsHiddenNpc` NPCs (45/111/139/32767) are skipped.
  - `0x09FD` for a unit already known is treated as a walk.
  - Position: `link.ToRo3` gives the point, and `Nav.WalkHeight` → `Born.Y` gives its height.
  - Speed is ms/cell converted to m/s (clamped 0.5–15; `DefaultWalkSpeed = 150` when the unit sent 0).
  - HP `-1` (unhurt) becomes 100/100.
  - The entities copy `MonsterUnit.Entity` (type 1, empty name unless the model is a fallback, NPCConfig camp/element, properties 101/2000/2002/113/102/2001) and `SceneService.NpcEntity` (type 2, name without `#tag`).
  - API: `Apply`, `TickMovementCompletion` (snaps and stops at the end of a walk), `Forget` (sends leaves for live units and drops the account), `Clear`, `ClearScene`, `FlushSnapshotAsync` (one 31037 with every unit of the scene), `SendBatchAsync` (31037 → 31081 → 31014, using the `GameAoiSink` constants).
  - When a same-map warp makes one tick leave and re-enter the same uid, the leaves go in a separate 31037 first.
- `src/Ro3Emu.Server/Rathena/HybridSync.cs`: `IStartupInitializer, IGameTicker`.
  - `Initialize` returns at once when `!link.Enabled`, so `HookOrderTests` is unchanged. Otherwise it sets up `HybridOwnsTravel`, `sessions.AccountGone`, `Loaded`/`Resync`/`Leaving`, and `loop.Add(this)`.
  - `Tick` goes through `sessions.Players()` (winner sessions with a role and an rAthena player) and drains up to `MaxEventsPerTick = 256` per tick.
    - A warp runs `Forget` (leaves) and is coalesced so the last one wins.
    - A disconnect runs `Forget` and logs.
    - It then sends one batch via `PostOwned` ("hybrid aoi"), then the warp via `PostOwned` ("hybrid warp").
  - `OnAccountGone`:
    - calls `link.Leave` right away;
    - cleans the mirror and the pending warps on the loop, directly when already on it;
    - otherwise uses `PostRuntime` only while `Phase == Accepting`, catching `InvalidOperationException`.
  - `ApplyWarpAsync`:
    - takes the point from `HybridPoint`, falling back to `GroundedFallback` (`Nav.WalkHeight` → `Born.Y` → current Y);
    - a same-map warp while `SceneLoading` goes into `_pendingWarps`.
  - `OnSceneLoadedAsync`: applies the pending warp, then `FlushSnapshotAsync`.
  - `OnSceneResyncAsync`: `FlushSnapshotAsync`.
  - `OnSceneLeavingAsync`: `ClearScene` of the scene being left only, which keeps units already buffered for the destination.
- `src/Ro3Emu.Server/Composition/CoreComposition.cs`: `HybridModelMap.Load(options.DataDir, logger)` and `HybridWorldMirror` are registered as singletons.

## Notes for 01-04 / 01-05 (Gemini)

- Hybrid units are **not** in `World`/`MapInstance`: native combat/AI never sees them. Phase 2 can find the AID with `HybridUid.ToAid(uid)`.
- For tests, `RoConnection` has an `internal` constructor that takes a `Stream`, and `new RoPacketTable(dict)` / `RoPacketTable.Empty` exist. `RathenaPlayer.TryParseUnitPacket` is `internal static` (the tests already have `InternalsVisibleTo`).
- Whether the RO3 client accepts a 31037 enter for a uuid it already shows was not tested live. The mirror never does it: units already known get 31081/31014.
- No live test with the game client has been done (the game and rAthena were not running). The first manual test is: log into `prt_fild08` and watch Poring/Lunatic/Fabre/Pupa appear, walk and vanish.

## Verification

- `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release`: **0 warnings, 0 errors**.
- `HookOrderTests` + `HybridModelMapTests` + `CodeShapeTests`: all pass except `MethodsOver80LinesOnlyGoDown`. It sits at 66 vs a ceiling of 65 because of `SdkEndpoints.Map` alone, which is Plan 01-04's job.
- Full `Category!=Slow` suite: **1816 passed, 1 failed** (only `MethodsOver80LinesOnlyGoDown`, `SdkEndpoints.Map`), 1732 skipped.
