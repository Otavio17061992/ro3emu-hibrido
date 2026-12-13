<!-- refreshed: 2026-12-13 -->
# Architecture

**Analysis Date:** 2026-12-13

## System Overview

RO3Emu Hybrid couples an unmodified-gameplay **rAthena pre-renewal server** (RO1 authority, `PACKETVER 20200401`, no obfuscation) with the **Ragnarok Online 3 Unity client** (3D visual renderer) by embedding a per-player RO1 TCP client bridge inside RO3Emu (`.NET 10`). rAthena is the source of truth for accounts, characters, maps, movement, and upcoming gameplay rules (phases 1-6); RO3Emu translates rAthena state into RO3 protobuf/AOI messages while keeping upstream RO3Emu's full single-threaded engine, persistence, and client-patching stack intact.

```text
┌────────────────────────────────────────────────────────────────────────────┐
│                   RO3 Unity Client (C:\Games\Ragnarok3)                    │
│  Patched via `src/Ro3Emu.ClientTools` + `src/Ro3Emu.ClientPatching`        │
│  Runtime hooks: `src/Ro3Emu.ClientHooks` (`Ro1Layout`, `ChatCooldown`,     │
│                 `UiTweaks`, `LuaPatches`, `Diagnostics`, `UrlRewrite`)     │
└───────────┬──────────────────────────┬──────────────────────────┬──────────┘
            │ HTTP (:5380)             │ TCP MicroGate (:20000)   │ TCP GameGate (:33100)
            │ `/sdk/login`             │ Phonest RC4+ZLib         │ Phonest RC4+ZLib
            ▼                          ▼                          ▼
┌────────────────────────────────────────────────────────────────────────────┐
│                  RO3Emu Hybrid Server (`src/Ro3Emu.Server`)                │
├──────────────────────┬──────────────────────────┬──────────────────────────┤
│ HTTP & Auth Layer    │ Gate & Message Pipeline  │ Hybrid Bridge Layer      │
│ `Http/SdkEndpoints`  │ `Micro/MicroGateServer`  │ `Rathena/RathenaLink`    │
│ `Http/OpsEndpoints`  │ `Game/Core/GameGateServer│ `Rathena/RathenaPlayer`  │
│ `Http/PanelBackend*` │ `Game/Core/GameMessageHandler`│ `Rathena/RathenaProtocol`│
│                      │ `Game/Messages/*`        │ `Rathena/HybridSync`     │
└───────────┬──────────┴─────────────┬────────────┴────────────┬─────────────┘
            │                        │                         │
            │                        ▼                         │ Raw RO1 TCP
            │         ┌──────────────────────────────┐         │ (little-endian,
            │         │ Single-Threaded `GameLoop`   │         │  2-byte packet id)
            │         │ `Game/Core/GameLoop.cs`      │         ▼
            │         │ `Maps/World.cs` + `GameAoiSink` │  ┌─────────────────────────┐
            │         │ `Game/Core/SceneService.cs`  │  │ rAthena Pre-Renewal     │
            │         │ `Game/Core/RoleSessionService`│ │ Login (:6900) -> Char   │
            │         │ `Game/Combat/*`, `Character/*`│ │ -> Map Server           │
            │         └──────────────┬───────────────┘  │ (PACKETVER 20200401)    │
            │                        │ `DbPlan`         └─────────────────────────┘
            ▼                        ▼
┌────────────────────────────────────────────────────────────────────────────┐
│                 SQLite WAL Persistence (`Accounts/Persistence`)            │
│  Single `DbWriter` (`ro3-db-writer`) + `DbReadPool` (gameplay 4 / panel 2) │
│  `Economy/EconomyLedgerWrite` + `Accounts/DatabaseMigrations`              │
└────────────────────────────────────────────────────────────────────────────┘
```

## Component Responsibilities

| Component | Responsibility | File |
|-----------|----------------|------|
| Hybrid Bridge Coordinator | Singleton config (`Rathena` section), login verification (`CheckLoginAsync`), credential cache, per-account `RathenaPlayer` registry, RO1↔RO3 map coordinate calibration (`ToRo3`, `ToRathena`) | `src/Ro3Emu.Server/Rathena/RathenaLink.cs` |
| Hybrid Per-Player RO1 Client | Performs RO1 login→char→map handshake, maintains background reader (`ReadLoopAsync`) and 10 s keep-alive (`0x0360`), sends `CZ_REQUEST_MOVE2` (`0x035F`), tracks nearby `Units` (`0x09FD`/`0x09FE`/`0x09FF`/`0x0080`), raises `Warped` on `0x0091` | `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs` |
| Hybrid Wire Protocol | Little-endian RO1 TCP framer (`RoConnection`), packet-length lookup (`Manual` + `<DataDir>/rathena/packet_lengths_20200401.txt`), binary read/write & 3-byte PosDir/PIN permutation helpers (`Pkt`) | `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs` |
| Hybrid rAthena→RO3 Sync | `IStartupInitializer` wiring `SceneService.HybridOwnsTravel` and `RathenaLink.OnWarp`, marshalling rAthena warps onto `GameLoop` via `loop.PostOwned` | `src/Ro3Emu.Server/Rathena/HybridSync.cs` |
| Host Composition Root | Builds ASP.NET Core host, registers 11 feature composition modules (`CoreComposition`, `CharacterComposition`, `CombatComposition`, etc.), wires hooks and GM commands | `src/Ro3Emu.Server/ServerHost.cs`, `src/Ro3Emu.Server/Composition/CoreComposition.cs` |
| Single-Threaded Game Loop | Dedicated `game-loop` thread with custom `SynchronizationContext`, 50 ms `IGameTicker` tick, priority timer queue, virtualizable `TimeProvider`, graceful drain | `src/Ro3Emu.Server/Game/Core/GameLoop.cs` |
| Network Gates & Framing | Async TCP listener (`GateListener`), RSA key exchange + RC4 + ZLib (`StreamConvertor`), Phonest framing (`PhonestChannel`), pre-world (`MicroGateServer`) and world (`GameGateServer`) gates | `src/Ro3Emu.Server/Net/GateListener.cs`, `src/Ro3Emu.Server/Micro/MicroGateServer.cs`, `src/Ro3Emu.Server/Game/Core/GameGateServer.cs` |
| Message Router & Admission | Validates `SessionStage`, rate limits, acquires `OwnerRegistry` reservations (`RouteAdmission`), dispatches protobuf payloads across ordered `IMessageModule`s | `src/Ro3Emu.Server/Game/Core/GameMessageHandler.cs`, `src/Ro3Emu.Server/Game/Messaging/MessageRoutes.cs` |
| Role Session & Movement | Role create/select (`InitializeSelectedRoleAsync` places role from rAthena), `WalkAsync` (forwards steps to `RathenaLink.Ro3Walked`), avatar/settings/reconnect setup | `src/Ro3Emu.Server/Game/Core/RoleSessionService.cs` |
| Scene & Map Lifecycle | Scene handoffs (`70010` / `30005`), native monster spawning (`EnsureSpawnedAsync`), native NPC `31037` push, `HybridPoint` navmesh snapping, `HybridOwnsTravel` portal suppression | `src/Ro3Emu.Server/Game/Core/SceneService.cs` |
| AOI & World Simulation | Spatial grid (`World`, `MapInstance`), server-owned units (`WorldUnit`, `MonsterUnit`), RO3 AOI protobuf emission (`31037` enter/leave, `31081` movement, `31014` facing) | `src/Ro3Emu.Server/Maps/World.cs`, `src/Ro3Emu.Server/Maps/GameAoiSink.cs`, `src/Ro3Emu.Server/Maps/WorldUnit.cs`, `src/Ro3Emu.Server/Maps/MonsterUnit.cs` |
| Combat & Skills | Target lock (`31029`), skill cast (`31102`), auto-attack loop (`AttackLoop`), swing/hit (`31100`/`31101`), HP/state sync (`31048`/`31049`), death/revive (`31013`), field monster AI (`MonsterService`) | `src/Ro3Emu.Server/Game/Combat/CombatService.cs`, `src/Ro3Emu.Server/Game/Combat/SkillCastingService.cs`, `src/Ro3Emu.Server/Game/Combat/MonsterService.cs` |
| Character, Stats & Inventory | Level/EXP/stat points (`5066`/`5067`/`31500`), bag/equipment/item use (`5009`/`5007`/`31323`), `AutoSync` delta diffs, feature gates (`FunctionService.HybridAlwaysOpen`) | `src/Ro3Emu.Server/Game/Character/CharacterService.cs`, `src/Ro3Emu.Server/Game/Character/CharacterInventoryService.cs`, `src/Ro3Emu.Server/Game/Character/FunctionService.cs` |
| SQLite WAL Persistence | Single writer thread (`DbWriter`) executing detached `DbPlan` commands with revision CAS + receipts + economy ledger; isolated gameplay & panel `DbReadPool`s | `src/Ro3Emu.Server/Accounts/Persistence/DbWriter.cs`, `src/Ro3Emu.Server/Accounts/Persistence/DbPlan.cs`, `src/Ro3Emu.Server/Accounts/AccountStore.cs` |
| Client Patching & Hooks | Mono.Cecil IL/literal patcher (`ClientPatcher`), CLI (`Ro3Emu.ClientTools`), runtime Unity/xLua hooks (`Ro1Layout`, `ChatCooldown`, `UiTweaks`, `LuaPatches`, `Diagnostics`) | `src/Ro3Emu.ClientPatching/ClientPatcher.cs`, `src/Ro3Emu.ClientTools/Program.cs`, `src/Ro3Emu.ClientHooks/UiTweaks.cs` |

## Pattern Overview

**Overall:** Hybrid Protocol-Bridge over a Single-Threaded, Event-Driven Game Server with Detached Durable Persistence.

**Key Characteristics:**
- **Dual-Authority Bridge (Hybrid Mode):** When `RathenaLink.Enabled` is true (controlled by `Rathena:Enabled` and presence of `<DataDir>/rathena/packet_lengths_20200401.txt` + `map_calibration.json`), rAthena is authoritative for login, character spawn/map, and portal travel. Each signed-in RO3 account owns a live `RathenaPlayer` TCP connection running off the loop; inbound rAthena events post back onto `GameLoop` via `loop.PostOwned(...)`.
- **Single-Threaded Loop Confinement:** All live gameplay state (`GameSession`, `World`, `MapInstance`, `MonsterUnit`, combat, inventories) is mutated exclusively on `GameLoop`'s dedicated thread (`game-loop`). `GameLoop.AssertOnLoop()` guards critical paths, and a custom `SynchronizationContext` keeps `async/await` continuations on the loop.
- **Commit-Before-Reply & Ownership Reservations:** Before mutating durable state, requests acquire `ReservationKey` locks in `OwnerRegistry`, build a detached `DbPlan`, commit durably on `DbWriter`, and mutate in-memory state only inside the post-commit callback.
- **Modular Composition & Ordered Hooks:** `ServerHost.Create` wires 11 `*Composition.cs` modules. Cross-cutting events use deterministic ordered hooks (`IRoleLifecycle` with `RoleLifecycleOrder`, `AsyncHook<T>`, `SyncHook<T>`, `OrderedHook<T>`, `IEnumerable<ICombatRule>`, `IEnumerable<INpcInteractionHandler>`).
- **Source-Generated Config Views:** `Ro3Emu.Server.Generators` (`ConfigTableGenerator.cs`) generates strongly typed config accessors from `[ConfigTable]` / `[ConfigConstants]` over exported client JSON tables (`src/Ro3Emu.Server/Data/Config/Tables/`).
- **Non-Invasive Client Injection:** Client Lua/proto bundles are RSA-signed and untouched; `ClientPatcher` rewrites managed DLLs via Mono.Cecil (backed up to `<client>\ro3emu-backup`) and injects `Ro3Emu.ClientHooks.dll` + `Ro3Emu.Loc.dll` to hook Unity's per-frame pump and xLua tables at runtime.

## Layers

**Client & Runtime Hooks Layer:**
- Purpose: Renders the 3D world, adapts RO3's PC HUD to RO1 conventions (top F1-F12 bar, level-1 chat/stats/skills), redirects URLs/RSA key to the local emulator.
- Location: `src/Ro3Emu.ClientHooks/`, `src/Ro3Emu.ClientPatching/`, `src/Ro3Emu.ClientTools/`, `src/Ro3Emu.Loc/`
- Contains: Mono.Cecil IL patches (`ClientPatcher.cs`), per-frame UI pump (`UiTweaks.Tick`), RO1 shortcut bar (`Ro1Layout.cs`), xLua table wrappers (`LuaPatches.cs`, `ChatCooldown.cs`), GM diagnostics (`Diagnostics.cs` on msg `77012`).
- Depends on: Unity client managed DLLs (`ClientManaged`, obfuscated `Obf_R.*` xLua types).
- Used by: `jogar_hibrido.bat` via `Ro3Emu.ClientTools play`.

**Transport & HTTP Entry Layer:**
- Purpose: Handles HTTP SDK login, server list, operator/GM HTTP endpoints, web panel, and encrypted TCP gates.
- Location: `src/Ro3Emu.Server/Http/`, `src/Ro3Emu.Server/Net/`, `src/Ro3Emu.Server/Micro/`, `src/Ro3Emu.Server/Voice/`
- Contains: `SdkEndpoints.cs`, `OpsEndpoints.cs`, `PanelBackend*.cs`, `GateListener.cs`, `PhonestChannel.cs`, `StreamConvertor.cs`, `MicroGateServer.cs`, `GameGateServer.cs`.
- Depends on: `Accounts/`, `Rathena/RathenaLink.cs`, `Game/Core/GameLoop.cs`, `Game/Core/GameMessageHandler.cs`.
- Used by: Unity client, `Ro3Emu.Bot`, `Ro3Emu.Panel`, operator scripts.

**Hybrid rAthena Bridge Layer:**
- Purpose: Speaks native RO1 `PACKETVER 20200401` TCP protocol to rAthena (login/char/map servers) and translates state/events to and from RO3Emu.
- Location: `src/Ro3Emu.Server/Rathena/`
- Contains: `RathenaProtocol.cs` (`RoConnection`, `Pkt`), `RathenaLink.cs`, `RathenaPlayer.cs`, `HybridSync.cs`.
- Depends on: `Game/Core/GameLoop.cs`, `Game/Core/SceneService.cs`, `Game/Core/SessionRegistry.cs`, `Maps/WorldData.cs` (`MapPoint`).
- Used by: `Composition/CoreComposition.cs`, `Http/SdkEndpoints.cs`, `Game/Core/RoleSessionService.cs`, `Game/Core/SessionRegistry.cs`.

**Message Routing & Ownership Layer:**
- Purpose: Enforces session stage, rate limits, ownership reservations, and typed protobuf dispatch onto the game loop.
- Location: `src/Ro3Emu.Server/Game/Messaging/`, `src/Ro3Emu.Server/Game/Ownership/`, `src/Ro3Emu.Server/Game/Messages/`
- Contains: `GameMessageHandler.cs`, `MessageRoutes.cs`, `IMessageModule`, `RouteAdmission`, `OwnerRegistry.cs`, `ReservationCoordinator.cs`, 9 `*Messages.cs` modules.
- Depends on: `Game/Core/`, `Protos/romsg/` (144 proto files), `Protos/phonest/` (3 proto files).
- Used by: `GameGateServer.cs`.

**World, AOI & Gameplay Services Layer:**
- Purpose: Runs the live 3D world, AOI visibility, scenes, combat, monsters, character progression, inventory, NPCs, social, guilds, dungeons, and market.
- Location: `src/Ro3Emu.Server/Maps/`, `src/Ro3Emu.Server/Game/{Core,Character,Combat,Activities,Dungeon,Guild,Market,Social,Territory,Bots}/`
- Contains: `World.cs`, `GameAoiSink.cs`, `WorldUnit.cs`, `MonsterUnit.cs`, `SceneService.cs`, `RoleSessionService.cs`, `CombatService.cs`, `SkillCastingService.cs`, `MonsterService.cs`, `CharacterService.cs`, `CharacterInventoryService.cs`, `FunctionService.cs`, etc.
- Depends on: `Data/` (typed config views), `Accounts/` (stores & `DbPlan`s), `Economy/`.
- Used by: `Game/Messages/*`, `Rathena/HybridSync.cs`, `Http/PanelBackend*.cs`.

**Static Game Data & Persistence Layer:**
- Purpose: Loads exported client config tables, navmeshes, and scene-editor data; executes serialized SQLite WAL writes and isolated snapshot reads.
- Location: `src/Ro3Emu.Server/Data/`, `src/Ro3Emu.Server/Accounts/`, `src/Ro3Emu.Server/Economy/`, `src/Ro3Emu.Server/Reconstructed/`
- Contains: `GameData.cs`, 306 generated views in `Data/Config/Tables/`, `WorldData.cs`, `NavGrid.cs`, `AccountStore.cs`, `RoleStore.cs`, `ItemStore.cs`, `DbWriter.cs`, `DbReadPool.cs`, 83 `DbPlan` files in `Accounts/Persistence/`.
- Depends on: `Microsoft.Data.Sqlite`, `Ro3Emu.Server.Generators`.
- Used by: All gameplay services and HTTP/panel backends. (Zero reverse dependency from `Data/` or `Net/` to `Game/`.)

## Data Flow

### Primary Request Path (Hybrid Login → World Entry → Movement → Warp)

1. **HTTP Login (`POST /sdk/login`)** (`src/Ro3Emu.Server/Http/SdkEndpoints.cs:49-95`):
   - When `rathena.Enabled`, calls `await rathena.CheckLoginAsync(identity, credential)` (`0x0064` → expects `0x0AC4` on rAthena port `6900`). Refuses with `{ code = 401 }` if rejected or unreachable.
   - Auto-registers or signs into the matching RO3 SQLite account (`accounts.SignInAsync`), caches `(identity, credential)` in memory via `rathena.Remember(account, identity, credential)`, and returns an SDK token.
2. **MicroGate (`:20000`) & GameGate (`:33100`) Handshake** (`src/Ro3Emu.Server/Micro/MicroGateServer.cs`, `src/Ro3Emu.Server/Game/Core/GameGateServer.cs`):
   - Client exchanges RSA-encrypted RC4 session key (`StreamConvertor`), authenticates via `GateAuthRegistry`, and opens a `GameSession`.
3. **Role Selection & rAthena Connection** (`src/Ro3Emu.Server/Game/Core/RoleSessionService.cs:278-387`):
   - On `MsgId.LoginRoleSelect` (`1007`), `InitializeSelectedRoleAsync` calls `rathena.EnterAsync(session.Account!, role.Name)`.
   - `RathenaPlayer.ConnectAsync` (`src/Ro3Emu.Server/Rathena/RathenaPlayer.cs:55-165`) connects to rAthena Login (`0x0064`), Char (`0x0065`, PIN `0x08B9`/`0x08B8`, char list `0x099D`, auto-create `0x0A39` if empty, select `0x0066` → `0x0AC5`), and Map (`0x0436` → `0x02EB`/`0x0A18` → sends `0x007D` LoadEndAck), then spawns `ReadLoopAsync` and `KeepAliveAsync` (`0x0360` every 10 s).
   - `rathena.ToRo3(ro1.Map, ro1.X, ro1.Y)` converts RO1 map/cell to RO3 `(sceneEntry, x + 0.5 + offsetX, z + 0.5 + offsetZ)` using `map_calibration.json`, and `scene.HybridPoint(...)` snaps within radius 0..6 to walkable RO3 navmesh.
   - `PublishSelectedRoleAsync` sends `1007`, avatar ticket, settings (`5061`), runs `IRoleLifecycle` login steps (`RoleSystems.LoginAsync`), and pushes `MsgId.SwitchSceneLine` (`70010`).
4. **Scene Load** (`src/Ro3Emu.Server/Game/Core/SceneService.cs:109-230, 267-358`):
   - During `EnterSceneCoreAsync`, `monsters.EnsureSpawnedAsync(destination)` spawns native RO3 field monsters (line 191).
   - Client responds with `MsgId.SceneLoaded` (`30005`). `SceneLoadedAsync` sends `EntitySelf` (`31005`), `SelfInfoEndFrameNotify` (`31053`), buffs, native map NPCs via `GameAoiSink.SyncAoiView` (`31037`, lines 320-326), invokes `Scene.Loaded` hooks, joins `World` AOI (`world.JoinAsync`), and invokes `Scene.AfterLoaded`.
5. **RO3 → rAthena Walk Sync** (`src/Ro3Emu.Server/Game/Core/RoleSessionService.cs:389-418`):
   - Client sends `MsgId.Walk` (`31082`). `WalkAsync` updates `session.Position`, marks lazy position persistence dirty, and calls `rathena.Ro3Walked(account, sceneEntry, x, z, walk.BStop)`.
   - `RathenaLink.Ro3Walked` converts RO3 `(x, z)` back to RO1 `(map, cellX, cellY)` via `ToRathena` and calls `player.FollowRo3(cell.X, cell.Y, stop)` (throttled to 150 ms while walking, immediate on stop), which sends `CZ_REQUEST_MOVE2` (`0x035F`).
6. **rAthena → RO3 Warp Sync** (`src/Ro3Emu.Server/Rathena/HybridSync.cs:14-48`):
   - Native RO3 portal/Kafra travel (`32700` interact IDs `8` and `9`) is suppressed when `SceneService.HybridOwnsTravel(s)` is true (`src/Ro3Emu.Server/Game/Core/SceneService.cs:436`).
   - When the character hits an RO1 warp in rAthena, `ReadLoopAsync` receives `ZC_NPCACK_MAPMOVE` (`0x0091`), clears `Units`, replies `0x007D`, and fires `Warped` → `RathenaLink.OnWarp` → `HybridSync` calls `loop.PostOwned(session, () => ApplyWarpAsync(session, c), "hybrid warp")` → executes `scene.TeleportInMapAsync` (same scene, >= 2 m away) or `scene.EnterSceneAsync` (different scene) on `GameLoop`.
7. **Logout Cleanup** (`src/Ro3Emu.Server/Game/Core/SessionRegistry.cs:96-113`):
   - When an account's last `GameSession` unregisters, `SessionRegistry.AccountGone` invokes `RathenaLink.Leave(account)`, disposing the `RathenaPlayer` TCP connection and stopping its reader/keep-alive loops.

### Upcoming Hybrid Phases 1-6 Hook Points (Where to Wire Into Core RO3Emu)

| Phase | RO1 Packets (rAthena) | Core RO3Emu Integration Points |
|-------|-----------------------|--------------------------------|
| **Phase 1: Monsters & NPCs in 3D** | `0x09FD` / `0x09FE` / `0x09FF` (unit enter/move-enter, already parsed into `RathenaPlayer.Units`), `0x0080` (vanish), `0x0086` (`ZC_NOTIFY_MOVE`, unit walk), `0x0088` (`ZC_STOPMOVE`) | Suppress native RO3 spawns in `SceneService.EnterSceneCoreAsync` (`src/Ro3Emu.Server/Game/Core/SceneService.cs:191`, `monsters.EnsureSpawnedAsync`) and native RO3 NPC `31037` push in `SceneLoadedAsync` (`SceneService.cs:320-326`) & `ResyncAsync` (`SceneService.cs:378-381`) on calibrated hybrid maps. Drive hybrid entities via `WorldUnit` / `MonsterUnit` subclasses or per-session `GameAoiSink.SyncAoiView` (`31037`), `GameAoiSink.MovementChange` (`31081`), `CombatService.EntityBaseChange` (`31049`). Note: `MonsterService.Ro1Aggression.cs` & `MonsterService.Ro1Hp.cs` are *upstream* RO3Emu config tuners, not the rAthena bridge. |
| **Phase 2: RO1 Combat** | `0x0437` (`CZ_REQUEST_ACT2` attack), `0x08C8` (`ZC_NOTIFY_ACT3` damage/action), HP updates, death/revive packets | Intercept player lock (`CombatService.LockEnemy` `31029` in `WorldMessages.cs:175`), skill/normal attack (`CombatService.UseSkill` `31102` in `CharacterMessages.cs:62` → `SkillCastingService.CastAsync`), and revive (`CombatService.Relive` `31013` in `WorldMessages.cs:36` → `CombatService.ReviveAsync` / `WorldCoreService.Revive.cs`). Emit RO3 combat visuals with `31100` (`UseInSkill`), `31101` (`SkillHit`), `31048` (`AoiAttrChange` HP=2000, MaxHP=101), `31049` (`EntityBaseChange` Alive/Dead). |
| **Phase 3: RO1 Progression** | Status/EXP/level/stat-point packets (`0x00B0`/`0x00B1`/`0x00BD`/`0x00BE`/`0x00BB`) | Sync to RO3 client via `CharacterService` (`src/Ro3Emu.Server/Game/Character/CharacterService.cs`, `CharacterService.Progression.cs`, `CharacterService.Sync.cs`): `RoleBaseInfoSync` (`5066`), `BaseAttrSync` (`5067`), `OnePropertyChange` (`31008`), `AllocateAttrPoints` (`31500` in `CharacterMessages.cs:41`), `StatCalculator.cs`. Max stat is already `CharacterService.MaxStat = 99`. |
| **Phase 4: RO1 Items & Drops** | Floor item enter/vanish, pick-up (`0x0362`), inventory list, item use (`0x0439`), weight/zeny | Hook `CharacterInventoryService` (`src/Ro3Emu.Server/Game/Character/CharacterInventoryService.cs`), `CharacterService.ItemUse` (`31323`, `CharacterMessages.cs:45`), `CharacterService.ItemsSync` (`5009`), `CharacterService.EquipSync` (`5007`), `CharacterService.GetRewardNotify` (`31322`). |
| **Phase 5: RO1 NPCs & Dialogues** | NPC click (`0x0090`), dialogue text/next/menu/close (`0x00B4`/`0x00B5`/`0x00B6`/`0x00B7`/`0x00B8`/`0x00B9`), shop/storage | Hook `INpcInteractionHandler` chain (`CharacterMessages.cs:75-79`, `SceneService.InteractAsync` `32700`, `SceneService.ClientNpcInteract` `31208`, `SceneService.DialogueActionTrigger` `31207`) and `ShopService` (`src/Ro3Emu.Server/Game/Market/ShopService.cs`). |
| **Phase 6: RO1 Skills** | Skill list (`0x010F`), skill use target/ground (`0x0438`/`0x0439` etc.), cast/effect packets | Hook `SkillService` (`src/Ro3Emu.Server/Game/Character/SkillService.cs`), `SkillCastingService` (`src/Ro3Emu.Server/Game/Combat/SkillCastingService.cs`), and client shortcut bar (`src/Ro3Emu.ClientHooks/Ro1Layout.cs` maps F1-F12 to RO3 slots). |

### State Management

- **Live World State:** Owned on `GameLoop` inside `GameSession` (composed of domain containers: `Combat`, `Profile`, `Season`, `Activities`, `Instances`, `Social`, `WorldState`, plus typed `SessionSlot<T>` slots), `World` (per-scene spatial grids and `MapInstance` units), and per-feature singleton services.
- **Client Dataset Synchronization (`AutoSync`):** Persistent RO3 datasets (`5007` equip, `5009` items, `5061` settings, `5066` role base info, `5067` base stats, etc.) are synced via `AutoSync` (`src/Ro3Emu.Server/Game/Core/AutoSync.cs`), which diffs two `romsg.X` protobuf snapshots into `romsg.XIncrement` (field `N` → `N*10`, wrappers `{all=1, inc=2}`, maps `{all=1, inc=2, del=3}`).
- **Durable State (`DbPlan`):** All mutations build a detached `DbPlan` (`src/Ro3Emu.Server/Accounts/Persistence/DbPlan.cs`) declaring `RoleWrites` / `EntityWrites`, verified via CAS revision vectors (`ExpectedRevisions`, `ExpectedEntities`) inside a SQLite WAL transaction on `DbWriter` (`ro3-db-writer`).

## Key Abstractions

**`GameLoop` & `IGameTicker`:**
- Purpose: Serializes all gameplay mutations and periodic ticks (`50 ms`) onto one thread with virtualizable time (`TimeProvider`) and async continuations via `LoopContext`.
- Examples: `src/Ro3Emu.Server/Game/Core/GameLoop.cs`, `src/Ro3Emu.Server/Maps/WorldUnit.cs` (`MapInstance : IGameTicker`), `src/Ro3Emu.Server/Game/Combat/CombatService.cs`.
- Pattern: Single-threaded actor loop; off-loop callers (such as `RathenaPlayer.ReadLoopAsync` via `HybridSync`) MUST marshal work with `loop.PostOwned(session, work, name)` or `loop.Post(...)`.

**`IMessageModule` & `MessageRoutes`:**
- Purpose: Declarative routing of `uint` `romsg` message IDs to typed protobuf handlers with stage checks (`SessionStage`), rate limiting, and `OwnerRegistry` admission (`RouteAdmission.Any` / `Account` / `Role` / `Economic` / `Runtime` / `Default`).
- Examples: `src/Ro3Emu.Server/Game/Messages/CoreMessages.cs`, `src/Ro3Emu.Server/Game/Messages/WorldMessages.cs`, `src/Ro3Emu.Server/Game/Messages/CharacterMessages.cs`.
- Pattern: Modular route registration ordered in `CoreComposition.cs:107-118` (interceptors run in module registration order: World → Economy → Character).

**`IRoleLifecycle` & `AsyncHook<T>` / `SyncHook<T>` / `OrderedHook<T>`:**
- Purpose: Deterministic cross-service sequencing for role load, login sync, movement, leave, and scene transitions without circular DI dependencies.
- Examples: `src/Ro3Emu.Server/Game/Core/RoleLifecycle.cs` (`RoleLifecycleOrder`), `src/Ro3Emu.Server/Game/Core/AsyncHook.cs`, `src/Ro3Emu.Server/Game/Core/SceneService.cs` (`Leaving`, `BeforeSelf`, `Loaded`, `AfterLoaded`, `Resync`).
- Pattern: Explicit numeric ordering constants pinned by snapshot tests (`tests/Ro3Emu.Tests/Snapshots/hook-order.txt`).

**`WorldUnit` & `IAoiSink`:**
- Purpose: Decouples spatial visibility and tick simulation (`World`, `MapInstance`) from RO3 wire serialization (`GameAoiSink`).
- Examples: `src/Ro3Emu.Server/Maps/WorldUnit.cs`, `src/Ro3Emu.Server/Maps/MonsterUnit.cs`, `src/Ro3Emu.Server/Maps/GameAoiSink.cs`.
- Pattern: Abstract entity base (`Entity() -> EntityBase`, `Tick(MapInstance, GameTime)`) managed via per-unit `PresentationGate` semaphores so AOI enter/move/leave never race.

**`DbPlan` & `OwnerRegistry`:**
- Purpose: Commit-before-reply durable transactions with optimistic revision checking and idempotent economy receipts.
- Examples: `src/Ro3Emu.Server/Accounts/Persistence/DbPlan.cs`, `src/Ro3Emu.Server/Accounts/Persistence/DbWriter.cs`, `src/Ro3Emu.Server/Game/Ownership/OwnerRegistry.cs`.
- Pattern: Command object (values only) executed on dedicated `ro3-db-writer` thread; receipt field names are pinned by `ReceiptFieldNamesTests`.

**`RathenaLink` & `RathenaPlayer`:**
- Purpose: Bridges RO3 accounts/sessions to live rAthena TCP connections and translates between RO1 grid coordinates and RO3 world coordinates.
- Examples: `src/Ro3Emu.Server/Rathena/RathenaLink.cs`, `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`, `src/Ro3Emu.Server/Rathena/HybridSync.cs`.
- Pattern: One `RathenaPlayer` per online RO3 account; async socket tasks off the loop communicate back to `GameLoop` through callbacks marshalled with `loop.PostOwned`.

## Entry Points

**Server Executable:**
- Location: `src/Ro3Emu.Server/Program.cs` → `src/Ro3Emu.Server/ServerHost.cs`
- Triggers: `iniciar_servidor_hibrido.bat` or `dotnet run` (also handles offline CLI flags `--restore-backup`, `--vacuum`, `--rollback-update`).
- Responsibilities: Runs pending restores, builds Kestrel HTTP (`:5380`), Web Panel (`:5381`), MicroGate (`:20000`), GameGate (`:33100`), VoiceGate, `GameLoop`, and `IStartupInitializer`s (including `HybridSync`).

**Client Patch & Launch CLI:**
- Location: `src/Ro3Emu.ClientTools/Program.cs`
- Triggers: `jogar_hibrido.bat` (`Ro3Emu.ClientTools play <client dir> <server url>`).
- Responsibilities: Downloads `/ro3emu/gate-key.pem`, patches managed Unity DLLs via `ClientPatcher.Patch` (injecting `Ro3Emu.ClientHooks.dll` and `Ro3Emu.Loc.dll`), and launches `ro3.exe`.

**Client Runtime Hook Pump:**
- Location: `src/Ro3Emu.ClientHooks/UiTweaks.cs` (`UiTweaks.Tick`), `src/Ro3Emu.ClientHooks/Ro1Layout.cs` (`Ro1Layout.Keys` / `Tick`), `src/Ro3Emu.ClientHooks/LuaPatches.cs` (`LuaPatches.Tick`)
- Triggers: Hooked into Unity's frame update loop by `ClientPatcher`; remote GM diagnostics enter via `Diagnostics.Run` on message `77012`.
- Responsibilities: Rearranges PC HUD into RO1 F1-F12 top bar (`Ro1Layout`), unlocks chat channel level gates in xLua (`ChatCooldown.HybridNoChannelLevel`), applies client Lua/UI fixes.

**Headless Test Bot CLI:**
- Location: `src/Ro3Emu.BotCli/Program.cs` (using `src/Ro3Emu.Bot/BotClient.cs`)
- Triggers: Manual/automated integration tests (`BOT_ACCOUNT` / `BOT_PASS` env vars for hybrid testing without Unity).
- Responsibilities: Runs full HTTP → MicroGate → GameGate protocol flow against a test server instance.

## Architectural Constraints

- **Threading:** All live gameplay state MUST be accessed/mutated only on `GameLoop`. `RathenaPlayer.ReadLoopAsync` and `KeepAliveAsync` run on ThreadPool tasks (`Task.Run`); any callback touching `GameSession`, `World`, `SceneService`, or `MonsterUnit` MUST post to `GameLoop` via `loop.PostOwned(session, ...)` (see `HybridSync.cs:22`). `RathenaPlayer.Units` is a `ConcurrentDictionary` because it is written on the reader thread and read elsewhere.
- **Global / Static Mutable State:** Core RO3Emu forbids mutable `static` fields so tests can host multiple servers in one process (`AGENTS.md`). **Current hybrid exceptions to watch:**
  - `src/Ro3Emu.Server/Game/Core/SessionRegistry.cs:96` has `public static Action<string>? AccountGone { get; set; }`, overwritten by `RathenaLink`'s constructor (`RathenaLink.cs:47`).
  - `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs:80` has `internal static Dictionary<ushort, int> Generated = [];`, overwritten by `RoConnection.LoadTable` (`RathenaLink.cs:46`).
  - New hybrid services should prefer instance DI injection (like `HybridSync` receiving `SessionRegistry`) over new `static` hooks.
- **Persisted Namespace & Receipt Stability:** All gameplay services under `src/Ro3Emu.Server/Game/*` keep `namespace Ro3Emu.Server.Game;` (ADR 0006) for persisted type-name compatibility. `DbPlan` field names are written into receipts and pinned by `ReceiptFieldNamesTests` — never rename or move them.
- **Client Signing Constraint:** RO3 client Lua bytecode and `.proto` files are RSA-signed (`RO3.ClientSecurity`) and `LA_LuaManager.DoString` is disabled outside Editor. Client changes MUST be implemented as C# hooks in `src/Ro3Emu.ClientHooks/` mutating xLua tables/delegates or Unity `Transform`/UI objects (and keeping pushed C# delegates in `static readonly` fields so xLua's weak object pool does not GC them — see `ChatCooldown.cs:22`, `LuaPatches.cs:65`).
- **Build & Analyzer Ratchets:** Warnings fail the build (`Directory.Build.props`). `tests/Ro3Emu.Tests/CodeShapeTests.cs` enforces downward-only ratchets on methods > 80 lines, classes with 15+ constructor parameters, `Role!` null-forgiving accesses, lines > 200 chars, and exposed `List<Func/Action>` hook lists in `Game/`.
- **Hybrid Coordinate Calibration:** 1 RO1 cell = 1 RO3 metre (`x + 0.5f + OffsetX`, `y + 0.5f + OffsetZ` in `RathenaLink.ToRo3`). Some RO3 scenes have props blocking cells that RO1 considers walkable, so placements must pass through `SceneService.HybridPoint` (radius 0..6 navmesh search).
- **rAthena Protocol Version:** Hardcoded to `PACKETVER 20200401` (unobfuscated), with fixed/variable packet lengths split between `RoConnection.Manual` (`RathenaProtocol.cs:96-129`) and `<DataDir>/rathena/packet_lengths_20200401.txt`. Unknown packet IDs fall back to a 300 ms drain of `_buffer` (`RathenaProtocol.cs:51-56`), which can desync framing if an unmapped variable/fixed packet arrives mid-stream.

## Anti-Patterns

### Mutating `GameSession` or `World` Directly From `RathenaPlayer.ReadLoopAsync`

**What happens:** Calling `SceneService`, `World.AddUnitAsync`, or modifying `GameSession` properties directly inside a `RathenaPlayer` packet handler or event callback on the ThreadPool reader thread.
**Why it's wrong:** Violates `GameLoop` single-thread confinement, causes race conditions on `World` spatial grids, `GameSession` fields, and `OwnerRegistry` leases, and fails `GameLoop.AssertOnLoop()`.
**Do this instead:** Marshal every inbound rAthena state change onto `GameLoop` using `loop.PostOwned(session, () => ApplyAsync(session, data), "hybrid <op>")`, as done in `src/Ro3Emu.Server/Rathena/HybridSync.cs:22`.

### Adding Mutable `static` Delegates to Bridge `Rathena/` and `Game/`

**What happens:** Adding `public static Action<...>?` properties on `Game/` services so `RathenaLink` can hook them without DI references (as currently exists on `SessionRegistry.AccountGone`).
**Why it's wrong:** Breaks multi-host isolation in `tests/Ro3Emu.Tests`, where multiple `ServerHost` instances run concurrently in one process and overwrite each other's static callbacks.
**Do this instead:** Inject both the `Game/` service and `RathenaLink` into an instance `IStartupInitializer` (like `HybridSync` wiring `scene.HybridOwnsTravel` in `src/Ro3Emu.Server/Rathena/HybridSync.cs:11-24`), or wire an instance delegate in `Composition/CoreComposition.cs`.

### Letting xLua Garbage-Collect Hook Delegates

**What happens:** Passing an inline lambda or newly constructed delegate directly into `luaTable.Obf_luA<string, MyDelegate>("Method", (a, b) => ...)` in `src/Ro3Emu.ClientHooks/`.
**Why it's wrong:** xLua holds pushed C# delegates weakly in its object pool; once .NET GC collects the delegate, subsequent Lua calls throw or silently break.
**Do this instead:** Store every pushed delegate in a `private static readonly` field before assigning it to a Lua table, as shown in `src/Ro3Emu.ClientHooks/ChatCooldown.cs:22` and `src/Ro3Emu.ClientHooks/LuaPatches.cs:65`.

### Hardcoding RO3 Config Values or Scattering Numeric Message IDs

**What happens:** Writing raw JSON table field names or bare numeric message/error/attribute IDs in service code.
**Why it's wrong:** Violates RO3Emu conventions and bypasses startup schema validation (`ConfigValidator`).
**Do this instead:** Read tables through generated views in `src/Ro3Emu.Server/Data/Config/Tables/`, keep shared message IDs in `src/Ro3Emu.Server/Game/Core/MsgId.cs`, service-local IDs as `public const uint` on the owning service, and cite the RO1 packet ID + field layout in comments for all `Rathena/` hybrid rules (`docs/hybrid/BRIEF.md`).

## Error Handling

**Strategy:** Explicit refusal codes (`ErrorCodes`) for client-visible failures, defensive isolation for cross-service hooks and client hooks, fail-fast shutdown on terminal storage corruption.

**Patterns:**
- **Client Requests:** Validate preconditions against `GameData` and session state, reply with a named `ErrorCodes` value (`src/Ro3Emu.Server/Game/Core/ErrorCodes.cs`), never throw for bad client input.
- **Unrouted Messages:** `GameMessageHandler.UnroutedAsync` (`src/Ro3Emu.Server/Game/Core/GameMessageHandler.cs:74-83`) sends an empty protobuf response from `MsgCatalog.EmptyResponse(msgId)` so client 10 s request timeouts do not hang UIs.
- **rAthena Bridge Resilience:** `RathenaLink.CheckLoginAsync` and `EnterAsync` catch `SocketException`/`IOException`/`InvalidOperationException`, log warnings, and degrade cleanly (refuse login or keep RO3 fallback position). `RathenaPlayer.ReadLoopAsync` marks `Alive = false` in `finally` on socket failure.
- **Database Faults:** `DbWriter` retries transient `SQLITE_BUSY`/`SQLITE_LOCKED` at `COMMIT` with bounded backoff (`50/150/300 ms`); terminal errors (`SQLITE_FULL`, `SQLITE_IOERR`) trigger `TerminalFault` → `IHostApplicationLifetime.StopApplication()`.
- **Client Hooks:** Every per-frame/periodic hook (`UiTweaks.Tick`, `Ro1Layout.Keys`, `LuaPatches.Tick`, `Diagnostics.Run`) wraps Unity/xLua interop in `try/catch` and logs to `Player.log` so a UI/Lua mismatch never crashes the game frame pump.

## Cross-Cutting Concerns

**Logging:** `Microsoft.Extensions.Logging` console logger (Windows Event Log explicitly cleared in `CoreComposition.cs:22` to avoid blocking `GameLoop`), source-generated `[LoggerMessage]` helpers on hot paths, `RecentLogBuffer` for bug reports, and `TrafficLog` for wire dumps. Client hooks write to Unity `Player.log` (`C:\Users\joaoa\AppData\LocalLow\gravity\ro3\Player.log`).
**Validation:** Startup `ConfigValidator` validates exported client tables; `ServerHost.Resolve` validates all `ServerOptions` bounds; `GameMessageHandler` enforces `SessionStage` and per-message rate limits (`GameMessageHandler.Rates.cs`); `CheatMonitor` runs off-loop heuristics.
**Authentication:** In hybrid mode, `SdkEndpoints` delegates credential verification to rAthena Login (`0x0064` → `0x0AC4`) before issuing an RO3 SDK token; `MicroGate` exchanges the SDK ticket for a `MixedLoginToken` consumed by `GameGate` via `GateAuthRegistry`. Operator HTTP endpoints (`/ro3emu/gm`, `/metrics`) authenticate via `X-Ro3Emu-Operator` header against `<DataDir>/operator.token` (`Http/OperatorToken.cs`).

---

*Architecture analysis: 2026-12-13*
