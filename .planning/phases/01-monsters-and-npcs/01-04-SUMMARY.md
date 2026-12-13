# Plan 01-04 Summary: Native Entity Suppression, Travel Blocking, Hybrid Gating & Shape Fix

**Executor:** gemini
**Completed:** 2026-12-13
**Requirements Satisfied:** `UNIT-03`, `BRDG-03`

## What Was Built

- [`src/Ro3Emu.Server/Game/Core/SceneService.cs`](../../../src/Ro3Emu.Server/Game/Core/SceneService.cs):
  - Added `HybridSuppressesNativeSpawns` (`Func<long, bool>?`) and `HybridSuppressesNativeNpcs` (`Func<GameSession, bool>?`) alongside `HybridOwnsTravel`.
  - Guarded `monsters.EnsureSpawnedAsync(destination)` on calibrated hybrid maps.
  - Filtered native map NPCs in both `SceneLoadedAsync` and `ResyncAsync` via `VisibleMapNpcs` to retain `WorldNpcKind.Portal` visuals while preserving the empty-`31037` reconnect invariant (`npcView.Bases.Count > 0 || reconnectAoi`).
  - Updated `HybridPoint` to fall back to `new MapPoint(x, map.Born?.Y ?? 0f, z, face)` when `worldData.Map(scene)` exists without a nav grid (enabling `SyntheticData` login placement in Plan `01-05`).
  - Blocked unbridged RO3 travel paths (`30012` `SceneTeleportAsync`, `30131` `CustomJumpAsync`, `30016` `TaskTrackTeleportAsync`) when `HybridOwnsTravel?.Invoke(s) == true`.
- [`src/Ro3Emu.Server/Game/Activities/MvpService.cs`](../../../src/Ro3Emu.Server/Game/Activities/MvpService.cs):
  - Stored existing `SceneService scene` ctor param as `_scene` (zero new dependencies) and suppressed native field MVP activation/spawning on calibrated hybrid scenes.
- [`src/Ro3Emu.Server/Game/Core/WorldCoreService.Movement.cs`](../../../src/Ro3Emu.Server/Game/Core/WorldCoreService.Movement.cs):
  - Blocked native Fly/Butterfly Wing jumps (`WingJumpAsync`) when `HybridOwnsTravel?.Invoke(s) == true`.
- [`src/Ro3Emu.Server/Game/Character/FunctionService.cs`](../../../src/Ro3Emu.Server/Game/Character/FunctionService.cs):
  - Added `HybridMode` flag (default `false`) gating `HybridAlwaysOpen` so non-hybrid servers/tests preserve original level-gated function progression.
- [`src/Ro3Emu.Server/Rathena/HybridSync.cs`](../../../src/Ro3Emu.Server/Rathena/HybridSync.cs):
  - Injected `FunctionService` and wired `functions.HybridMode = true`, `scene.HybridSuppressesNativeSpawns = link.IsCalibratedScene`, and `scene.HybridSuppressesNativeNpcs` strictly inside `Initialize()` when `link.Enabled == true`.
- [`src/Ro3Emu.Server/Http/SdkEndpoints.cs`](../../../src/Ro3Emu.Server/Http/SdkEndpoints.cs) & [`src/Ro3Emu.Server/Game/Core/RoleSessionService.cs`](../../../src/Ro3Emu.Server/Game/Core/RoleSessionService.cs):
  - Split `SdkEndpoints.Map` (was 90 lines) into `HandleLoginAsync` and `HandleServerList`, bringing `CodeShapeTests.MethodsOver80LinesOnlyGoDown` back within the `65` ceiling.
  - Converted hybrid log calls in `SdkEndpoints.cs` and `RoleSessionService.cs` to `[LoggerMessage]` partial methods (`CA1848`).

## Verification

- `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release`: **0 warnings, 0 errors**.
- `dotnet test tests/Ro3Emu.Tests/Ro3Emu.Tests.csproj -c Release --no-restore --filter "FullyQualifiedName~CodeShapeTests|FullyQualifiedName~HookOrderTests|FullyQualifiedName~HybridModelMapTests"`: **62 passed, 0 failed** (1 `[ClientDataFact]` skipped).
- `dotnet format whitespace Ro3Emu.NoClient.slnf --include ... --verify-no-changes`: **0 diffs**.
