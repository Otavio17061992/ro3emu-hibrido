# Codebase Concerns

**Analysis Date:** 2026-12-13

## Tech Debt

**Process-Wide Static Mutable State in Hybrid Bridge:**
- Issue: `RathenaLink` assigns a static callback `SessionRegistry.AccountGone = Leave` (`src/Ro3Emu.Server/Rathena/RathenaLink.cs:47`, `src/Ro3Emu.Server/Game/Core/SessionRegistry.cs:96`), and `RoConnection` stores packet sizes in a static mutable dictionary `RoConnection.Generated` (`src/Ro3Emu.Server/Rathena/RathenaProtocol.cs:80,90`). Both violate the host-isolation rule in `AGENTS.md` (tests spin up multiple `ServerHost` instances in one process).
- Files: `src/Ro3Emu.Server/Rathena/RathenaLink.cs`, `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`, `src/Ro3Emu.Server/Game/Core/SessionRegistry.cs`
- Impact: Running parallel or sequential `ServerHost` test instances clobbers `AccountGone` and `Generated`, causing cross-host session teardown leaks or mismatched packet tables.
- Fix approach: Replace `SessionRegistry.AccountGone` with an instance-scoped hook/event on `SessionRegistry` subscribed by `HybridSync.Initialize()`, and pass a `RoPacketTable` instance from `RathenaLink` into `RoConnection`.

**Unconditional Hybrid Overrides Applied Even When Hybrid Mode Is Off:**
- Issue: Several hybrid changes execute regardless of `RathenaLink.Enabled`:
  - `FunctionService.HybridAlwaysOpen` (`src/Ro3Emu.Server/Game/Character/FunctionService.cs:96-102`) unconditionally unlocks 20 functions (stats, skills, chat channels, whispers) at level 1.
  - `CharacterService.MaxStat` was lowered from `130` to `99` (`src/Ro3Emu.Server/Game/Character/CharacterService.cs:37`) and the >100 stat cost curve removed (`src/Ro3Emu.Server/Game/Character/CharacterService.Progression.cs:36-37`).
  - `ChatCooldown.HybridNoChannelLevel` (`src/Ro3Emu.ClientHooks/ChatCooldown.cs:41,76-141`) and `Ro1Layout.Tick` (`src/Ro3Emu.ClientHooks/UiTweaks.cs:53`) run unconditionally in the client unless disabled via `<client>/ro3emu/ro1layout.off`.
- Files: `src/Ro3Emu.Server/Game/Character/FunctionService.cs`, `src/Ro3Emu.Server/Game/Character/CharacterService.cs`, `src/Ro3Emu.Server/Game/Character/CharacterService.Progression.cs`, `src/Ro3Emu.ClientHooks/ChatCooldown.cs`, `src/Ro3Emu.ClientHooks/Ro1Layout.cs`, `src/Ro3Emu.ClientHooks/UiTweaks.cs`
- Impact: Breaks compatibility with upstream RO3Emu tests/modes that assert level-gated functions or >99 stats, and applies RO1 HUD/chat hacks even when connecting to a non-hybrid RO3Emu server.
- Fix approach: Gate server-side hybrid behavior on `RathenaLink.Enabled` (or a per-session hybrid check), and signal hybrid mode to client hooks via message `77012` (the existing `Diagnostics` / `ChatCooldown` channel) instead of unconditional client patching.

**Leftover Diagnostic Probing in Client Hooks:**
- Issue: `ChatCooldown.HybridNoChannelLevel` (`src/Ro3Emu.ClientHooks/ChatCooldown.cs:78-141`) brute-forces 7 candidate level getter names and 8 candidate row getter names on every startup, logs full metatable method dumps to `Player.log`, and wraps `LC_ChatHelper.CheckChannelSpeakLimit` purely to log its return value (`ChatCooldown.cs:193-199`, comment: "its meaning is not known yet").
- Files: `src/Ro3Emu.ClientHooks/ChatCooldown.cs`
- Impact: Noisy startup logs, redundant xLua reflection calls on every `LuaEnv` creation, and unverified chat limit bypasses.
- Fix approach: Trim `HybridNoChannelLevel` down to the verified Lua symbols once confirmed from `Player.log` (Claude specialist task per `docs/hybrid/DIVISAO-IA.md`).

**Code-Shape & Roslyn Analyzer Ratchet Pressure:**
- Issue: `tests/Ro3Emu.Tests/CodeShapeTests.cs` enforces strict downward-only ceilings across all of `src/Ro3Emu.Server` (`MethodsOver80Lines = 65`, `ClassesWith15OrMoreDependencies = 25`, `MaxClassDependencies = 20`, `RoleNullForgiving = 954`, `LinesOver200Chars = 0`, `NumericSendGameCalls = 0`, `SystemClockCallsInGame = 0`), and `.editorconfig` enforces exact-count analyzer baselines (`CA1848`, `CA1873`, `CA1305`, `CA1822`, etc.) verified by `tools/AnalyzerBaseline`.
  - `RathenaPlayer.ConnectAsync` (`src/Ro3Emu.Server/Rathena/RathenaPlayer.cs:55-165`) is already 110 lines (exceeds `MaxMethodLines = 80`), and `ReadLoopAsync` (`RathenaPlayer.cs:198-252`, 55 lines) will exceed 80 lines as soon as Phase 1–2 packet handlers are added.
  - `RoleSessionService` (`src/Ro3Emu.Server/Game/Core/RoleSessionService.cs:10-18`) is at **19 constructor dependencies** (1 below the hard ceiling of 20).
  - `Rathena/*` uses direct `_log.LogInformation`/`LogWarning` calls (raising `CA1848` counts) and `Environment.TickCount64`/`Environment.TickCount` (`RathenaPlayer.cs:35,143,191`) instead of `TimeProvider`.
- Files: `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`, `src/Ro3Emu.Server/Rathena/RathenaLink.cs`, `src/Ro3Emu.Server/Game/Core/RoleSessionService.cs`, `tests/Ro3Emu.Tests/CodeShapeTests.cs`, `.editorconfig`
- Impact: Failing `dotnet test` (`CodeShapeTests`) and `AnalyzerBaseline` checks in CI; injecting `RathenaLink` into additional heavy services (`CombatService`, `CharacterService`, `SceneService`) risks hitting dependency ratchets.
- Fix approach: Split `RathenaPlayer.ConnectAsync` into login/char/map helpers and dispatch `ReadLoopAsync` packets into focused handler methods/classes; use `[LoggerMessage]` source-generated logging; keep hybrid orchestration inside `Rathena/` via thin hooks/events rather than adding new constructor dependencies to `Game/` services.

**Windows Build Lock When Hybrid Server Executable Is Running:**
- Issue: Running `C:\Ragnarok3\iniciar_servidor_hibrido.bat` executes `Ro3Emu.Server.exe` directly from the Release output folder (`docs/hybrid/BRIEF.md:69-70`, `docs/hybrid/DIVISAO-IA.md:59-60`). Subsequent `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release` calls fail on Windows with file-copy/access-denied lock errors (`MSB3021`/`MSB3027`) while the user's server is live.
- Files: `docs/hybrid/BRIEF.md`, `docs/hybrid/DIVISAO-IA.md`
- Impact: Blocks edit-build-test verification during AI sessions when the user leaves the hybrid server open.
- Fix approach: Compile verification builds to an isolated output directory (`dotnet build ... -c Release -o <temp-dir>`) or ask the user to stop the running server before building in place; never kill user-launched processes.

## Known Bugs

**Infinite Busy-Loop on rAthena TCP Disconnect / EOF:**
- Symptoms: When rAthena closes the map-server TCP connection cleanly (server restart, kick, or idle disconnect), `ReadLoopAsync` enters an immediate zero-delay infinite loop burning 100% of a CPU core, and `RathenaPlayer.Alive` never flips to `false`.
- Files: `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs:63-76`, `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs:202-206,183-196`
- Trigger: `FillAsync` returns `false` both on timeout (`OperationCanceledException`) AND on socket EOF (`n == 0` at line 72). `ReadPacketAsync` returns `null`, and `ReadLoopAsync:205` executes `if (pk is null) { if (_stop.IsCancellationRequested) break; continue; }`, looping immediately without delay. Meanwhile, `KeepAliveAsync` swallows `IOException` silently (`RathenaPlayer.cs:195`) without canceling `_stop` or marking `Alive = false`.
- Workaround: None; player must log out of RO3 to trigger `Leave(account)`. Fix by distinguishing EOF (throwing `EndOfStreamException` or returning a distinct status in `FillAsync`) from read timeout, and having `KeepAliveAsync` cancel `_stop` on socket failure and notify `HybridSync`.

**Unknown rAthena Packet IDs Desynchronize the Entire TCP Stream:**
- Symptoms: Encountering any packet ID missing from `Manual()` and `packet_lengths_20200401.txt` (`len == 0`) drops following packets or corrupts stream framing for the rest of the session.
- Files: `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs:45-60,122`
- Trigger: When `PacketLength(id) == 0`, `ReadPacketAsync` sleeps 300 ms and consumes `_buffer.Count` bytes (`len = _buffer.Count`, line 55) as one packet. If rAthena coalesced multiple packets into the same TCP segment (routine on map load, mob spawns, combat bursts, or NPC scripts), subsequent valid packets are swallowed or sliced mid-frame. Additionally, variable-length packets (`len == -1`) do not validate `len >= 4`: a corrupted/zero length causes `_buffer.RemoveRange(0, 0)` and an infinite loop. Furthermore, line 122 documents that `packet_lengths_20200401.txt` already contains stale sizes (`0x01D7` listed as 11 instead of 15); Phases 1–6 will exercise dozens of previously unseen combat, skill, drop, and dialog packets.
- Workaround: Hand-override mis-sized packets in `Manual()` (`RathenaProtocol.cs:96-129`). Fix by validating `len >= 4` for variable packets, auditing `packet_lengths_20200401.txt` against rAthena `PACKETVER 20200401` structs, and treating `len == 0` as a fatal framing error (log hex dump and reconnect/disconnect rather than silently corrupting the stream).

**Incorrect Unit Name Offset Parsing in `0x09FF` / `0x09FE` / `0x09FD`:**
- Symptoms: Monster, NPC, and player names in `RathenaPlayer.Units` can contain garbage binary bytes or truncated fields, and `0x0087` / `0x0080` / `0x0091` lack bounds checks before indexing `d[...]`.
- Files: `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs:209-243`, `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs:149-153`
- Trigger: `RathenaPlayer.cs:230,239` reads unit names via `Pkt.Str(d, d.Length - 24, 24)`, assuming the name is always a fixed 24-byte tail. In rAthena `PACKETVER 20200401`, `packet_idle_unit` (`0x09FF`), `packet_spawn_unit` (`0x09FE`), and `packet_unit_walking` (`0x09FD`) have a variable-length `name[]` starting at a fixed header offset (often empty for monsters until `CZ_REQNAME` `0x0368` is queried). Reading from `d.Length - 24` when `name` is shorter than 24 bytes reads back into numeric header fields (HP, flags, coordinates). Additionally, `Pkt.Str` uses `Encoding.ASCII`, mangling non-ASCII characters (e.g., accented Portuguese NPC dialogs/names) into `?`, and `ReadRawAsync(4)` (`RathenaProtocol.cs:32-38`) ignores `FillAsync` returning `false`, throwing `ArgumentException` in `_buffer.GetRange(0, 4)` on short read.
- Workaround: None yet (units are stored in `Units` but not yet rendered in RO3). Must be fixed before Phase 1 (Claude specialist task).

**Same-Map Warp Dropped During Scene Load & Wrong Y-Height Fallback:**
- Symptoms: A portal or NPC script that immediately warps the player on map load is silently dropped; a warp whose target fails `HybridPoint` spawns the player at the *previous* map's Y altitude (falling through ground or floating).
- Files: `src/Ro3Emu.Server/Rathena/HybridSync.cs:34-41`, `src/Ro3Emu.Server/Game/Core/SceneService.cs:249-255`
- Trigger: `HybridSync.ApplyWarpAsync` returns immediately if `at.Scene == s.SceneEntry && s.SceneLoading` (`HybridSync.cs:37`). On line 34, if `scene.HybridPoint(...)` returns `null` (cell blocked beyond radius 6 or missing nav grid), it falls back to `new MapPoint(at.X, s.Position.Y, at.Z, s.Face)` using the old scene's Y coordinate.
- Workaround: None. Queue pending warps until `SceneLoaded` completes and ground fallback coordinates via `MapWorld.Grounded` / `BornPoint`.

## Security Considerations

**Plaintext rAthena Credentials Retained Indefinitely in Process Memory:**
- Risk: `RathenaLink._credentials` (`src/Ro3Emu.Server/Rathena/RathenaLink.cs:18,78`) stores every logged-in account's plaintext `(User, Pass)` in a `ConcurrentDictionary` for the entire lifetime of the server process and never removes them on `Leave()` or logout.
- Files: `src/Ro3Emu.Server/Rathena/RathenaLink.cs`, `src/Ro3Emu.Server/Http/SdkEndpoints.cs:91`
- Current mitigation: Personal single-player localhost deployment (`docs/hybrid/BRIEF.md:7`).
- Recommendations: Clear credentials on logout or avoid holding passwords longer than needed; also note that `RathenaLink` defaults `Pin` to `"1234"` (`RathenaLink.cs:36`) and `Pkt.EncryptPin` (`RathenaProtocol.cs:174-186`) assumes numeric-only ASCII digits without validation.

**Hybrid Login Auto-Registers Arbitrary Local RO3 Accounts on rAthena Acceptance:**
- Risk: `SdkEndpoints.cs:70-76` sets `register = true` whenever rAthena accepts credentials, bypassing local RO3 registration controls. If rAthena password changes later, `accounts.SignInAsync(identity, credential, register: true)` against an existing local RO3 account with the old password hash will fail with a password mismatch even though rAthena accepted it.
- Files: `src/Ro3Emu.Server/Http/SdkEndpoints.cs:68-92`
- Current mitigation: Local single-user use.
- Recommendations: Sync/update the local RO3 password hash when rAthena is authoritative and accepts login, or decouple hybrid session binding from local password verification.

## Performance Bottlenecks

**Per-Packet Heap Allocations and $O(N)$ Buffer Shifting in `RoConnection`:**
- Problem: Every incoming rAthena packet triggers multiple heap allocations and full-buffer memmoves.
- Files: `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs:12,44,49,58-59,66,73`
- Cause: `RoConnection` stores incoming bytes in `List<byte> _buffer`. `ReadPacketAsync` calls `_buffer.ToArray()` once or twice per packet just to read 2-byte headers (`lines 44,49`), calls `_buffer.RemoveRange(0, len)` (an $O(N)$ shift of the remaining buffer), and `FillAsync` allocates `new byte[8192]` on every call plus `chunk.AsSpan(0, n).ToArray()` on every socket read (`lines 66,73`).
- Improvement path: Replace `List<byte>` with a pooled circular buffer / `ArrayBufferWriter<byte>` / `PipeReader` (`System.IO.Pipelines`) before Phase 1–2 introduces high-frequency unit movement and combat packets.

**`GameLoop` Queue Saturation and Role-Lock Contention Under High-Frequency rAthena Events:**
- Problem: Posting one `loop.PostOwned(session, ...)` per incoming rAthena packet from `ReadLoopAsync` risks saturating `GameLoop.MaxOrdinaryWork` (`4096`) and serializing every mob movement/damage packet through `OwnerRegistry` role reservations.
- Files: `src/Ro3Emu.Server/Rathena/HybridSync.cs:18-23`, `src/Ro3Emu.Server/Game/Core/GameLoop.cs:56,196-200`, `src/Ro3Emu.Server/Game/Core/GameLoop.Ownership.cs:67-86`
- Cause: `GameLoop.Post` throws `InvalidOperationException` when `_ordinaryWork >= 4096` or during shutdown (`GameLoop.cs:198-199`). `PostOwned` acquires `ReservationKey.Role(role.Id)` for every posted work item. In Phases 1–2, entering a dense map (e.g., `prt_fild08` or Prontera) delivers bursts of 50–150 unit spawn/move/attack packets per second.
- Improvement path: Batch rAthena reader updates into a per-player lock-free queue (`ConcurrentQueue`) drained once per `GameLoop` tick (`IGameTicker`, 20 Hz) via runtime intent (no persistence reservation needed for pure AOI/combat rendering updates).

**`Ro1Layout.Tick` Full Hierarchy Walks Every 10th Frame:**
- Problem: `Ro1Layout.Tick()` calls `GameObject.Find("UI_Sys_MainWidget_PC(Clone)")` every 10 frames (`UiTweaks.cs:31,53`), and while `Slots.Count < 12` calls `GetComponentsInChildren<TMP_Text>(true)` and `GetComponentsInChildren<RectTransform>(true)` across the entire bottom HUD every 300 frames.
- Files: `src/Ro3Emu.ClientHooks/Ro1Layout.cs:89-114,152-211`, `src/Ro3Emu.ClientHooks/UiTweaks.cs:26-59`
- Cause: Unity's `GameObject.Find` scans active scene roots linearly; polling is needed because client UI creation is driven by obfuscated Lua.
- Improvement path: Cache the widget reference while non-null (`widget != null` Unity lifetime check) instead of calling `GameObject.Find` every 10th frame.

## Fragile Areas

**Concurrency & Cross-Thread Races Between `RathenaPlayer` and `GameLoop`:**
- Files: `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs:18-46,208-243`, `src/Ro3Emu.Server/Rathena/RathenaLink.cs:88-121`, `src/Ro3Emu.Server/Rathena/HybridSync.cs:18-23`, `src/Ro3Emu.Server/Game/Core/SessionRegistry.cs:98-113`
- Why fragile:
  1. `_lastWalk` (`RathenaPlayer.cs:25,37,222`) is read/written on `GameLoop` (`FollowRo3`) AND mutated from the background `ReadLoopAsync` thread without locking or atomicity (value-tuple tearing).
  2. `Character` (`RathenaPlayer.cs:18`) is mutated from `ReadLoopAsync` and read on `GameLoop` (`RathenaLink.Ro3Walked`) without `volatile` or synchronization.
  3. `FollowRo3` fires unawaited `_ = WalkSafeAsync(x, y)` (`RathenaPlayer.cs:39`), allowing overlapping walk tasks to race on `_send` (`SemaphoreSlim`) and arrive out of order at rAthena.
  4. `HybridSync.OnWarp` (`HybridSync.cs:20-22`) runs on `ReadLoopAsync` and calls `loop.PostOwned(session, ...)`, which immediately reads `session.Role`, `session.Attachment`, and `session.Owner` off the `GameLoop` thread (cross-thread race against `RoleSessionService` / `RoleHandover`).
  5. `SessionRegistry.Unregister` (`SessionRegistry.cs:100-112`) invokes `AccountGone?.Invoke(session.Account)` **while holding `_sync`**, running `RathenaPlayer.Dispose()` (disposing TCP socket, `CancellationTokenSource`, and `SemaphoreSlim`) under the session registry's global lock.
  6. `RathenaLink.EnterAsync` (`RathenaLink.cs:88-105`) is not serialized per account; concurrent role selections can race and leak an undisposed `RathenaPlayer`. Also `EnterAsync` performs up to 3 sequential TCP handshakes (login → char → map) with 4–5 s timeouts while awaited inside `RoleSessionService.InitializeSelectedRoleAsync` (`RoleSessionService.cs:289`) during role selection.
- Safe modification: Treat `ReadLoopAsync` strictly as a packet producer pushing immutable events into a thread-safe queue consumed on `GameLoop`; never touch `GameSession` or call `PostOwned` directly from the reader thread; invoke `Leave` outside `SessionRegistry._sync`; serialize outgoing `SendAsync` through a bounded `Channel<byte[]>` writer loop instead of fire-and-forget tasks.
- Test coverage: **Zero** automated tests cover `Rathena/*` or `HybridSync`.

**Native RO3 Entity Suppression & Entity UID Namespace Collisions (Phase 1 Critical):**
- Files: `src/Ro3Emu.Server/Game/Core/SceneService.cs:186-206,318-350,369-389,409-449`, `src/Ro3Emu.Server/Game/Combat/MonsterService.cs:50,234-302`, `src/Ro3Emu.Server/Maps/World.cs:55-120`, `src/Ro3Emu.Server/Maps/WorldData.cs:202,438-448`
- Why fragile:
  1. **Native monsters and NPCs still spawn on hybrid maps**: `SceneService.EnterSceneAsync` unconditionally calls `monsters.EnsureSpawnedAsync(destination)` (`SceneService.cs:191`) and `PlayerEntering.InvokeAsync(destination)` (`line 199`, waking bots/MVPs/activities), and `SceneService.SceneLoadedAsync` / `ResyncAsync` unconditionally send all `map.Npcs` (`lines 320-326,379-381`).
  2. **Portals live inside `map.Npcs`**: Naively suppressing all `map.Npcs` in hybrid mode removes visual warp portals (`WorldNpcKind.Portal`) and breaks reconnect resync if no `SyncAoiView` (31037) is sent (`SceneService.cs:327-332`: client reconnect stalls until it receives a `31037`, even an empty one).
  3. **Client-baked scene objects**: Suppression on the server only hides AOI entities; client Unity bundles (`MapModules.cs`, `NpcActComponents.cs`) may still render static decorations or trigger areas.
  4. **Crowded UID namespace below $2^{53}$**: The RO3 client stores unit UIDs in IEEE-754 `double` arrays (`LC_InteractManager m_kShareMemory`, see `src/Ro3Emu.Server/Game/Market/StallsService.cs:395`), requiring all UIDs `< 2^53`. Every single bit shift from `1L << 40` through `1L << 52` is already claimed (`WorldData` `1<<40`, `MonsterService` `1<<41`, `GatheringService` `1<<42`, `Cart` `1<<43`, `Cargo` `1<<44`, `WorldPickup` `1<<45`, `Rift` `1<<46|1<<45`, `SceneActor` `1<<47`, `ChickenChests` `1<<48`, `WarMachines` `1<<49`, `CompanionUnit` `1<<50`, `TowerPetUnit` `1<<51`, `PetFollower` `1<<52`). Passing raw rAthena `uint` GIDs (`110000000+`) risks colliding with RO3 role IDs or low UID ranges, while picking an overlapping high bit breaks `INpcInteractionHandler` routing!
  5. **Unblocked native travel paths**: `SceneService.cs:436` blocks only `InteractPortal` (8) and `InteractKafraTeleport` (9). `SceneTeleportAsync` (`30012`, `SceneService.cs:466`), `CustomJumpAsync` (`30131`, `SceneService.cs:489`), `TaskTrackTeleportAsync` (`30016`, `SceneService.cs:506`), Fly/Butterfly Wings (`WorldCoreService.Movement.cs:102`), and revive-to-town (`WorldCoreService.Revive.cs`) can still move the RO3 client independently of rAthena, splitting the two worlds.
- Safe modification: Suppress native monster/NPC spawning per-session or via a dedicated hybrid scene policy while preserving portal visuals (or replacing them with rAthena warp units) and always sending at least an empty `SyncAoiView` on reconnect. Allocate a documented, disjoint UID sub-range below `2^53` (e.g., `(1L << 46) | (1L << 44)` or similar verified unused mask) for rAthena-mirrored entities, and audit all `INpcInteractionHandler` implementations so hybrid NPCs don't get rejected by `worldData.Npc(req.NpcUid) == null` (`SceneService.cs:413`).
- Test coverage: No tests verify hybrid entity suppression or UID isolation.

**Map Calibration Gaps & Coordinate Mapping Edge Cases:**
- Files: `src/Ro3Emu.Server/Rathena/RathenaLink.cs:20-21,48-56,123-133`, `src/Ro3Emu.Server/Game/Core/SceneService.cs:249-255`, `docs/hybrid/BRIEF.md:33-34`
- Why fragile:
  1. **Uncalibrated maps (e.g., Izlude)**: `docs/hybrid/BRIEF.md:33` notes that **Izlude does not match** among the 81 calibrated maps, and `dewata`, `gl_church`, `glast_01` require non-zero offsets. Entering an uncalibrated map (or any indoor/dungeon RO1 map absent from `map_calibration.json`) makes `ToRo3` return `null`, logging a warning and leaving the RO3 client stuck on the previous map while rAthena moved the character!
  2. **Many-to-one scene reverse lookup loss**: `RathenaLink.cs:55` builds `_rathenaMapOfScene.TryAdd(scene, m.Name)`. If two RO1 maps share a single RO3 `sceneEntry`, `ToRathena(scene, x, z)` always returns the first map name, causing `Ro3Walked` (`RathenaLink.cs:114`) to silently discard all walk packets on the second map!
  3. **NavMesh mismatch (`HybridPoint` radius 0..6)**: RO3 props and terrain can block cells that are walkable in rAthena `.gat` files. `SceneService.HybridPoint` searches radii `0..6` meters; if blocked further (or if a monster spawns in a prop), `HybridPoint` returns `null`, and warping/spawning fails or misplaces entities.
- Safe modification: Use the player's current `player.Character.Map` as the authoritative map name in `Ro3Walked` instead of reverse-mapping `scene` via `_rathenaMapOfScene` (only verify that `ToRo3(player.Character.Map, ...)` matches `scene`); add fallback behavior or clear user feedback when rAthena enters an uncalibrated map like Izlude.
- Test coverage: None.

**Client Hooks Coupled to Obfuscated xLua Symbols & Hardcoded Unity Prefab Paths:**
- Files: `src/Ro3Emu.ClientHooks/LuaPatches.cs`, `src/Ro3Emu.ClientHooks/ChatCooldown.cs`, `src/Ro3Emu.ClientHooks/Ro1Layout.cs`, `src/Ro3Emu.ClientHooks/UiTweaks.cs`
- Why fragile:
  1. **No Lua source execution**: `LA_LuaManager.Obf_KD` (`DoString`) is disabled outside Unity Editor (`LuaPatches.cs:7-11`), so every client hook monkey-patches xLua tables using obfuscated symbols (`Obf_R.Obf_ff`, `Obf_R.Obf_Ef`, `Obf_R.Obf_Cf`, `Obf_RuA`, `Obf_luA`, `Obf_HuA`, `Obf_LuA`, `Obf_MD`). Any client binary update re-obfuscates these names.
  2. **Weak xLua delegate pool**: Pushed C# delegates MUST be rooted in `static readonly` fields (`LuaPatches.cs:64`, `ChatCooldown.cs:21`), or GC collects them and crashes Lua on next invocation.
  3. **Single-exception latch kills all subsequent patches**: `LuaPatches.Tick` (`LuaPatches.cs:130-134`) catches any exception across all ~18 installers and sets `_doneEnv = env`, permanently skipping every remaining patch in that `LuaEnv` without retry.
  4. **Fragile HUD scraping & synthetic keyboard injection in `Ro1Layout`**: `Ro1Layout.cs` depends on hardcoded Unity paths (`UI_Sys_MainWidget_PC(Clone)`, `Root/Group_SafeScreen/Transf_Mid/Pan_BottomMid`, `Cell_RTransform`, `UI_Com_JoyStickSkillItemWidget0..5_RTransform`) and key text scraping (`"1".."0","Q","E"`). Custom player keybinds, HUD mode switches, or pressing F1 (RO3's native hide-HUD shortcut, noted at `Ro1Layout.cs:173`) break discovery. `Keys()` (`Ro1Layout.cs:49-86`) injects synthetic `KeyboardState` events for 2 frames without checking if a `TMP_InputField` (chat box) has focus, drops overlapping F-key presses while `_pressed != null`, and permanently clears `Slots` on any exception (`line 74`).
  5. **Not built in CI**: `Ro3Emu.ClientHooks` requires `-p:ClientManaged=C:/Games/Ragnarok3/ro3_Data/Managed` and is excluded from `Ro3Emu.NoClient.slnf`, so broken hooks are only discovered on manual local build.
- Safe modification: Isolate each `LuaPatches` installer in its own `try/catch`; guard `Ro1Layout.Keys()` against focused `TMP_InputField`s; delegate all new xLua/Unity hook work to **Claude** per `docs/hybrid/DIVISAO-IA.md`.
- Test coverage: Zero automated tests for `Ro3Emu.ClientHooks`.

**Silent Reconnect & Role-Switch Desync with `RathenaLink`:**
- Files: `src/Ro3Emu.Server/Game/Core/ReconnectService.cs`, `src/Ro3Emu.Server/Game/Core/RoleSessionService.cs:286-298`, `src/Ro3Emu.Server/Http/SdkEndpoints.cs:91`
- Why fragile: `RathenaLink.Knows(account)` is only true if the client went through `SdkEndpoints` HTTP login in the current server process. If a client reconnects after a server restart with a cached token or re-attaches without HTTP login, `rathena.Knows` is `false` and `RoleSessionService.cs:289` silently falls back to native RO3 mode without connecting to rAthena. Conversely, during a Phonest silent reconnect (`ReconnectService`), `SceneService.ResyncAsync` (`SceneService.cs:369-389`) replays native `map.Npcs` and `world.ReplayViewAsync`, and will NOT replay rAthena hybrid entities unless hooked into `SceneService.Resync`.
- Safe modification: Subscribe hybrid entity replay to `SceneService.Resync` in Phase 1, and handle missing rAthena credentials explicitly (refuse login / require re-auth) when `RathenaLink.Enabled` is true.
- Test coverage: None.

## Scaling Limits

**Single-Host Local Assumption in `RathenaPlayer`:**
- Current capacity: Designed for personal single-player local use (`docs/hybrid/BRIEF.md:7`, `RathenaPlayer.cs:66` ignores char/map server IPs from `0x0AC4`/`0x0AC5` and hardcodes `link.Host`).
- Limit: Multi-host or split char/map server deployments will fail to connect; each logged-in player spawns 2 dedicated background tasks (`ReadLoopAsync`, `KeepAliveAsync`) plus a `TcpClient` socket.
- Scaling path: Acceptable for personal use; if multi-host is ever needed, parse the IPv4 address from `0x0AC4` / `0x0AC5` with an optional localhost override config.

**`GameLoop` Single-Thread Tick Budget (50 ms tick, 10 ms timer budget, 4096 work queue):**
- Current capacity: Single-threaded game loop (`src/Ro3Emu.Server/Game/Core/GameLoop.cs:33-58`).
- Limit: `MaxOrdinaryWork = 4096`; unbatched cross-thread `Post` calls from rAthena sockets or blocking I/O on the loop will starve ticks or trigger queue rejection.
- Scaling path: Coalesce incoming rAthena world updates into per-tick batches drained by an `IGameTicker`.

## Dependencies at Risk

**External rAthena Packet Table & Calibration Files (`<DataDir>/rathena/`):**
- Risk: Hybrid mode silently disables itself (`RathenaLink.cs:40-45`) if `<DataDir>/rathena/packet_lengths_20200401.txt` or `map_calibration.json` is missing. Both files live outside git (`C:\Ragnarok3\ro3emu-hibrido-data\rathena\`), are tightly coupled to rAthena `PACKETVER 20200401` (unobfuscated), and `packet_lengths_20200401.txt` already has known size mismatches (`0x01D7`, `RathenaProtocol.cs:122`).
- Impact: Any rAthena `PACKETVER` change or packet-struct mismatch causes silent TCP stream desynchronization or disables hybrid mode.
- Migration plan: Version-check or embed minimal known-good packet-length overrides in code for all packets used in Phases 1–6, and add unit tests validating packet parsing against captured fixtures.

**Proprietary Unity Client Assemblies (`C:/Games/Ragnarok3/ro3_Data/Managed`):**
- Risk: `src/Ro3Emu.ClientHooks` cannot compile without local proprietary client DLLs containing obfuscated symbols (`Obf_R.*`, `LA_LuaManager.Obf_*`).
- Impact: CI never compiles `ClientHooks`; any refactor of shared constants (e.g., `StallNameMaxLength`, message `77012` commands) can silently drift between server and client hooks.
- Migration plan: Always build `src/Ro3Emu.ClientTools/Ro3Emu.ClientTools.csproj -c Release -p:ClientManaged=C:/Games/Ragnarok3/ro3_Data/Managed` locally after any client-hook change.

## Missing Critical Features

These architectural gaps in the RO3Emu server/client protocol directly affect **Phases 1–6** (`docs/hybrid/BRIEF.md:44-55`) and represent the primary areas where **Claude specialist handoffs** (`docs/hybrid/DIVISAO-IA.md`) will be critical:

**Phase 1 — Hybrid Unit Lifecycle, Movement (`0x0086`), and Monster/NPC Model Mapping:**
- Problem: `RathenaPlayer` parses `0x09FF`/`0x09FE`/`0x09FD`/`0x0080` into `Units`, but raises no events, does NOT handle `0x0086` (`ZC_NOTIFY_MOVE`, live mob walking), does not fix the `d.Length - 24` name offset bug, and has no RO1 mob/NPC ID → RO3 `NPCConfig` model mapping table or hybrid `WorldUnit` representation.
- Blocks: Rendering rAthena monsters and NPCs in 3D and suppressing native RO3 entities on hybrid maps.
- **Claude handoff boundary:** Verifying exact `PACKETVER 20200401` byte layouts for `0x09FF`/`0x09FE`/`0x09FD`/`0x0086`/`0x0080`/`0x0368` (`CZ_REQNAME`) and threading/GameLoop sync design in `src/Ro3Emu.Server/Rathena/`. (Gemini can build the RO1→RO3 monster mapping data table and unit tests once the contract exists.)

**Phase 2 — RO1 Combat Bridge (Attack `0x0437`, Damage/Death Packets, Player Respawn):**
- Problem: `CombatService` (`src/Ro3Emu.Server/Game/Combat/CombatService.cs`) and `SkillCastingService` (`src/Ro3Emu.Server/Game/Combat/SkillCastingService.Casting.cs`) run RO3's native server-driven `AttackLoop`, damage formulas, hit timers, and death/revive flow (`WorldCoreService.Revive.cs`). There is no hybrid interception for `LockEnemy` (`31029`) / `UseSkill` (`31102`) normal attacks to forward `CZ_REQUEST_ACT2` (`0x0437`) to rAthena, nor translation of rAthena `ZC_NOTIFY_ACT3` (`0x08C8`), HP updates (`0x0977` mob HP), death (`0x0080` type 1), or player respawn (`CZ_RESTART` `0x00B2`) into RO3 `UseInSkill` (`31100`), `SkillHit` (`31101`), `AoiAttrChange` (`31048`), and `EntityBaseChange` (`31049`).
- Blocks: Fighting rAthena monsters in 3D with RO1 damage/HP/death.
- **Claude handoff boundary:** Discovering exact RO3 `31100`/`31101`/`31048`/`31049` minimal fields required by the client to animate swings, floating damage numbers, and mob/player death without running native RO3 combat timers, plus rAthena `0x0437`/`0x08C8`/`0x0977` packet framing.

**Phase 3 — Authoritative RO1 Progression Sync (EXP, Levels, HP/SP, RO1 Stat Costs):**
- Problem: `CharacterService.Progression.cs` and `CharacterStatsService.cs` compute EXP curves, stat point totals, stat step costs (`BasePointConfig`), and derived combat stats (`StatSheet`) from RO3 config tables and SQLite `RoleProgress` (`src/Ro3Emu.Server/Game/Character/CharacterService.Progression.cs:22-52`, `CharacterStatsService.cs:103-145`). In hybrid mode, rAthena owns Base/Job EXP, levels, HP/SP, status points, and stat allocations (`CZ_STATUS_CHANGE` `0x00BB`, `ZC_STATUS` `0x00BD`, `ZC_PAR_CHANGE` `0x00B0`, `ZC_LONGPAR_CHANGE` `0x00B1`, `ZC_LONGLONGPAR_CHANGE` `0x0ACB`). Pushing rAthena's values cleanly through RO3's `5066`/`5067`/`31008`/`31048` without RO3's `CharacterStatsService.Refresh` overwriting them is not designed yet.
- Blocks: Syncing RO1 level-ups, EXP bar, HP/SP, and Alt+A stat allocation with rAthena.
- **Claude handoff boundary:** Mapping RO1 status/EXP packets into RO3 `RoleBaseInfoSync` (`5066`), `BaseAttrSync` (`5067`), and `OnePropertyChange` (`31008`) while preventing RO3's `StatSheet` / SQLite persistence from fighting rAthena's numbers.

**Phase 4 — Missing Native RO3 Ground-Drop Entity Protocol & Inventory Sync:**
- Problem: Standard RO3 field gameplay does **not** spawn loot items on the ground — drops go straight into the player's bag (`RewardService` / `KillBagSync`). Only the Battle Royale minigame (`src/Ro3Emu.Server/Game/Activities/ChickenBattleService.ChickenItems.cs:47-59`) spawns interactable chest NPCs (`EntityType = 2`, custom messages `82631`/`82632`). Rendering rAthena floor drops (`ZC_ITEM_FALL_ENTRY` `0x0ADD` / `ZC_ITEM_DISAPPEAR` `0x00A1`) and clicking them to send `CZ_ITEM_PICKUP` (`0x0362`), plus bridging RO1 item IDs, weight, zeny, and potion consumption (`31323` `ItemUse` → `CZ_USE_ITEM` `0x0439`), has no native RO3 field counterpart.
- Blocks: Seeing and picking up drops in `prt_fild08`, using RO1 potions, and syncing inventory/weight/zeny.
- **Claude handoff boundary:** Designing how ground drops render and get clicked in RO3 (repurposing interactable `EntityType = 2` NPCs / `NpcInteraction` vs. client hooks) and parsing rAthena's PACKETVER 20200401 inventory list packets (`0x0B09`/`0x0B0A`/`0x0B39`).

**Phase 5 — Missing Dynamic Server-Driven NPC Dialog Protocol (Kafra, Healer, Shops):**
- Problem: RO3 NPC dialogs are **client-driven** from static `DialogueConfig` / `NPCInteractConfig` tables (`src/Ro3Emu.Server/Game/Core/WorldInteractionService.cs:67`, `SceneService.cs:410-449`, `TaskService.cs:12`). RO3Emu has **no** protocol for pushing arbitrary server-authored dialog text and dynamic choice menus from rAthena (`ZC_SAY_DIALOG` `0x00B4`, `ZC_WAIT_DIALOG` `0x00B5`, `ZC_CLOSE_DIALOG` `0x00B6`, `ZC_MENU_LIST` `0x00B7`, `CZ_CHOOSE_MENU` `0x00B8`, `CZ_REQ_NEXT_SCRIPT` `0x00B9`), nor RO1 Kafra storage / NPC buy-sell shop bridging.
- Blocks: Talking to rAthena Kafras, Healers, job changers, and NPC shops.
- **Claude handoff boundary:** **Mandatory Claude task** — requires discovering either an injectable RO3 UI dialog hook (`src/Ro3Emu.ClientHooks`) or a custom dialog widget driven over message `77012` / chat/dialog RPC, plus rAthena NPC/shop/storage packet handling.

**Phase 6 — RO1 Skill Mapping & Hotbar Execution:**
- Problem: RO3's `SkillService` (`src/Ro3Emu.Server/Game/Character/SkillService.cs`) and `SkillCastingService` (`SkillCastingService.Casting.cs`) validate RO3 `SkillConfig` rows, RO3 cooldowns, RO3 SP costs, and career trees. Bridging RO1 skills (`ZC_SKILLINFO_LIST` `0x010F`, `CZ_USE_SKILL` `0x0438`, `CZ_USE_SKILL_TOGROUND` `0x0366`) onto the RO1 top bar (`Ro1Layout.cs`) requires translating RO3 skill IDs/casts into rAthena skill packets and rendering cast bars/effects from rAthena responses (`ZC_USESKILL_ACK` `0x07FB`, `ZC_NOTIFY_SKILL2` `0x01DE`) without RO3 refusing or double-applying effects.
- Blocks: Using RO1 active skills from F1–F12.
- **Claude handoff boundary:** Packet discovery for rAthena skill cast/ground/effect packets and bypassing RO3 client/server cast-validation mismatches (including client hooks if RO3 refuses to cast a skill whose RO3 config target/range differs from RO1).

## Test Coverage Gaps

**Zero Automated Tests for `src/Ro3Emu.Server/Rathena/*`:**
- What's not tested: `RoConnection` framing (fixed/variable/unknown lengths, partial TCP reads, EOF handling), `Pkt` encoding (`PosDir`, `WritePos`, `EncryptPin`, `Str`), `RathenaLink` coordinate conversion (`ToRo3`/`ToRathena`, offsets, uncalibrated maps like Izlude, many-to-one map collisions), `RathenaPlayer` handshake & `ReadLoopAsync` packet dispatch, and `HybridSync` warp routing.
- Files: `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`, `src/Ro3Emu.Server/Rathena/RathenaLink.cs`, `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`, `src/Ro3Emu.Server/Rathena/HybridSync.cs`
- Risk: Packet framing bugs, stream desyncs, EOF busy-loops, and coordinate bugs go undetected until live gameplay testing.
- Priority: High (build a fake loopback TCP rAthena server fixture in `tests/Ro3Emu.Tests` using synthetic data so all hybrid packet & sync logic runs in `dotnet test` without requiring live rAthena or Unity).

**Potential Regressions in Upstream Tests from Unconditional Hybrid Edits:**
- What's not tested: Whether commit `54c7e9d` (`MaxStat = 99`, `FunctionService.HybridAlwaysOpen`, `RathenaPlayer.ConnectAsync` > 80 lines, new `CA1848` log calls) currently breaks `CodeShapeTests`, `AnalyzerBaseline`, `CharacterService` stat tests, or `FunctionService` gating tests.
- Files: `src/Ro3Emu.Server/Game/Character/CharacterService.cs`, `src/Ro3Emu.Server/Game/Character/FunctionService.cs`, `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`, `tests/Ro3Emu.Tests/CodeShapeTests.cs`
- Risk: Silent CI red builds or broken ratchets accumulating before Phase 1 starts.
- Priority: High (run `dotnet test tests/Ro3Emu.Tests -c Release --filter "Category!=Slow"` and `dotnet run --project tools/AnalyzerBaseline -c Release` as an early baseline check).

**Zero Automated Verification of `src/Ro3Emu.ClientHooks`:**
- What's not tested: `Ro1Layout.cs`, `ChatCooldown.cs`, `LuaPatches.cs`, `UiTweaks.cs` have no compile check in CI (`Ro3Emu.NoClient.slnf`) and no automated tests.
- Files: `src/Ro3Emu.ClientHooks/Ro1Layout.cs`, `src/Ro3Emu.ClientHooks/ChatCooldown.cs`, `src/Ro3Emu.ClientHooks/LuaPatches.cs`
- Risk: Regressions in HUD layout, F1–F12 key injection, or xLua wrapping are only caught manually in-game via `Player.log`.
- Priority: Medium (manual verification via `jogar_hibrido.bat` and `!client find` GM diagnostics remains required).

---

*Concerns audit: 2026-12-13*
