# Phase 1: Monsters & NPCs in 3D (+ Bridge Hardening) - Research

**Researched:** 2026-12-13
**Domain:** rAthena `PACKETVER 20200401` TCP bridge hardening, single-threaded `GameLoop` synchronization, RO3 AOI protobuf mirroring (`31037`/`31081`/`31014`), disjoint entity UID allocation (`< 2^53`), native RO3 entity suppression, and RO1→RO3 `NPCConfig` model mapping
**Confidence:** HIGH (all server internals, UID ranges, protobuf schemas, `NPCConfig` IDs, and `PACKETVER 20200401` unit entry structs verified directly from workspace files; only `0x0086` byte offsets and RO1 direction enum mapping remain `[ASSUMED]` for Claude to cross-check against `clif.cpp`/`path.hpp` during execution)

<phase_requirements>
## Phase Requirements

| ID | Description | Research Support |
|----|-------------|------------------|
| BRDG-01 | Fix `RoConnection` EOF busy-loop, harden packet framing (`len >= 4`, safe unknown-ID error), remove static `RoConnection.Generated` and static `SessionRegistry.AccountGone` | Verified bugs in `RathenaProtocol.cs:41-91`, `RathenaPlayer.cs:183-206`, `SessionRegistry.cs:96-113`; instance `RoPacketTable` + instance `SessionRegistry` event outside `_sync` lock |
| BRDG-02 | Marshal all inbound `RathenaPlayer` events onto `GameLoop` via a thread-safe per-player queue drained on tick (eliminating off-loop `PostOwned`, `_lastWalk`/`Character` races, and lock-held disposal) | Verified `GameLoop.Ownership.cs:89-103` runs `IGameTicker.Tick` on `GameLoop` under runtime scope; `ConcurrentQueue<RathenaEvent>` drained at 20 Hz avoids `MaxOrdinaryWork = 4096` overflow and `Role` lock contention |
| BRDG-03 | Fix `RathenaLink.Ro3Walked` reverse map lookup, fix `HybridSync` same-map warp during `SceneLoading` and grounded Y fallback, and gate hybrid overrides cleanly when `RathenaLink.Enabled` is false | Verified `RathenaLink.cs:111-116`, `HybridSync.cs:34-41`, `FunctionService.cs:96-102`; use authoritative `player.Character.Map`, queue pending warp until `Scene.Loaded`, fallback Y via `worldData.Map(at.Scene)?.Born` |
| BRDG-04 | Add automated unit/integration tests for `RathenaProtocol`, `RathenaLink`, `RathenaPlayer`, and `HybridSync` using a fake loopback TCP rAthena fixture in `tests/Ro3Emu.Tests` | Verified `TestServer.StartSyntheticAsync(..., dataDir, args)` accepts `--Rathena:*` args directly without violating `CodeShapeTests` ratchets (`ServerHostCreateOutsideTestServer`, `TaskDelayCallsInTests`, `ClearAllPoolsInTests`) |
| UNIT-01 | Parse rAthena `PACKETVER 20200401` unit packets accurately (`0x09FF`, `0x09FE`, `0x09FD`, `0x0080`, `0x0086`, `0x0088`) with fixed-offset variable-length name parsing | Verified exact `PACKETVER 20200401` structs from `C:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:22180-22395,27976-27981,28100-28106` (`0x09FE` header 83B, `0x09FF` header 84B, `0x09FD` header 90B) and live capture `map_sequence.txt:42-45` |
| UNIT-02 | Maintain a disjoint hybrid entity UID namespace `< 2^53` and mirror rAthena monsters and NPCs into RO3 AOI (`31037`, `31081`, `31014`), including replay on scene load and silent reconnect (`SceneService.Resync`) | Verified all 19 existing UID namespaces (`1L << 40` through `1L << 52`); `HybridUidBase = (1L << 50) | (1L << 49)` is 100% disjoint and losslessly encodes 32-bit rAthena `AID`; per-session AOI mirror cleanly handles pre-`30005` bursts and `SceneService.Resync` |
| UNIT-03 | Suppress native RO3 field monsters and native RO3 NPCs on calibrated hybrid maps while preserving warp portals, reconnect `31037` invariants, and blocking unbridged travel (`30012`, `30131`, `30016`, wings) | Verified exact hook sites in `SceneService.cs:191,320-332,378-382,436,466-514` and `WorldCoreService.Movement.cs:102-110`; preserve `WorldNpcKind.Portal` (`Tag 26`) while hiding `Npc` (`Tag 2`) and `Kafra` (`Tag 28`) |
| UNIT-04 | Provide an extensible RO1 mob/NPC class ID → RO3 `NPCConfig` model mapping table (covering `prt_fild08`, Prontera, and early-game mobs/NPCs, with safe fallback) | Verified exact RO3 `NPCConfig` IDs from `c:\Ragnarok3\ro3emu-hibrido-data\config\NPCConfig.json` + `Localization_en.json` (`5000001` Poring, `5000002` Lunatic, `5000003` Fabre, `5000035` Pupa, `5000017` Drops, `100001` Kafra, etc.) |
</phase_requirements>

## Project Constraints (from AGENTS.md & docs/hybrid/)

- **Two-AI work split (`docs/hybrid/DIVISAO-IA.md`):** Every `PLAN.md` MUST declare `**Executor:** gemini` or `**Executor:** claude` with a one-sentence reason directly under the title. Gemini executes planning, data tables, known-pattern code, and tests; Claude executes RO1 packet framing/layouts, `Rathena/`↔`GameLoop` concurrency, `Ro3Emu.ClientHooks`, and live debugging via handoffs in `.planning/handoffs/`. `[VERIFIED: docs/hybrid/DIVISAO-IA.md:7-43]`
- **Hybrid 1:1 citation rule (`AGENTS.md`, `docs/hybrid/BRIEF.md`):** In `src/Ro3Emu.Server/Rathena/` and the hooks it calls, rAthena is the source of truth — cite RO1 packet IDs and field layouts instead of RO3 client Lua files. `[VERIFIED: AGENTS.md:10-11]`
- **GameLoop confinement & zero mutable `static` state (`AGENTS.md`):** All live gameplay state mutates only on `GameLoop`. Mutable state belongs to host instances, never `static` fields (multi-host test isolation). `[VERIFIED: AGENTS.md:38-42]`
- **Warnings fail the build (`AGENTS.md`):** No `#pragma warning disable`, no `NoWarn`, no compiler-silencing `!`. Must pass `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release`, `dotnet test tests/Ro3Emu.Tests -c Release --filter "Category!=Slow"`, and `dotnet format whitespace --folder`. `[VERIFIED: AGENTS.md:18-28]`
- **Downward-only shape & analyzer ratchets (`tests/Ro3Emu.Tests/CodeShapeTests.cs`, `.editorconfig`):**
  - Server methods ≤ 80 lines (`MethodsOver80Lines = 65`); `RathenaPlayer.ConnectAsync` is currently 110 lines (`RathenaPlayer.cs:55-165`) and should be split!
  - Classes < 15 constructor dependencies (hard ceiling `MaxClassDependencies = 20`; `RoleSessionService` is already at 19).
  - Zero `LinesOver200Chars`, zero `NumericSendGameCalls`, zero `SystemClockCallsInGame` (in `Game/`), `Maps/` files referencing `Ro3Emu.Server.Game` capped at `6` (do NOT put hybrid unit classes in `Maps/` — keep them in `Rathena/`!).
  - Test ratchets: `ServerHostCreateOutsideTestServer = 193`, `ClearAllPoolsInTests = 61`, `TaskDelayCallsInTests = 529`. **New tests MUST use `TestServer` (never `ServerHost.Create`), never call `SqliteConnection.ClearAllPools()`, and never call `Task.Delay(...)`!** `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:14-41,181-189]`
  - `.editorconfig` enforces file-scoped namespaces, collection expressions `[]`, primary constructors (`IDE0290`), `_camelCase` private fields, `PascalCase` `const`/`static readonly`, `[LoggerMessage]` (`CA1848` baseline 370 — do not add raw `_log.LogInformation`/`LogWarning` calls!), and `CultureInfo.InvariantCulture` (`CA1305` baseline 390). `[VERIFIED: .editorconfig:19-93]`
- **Hook-order snapshot (`tests/Ro3Emu.Tests/HookOrderTests.cs`):** `Snapshots/hook-order.txt` pins every subscriber on `SceneService.Loaded`, `SceneService.Leaving`, `SceneService.Resync`, etc. on a default synthetic server (`RathenaLink.Enabled == false`). **Subscribe hybrid hooks inside `if (!link.Enabled) return;` in `HybridSync.Initialize()`** so non-hybrid hook snapshots stay untouched! `[VERIFIED: tests/Ro3Emu.Tests/Snapshots/hook-order.txt:383-451]`
- **Git & Windows build safety:** Short imperative English commit messages, **no attribution trailers**. Never kill user-launched server/game/rAthena processes; if `Ro3Emu.Server.exe` is locked, build with `-o <temp-dir>` or ask the user to stop the server. `[VERIFIED: docs/hybrid/DIVISAO-IA.md:57-61]`

## Summary

Phase 1 transforms RO3Emu Hybrid from a walking-only prototype into a reliable, tested visual mirror of rAthena's living world in Prontera (`10100`) and `prt_fild08` (`10111`). Codebase inspection uncovered three high-severity findings that directly shape the Phase 1 plan:

1. **Silent unit-dropping & corrupted-name bug in existing `RathenaPlayer.cs`:** By inspecting the preprocessed rAthena `PACKETVER 20200401` C++ structs (`C:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:22180-22395`), `0x09FE` (`packet_spawn_unit`) has an **83-byte** fixed header, `0x09FF` (`packet_idle_unit`) has an **84-byte** fixed header (extra `uint8 state` at offset 68), and `0x09FD` (`packet_unit_walking`) has a **90-byte** fixed header (`moveStartTime` + `MoveData[6]`). Existing `RathenaPlayer.cs:226-240` gated on `d.Length > 90` / `d.Length > 96` and read `d.Length - 24`, which silently drops short-named mobs (`"Poring"`, `"Pupa"`, `"Fabre"`, `"Drops"`, `"Spore"`, `"Willow"` are all ≤ 6 bytes!) and reads backwards into `maxHP`/`HP`/`body` whenever `name` is shorter than 24 bytes. Even better, all three packets ALREADY carry `speed`, `clevel`, `maxHP`, `HP`, `isBoss`, and `PosDir`/`MoveData`, giving RO3 complete monster metadata immediately upon entry.
2. **Per-session AOI mirroring beats shared `World` `WorldUnit` registration:** rAthena already performs per-player AOI filtering and blasts `0x09FF` units immediately after `0x007D` LoadEndAck — **1 to 3 seconds before** the Unity client finishes loading the 3D scene and sends `30005 SceneLoaded`. Mirroring rAthena units per session (buffered while `session.SceneLoading`, flushed in one `31037` inside `Scene.Loaded` and `Scene.Resync`, and updated via `31037`/`31081`/`31014` from an `IGameTicker` draining a per-player `ConcurrentQueue`) eliminates login/warp drop races, prevents native RO3 `CombatService`/`MonsterService` from targeting hybrid units via `MapInstance.Near`, and avoids `GameLoop.MaxOrdinaryWork` saturation and `Role` lock contention.
3. **Every classic `prt_fild08` and Prontera monster/NPC already exists in RO3 `NPCConfig.json`:** Querying `c:\Ragnarok3\ro3emu-hibrido-data\config\NPCConfig.json` + `Localization_en.json` revealed 162 native RO3 wild monsters (`5000001` Poring, `5000002` Lunatic, `5000003` Fabre, `5000035` Pupa, `5000017` Drops, `5000007` Willow, `5000005` Chonchon, `5000011` Roda Frog, `5000014` Spore, `5000008` Condor, etc.), mini-bosses (`5100000`..`5100011`), MVPs (`5020001`..`5020018`), and town NPCs (`100001`/`100004` Kafra Staff, `100019` Item Merchant, `100182` Guard, `100034` Inn Attendant, `100091` Blacksmith). For UIDs, **`HybridUidBase = (1L << 50) | (1L << 49)`** is strictly below `2^53`, 100% disjoint from all 19 existing RO3 UID namespaces (`1L << 40..52`), and losslessly embeds the 32-bit rAthena `AID` in bits `0..31`.

**Primary recommendation:** Split Phase 1 into 5 plans respecting `docs/hybrid/DIVISAO-IA.md`: **Plan 01-01 (Claude)** hardens `RoConnection`/`RathenaPlayer` and fixes `PACKETVER 20200401` unit parsing; **Plan 01-02 (Gemini, parallel)** builds the RO1→RO3 `NPCConfig` mapping table and mapper; **Plan 01-03 (Claude)** wires `IGameTicker` queue-drained `GameLoop` sync, `SessionRegistry` cleanup, warp fixes, hybrid UIDs, and per-session AOI mirroring + reconnect replay; **Plan 01-04 (Gemini)** wires native RO3 monster/NPC suppression, remaining travel blocks (`30012`/`30131`/`30016`/wings), and `FunctionService` gating; **Plan 01-05 (Gemini)** adds the loopback `FakeRathenaServer` and automated test suite on `TestServer` + `SyntheticData`.

## Architectural Responsibility Map

| Capability | Primary Tier | Secondary Tier | Rationale |
|------------|-------------|----------------|-----------|
| RO1 TCP framing, keep-alive, `PACKETVER 20200401` packet parsing & outbound serialization | Hybrid Bridge (`RathenaProtocol`, `RathenaPlayer`) — off-loop async I/O | — | Owns raw TCP socket and little-endian wire framing; must never touch `GameSession` or `World` directly |
| Event marshalling, tick batching, warp queueing, & per-session RO3 AOI mirroring (`31037`/`31081`/`31014`) | `GameLoop` (`HybridSync : IStartupInitializer, IGameTicker`, `HybridWorldMirror`) | `SceneService` hooks (`Loaded`, `Leaving`, `Resync`) | Single-threaded loop confinement guarantees race-free `GameSession` state and ordered wire sends |
| RO1 mob/NPC ID → RO3 `NPCConfig` template resolution | Hybrid Bridge Data (`HybridEntityMapper`) | `GameData` (`NPCConfig`) | Pure read-only lookup table validated against `GameData` at load/lookup time |
| Native RO3 entity suppression & travel blocking | World Scene Tier (`SceneService`, `WorldCoreService`, `FunctionService`) | Wired by `HybridSync.Initialize()` | Thin instance delegates (`HybridOwnsTravel`, `HybridSuppressesNativeSpawns`, `HybridSuppressesNativeNpcs`) avoid new constructor deps on heavy `Game/` services |
| Automated hybrid regression testing | Test Harness (`tests/Ro3Emu.Tests`) | `TestServer`, `SyntheticData`, `FakeRathenaServer` | In-process loopback TCP fixture runs under `dotnet test` with zero live rAthena/Unity dependency |

## Standard Stack

No external NuGet packages are required for Phase 1. Everything builds on `.NET 10` BCL primitives already referenced by `src/Ro3Emu.Server`:

### Core
| Library / API | Version | Purpose | Why Standard |
|---------------|---------|---------|--------------|
| `System.Net.Sockets` (`TcpClient`, `TcpListener`, `NetworkStream`) | .NET 10 BCL | Raw RO1 TCP connection (`RoConnection`) and loopback test fixture (`FakeRathenaServer`) | Already used by `RathenaProtocol.cs` `[VERIFIED: src/Ro3Emu.Server/Rathena/RathenaProtocol.cs:2]` |
| `System.Threading.Channels` (`Channel<byte[]>`) | .NET 10 BCL | Single-writer serialized outbound packet queue in `RathenaPlayer` | Eliminates out-of-order fire-and-forget `_ = WalkSafeAsync(...)` tasks `[VERIFIED: src/Ro3Emu.Server/Rathena/RathenaPlayer.cs:39]` |
| `System.Collections.Concurrent` (`ConcurrentQueue<T>`) | .NET 10 BCL | Lock-free producer/consumer queue from `ReadLoopAsync` to `GameLoop` `IGameTicker` | Zero contention on `GameLoop`, bounded per-tick drain |
| `System.Buffers.Binary` (`BinaryPrimitives`) + `ArrayBufferWriter<byte>` / pooled `byte[]` | .NET 10 BCL | Zero-copy little-endian framing without per-packet `List<byte>.ToArray()` / `RemoveRange` | Replaces $O(N)$ shifting in `RathenaProtocol.cs:12,44,49,58-59` |
| `Google.Protobuf` (`Romsg.*`) | Existing repo ref | RO3 wire messages (`AoIViewChangeData`, `EntityBase`, `MovementChangeNtf`, `EntityFaceToAll`) | Native RO3 protocol layer `[VERIFIED: src/Ro3Emu.Server/Maps/GameAoiSink.cs:1]` |
| `xUnit` + `TestServer` + `SyntheticData` + `BotClient` | Existing test stack | Automated unit & integration tests | Required by `AGENTS.md` and `CodeShapeTests.cs` `[VERIFIED: tests/Ro3Emu.Tests/TestServer.cs:16]` |

**Package Legitimacy Audit:** Skipped — Phase 1 installs zero external packages.

## Exact Codebase Audit (Verified Findings)

### 1. Exhaustive Entity UID Namespace Audit (`< 2^53`)

The RO3 client passes unit UIDs through a `double` array (`LC_InteractManager m_kShareMemory`), so every unit UID MUST stay strictly below $2^{53} = 9,007,199,254,740,992$ (`0x0020_0000_0000_0000L`) `[VERIFIED: src/Ro3Emu.Server/Game/Dungeon/ScriptedDungeonService.Scripted.cs:27-32]`.

Every single existing UID allocation in `src/Ro3Emu.Server` was audited by reading its source file:

| Bit Range / Constant | Verbatim Definition | Check Used by Owner | File & Lines |
|----------------------|---------------------|---------------------|--------------|
| `1L << 40` | `private const long NpcUidBase = 1L << 40;` | `if (uid < NpcUidBase) return null; long scene = (uid - NpcUidBase) >> 16;` | `[VERIFIED: src/Ro3Emu.Server/Maps/WorldData.cs:202,277-280]` |
| `1L << 41` | `private const long UidBase = 1L << 41;` | `Uid = UidBase \| ++_serial` | `[VERIFIED: src/Ro3Emu.Server/Game/Combat/MonsterService.cs:50,282]` |
| `1L << 42` | `private const long UidBase = 1L << 42;` | `_nodes.ContainsKey(uid)` | `[VERIFIED: src/Ro3Emu.Server/Game/Character/GatheringService.cs:22,94]` |
| `3L << 42` (`(1L<<43)\|(1L<<42)`) | `private const long ConchUidBase = 3L << 42;` | `if (req.NpcUid >> 40 != ConchUidBase >> 40) return false;` | `[VERIFIED: src/Ro3Emu.Server/Game/Activities/AdventureActivityService.Conches.cs:15,177]` |
| `1L << 43` | `private const long CartUidBase = 1L << 43;` | `monster.Uid & ~CartUidBase` | `[VERIFIED: src/Ro3Emu.Server/Game/Territory/TerritoryEscortService.Actors.cs:14]` |
| `1L << 44` | `private const long CargoUidBase = 1L << 44;` | `uid >= CargoUidBase && uid < CargoUidBase * 2` (`[2^44, 2^45)`) | `[VERIFIED: src/Ro3Emu.Server/Game/Territory/TerritoryEscortService.Actors.cs:15,56]` |
| `1L << 45` | `internal const long WorldPickupUidBase = 1L << 45; internal const long WorldPickupUidEnd = 1L << 46;` | `[2^45, 2^46)` | `[VERIFIED: src/Ro3Emu.Server/Game/Territory/TerritoryWarsService.WorldTypes.cs:12-13]` |
| `1L << 46` | `internal const long TreasureUidPrefix = 1L << 46;` | `TreasureUidPrefix \| session.Role!.Id` | `[VERIFIED: src/Ro3Emu.Server/Game/Core/SceneService.Treasure.cs:14,17]` |
| `(1L << 46) \| (1L << 45)` | `private const long RiftUidBase = 1L << 46 \| 1L << 45;` | `uid >= RiftUidBase && uid < 1L << 47` | `[VERIFIED: src/Ro3Emu.Server/Game/Activities/RiftBattleService.Rift.cs:28,58]` |
| `1L << 47` | `internal const long SceneActorUidBase = 1L << 47;` | `[2^47, 2^48)` | `[VERIFIED: src/Ro3Emu.Server/Game/Dungeon/ScriptedDungeonService.Scripted.cs:32,161]` |
| `1L << 48` | `private const long ChestUidBase = 1L << 48;` | `ChestUidBase \| serial` | `[VERIFIED: src/Ro3Emu.Server/Game/Activities/ChickenBattleService.ChickenItems.cs:61-63]` |
| `1L << 48` | `internal const long UidPrefix = 1L << 48;` | `[2^48, 2^49)` | `[VERIFIED: src/Ro3Emu.Server/Game/Guild/GuildCampfireService.cs:38-42]` |
| `1L << 49` | `internal const long ProjectionIdBase = 1L << 49;` | Plus `7_000_000_000_000L` / `7_100_000_000_000L` | `[VERIFIED: src/Ro3Emu.Server/Game/Market/StallsService.cs:396,404]` |
| `1L << 49` (+ sub-bits 40,46,47,48) | `CannonUidBase = 1L << 49;`, `SiegeBagUidBase = (1L << 49) \| (1L << 46), SiegeBagUidMask = ~((1L << 46) - 1);` | All `< 1L << 50` (bit 50 is 0) | `[VERIFIED: src/Ro3Emu.Server/Game/Territory/WarMachineService.WarMachines.cs:20]`, `[VERIFIED: src/Ro3Emu.Server/Game/Territory/SiegeService.SiegeBags.cs:26,61]` |
| `1L << 50` | `internal const long UidBase = 1L << 50;` | `CompanionUnit.UidBase \| serial` (bit 49 is 0) | `[VERIFIED: src/Ro3Emu.Server/Game/Combat/CompanionUnit.cs:26]` |
| `1L << 51` | `internal const long UidBase = 1L << 51, UidLimit = 1L << 52;` | `[2^51, 2^52)` | `[VERIFIED: src/Ro3Emu.Server/Game/Combat/TowerPetUnit.cs:16]` |
| `1L << 52` | `private long _nextActorId = 1L << 52;` | `>= 2^52` (also `FactionWorldService.ScenePointUidBase = 1L << 52`) | `[VERIFIED: src/Ro3Emu.Server/Game/Character/PetFollowerService.cs:15]` |

**Prescribed Hybrid Entity UID Namespace:**
```csharp
/// <summary>
/// Hybrid (rAthena) mirrored entity UIDs: bit 50 | bit 49 (0x0006_0000_0000_0000), strictly below 2^53
/// (IEEE-754 double precision limit of LC_InteractManager m_kShareMemory) and disjoint from every native
/// RO3 namespace (1L << 40..52, including CompanionUnit at 1L << 50 with bit 49 clear, TowerPetUnit at
/// [2^51, 2^52), and WarMachine/SiegeBag below 2^50). Low 32 bits store the rAthena uint32 AID losslessly;
/// bits 32..39 are reserved for future hybrid sub-kinds (0 = unit, 1 = Phase 4 ground item).
/// </summary>
public const long HybridUidBase = (1L << 50) | (1L << 49);
public const long HybridUidMask = ~((1L << 40) - 1);

public static long ToHybridUid(uint rathenaAid) => HybridUidBase | rathenaAid;
public static bool IsHybridUid(long uid) => (uid & HybridUidMask) == HybridUidBase;
public static uint ToRathenaAid(long uid) => (uint)(uid & 0xFFFF_FFFFL);
```
- **Exactness proof:** Max value with 32-bit AID is `0x0006_0000_FFFF_FFFFL` (`1,688,854,155,231,231`) $\ll 2^{53} - 1$ (`9,007,199,254,740,991`).
- **Disjointness proof:** Every existing range check (`WorldData.Npc`, `Conches`, `Cargo`, `WorldPickup`, `Rift`, `SceneActor`, `Campfire`, `SiegeBag`, `CompanionUnit`, `TowerPetUnit`, `PetFollower`) rejects `0x0006_0000_xxxx_xxxxL`!
- **Forward compatibility for Phases 2, 4, 5:** `ToRathenaAid(uid)` lets Phase 2 (`0x0437` attack target), Phase 4 (`0x0362` floor pickup using `HybridDropBase = HybridUidBase | (1L << 32)`), and Phase 5 (`0x0090` NPC click) recover rAthena's exact `uint32 AID` in $O(1)$!

---

### 2. Verified `PACKETVER 20200401` Unit Packet Layouts (`UNIT-01`)

All three unit entry structs were verified directly from the preprocessed `PACKETVER 20200401` rAthena headers (`#pragma pack(push, 1)`, little-endian) in `C:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt` and cross-checked against live captures in `C:\Ragnarok3\ro3-rathena-bridge\RathenaProbe\bin\Release\net10.0\map_sequence.txt`:

#### `0x09FE` — `struct packet_spawn_unit` (variable, fixed header = **83 bytes**) `[VERIFIED: C:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:22180-22249]`
| Offset | Size | C++ Field | Meaning |
|--------|------|-----------|---------|
| `0` | 2 | `int16 PacketType` | `0x09FE` |
| `2` | 2 | `int16 PacketLength` | Total bytes (`>= 83`, typically `83 + nameLen` or `107`) |
| `4` | 1 | `uint8 objecttype` | `0x0`=PC, `0x5`=MOB, `0x6`=NPC, `0x7`=PET, `0x8`=HOM, `0x9`=MER, `0xA`=ELEM `[ASSUMED]` |
| `5` | 4 | `uint32 AID` | **Primary unit ID** (mobs/NPCs have `AID >= 110000000`, `GID == 0`) `[VERIFIED: map_sequence.txt:42-45]` |
| `9` | 4 | `uint32 GID` | Char ID for PCs, `0` for NPCs/mobs |
| `13` | 2 | `int16 speed` | Walk speed in **ms per cell** (e.g., `150` = 6.67 m/s, `400` = 2.5 m/s) |
| `23` | 2 | `int16 job` | RO1 mob class ID (e.g., `1002` Poring) or NPC sprite ID (e.g., `112` Kafra, `45` Warp, `139` Hidden) |
| `63` | 3 | `uint8 PosDir[3]` | Packed `(X, Y, Dir)` decoded by `Pkt.PosDir(d, 63)` |
| `68` | 2 | `int16 clevel` | Unit level |
| `72` | 4 | `int32 maxHP` | Max HP (may be `0` until damaged for monsters; guard against 0!) |
| `76` | 4 | `int32 HP` | Current HP |
| `80` | 1 | `uint8 isBoss` | Boss flag |
| `81` | 2 | `int16 body` | Body sprite override |
| `83` | `d.Length - 83` (max 24) | `char name[(23 + 1)]` | Null-terminated unit name (may be 0 bytes for mobs!) |

#### `0x09FF` — `struct packet_idle_unit` (variable, fixed header = **84 bytes**) `[VERIFIED: C:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:22325-22395]`
Identical to `0x09FE` through offset `67` (`ySize`), plus **1 byte `uint8 state` at offset `68`** (`0` = standing, `1` = dead, `2` = sitting), shifting offsets `68..83` by **+1**:
- `68` (1B): `uint8 state`
- `69` (2B): `int16 clevel`
- `73` (4B): `int32 maxHP`
- `77` (4B): `int32 HP`
- `81` (1B): `uint8 isBoss`
- `82` (2B): `uint16 body`
- `84` (`d.Length - 84`, max 24B): `char name[(23 + 1)]`
- **Live wire confirmation:** `map_sequence.txt:42` shows `0x09FF(108): FF 09 6C 00 06 86 AB 8E 06 00 00 00 ...` (`108 = 84 + 24`, `objecttype = 0x06`, `AID = 110013318`, `GID = 0`) `[VERIFIED: C:\Ragnarok3\ro3-rathena-bridge\RathenaProbe\bin\Release\net10.0\map_sequence.txt:42]`.

#### `0x09FD` — `struct packet_unit_walking` (variable, fixed header = **90 bytes**) `[VERIFIED: C:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:22251-22323]`
Identical to `0x09FE` through offset `36` (`accessory`), plus **+4B `uint32 moveStartTime` at `37..40`** and **`uint8 MoveData[6]` at `67..72`** (instead of `PosDir[3]` at `63..65`):
- `37` (4B): `uint32 moveStartTime`
- `67` (6B): `uint8 MoveData[6]` — packed `(fromX, fromY, toX, toY, sx, sy)`:
  - `x0 = (d[67] << 2) | (d[68] >> 6)`
  - `y0 = ((d[68] & 0x3F) << 4) | (d[69] >> 4)`
  - `x1 = ((d[69] & 0x0F) << 6) | (d[70] >> 2)`
  - `y1 = ((d[70] & 0x03) << 8) | d[71]`
- `75` (2B): `int16 clevel`
- `79` (4B): `int32 maxHP`
- `83` (4B): `int32 HP`
- `87` (1B): `uint8 isBoss`
- `88` (2B): `uint16 body`
- `90` (`d.Length - 90`, max 24B): `char name[(23 + 1)]`

#### Other Phase 1 Packets
- **`0x0080` (`PACKET_ZC_NOTIFY_VANISH`, 7 bytes)** `[VERIFIED: pp_out.txt:27976-27981]`:
  - `0..1` `int16 packetType = 0x0080`, `2..5` `uint32 gid` (`AID`), `6` `uint8 type` (`0`=out of sight, `1`=died, `2`=logged out, `3`=teleported, `4`=trick dead).
- **`0x0088` (`PACKET_ZC_STOPMOVE`, 10 bytes)** `[VERIFIED: pp_out.txt:28100-28106]`:
  - `0..1` `int16 packetType = 0x0088`, `2..5` `uint32 AID`, `6..7` `uint16 xPos`, `8..9` `uint16 yPos`.
  - **Bug in current `RathenaPlayer.cs:215`:** Only handles `0x0088` when `Pkt.U32(d, 2) == Character.AccountId`. Must ALSO stop mirrored units when `AID != Character.AccountId`!
- **`0x0086` (`ZC_NOTIFY_MOVE`, 16 bytes)** `[VERIFIED: RathenaProtocol.cs:124 (size 16)]` / `[ASSUMED]` (field offsets to confirm in `clif.cpp`):
  - `0..1` `uint16 packetType = 0x0086`, `2..5` `uint32 gid` (`AID`), `6..11` `uint8 MoveData[6]` (`fromX, fromY -> toX, toY`), `12..15` `uint32 moveStartTime`.
  - **Note:** `0x0086` is ABSENT from `packet_lengths_20200401.txt` (verified by search) and MUST remain in `Manual()`!
- **Optional unit name queries (for mobs whose `0x09FF`/`0x09FE` has empty `name`):**
  - Outbound `0x0368` (`CZ_REQNAME2`, 6 bytes: `id` + `uint32 gid`) `[VERIFIED: packet_lengths_20200401.txt: 0x0368 6]`.
  - Inbound `0x0A30` (`PACKET_ZC_ACK_REQNAMEALL`, 106 bytes: `packet_id`, `int32 gid`, `char name[24]`, ...) `[VERIFIED: pp_out.txt:25057-25066]` and `0x0ADF` (`PACKET_ZC_ACK_REQNAMEALL_NPC`, 58 bytes: `packet_id`, `int32 gid`, `int32 groupId`, `char name[24]`, `char title[24]`) `[VERIFIED: pp_out.txt:25080-25087]`.
  - Also add `0x0095 => 30` (`ZC_ACK_REQNAME`) and `0x0195 => 102` (`ZC_ACK_REQNAMEALL` old) to `Manual()` since both are missing from `packet_lengths_20200401.txt` `[VERIFIED: packet_lengths_20200401.txt search]`.

---

### 3. RO3 AOI Wire Payloads Needed to Render Monsters & NPCs (`UNIT-02`)

Verified directly from `Protos/romsg/MG_Entity.proto:61-166`, `Protos/romsg/MG_Scene.proto:231-301`, `Maps/MonsterUnit.cs:189-239`, `Maps/GameAoiSink.cs:10-75`, and `Game/Core/SceneService.cs:392-407`:

1. **Enter / Leave (`GameAoiSink.SyncAoiView = 31037`, `romsg.AoIViewChangeData`):**
   - Enter: add `EntityBase` to `view.Bases`.
   - Leave: add `(ulong)hybridUid` to `view.LeaveAoi`.
2. **Monster `EntityBase` (`EntityType = 1`, `UT_Monster`):** `[VERIFIED: Maps/MonsterUnit.cs:202-228]`
   - `Uuid = (ulong)HybridUid`
   - `EntityTemplateID = (ulong)ro3NpcConfigId` (must be `_iNPCType == 1` in `NPCConfig`)
   - `EntityType = 1`
   - `Name = ""` (client shows `NPCConfig._kName` when empty; if unmapped fallback model is used, pass rAthena's name or verify in-client whether `Name` overrides nameplate)
   - `EntityCamp = (int)(NPCConfig.Get(data, templateId)?.Camp ?? 3)` (all wild monsters in `NPCConfig.json` use `_iCamp = 3`)
   - `ElementType = (int)(NPCConfig.Get(data, templateId)?.Element ?? 0)`
   - `Face = faceDeg`
   - `State = dead ? EntityState.Dead : EntityState.Alive`
   - `BornTimeMs = nowMs`
   - `MovementInfo = new MovementInfo { Pos = pos, Face = faceDeg, ServerTime = nowMs, MoveType = ... }` (if created from `0x09FD`, populate `MoveTypeWalk`, `MoveDuration`, `MovementWalk { Dir = faceDeg, Speed = speedMps, Acc = 0, EndHeight = toY }`)
   - `NotifyType = EntityBase.Types.NotifyType.All`
   - `Property`: `(101, maxHp)`, `(2000, hp)`, `(2002, level)`, `(113, speedCm)`, `(102, 0)`, `(2001, 0)`.
     - **Critical guard:** If rAthena sends `maxHP <= 0` in `0x09FF`/`0x09FE`/`0x09FD`, substitute a positive fallback (e.g., `100` / `100`) so the client does not draw an empty HP bar or dead state!
     - **Speed conversion:** rAthena `speed` is ms/cell (1 cell = 1 m). Convert via `speedMps = speed > 0 ? Math.Clamp(1000f / speed, 0.5f, 15f) : 0f`, `speedCm = (int)MathF.Round(speedMps * 100f)`.
3. **NPC `EntityBase` (`EntityType = 2`, `UT_Npc`):** `[VERIFIED: Game/Core/SceneService.cs:392-407]`
   - `Uuid = (ulong)HybridUid`
   - `EntityTemplateID = (ulong)ro3NpcConfigId` (must be `_iNPCType == 2` in `NPCConfig`)
   - `EntityType = 2`
   - `Name = CleanNpcName(unit.Name)` (strip `#...` hidden rAthena script tag suffix!)
   - `EntityCamp = 0`
   - `Face = faceDeg`
   - `MovementInfo = new MovementInfo { Pos = pos, Face = faceDeg, ServerTime = nowMs }`
   - `NotifyType = EntityBase.Types.NotifyType.All`
4. **Unit Walk / Stop (`GameAoiSink.MovementChange = 31081`, `romsg.MovementChangeNtf`):** `[VERIFIED: Game/Combat/MonsterService.cs:1007-1029]`
   - Walk (`0x0086` / `0x09FD`): compute `face = MonsterService.Angle(fromX, fromZ, toX, toZ)` (`Atan2(dx, dz)` degrees, `0 = +z`, clockwise toward `+x`), `dist = sqrt(dx^2 + dz^2)`, `durationMs = Math.Clamp((int)(dist / speedMps * 1000f), 1, 30000)`. Send `MovementChangeNtf { Uid = hybridUid, TransType = MoveTransNormal, MovementInfo = { Pos = fromPos, ServerTime = nowMs, MoveDuration = durationMs, Face = face, MoveType = MoveTypeWalk, MovementWalk = { Dir = face, Speed = speedMps, Acc = 0, EndHeight = toY } } }`.
   - Stop (`0x0088` or when a walk segment reaches `EndMs`): send `MovementChangeNtf { Uid = hybridUid, TransType = MoveTransNormal, MovementInfo = { Pos = pos, ServerTime = nowMs, Face = face, MoveType = MoveTypeNone } }`.
   - Facing (`GameAoiSink.EntityFaceToAllId = 31014`, `EntityFaceToAll { EntityID = (ulong)hybridUid, Face = face }`).
   - **Grounding:** Resolve Y via `worldData.Map(scene)?.Nav?.WalkHeight(x, z, hintY) ?? worldData.Map(scene)?.Born?.Y ?? session.Position.Y` (and for spawn/warp cells blocked by RO3 props, use `scene.HybridPoint` or `Nav.WalkHeight` fallback).

---

### 4. Exact Native Suppression & Unbridged Travel Hook Sites (`UNIT-03`, `BRDG-03`)

All hook sites verified directly in `src/Ro3Emu.Server/`:

| Site | Current Code | Phase 1 Change |
|------|--------------|----------------|
| Native field monsters | `SceneService.cs:191`: `if (!s.IsBot) await monsters.EnsureSpawnedAsync(destination);` | Guard with `&& HybridSuppressesNativeSpawns?.Invoke(scene) != true` `[VERIFIED: SceneService.cs:191]` |
| Native field MVPs (optional extra hygiene) | `MvpService.cs:269-271`: `ActivateLine(RuntimeMapKey runtime)` subscribed to `scene.PublicLineOpened` | Guard `PublicLineOpened.Invoke(destination)` or add `MvpService` delegate check so RO3 MVPs don't spawn on calibrated hybrid maps (`prt_fild04` etc.) `[VERIFIED: MvpService.cs:169,269-271]` |
| Native map NPCs on load | `SceneService.cs:320-332`: loops `map.Npcs` and sends `31037` (or empty `31037` if `reconnectAoi`) | Filter `map.Npcs` to `npc.Kind == WorldNpcKind.Portal` when `HybridSuppressesNativeNpcs?.Invoke(s) == true`; **always** send `31037` if `view.Bases.Count > 0 \|\| reconnectAoi` `[VERIFIED: SceneService.cs:320-332]` |
| Native map NPCs on reconnect resync | `SceneService.cs:378-382`: loops `map.Npcs` and sends `31037` unconditionally | Same `WorldNpcKind.Portal` filter when `HybridSuppressesNativeNpcs?.Invoke(s) == true`; keep unconditional `SendGameAsync(SyncAoiView, view)` (empty `31037` completes client resync) `[VERIFIED: SceneService.cs:378-382]` |
| Unbridged `30012` SceneTeleport | `SceneService.cs:466-482` | If `HybridOwnsTravel?.Invoke(s) == true`, reply `ErrorCodes.FeatureUnavailable` (or `Parameter`) and do NOT call `EnterSceneAsync` `[VERIFIED: SceneService.cs:466-482]` |
| Unbridged `30131` CustomJump | `SceneService.cs:489-503` | If `HybridOwnsTravel?.Invoke(s) == true`, reply `ErrorCodes.FeatureUnavailable` and do NOT call `EnterSceneAsync` `[VERIFIED: SceneService.cs:489-503]` |
| Unbridged `30016` TaskTrackTeleport | `SceneService.cs:506-514` | If `HybridOwnsTravel?.Invoke(s) == true`, return `false` `[VERIFIED: SceneService.cs:506-514]` |
| Unbridged Fly / Butterfly Wings | `WorldCoreService.Movement.cs:102-110` (`WingJumpAsync`) | If `_scene.HybridOwnsTravel?.Invoke(s) == true`, return `false` `[VERIFIED: WorldCoreService.Movement.cs:102-110]` |
| Unconditional `FunctionService.HybridAlwaysOpen` | `FunctionService.cs:96-102`: `if (HybridAlwaysOpen.Contains(functionId)) return true;` | Add `public bool HybridMode { get; set; }` (default `false`), set `true` in `HybridSync.Initialize()` only when `link.Enabled`, check `if (HybridMode && HybridAlwaysOpen.Contains(functionId)) return true;` `[VERIFIED: FunctionService.cs:96-102]` |
| Static `SessionRegistry.AccountGone` & lock-held `Dispose` | `SessionRegistry.cs:96,100-113` | Replace `public static Action<string>? AccountGone` with instance `public event Action<string>? AccountGone;` (or `Action<string>?` property) and invoke **after** releasing `lock (_sync)`! `[VERIFIED: SessionRegistry.cs:96-113]` |

**Prontera (`10100`) & `prt_fild08` (`10111`) SceneEditor NPC Breakdown** `[VERIFIED: c:\Ragnarok3\ro3emu-hibrido-data\sceneeditor\sc_prontera_001_sceneeditor.json & sc_prt_fild08_001_sceneeditor.json]`:
- **`prontera` (`10100`):** 98 `Tag=2` (`Npc`, `IsServerNpc=true`), 6 `Tag=28` (`Kafra`), 8 `Tag=26` (`Portal`, including 1 `SubType=300` air trigger already filtered by `WorldData.cs:424`). Filtering to `Portal` hides all 104 native NPCs/Kafras while keeping the 7 ground warp visuals!
- **`prt_fild08` (`10111`):** 21 `Tag=2` (`Npc`), 3 `Tag=28` (`Kafra`), 5 `Tag=26` (`Portal`), and 19 monster spawn groups (`5000001` Poring, `5000002` Lunatic, `5000003` Fabre, `5000035` Pupa). Suppressing spawns + non-portal NPCs leaves a clean 3D field with only the 5 warp portals + rAthena's live mobs & NPCs!

---

### 5. Verified RO1 → RO3 `NPCConfig` Model Mapping Data (`UNIT-04`)

All RO3 `NPCConfig` IDs below were verified directly from `c:\Ragnarok3\ro3emu-hibrido-data\config\NPCConfig.json` + `Localization_en.json`:

#### `prt_fild08` & Common Early-Game RO1 Monsters (`_iNPCType = 1`, `_iCamp = 3`)
| RO1 Mob ID `[ASSUMED]` | RO1 Name | Verified RO3 `NPCConfig._iID` | RO3 Name & UnitId |
|------------------------|----------|-------------------------------|-------------------|
| `1001` | Scorpion | `5000022` | Scorpion (`31022`) |
| `1002` | **Poring** (`prt_fild08`) | `5000001` | Poring (`31001`) — **safe monster fallback** |
| `1004` | Hornet | `5000051` | Hornet (`31238`) |
| `1005` | Familiar | `5000019` | Familiar (`31019`) |
| `1007` | **Fabre** (`prt_fild08`) | `5000003` | Fabre (`31003`) |
| `1008` | **Pupa** (`prt_fild08`) | `5000035` | Pupa (`31035`) `[VERIFIED: ro1-monster-hp.json:6-8]` |
| `1009` | Condor | `5000008` | Condor (`31008`) |
| `1010` | Willow | `5000007` | Willow (`31007`) |
| `1011` | Chonchon | `5000005` | Chonchon (`31005`) |
| `1012` | Roda Frog | `5000011` | Roda Frog (`31011`) |
| `1013` | Wolf | `5000095` | Wolf (`31122`) |
| `1014` | Spore | `5000014` | Spore (`31014`) |
| `1015` | Zombie | `5000054` | Zombie (`31099`) |
| `1018` | Creamy | `5000016` | Creamy (`31016`) |
| `1019` | Peco Peco | `5000083` | Peco Peco (`31110`) |
| `1020` | Mandragora | `5000025` | Mandragora (`31025`) |
| `1023` | Orc Warrior / Skeleton | `5000084` (Skeleton `1076`), `5000052` (Soldier Skeleton `1028`), `5000066` (Archer Skeleton `1016`) | Verified wild rows |
| `1025` | Boa | `5000028` | Boa (`31028`) |
| `1031` | Poporing | `5000023` | Poporing (`31023`) |
| `1042` | Steel Chonchon | `5000104` | Steel Chonchon (`31131`) |
| `1047` | Peco Peco Egg | `5000033` | Peco Peco Egg (`31033`) `[VERIFIED: ro1-monster-hp.json:16-18]` |
| `1048` | Thief Bug Egg | `5000034` | Thief Bug Egg (`31034`) |
| `1049` | Picky | `5000004` | Picky (`31004`) |
| `1050` | Picky (Eggshell) | `5000006` | Super Picky (`31006`) |
| `1051` | Thief Bug | `5000015` | Thief Bug (`31015`) |
| `1052` | Rocker | `5000010` | Rocker (`31010`) |
| `1053` | Thief Bug Female | `5000024` | Thief Bug Female (`31024`) |
| `1054` | Thief Bug Male | `5000026` | Thief Bug Male (`31026`) |
| `1055` | Muka | `5000050` | Muka (`31092`) |
| `1056` | Smokie | `5000027` | Smokie (`31027`) |
| `1057` | Yoyo | `5000021` | Yoyo (`31021`) |
| `1058` | Metaller | `5000112` | Metaller (`31139`) |
| `1060` | Bigfoot | `5000031` | Bigfoot (`31031`) |
| `1063` | **Lunatic** (`prt_fild08`) | `5000002` | Lunatic (`31002`) |
| `1068` | Hydra | `5000058` | Hydra (`31086`) |
| `1077` | Poison Spore | `5000029` | Poison Spore (`31029`) |
| `1088` | Vocal (Mini) | `5100000` | Rocker/Vocal Mini (`31169`) |
| `1089` | Toad (Mini) | `5100010` | Toad (`31180`) |
| `1090` | Mastering (Mini) | `5100002` | Mastering (`31173`) |
| `1091` | Dragon Fly (Mini) | `5100003` | Dragon Fly (`31174`) |
| `1092` | Vagabond Wolf (Mini) | `5100006` | Vagabond Wolf (`31176`) |
| `1093` | Eclipse (Mini) | `5100001` | Eclipse (`31172`) |
| `1094` | Ambernite | `5000013` | Ambernite (`31013`) |
| `1095` | Andre | `5000057` | Andre (`31055`) |
| `1096` | Angeling | `5020001` | Angeling (`33001`) |
| `1097` | Ant Egg | `5000085` | Ant Egg (`31112`) `[VERIFIED: ro1-monster-hp.json:25-27]` |
| `1105` | Deniro | `5000055` | Deniro (`31100`) |
| `1107` | Desert Wolf Baby | `5000020` | Baby Desert Wolf (`31020`) |
| `1113` | **Drops** (`prt_fild08`) | `5000017` | Drops (`31017`) |
| `1114` | Dustiness | `5000048` | Dustiness (`31090`) |
| `1120` | Ghostring | `5100005` | Ghostring (`31175`) |
| `1121` | Giearth | `5000061` | Giearth (`31039`) |
| `1128` | Horn | `5000030` | Horn (`31030`) |
| `1160` | Piere | `5000056` | Piere (`31101`) |
| `1161` | Plankton | `5000089` | Plankton (`31116`) |
| `1165` | Sandman | `5000123` | Sandman (`31150`) |
| `1166` | Savage | `5000077` | Savage (`31107`) |
| `1167` | Savage Babe | `5000009` | Savage Babe (`31009`) |
| `1175` | Tarou | `5000018` | Tarou (`31018`) |
| `1177` | Zenorc / Vadon (`1066`) | `5000094` | Vadon (`31121`) |
| `1242` | Marin | `5000088` | Marin (`31115`) |
| `1086` | Golden Thief Bug | `5020002` | Golden Thief Bug (`33002`) |
| `1039` | Baphomet | `5020013` | Baphomet (`33017`) |
| `1080`–`1085` | Plants/Mushrooms | `5000025` (Mandragora) or `5000014` (Spore) | Visual approximation |

*(Plus `src/Ro3Emu.Server/Reconstructed/ro1-aggressive-monsters.json` already contains ~200+ RO1 ID ↔ RO3 `NPCConfig` ID pairs verified against `mob_db.yml`! Gemini can inspect `ro1-aggressive-monsters.json` during Plan 01-02 to populate a rich, verified 100+ mob table effortlessly!)*

#### Prontera & Common RO1 NPCs (`_iNPCType = 2`, `_iCamp = 0`)
| RO1 NPC Sprite ID `[ASSUMED]` | RO1 Role | Verified RO3 `NPCConfig._iID` | RO3 Name & UnitId |
|-------------------------------|----------|-------------------------------|-------------------|
| `45` (`JT_WARPNPC`), `111` (`JT_CLEAR_NPC`), `139` (`JT_HIDDEN_WARP_NPC`), `32767` (`JT_INVISIBLE`) | Invisible / Warp portal | **SKIP** (do not render as human NPC; RO3 keeps `WorldNpcKind.Portal` visuals) | — |
| `112`–`117` (Kafra 1–6) | Kafra Employee | `100001` (`Unit 100045`) or `100004` (`Unit 100076`) | Kafra Staff `[VERIFIED: NPCConfig.json]` |
| `105` (Soldier / Guard) | Prontera Guard / Guide | `100182` (`Unit 100073`) or `100030` (`Unit 100087`) | Guard / Knight's Member |
| `85`, `86`, `87`, `89`, `98` | Merchants / Dealers | `100019` (`Unit 100092`) | Item Merchant |
| `63`, `726` | Blacksmith / Refiner | `100091` (`Unit 100051`) | Blacksmith Making Repairs |
| `53`, `79`, `91`, `721` | Inn / Healer / Nurse / Priest | `100034` (`Unit 100092`) | Inn Attendant |
| `46`–`52`, `54`–`62`, `90`–`104` (Generic Male/Female) | Townspeople / Fallback | `100026` (`Unit 100053`, Young Man) / `100027` (`Unit 100090`, Woman) — **safe NPC fallback** | Young Man / Woman |

**Important NPC template note:** Notice `100001`/`100004` have `_iInteractID = [10000101, 9]` (includes native Kafra teleport `9`), whereas `100019`/`100026`/`100027`/`100182` have single talk interact IDs without `9` `[VERIFIED: NPCConfig.json query]`. Since `HybridOwnsTravel` blocks `InteractKafraTeleport` (`9`) and `worldData.Npc(hybridUid)` returns `null` (Phase 5 will add a hybrid `INpcInteractionHandler`), using `100001` for Kafra looks authentic and cannot trigger native RO3 Kafra teleport!

## Architecture Patterns

### System Architecture Diagram (Phase 1 Target)

```text
  rAthena Map Server (PACKETVER 20200401 TCP)
         │  0x09FE / 0x09FF / 0x09FD / 0x0086 / 0x0088 / 0x0080 / 0x0091
         ▼
  ┌─────────────────────────────────────────────────────────────────────┐
  │ Off-Loop Socket Layer (RathenaProtocol + RathenaPlayer)             │
  │  • RoConnection(RoPacketTable): EOF throws EndOfStreamException,    │
  │    len < 4 or unknown ID fails loudly & closes socket               │
  │  • ReadLoopAsync: parses immutable RathenaEvent structs (UnitEnter, │
  │    UnitMove, UnitStop, UnitVanish, Warped, Disconnected)            │
  │    → enqueues into per-player ConcurrentQueue<RathenaEvent>         │
  │  • Outbound Channel<byte[]> writer loop (serialized 0x035F/0x0360)  │
  └──────────────────────────────┬──────────────────────────────────────┘
                                 │ ConcurrentQueue<RathenaEvent> (lock-free)
                                 ▼
  ┌─────────────────────────────────────────────────────────────────────┐
  │ GameLoop Thread (20 Hz IGameTicker: HybridSync + HybridWorldMirror) │
  │  1. Drain up to N events/tick per online session                    │
  │  2. Warped (0x0091):                                                │
  │     • If SceneLoading on same scene → store PendingWarp             │
  │     • Else PostOwned(session, ApplyWarpAsync) ON GameLoop           │
  │  3. UnitEnter/Move/Stop/Vanish:                                     │
  │     • Filter hidden/warp NPCs (job 45/111/139/32767)                │
  │     • Map RO1 job → RO3 NPCConfig via HybridEntityMapper            │
  │     • Convert RO1 (x,y) → RO3 (x,y,z) via RathenaLink.ToRo3 + Nav   │
  │     • Update session's per-account MirroredUnit dictionary          │
  │     • If !session.SceneLoading: batch & send 31037 / 31081 / 31014  │
  │  4. Scene.Loaded & Scene.Resync (subscribed only when link.Enabled):│
  │     • Flush full MirroredUnit snapshot in one 31037 packet          │
  │     • Apply any queued PendingWarp                                  │
  │  5. Scene.Leaving & SessionRegistry.AccountGone (outside _sync):    │
  │     • Clear mirrored units / dispose RathenaPlayer cleanly          │
  └──────────────────────────────┬──────────────────────────────────────┘
                                 │ 31037 SyncAoiView / 31081 MovementChange
                                 ▼
                      RO3 Unity Client (3D View)
```

### Recommended File Structure (`src/Ro3Emu.Server/Rathena/`)

```text
src/Ro3Emu.Server/Rathena/
├── RathenaProtocol.cs       # RoPacketTable (instance), RoConnection (EOF/framing fixes), Pkt (MoveData, UTF-8/ASCII)
├── RathenaPlayer.cs         # Split ConnectAsync helpers, Channel<byte[]> writer, PACKETVER 20200401 unit parser, ConcurrentQueue<RathenaEvent>
├── RathenaLink.cs           # Instance RoPacketTable, IsCalibratedScene, fixed Ro3Walked (uses player.Character.Map), AccountGone hook
├── HybridEntityMapper.cs    # RO1 mob/NPC class ID → RO3 NPCConfig ID lookup (JSON + embedded defaults + safe fallbacks)
├── HybridUid.cs             # HybridUidBase = (1L<<50)|(1L<<49), ToHybridUid / IsHybridUid / ToRathenaAid
├── HybridSync.cs            # IStartupInitializer + IGameTicker: drains events on GameLoop, wires SceneService/FunctionService/SessionRegistry
└── HybridWorldMirror.cs     # Per-session mirrored unit state, EntityBase/MovementChangeNtf builders, Scene.Loaded/Resync/Leaving flush
```

*(Note: Keep all new hybrid classes in `src/Ro3Emu.Server/Rathena/`, NOT in `Maps/`, to respect `CodeShapeTests.CoreLayersRespectGameBoundaries` (`Maps` max 6 refs to `Game`) and `NoLooseSourceFilesInGameRoot`!)*

### Anti-Patterns to Avoid
- **Never call `loop.PostOwned(session, ...)` from `ReadLoopAsync`:** `PostOwned` immediately reads `session.Role`, `session.Attachment`, and `session.Owner` on the caller's thread (`GameLoop.Ownership.cs:70-72`). Always resolve `session` and call `PostOwned` from `IGameTicker.Tick` ON `GameLoop`!
- **Never invoke `RathenaLink.Leave` inside `lock (_sync)` in `SessionRegistry.Unregister`:** Capture `string? goneAccount` inside the lock and invoke `AccountGone?.Invoke(goneAccount)` AFTER exiting `lock (_sync)`.
- **Never push hybrid units into `World.AddUnitAsync` (`MapInstance.Units`):** Putting hybrid units into `World` exposes them to native `MonsterService` / `CombatService` AoE scans, `MapInstance.Tick` dormant polling, and RO3's 60 m `ViewRadius` instead of rAthena's authoritative AOI. Keep them per-session in `HybridWorldMirror`!
- **Never subscribe `HybridSync` to `SceneService.Loaded`/`Leaving`/`Resync` when `RathenaLink.Enabled == false`:** Doing so changes `tests/Ro3Emu.Tests/Snapshots/hook-order.txt` and fails `HookOrderTests`.
- **Never use `d.Length - 24` for unit names or `d.Length > 90` for `0x09FE`/`0x09FF`:** Always slice from fixed header offset (`83` for `0x09FE`, `84` for `0x09FF`, `90` for `0x09FD`).

## Don't Hand-Roll

| Problem | Don't Build | Use Instead | Why |
|---------|-------------|-------------|-----|
| Game-loop thread marshalling | Custom `Thread` + manual `ManualResetEvent` or per-packet `loop.PostOwned` | `IGameTicker` registered via `CoreComposition` + `ConcurrentQueue<RathenaEvent>` | `GameLoop` already runs all `IGameTicker`s at 20 Hz under a runtime scope (`GameLoop.Ownership.cs:102`) |
| Outbound TCP serialization | Fire-and-forget `_ = WalkSafeAsync(...)` racing on `SemaphoreSlim` | `Channel.CreateBounded<byte[]>` + single writer task | Guarantees strict FIFO ordering of `0x035F` walks and `0x0360` keep-alives |
| Integration test server bootstrap | Custom `ServerHost.Create` + manual port/SQLite teardown | `TestServer.StartSyntheticAsync(..., dataDir, args)` | `CodeShapeTests` forbids new `ServerHost.Create` and `SqliteConnection.ClearAllPools()` calls |
| Angle calculation for walking units | Ad-hoc trigonometry | `MonsterService.Angle(fromX, fromZ, toX, toZ)` | Already verified to match RO3 client `WalkReq.dir` convention (`0 = +z`, clockwise toward `+x`) `[VERIFIED: MonsterService.cs:1103-1108]` |
| Ground height snapping | Reusing player's previous `s.Position.Y` | `worldData.Map(scene)?.Nav?.WalkHeight(x, z, hintY) ?? map.Born?.Y` | Prevents units/warps from floating or sinking after map transitions |

## Common Pitfalls

### Pitfall 1: Units Arriving From rAthena Before `30005 SceneLoaded`
- **What goes wrong:** On login (`RoleSessionService.cs:289`) and warp (`0x0091`), `RathenaPlayer` sends `0x007D` LoadEndAck immediately, and rAthena blasts all nearby `0x09FF` NPCs/monsters within ~50 ms — while the RO3 Unity client takes 1–3 seconds to load the 3D scene and send `30005`. Sending `31037` before `30005` causes Unity to discard all units on scene finish!
- **How to avoid:** Always update the session's `MirroredUnits` map immediately on tick, but ONLY send live `31037`/`31081` packets when `!session.SceneLoading && session.ReceivesMessages`. Flush the entire `MirroredUnits` map in one `31037` inside `SceneService.Loaded` AND `SceneService.Resync`!

### Pitfall 2: Silent Reconnect Stalls Without `31037`
- **What goes wrong:** Suppressing all native `map.Npcs` on a map without portals could skip sending `31037` in `SceneLoadedAsync` (`SceneService.cs:327-332`) or `ResyncAsync` (`378-382`), causing the RO3 client to hang forever waiting for reconnect completion.
- **How to avoid:** Keep `WorldNpcKind.Portal` in the native `31037`, preserve the `else if (reconnectAoi)` / `if (view.Bases.Count > 0 || reconnectAoi)` empty-`31037` fallback in `SceneLoadedAsync`, and keep the unconditional `SendGameAsync(SyncAoiView, view)` in `ResyncAsync`.

### Pitfall 3: Rendering rAthena Invisible Trigger NPCs (`139`, `111`, `32767`) or Duplicate Warps (`45`)
- **What goes wrong:** rAthena sends invisible script triggers (`job == 139`, `111`, `32767`) and warp portals (`job == 45`) via `0x09FF` (`objecttype == 6`). Mapping them to a fallback human NPC spawns dozens of standing humans in doorways and fields!
- **How to avoid:** Explicitly skip `objecttype == 6` units whose `job` is in the invisible/warp ignore set (`45`, `111`, `139`, `32767`, `<= 0`). Since `WorldNpcKind.Portal` stays visible on RO3's side, warp visuals remain intact without duplicates.

### Pitfall 4: `CodeShapeTests` & `AnalyzerBaseline` Ratchet Failures
- **What goes wrong:** Adding a new method > 80 lines, adding raw `_log.LogInformation(...)` (`CA1848`), adding `Task.Delay(...)` in a test (`TaskDelayCallsInTests`), adding `ServerHost.Create` outside `TestServer`, or adding a `Maps/` file referencing `Ro3Emu.Server.Game` fails CI immediately.
- **How to avoid:** Keep methods ≤ 40–60 lines (and split `RathenaPlayer.ConnectAsync` to *lower* `MethodsOver80Lines`!), use `[LoggerMessage]` partial methods in `Rathena/`, place all new hybrid code in `src/Ro3Emu.Server/Rathena/`, and wait in tests with `TaskCompletionSource` / `BotClient.Inbox.WaitAsync` / `TestServer.UntilAsync` (zero new `Task.Delay` calls!).

### Pitfall 5: `0x09FF` Monsters With `maxHP == 0`
- **What goes wrong:** In rAthena, undamaged monsters often arrive in `0x09FF` / `0x09FE` / `0x09FD` with `maxHP = 0, HP = 0` (rAthena only reveals exact mob HP on hit via `0x0977` or when `show_mob_info` is enabled). Sending `Property (101, 0)` / `(2000, 0)` in RO3 `EntityBase` may cause the client to treat the monster as dead or unclickable.
- **How to avoid:** When building a monster `EntityBase`, if `unit.MaxHp <= 0`, send a positive placeholder (e.g., `100` / `100` or the RO3 `NPCConfig` template's MaxHp) until real HP updates arrive in Phase 2 (`0x0977`).

## Recommended Phase 1 Plan Breakdown (Gemini vs Claude per `DIVISAO-IA.md`)

| Plan | Scope & Requirements | Executor | Why This Executor (`DIVISAO-IA.md`) | Dependencies |
|------|---------------------|----------|-------------------------------------|--------------|
| **01-01** | **Bridge Framing & `PACKETVER 20200401` Unit Parsing** (`BRDG-01`, `UNIT-01`): Fix `RoConnection` EOF (`EndOfStreamException`) & framing (`len >= 4`, fatal unknown ID, pooled buffer, instance `RoPacketTable`), add `0x0086`/`0x0095`/`0x0195`/`0x0A30`/`0x0ADF` lengths, fix `0x09FE`(83B)/`0x09FF`(84B)/`0x09FD`(90B) parsing + `0x0086` + `0x0088` (all units) + `0x0080`, split `RathenaPlayer.ConnectAsync` (≤ 80 lines), add `Channel<byte[]>` writer and `ConcurrentQueue<RathenaEvent>` producer | **claude** | RO1 wire protocol framing, `PACKETVER 20200401` packet layouts (`0x0086` offset verification in `clif.cpp`), and socket/reader concurrency in `src/Ro3Emu.Server/Rathena/` | None (Wave 1) |
| **01-02** | **RO1→RO3 Monster & NPC Model Mapping Table** (`UNIT-04`): Create `HybridEntityMapper` + editable JSON/embedded mapping covering `prt_fild08`, Prontera, and 100+ early-game RO1 mobs (cross-referenced with `Reconstructed/ro1-aggressive-monsters.json` & `ro1-monster-hp.json`), Prontera NPCs (`100001` Kafra, `100019` Merchant, `100182` Guard, etc.), hidden/warp ignore set (`45`, `111`, `139`, `32767`), safe `GameData`-validated fallbacks, and unit tests | **gemini** | Data table (RO1 monster/NPC → RO3 model) + simple config loader + unit tests — explicitly Gemini territory in `DIVISAO-IA.md` | None (Wave 1, parallel with 01-01) |
| **01-03** | **GameLoop Tick Sync, Hybrid UIDs & Per-Session AOI Mirroring** (`BRDG-02`, `BRDG-03` [thread/warp], `UNIT-02`): Remove static `SessionRegistry.AccountGone` (invoke instance hook outside `_sync`), fix `RathenaLink.Ro3Walked` to use authoritative `player.Character.Map`, add `HybridUid` (`(1L<<50)\|(1L<<49)`), make `HybridSync` an `IGameTicker` draining `ConcurrentQueue<RathenaEvent>` on `GameLoop`, queue same-map warps during `SceneLoading` + grounded Y fallback, implement `HybridWorldMirror` (`31037`/`31081`/`31014` + `Scene.Loaded`/`Leaving`/`Resync` hooks gated on `link.Enabled`) | **claude** | `Rathena/`↔`GameLoop` threading, `SessionRegistry` lock safety, `OwnerRegistry`/`PostOwned` ownership, and AOI entity/movement synchronization | 01-01, 01-02 (Wave 2) |
| **01-04** | **Native Entity Suppression, Travel Blocking & Hybrid Gate Cleanup** (`UNIT-03`, `BRDG-03` [gating]): Add `HybridSuppressesNativeSpawns` & `HybridSuppressesNativeNpcs` delegates on `SceneService`, suppress native monsters (`SceneService.cs:191`) & non-portal NPCs (`SceneService.cs:320-332,378-382`) while preserving `WorldNpcKind.Portal` and reconnect `31037`, block `30012`/`30131`/`30016`/wings in hybrid mode, gate `FunctionService.HybridAlwaysOpen` behind `HybridMode` | **gemini** | Applies the exact existing `SceneService.HybridOwnsTravel` delegate pattern already established in `SceneService.cs:436,529` | 01-03 (Wave 3) |
| **01-05** | **Fake Loopback rAthena Fixture & Automated Phase 1 Test Suite** (`BRDG-04`): Build `FakeRathenaServer` (loopback `TcpListener` speaking Login/Char/Map + unit/warp/EOF/split-frame injection), `RathenaProtocolTests`, and `HybridBridgeTests` on `TestServer.StartSyntheticAsync` + `SyntheticData` covering all BRDG & UNIT requirements with zero `CodeShapeTests` ratchet regressions | **gemini** | Automated unit/integration tests and verification documentation — explicitly Gemini territory in `DIVISAO-IA.md` | 01-03, 01-04 (Wave 4) |

*(Note: After Plan 01-05 passes `dotnet test`, a quick live smoke test in Prontera and `prt_fild08` via `iniciar_servidor_hibrido.bat` + `jogar_hibrido.bat` confirms visual rendering, facing angles, and walking interpolation in Unity; any visual/packet anomaly hands off to Claude per `DIVISAO-IA.md`.)*

## Assumptions Log

| # | Claim | Section | Risk if Wrong |
|---|-------|---------|---------------|
| A1 | `0x0086` (`ZC_NOTIFY_MOVE`, 16B) byte layout is `packetType(0..1)`, `gid(2..5)`, `MoveData[6](6..11)`, `moveStartTime(12..15)` | Section 2 (`UNIT-01`) | Misread coordinates on moving monsters; Claude must confirm against `C:\Ragnarok\2_Server\src\map\clif.cpp` `clif_move` in Plan 01-01 |
| A2 | `objecttype` byte at offset `4` in `0x09FE`/`0x09FF`/`0x09FD` uses rAthena values `0x0`=PC, `0x5`=MOB, `0x6`=NPC, `0x7`=PET, `0x8`=HOM, `0x9`=MER, `0xA`=ELEM | Section 2 (`UNIT-01`) | Monsters misclassified as NPCs or skipped; Claude must confirm `enum e_objecttype` / `clif_set_unit_idle` in `C:\Ragnarok\2_Server` in Plan 01-01 (`0x06`=NPC already confirmed from `map_sequence.txt:42-45`) |
| A3 | RO1 8-direction `Dir` (0..7) goes counter-clockwise from North (`0=N, 1=NW, 2=W, 3=SW, 4=S, 5=SE, 6=E, 7=NE`), converting to RO3 clockwise yaw via `((8 - (dir & 7)) & 7) * 45f` | Section 3 (`UNIT-02`) | Idle NPCs/monsters face mirrored left/right; Claude confirms against `path.hpp` and live in-client check |
| A4 | Standard pre-renewal RO1 `mob_db` IDs (`1002` Poring, `1063` Lunatic, `1007` Fabre, `1113` Drops, etc.) and classic RO1 NPC sprite IDs (`45` warp, `111`/`139` hidden, `112`–`117` Kafra) match the user's `C:\Ragnarok\2_Server\db\pre-re\mob_db.yml` | Section 5 (`UNIT-04`) | Wrong model for a specific mob/NPC; Plan 01-02 can cross-check against `Reconstructed/ro1-aggressive-monsters.json` and editable JSON overrides |
| A5 | Whether non-empty `EntityBase.Name` on `EntityType = 1` overrides `NPCConfig._kName` in the RO3 client | Section 3 (`UNIT-02`) | Fallback monsters show "Poring" instead of rAthena name; verified in live smoke test after Plan 01-03 |

## Open Questions (RESOLVED)

1. **[RESOLVED] Monster names when rAthena sends empty `name` in `0x09FE`/`0x09FF`/`0x09FD`:**
   - Resolution (Plan `01-01` & `01-03`): Mapped monsters (`EntityType = 1`) use RO3 `NPCConfig._kName` (`EntityBase.Name = ""`) with zero extra round-trips; fallback monsters and NPCs (`EntityType = 2`) use `HybridModelMap.CleanNpcName` from the packet and update via `0x0095`/`0x0195`/`0x0A30`/`0x0ADF` (`UnitNameUpdatedEvent`).
2. **[RESOLVED] Existing `dotnet test` / `CodeShapeTests` status after commit `54c7e9d`:**
   - Resolution (verified live on 2026-12-13: 1,781 passed, 2 failed, 0 build warnings): `CodeShapeTests.MethodsOver80LinesOnlyGoDown` grew from `65` to `67` due to `RathenaPlayer.ConnectAsync` (111 lines, split in Plan `01-01`) and `SdkEndpoints.Map` (90 lines, split in Plan `01-04`). Residual `CA1848`/`CA1305` calls in `Rathena/*`, `SdkEndpoints.cs`, and `RoleSessionService.cs` are cleaned up in Plans `01-01`, `01-03`, and `01-04`, and `AnalyzerBaseline` is verified in Plan `01-05`.

## Environment Availability

| Dependency | Required By | Available | Version | Fallback |
|------------|------------|-----------|---------|----------|
| `.NET SDK` | Build & `dotnet test` | ✓ | `11.0.101` (sandboxed subagent cannot invoke `dotnet test` due to Registry telemetry guard; full dev shell works) | — |
| Exported RO3 data (`c:\Ragnarok3\ro3emu-hibrido-data`) | `NPCConfig.json`, `Localization_en.json`, `rathena/map_calibration.json`, `packet_lengths_20200401.txt` | ✓ | Present on disk (`3,943` NPC rows, `1,238` packet lengths, `81` calibrated maps) | `SyntheticData` for automated tests |
| Preprocessed rAthena headers (`C:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt`) | Verifying `PACKETVER 20200401` structs | ✓ | Present on disk | — |
| Live rAthena (`C:\Ragnarok\2_Server`) & RO3 Client (`C:\Games\Ragnarok3`) | Manual visual smoke test only (NOT required for `dotnet test`) | Assumed present per `PROJECT.md` | `PACKETVER 20200401` | `FakeRathenaServer` loopback fixture for CI/automated tests |

## Security Domain

`security_enforcement` is not explicitly disabled in `.planning/config.json`, so Phase 1 applies standard local-network defensive hygiene:

### Applicable ASVS Categories
| ASVS Category | Applies | Standard Control |
|---------------|---------|-----------------|
| V2 Authentication | No (unchanged from validated `AUTH-01`) | Existing `SdkEndpoints` + `RathenaLink.CheckLoginAsync` |
| V3 Session Management | Yes | Fix `SessionRegistry.Unregister` lock-held disposal; clear credentials / players cleanly on account teardown (`BRDG-01`/`BRDG-02`) |
| V4 Access Control | Yes | Block unbridged RO3 client travel RPCs (`30012`, `30131`, `30016`, wings) in hybrid mode so client cannot desync from rAthena (`UNIT-03`) |
| V5 Input Validation | Yes | Validate rAthena variable-length packet headers (`len >= 4`, max packet size cap e.g. 65535, bounds check every fixed header before slicing in `RathenaProtocol`/`RathenaPlayer`) (`BRDG-01`/`UNIT-01`) |
| V6 Cryptography | No (local unobfuscated RO1 TCP) | Existing RO3 RSA+RC4 gates unchanged |

### Known Threat Patterns for Raw TCP Binary Framing
| Pattern | STRIDE | Standard Mitigation |
|---------|--------|---------------------|
| Corrupted / short variable-length packet (`len < 4`) causing infinite loop or out-of-bounds slice | Denial of Service | Enforce `if (len < 4) throw new InvalidDataException(...)` and close connection cleanly |
| Socket EOF misclassified as timeout | Denial of Service (100% CPU busy-loop) | Throw `EndOfStreamException` on `n == 0` in `FillAsync` and exit `ReadLoopAsync` |
| Unknown packet ID corrupting TCP stream framing | Tampering / Desync | Treat `len == 0` as fatal framing error (log packet ID + hex prefix and disconnect cleanly instead of draining `_buffer.Count`) |

## Sources

### Primary (HIGH confidence)
- `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`, `RathenaLink.cs`, `RathenaPlayer.cs`, `HybridSync.cs` — current hybrid bridge implementation
- `src/Ro3Emu.Server/Maps/WorldData.cs`, `World.cs`, `WorldUnit.cs`, `MonsterUnit.cs`, `GameAoiSink.cs` — RO3 world, AOI, and unit serialization
- `src/Ro3Emu.Server/Game/Core/SceneService.cs`, `SceneService.Travel.cs`, `SceneService.Treasure.cs`, `SessionRegistry.cs`, `RoleSessionService.cs`, `GameLoop.cs`, `GameLoop.Ownership.cs`, `WorldCoreService.Movement.cs` — scene lifecycle, travel, and `GameLoop` ownership
- `src/Ro3Emu.Server/Game/Combat/MonsterService.cs`, `MonsterService.Ro1Hp.cs`, `MonsterService.Ro1Aggression.cs`, `CompanionUnit.cs`, `TowerPetUnit.cs` — monster spawning, movement packets, and RO1 reference data
- `src/Ro3Emu.Server/Game/Character/FunctionService.cs`, `GatheringService.cs`, `PetFollowerService.cs`, `CharacterService.cs`, `CharacterService.Progression.cs` — function gates & UID ranges
- `src/Ro3Emu.Server/Protos/romsg/MG_Entity.proto`, `MG_Scene.proto` — wire protobuf contracts
- `C:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:22180-22395,25057-25087,27976-27981,28100-28106` — preprocessed `PACKETVER 20200401` C++ structs
- `C:\Ragnarok3\ro3-rathena-bridge\RathenaProbe\bin\Release\net10.0\map_sequence.txt:42-45` — live captured `0x09FF` wire bytes from user's rAthena server
- `c:\Ragnarok3\ro3emu-hibrido-data\config\NPCConfig.json`, `Localization_en.json`, `sceneeditor\sc_prontera_001_sceneeditor.json`, `sc_prt_fild08_001_sceneeditor.json`, `rathena\map_calibration.json`, `rathena\packet_lengths_20200401.txt` — exported RO3 & calibration data
- `tests/Ro3Emu.Tests/CodeShapeTests.cs`, `TestServer.cs`, `SyntheticData.cs`, `Snapshots/hook-order.txt` — test architecture and CI ratchets

## Metadata

**Confidence breakdown:**
- Standard stack & tooling: HIGH — zero new packages, all `.NET 10` BCL + existing `TestServer`
- UID namespace & RO3 AOI wire format: HIGH — all 19 UID bit ranges and all protobuf messages verified directly by reading source files
- `PACKETVER 20200401` unit packets: HIGH for `0x09FE`/`0x09FF`/`0x09FD`/`0x0080`/`0x0088`/`0x0A30`/`0x0ADF` (verified from `pp_out.txt` + live capture); MEDIUM for `0x0086` offsets & `objecttype`/`Dir` enums (Claude verifies in `clif.cpp`/`path.hpp` during Plan 01-01)
- RO1→RO3 `NPCConfig` model IDs: HIGH — verified directly against `NPCConfig.json` + `Localization_en.json`

**Research date:** 2026-12-13
**Valid until:** 2027-01-12 (stable codebase & pinned `PACKETVER 20200401`)
