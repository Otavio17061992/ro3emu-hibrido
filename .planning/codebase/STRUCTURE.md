# Codebase Structure

**Analysis Date:** 2026-12-13

## Directory Layout

```text
ro3emu-hibrido/
├── Ro3Emu.slnx                     # Full solution (15 src + 3 test projects)
├── Ro3Emu.NoClient.slnf            # Client-independent solution filter (excludes ClientHooks, Loc, ClientTools)
├── Directory.Build.props           # Shared MSBuild properties (warnings-as-errors, .NET 10)
├── Directory.Packages.props        # Central NuGet package version management
├── AGENTS.md                       # Engineering rules + hybrid workflow pointer
├── CLAUDE.md / GEMINI.md           # Agent entry pointers
├── docs/                           # Architecture, ADRs, guides, research evidence, hybrid docs
│   ├── hybrid/                     # Hybrid brief (BRIEF.md) and AI work split (DIVISAO-IA.md)
│   ├── decisions/                  # ADRs 0001-0007
│   ├── guide/                      # Operator, config-tables, testing, hosting, panel guides
│   ├── research/                   # Client reverse-engineering evidence docs
│   └── systems/                    # Per-system design docs (monster-ai, leveling, dungeon, etc.)
├── prebuilt/client/                # Prebuilt Ro3Emu.ClientHooks.dll, Ro3Emu.Loc.dll, source.sha256
├── scripts/                        # Helper launch scripts (start.ps1, start.cmd, server.sh, join.cmd)
├── src/                            # All .NET projects (15 projects)
│   ├── Ro3Emu.Server/              # Main emulator server + Rathena hybrid bridge
│   ├── Ro3Emu.Server.Generators/   # Roslyn source generator for typed config table views
│   ├── Ro3Emu.ClientHooks/         # Unity runtime hook DLL injected into RO3 client (netstandard2.1)
│   ├── Ro3Emu.ClientPatching/      # Shared Mono.Cecil IL/literal client patcher library
│   ├── Ro3Emu.ClientTools/         # CLI to patch, launch, restore, inspect, and package the client
│   ├── Ro3Emu.Loc/                 # Client localization override DLL (netstandard2.1)
│   ├── Ro3Emu.Panel/               # Built-in player portal & admin web control panel
│   ├── Ro3Emu.DataExport/          # Sandboxed Lua 5.4 + asset/navmesh/icon exporter
│   ├── Ro3Emu.Bot/                 # Real-protocol headless RO3 client library
│   ├── Ro3Emu.BotCli/              # CLI driver for headless bot tests (supports hybrid BOT_ACCOUNT/BOT_PASS)
│   ├── Ro3Emu.LoadTest/            # S1-S9 multi-bot load and endurance benchmark runner
│   ├── Ro3Emu.Patcher/             # Content-addressed updater & Ed25519 channel signing
│   ├── Ro3Emu.Launcher/            # WPF + WebView2 player launcher
│   ├── Ro3Emu.Setup.Core/          # Shared setup/bootstrap/client discovery logic
│   └── Ro3Emu.Setup/               # All-in-one RO3Emu.exe setup wrapper
├── tests/                          # Automated test suites (3 test projects)
│   ├── Ro3Emu.Tests/               # 567 server/protocol/architecture/ratchet tests + Fixtures + Snapshots
│   ├── Ro3Emu.Patcher.Tests/       # Updater & signature verification tests
│   └── Ro3Emu.Setup.Tests/         # Setup & bootstrap flow tests
├── tools/                          # Standalone reverse-engineering, localization, release & world-data scripts
└── .github/                        # CI workflows (ci.yml, tests.yml, release.yml, pages.yml) and templates
```

## Directory Purposes

**`src/Ro3Emu.Server/Rathena/`:**
- Purpose: The hybrid RO1↔RO3 protocol bridge (all rAthena-specific networking, packet framing, coordinate calibration, and sync logic).
- Contains: `RathenaProtocol.cs` (TCP framer `RoConnection` + binary `Pkt` helpers), `RathenaLink.cs` (singleton link, login check, map calibration `ToRo3`/`ToRathena`), `RathenaPlayer.cs` (live login→char→map connection, `ReadLoopAsync`, `KeepAliveAsync`, `Units`), `HybridSync.cs` (`IStartupInitializer` posting rAthena warps onto `GameLoop`).
- Key files: `src/Ro3Emu.Server/Rathena/RathenaLink.cs`, `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`, `src/Ro3Emu.Server/Rathena/HybridSync.cs`, `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`.

**`src/Ro3Emu.Server/Composition/`:**
- Purpose: Feature-scoped DI registration and post-build hook/GM wiring called from `ServerHost.Create`.
- Contains: 11 `*Composition.cs` static partial classes (`CoreComposition`, `CharacterComposition`, `CombatComposition`, `ActivitiesComposition`, `BotComposition`, `DungeonComposition`, `GuildComposition`, `MarketComposition`, `PanelComposition`, `SocialComposition`, `TerritoryComposition`).
- Key files: `src/Ro3Emu.Server/Composition/CoreComposition.cs` (registers `RathenaLink` and `HybridSync` at lines 59-61).

**`src/Ro3Emu.Server/Game/Core/`:**
- Purpose: Core game loop, gate server, session state, scene transitions, role lifecycle, message dispatch, and world core services.
- Contains: `GameLoop.cs` (+ `.Drain.cs`, `.Ownership.cs`, `.WorkNames.cs`), `GameGateServer.cs`, `GameSession.cs`, `SessionRegistry.cs`, `RoleSessionService.cs`, `SceneService.cs` (+ `.Lines.cs`, `.Regions.cs`, `.Travel.cs`, `.Treasure.cs`, `.WalkCheck.cs`), `GameMessageHandler.cs`, `RoleLifecycle.cs`, `AsyncHook.cs`, `AutoSync.cs`, `MsgId.cs`, `ErrorCodes.cs`, `GmCommands*.cs`, `WorldCoreService*.cs`, `WorldInteractionService.cs`.
- Key files: `src/Ro3Emu.Server/Game/Core/RoleSessionService.cs`, `src/Ro3Emu.Server/Game/Core/SceneService.cs`, `src/Ro3Emu.Server/Game/Core/SessionRegistry.cs`, `src/Ro3Emu.Server/Game/Core/GameLoop.cs`.

**`src/Ro3Emu.Server/Maps/`:**
- Purpose: Spatial world simulation, AOI visibility grids, navmesh pathing, and server-controlled world units.
- Contains: `World.cs` (+ `.Dispatch.cs`, `.Visibility.cs`), `GameAoiSink.cs`, `WorldUnit.cs` (`WorldUnit`, `MapInstance`), `MonsterUnit.cs` (`MonsterTemplate`, `MonsterUnit`, `IMonsterBrain`), `GatheringUnit.cs`, `WorldData.cs`, `NavGrid.cs`, `RuntimeMapKey.cs`.
- Key files: `src/Ro3Emu.Server/Maps/World.cs`, `src/Ro3Emu.Server/Maps/GameAoiSink.cs`, `src/Ro3Emu.Server/Maps/WorldUnit.cs`, `src/Ro3Emu.Server/Maps/MonsterUnit.cs`.

**`src/Ro3Emu.Server/Game/Combat/`:**
- Purpose: Combat loop, skill casting, damage formulas, buffs, monster AI, pet combat, and boss scripts.
- Contains: `CombatService*.cs`, `SkillCastingService*.cs`, `CombatEffectsService*.cs`, `BuffService*.cs`, `MonsterService*.cs` (including upstream optional `MonsterService.Ro1Aggression.cs` and `MonsterService.Ro1Hp.cs`), `DamageFormula.cs`, `ICombatRule.cs`, `PetCombatService*.cs`.
- Key files: `src/Ro3Emu.Server/Game/Combat/CombatService.cs`, `src/Ro3Emu.Server/Game/Combat/SkillCastingService.cs`, `src/Ro3Emu.Server/Game/Combat/MonsterService.cs`.

**`src/Ro3Emu.Server/Game/Character/`:**
- Purpose: Character progression, base/derived stats, bag/equipment/item actions, skills, function unlocks, pets, mounts, cards, and rewards.
- Contains: `CharacterService*.cs`, `CharacterInventoryService*.cs`, `CharacterStatsService*.cs`, `StatCalculator.cs`, `SkillService*.cs`, `FunctionService.cs` (`HybridAlwaysOpen`), `EquipmentService*.cs`, `RewardService.cs`, `AttributeId.cs`, `ItemId.cs`.
- Key files: `src/Ro3Emu.Server/Game/Character/CharacterService.cs`, `src/Ro3Emu.Server/Game/Character/CharacterInventoryService.cs`, `src/Ro3Emu.Server/Game/Character/FunctionService.cs`, `src/Ro3Emu.Server/Game/Character/SkillService.cs`.

**`src/Ro3Emu.Server/Game/Messages/`, `Messaging/`, `Ownership/`, `Persistence/`:**
- Purpose: Wire routing modules, stage/admission infrastructure, multi-role ownership reservations, and lazy background persistence.
- Contains: 9 `*Messages.cs` (`IMessageModule`s), `MessageRoutes.cs`, `Admission.cs`, `INpcInteractionHandler.cs`, `OwnerRegistry.cs`, `ReservationCoordinator.cs`, `RoleHandover.cs`, `PositionPersistence.cs`, `SettingsPersistence.cs`.
- Key files: `src/Ro3Emu.Server/Game/Messages/CoreMessages.cs`, `src/Ro3Emu.Server/Game/Messages/WorldMessages.cs`, `src/Ro3Emu.Server/Game/Messages/CharacterMessages.cs`, `src/Ro3Emu.Server/Game/Ownership/OwnerRegistry.cs`.

**`src/Ro3Emu.Server/Game/{Activities,Dungeon,Guild,Market,Social,Territory,Bots}/`:**
- Purpose: Domain gameplay subsystems (all preserving `namespace Ro3Emu.Server.Game;`).
- Contains: Activities/tasks/MVPs/battle pass (93 files), Dungeons/raids/tower (52 files), Territory/siege/war machines (46 files), Guilds/GVG (38 files), Social/chat/mail/teams (35 files), Market/shops/trade/auction/stalls (22 files), Solo-world in-process bots (16 files).
- Key files: `src/Ro3Emu.Server/Game/Market/ShopService.cs`, `src/Ro3Emu.Server/Game/Social/ChatService.cs`, `src/Ro3Emu.Server/Game/Activities/TaskService.cs`.

**`src/Ro3Emu.Server/Accounts/` & `Accounts/Persistence/` & `Economy/`:**
- Purpose: SQLite WAL database engine, versioned migrations, single-writer `DbWriter`, isolated `DbReadPool`s, 83 `DbPlan` classes, and economy ledger verification.
- Contains: `AccountStore.cs`, `RoleStore.cs`, `ItemStore.cs`, `DatabaseBackup.cs`, `DatabaseRestore.cs`, `DbWriter.cs`, `DbPlan.cs`, `DatabaseMigrations.cs`, `EconomyLedgerWrite.cs`, `EconomyExactnessChecker.cs`.
- Key files: `src/Ro3Emu.Server/Accounts/AccountStore.cs`, `src/Ro3Emu.Server/Accounts/Persistence/DbWriter.cs`, `src/Ro3Emu.Server/Accounts/Persistence/DbPlan.cs`.

**`src/Ro3Emu.Server/Http/`, `Micro/`, `Net/`, `Data/`, `Protos/`, `Reconstructed/`:**
- Purpose: HTTP endpoints & panel backends (`Http/`), pre-world microservice gate (`Micro/`), Phonest TCP/RC4/ZLib transport (`Net/`), typed config tables (`Data/`, 306 generated views in `Data/Config/Tables/`), protobuf schemas (`Protos/romsg/` 144 files, `Protos/phonest/` 3 files), embedded tuning JSON (`Reconstructed/`).
- Key files: `src/Ro3Emu.Server/Http/SdkEndpoints.cs`, `src/Ro3Emu.Server/Net/GateListener.cs`, `src/Ro3Emu.Server/Data/GameData.cs`.

**`src/Ro3Emu.ClientHooks/`, `ClientPatching/`, `ClientTools/`, `Loc/`:**
- Purpose: Client modification toolchain and Unity/xLua runtime hooks.
- Contains: 41 runtime hook files in `ClientHooks/` (hybrid-specific: `Ro1Layout.cs`, `ChatCooldown.cs`), 8 Mono.Cecil patchers in `ClientPatching/`, CLI in `ClientTools/`, localization overrides in `Loc/`.
- Key files: `src/Ro3Emu.ClientHooks/Ro1Layout.cs`, `src/Ro3Emu.ClientHooks/ChatCooldown.cs`, `src/Ro3Emu.ClientHooks/UiTweaks.cs`, `src/Ro3Emu.ClientHooks/LuaPatches.cs`, `src/Ro3Emu.ClientHooks/Diagnostics.cs`, `src/Ro3Emu.ClientPatching/ClientPatcher.cs`, `src/Ro3Emu.ClientTools/Program.cs`.

## Key File Locations

**Entry Points:**
- `src/Ro3Emu.Server/Program.cs`: Server process entry point and offline maintenance CLI (`--restore-backup`, `--vacuum`, `--rollback-update`).
- `src/Ro3Emu.Server/ServerHost.cs`: Builds and wires the `WebApplication` host for both runtime and end-to-end tests.
- `src/Ro3Emu.ClientTools/Program.cs`: Client patch/launch/restore/release CLI (`play`, `patch`, `restore`, `launch`, `scan`, `members`).
- `src/Ro3Emu.BotCli/Program.cs`: Headless protocol bot CLI for automated/hybrid testing without Unity.
- `src/Ro3Emu.ClientHooks/UiTweaks.cs`: Per-frame Unity hook dispatcher (`UiTweaks.Tick`).

**Configuration:**
- `Directory.Build.props` & `Directory.Packages.props`: Solution-wide compiler rules (warnings as errors) and NuGet versions.
- `.editorconfig`: C# style rules and downward-only analyzer baseline.
- `src/Ro3Emu.Server/ServerOptions.cs`: Strongly typed `Ro3Emu` configuration section (ports, data dir, tuning).
- Runtime hybrid data (external to repo, under `<DataDir>/rathena/`, e.g., `C:\Ragnarok3\ro3emu-hibrido-data\rathena\`): `packet_lengths_20200401.txt`, `map_calibration.json`.

**Core Hybrid Bridge & Hook Locations:**
- `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`: RO1 packet framing & binary/PosDir/PIN helpers.
- `src/Ro3Emu.Server/Rathena/RathenaLink.cs`: Hybrid singleton, login check, player map, `ToRo3`/`ToRathena`.
- `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`: Live rAthena login→char→map TCP client & packet reader.
- `src/Ro3Emu.Server/Rathena/HybridSync.cs`: Applies rAthena warps on `GameLoop` and sets `SceneService.HybridOwnsTravel`.
- `src/Ro3Emu.Server/Http/SdkEndpoints.cs`: Hybrid login gate (`CheckLoginAsync`, `Remember`).
- `src/Ro3Emu.Server/Game/Core/RoleSessionService.cs`: Hybrid role spawn (`EnterAsync`, `ToRo3`, `HybridPoint`) and walk forwarding (`Ro3Walked`).
- `src/Ro3Emu.Server/Game/Core/SceneService.cs`: `HybridPoint`, `HybridOwnsTravel`, native monster spawn (`EnsureSpawnedAsync`), native NPC `31037` push.
- `src/Ro3Emu.Server/Game/Core/SessionRegistry.cs`: `AccountGone` logout hook to close `RathenaPlayer`.
- `src/Ro3Emu.Server/Game/Character/FunctionService.cs`: `HybridAlwaysOpen` level-1 unlocks (Stats, Skills, Chat).
- `src/Ro3Emu.ClientHooks/Ro1Layout.cs` & `src/Ro3Emu.ClientHooks/ChatCooldown.cs`: RO1 top shortcut bar (F1-F12) and level-1 chat channel unlocks.

**Testing:**
- `tests/Ro3Emu.Tests/CodeShapeTests.cs`: Architectural and code-shape ratchets (method length, DI param count, `Role!`, line length, raw hook lists).
- `tests/Ro3Emu.Tests/ReceiptFieldNamesTests.cs`: Pins persisted `DbPlan` receipt field names against `tests/Ro3Emu.Tests/Snapshots/receipt-field-names.txt`.
- `tests/Ro3Emu.Tests/Snapshots/`: Pinned lifecycle order, hook order (`hook-order.txt`), and receipt schemas.
- `tests/Ro3Emu.Tests/Fixtures/GameData/`: Synthetic game data fixtures (`SyntheticData.Dir`) for clientless CI tests.

## Naming Conventions

**Files:**
- Services & domain partial classes: `<Domain>Service.cs` + `<Domain>Service.<Subfeature>.cs` (e.g., `CharacterService.Progression.cs`, `SceneService.Travel.cs`, `MonsterService.Hatred.cs`).
- Hybrid bridge classes: `Rathena*.cs` or `Hybrid*.cs` under `src/Ro3Emu.Server/Rathena/`.
- Message modules: `<Domain>Messages.cs` under `src/Ro3Emu.Server/Game/Messages/`.
- Composition modules: `<Domain>Composition.cs` under `src/Ro3Emu.Server/Composition/`.
- Persistence plans: `<Domain>Plans.cs` or `<Specific>Plan.cs` under `src/Ro3Emu.Server/Accounts/Persistence/`.
- Client hooks: Feature-named PascalCase static classes under `src/Ro3Emu.ClientHooks/` (e.g., `Ro1Layout.cs`, `ChatCooldown.cs`).
- Tests: `<Feature>Tests.cs` under `tests/Ro3Emu.Tests/`.

**Directories:**
- PascalCase for all C# project folders and namespaces (`src/Ro3Emu.Server/Game/Combat/`), lowercase kebab-case for docs (`docs/systems/monster-ai.md`, `docs/hybrid/`).
- Namespace rule inside `Game/`: Subfolders (`Core`, `Character`, `Combat`, `Activities`, `Dungeon`, `Guild`, `Market`, `Social`, `Territory`) all share `namespace Ro3Emu.Server.Game;` except `Messaging`, `Ownership`, `Persistence`, `Bots` which use sub-namespaces (`Ro3Emu.Server.Game.Messaging`, etc.).

## Where to Add New Code

**New Hybrid Feature (Phases 1-6: rAthena Units, Combat, Progression, Items, NPCs, Skills):**
- RO1 packet parsing/building: `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs` (add missing `PACKETVER 20200401` lengths in `RoConnection.Manual` only when `packet_lengths_20200401.txt` is wrong or missing) and `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs` (new outbound senders + inbound `ReadLoopAsync` cases/events).
- rAthena↔RO3 state synchronization: New focused classes in `src/Ro3Emu.Server/Rathena/` (e.g., `HybridUnits.cs`, `HybridCombat.cs`, `HybridStats.cs`, `HybridItems.cs`, `HybridNpc.cs`, `HybridSkills.cs`) registered as singletons in `src/Ro3Emu.Server/Composition/CoreComposition.cs` alongside `RathenaLink` and `HybridSync`.
- Core RO3Emu interception hooks (keep minimal and instance-scoped):
  - Hide native RO3 monsters/NPCs: `src/Ro3Emu.Server/Game/Core/SceneService.cs` (`EnterSceneCoreAsync`, `SceneLoadedAsync`, `ResyncAsync`).
  - Combat/skill intercept: `src/Ro3Emu.Server/Game/Combat/CombatService.cs` & `SkillCastingService.cs`.
  - Progression/item intercept: `src/Ro3Emu.Server/Game/Character/CharacterService.cs` & `CharacterInventoryService.cs`.
  - NPC interaction intercept: implement `Game.Messaging.INpcInteractionHandler` with `Order < 1000` (runs before `SceneService`'s `Order = 1000`) and register in `CoreComposition.cs`.
- Tests: `tests/Ro3Emu.Tests/Rathena*Tests.cs` (unit tests for packet encoding/decoding, coordinate math, sync logic) + live verification with `src/Ro3Emu.BotCli/`.

**New Unity Client Hook (UI/HUD/xLua adaptation):**
- Implementation: New static class in `src/Ro3Emu.ClientHooks/<Feature>.cs`, ticked from `src/Ro3Emu.ClientHooks/UiTweaks.cs` (UI/Transform hooks) or installed from `src/Ro3Emu.ClientHooks/LuaPatches.cs` (xLua table/config hooks).
- Build verification: `dotnet build src/Ro3Emu.ClientTools/Ro3Emu.ClientTools.csproj -c Release -p:ClientManaged=C:/Games/Ragnarok3/ro3_Data/Managed`.

**New Core RO3Emu Gameplay Service / Message Handler:**
- Service: `src/Ro3Emu.Server/Game/<Domain>/<Feature>Service.cs` (`namespace Ro3Emu.Server.Game;`).
- Message routing: Map `MsgId` or service `public const uint` in the matching `src/Ro3Emu.Server/Game/Messages/<Domain>Messages.cs`.
- DI wiring: `src/Ro3Emu.Server/Composition/<Domain>Composition.cs`.
- Config table access: Add typed property to `src/Ro3Emu.Server/Data/Config/Tables/<Table>Config.cs` (compiled by `Ro3Emu.Server.Generators`).
- Persistence: New `DbPlan` in `src/Ro3Emu.Server/Accounts/Persistence/` (never rename existing receipt fields).

**Utilities & External Hybrid Calibration:**
- Shared binary/packet helpers for rAthena: `Pkt` in `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`.
- Map calibration tools (external sibling repo): `C:\Ragnarok3\ro3-rathena-bridge\Calibration`.

## Special Directories

**`prebuilt/client/`:**
- Purpose: Precompiled `Ro3Emu.ClientHooks.dll`, `Ro3Emu.Loc.dll`, and `source.sha256` so contributors/CI without the RO3 game client can package/verify without `ClientManaged`.
- Generated: Yes (built against client DLLs when hooks change).
- Committed: Yes.

**`src/Ro3Emu.Server/Protos/`:**
- Purpose: Protobuf `.proto` definitions (`phonest/` = 3, `romsg/` = 144) compiled at build time by `Grpc.Tools` into C# `Romsg.*` and `Phonest.Proto.*` types.
- Generated: Source `.proto` files are extracted from client; C# classes are generated into `obj/` during build.
- Committed: `.proto` files Yes; generated `.cs` in `obj/` No.

**`src/Ro3Emu.Server/Data/Config/Tables/`:**
- Purpose: 306 partial struct/class definitions annotated with `[ConfigTable]` / `[ConfigConstants]`, expanded at compile time by `src/Ro3Emu.Server.Generators/ConfigTableGenerator.cs`.
- Generated: Source stubs committed; boilerplate getters generated at compile time.
- Committed: Source stubs Yes.

**`docs/hybrid/` & `.planning/`:**
- Purpose: Hybrid project vision/roadmap (`docs/hybrid/BRIEF.md`), Gemini/Claude division of work (`docs/hybrid/DIVISAO-IA.md`), and GSD planning/handoffs (`.planning/`).
- Generated: Partially (codebase maps and GSD plans/handoffs).
- Committed: `docs/hybrid/` Yes; `.planning/` managed per GSD workflow.

**External Runtime Directories (Not in Git):**
- `C:\Ragnarok3\ro3emu-hibrido-data\`: Server `DataDir` holding SQLite DB, `operator.token`, exported RO3 game data, and `rathena/` (`packet_lengths_20200401.txt`, `map_calibration.json`).
- `C:\Games\Ragnarok3\`: RO3 Unity client installation (originals backed up in `ro3emu-backup\`).
- `C:\Ragnarok\2_Server\`: Local rAthena pre-renewal server (`PACKETVER 20200401`).

---

*Structure analysis: 2026-12-13*
