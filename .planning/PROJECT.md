# RO3Emu Hybrid (RO1 Pre-Renewal Gameplay + RO3 3D Client)

## What This Is

A personal, single-player, local-network hybrid Ragnarok server that pairs **rAthena pre-renewal** (`PACKETVER 20200401`, no obfuscation) as the authoritative gameplay engine with the **Ragnarok Online 3 Unity client** as the 3D visual renderer, bridged through this `.NET 10` fork of RO3Emu. rAthena owns all game rules and world truth; RO3Emu translates rAthena state into RO3 protobuf/AOI packets and adapts the client HUD via runtime hooks (`src/Ro3Emu.ClientHooks`).

## Core Value

Play authentic RO1 pre-renewal mechanics (movement, spawns, combat formulas, progression, drops, NPCs, skills) rendered live in RO3's 3D world without maintaining a duplicate game simulation.

## Near-Term Milestone Goal

**Hunt in `prt_fild08` with authentic RO1 rules**: walk around, see rAthena's monsters in 3D, attack with RO1 damage/HP/death, gain RO1 EXP and drops, and use RO1 potions.

## Context

- **Codebase state:** Brownfield fork of RO3Emu 1.0.39 (`f5924fe`) with initial hybrid bridge (`54c7e9d`), brief (`3273025`), and Gemini/Claude GSD workflow (`46dc1bc`). Full codebase map lives in `.planning/codebase/`.
- **Source of truth:** `docs/hybrid/BRIEF.md` (vision, architecture, roadmap), `docs/hybrid/DIVISAO-IA.md` (AI work split), and `AGENTS.md` (repository engineering rules).
- **External runtime dependencies:**
  - rAthena pre-renewal server at `C:\Ragnarok\2_Server` (Login port `6900`, `PACKETVER 20200401`). Test accounts: `ponte` (`PonteRO3`), `admin` (`PancadaSan`, Assassin Cross).
  - RO3 Unity client at `C:\Games\Ragnarok3` (launched via `C:\Ragnarok3\jogar_hibrido.bat`).
  - Hybrid server runtime data at `C:\Ragnarok3\ro3emu-hibrido-data` (launched via `C:\Ragnarok3\iniciar_servidor_hibrido.bat`, ports `5380/20000/33100/5381`, contains `<DataDir>/rathena/packet_lengths_20200401.txt` and `map_calibration.json` with 81 calibrated maps).

## Requirements

### Validated

- ✓ **AUTH-01**: Login validated against rAthena (`0x0064` → `0x0AC4`); character spawns in RO3 at rAthena's map and calibrated coordinates (`SdkEndpoints`, `RoleSessionService`, `RathenaLink`, `RathenaPlayer`).
- ✓ **MOVE-01**: 3D walking in RO3 forwards movement to rAthena (`0x035F`), persisting coordinates in rAthena's database.
- ✓ **WARP-01**: Native RO3 portal/Kafra travel suppressed in hybrid mode; RO1 warps (`0x0091`) move the player across maps in both servers (e.g., Prontera South → `prt_fild08`).
- ✓ **HUD-01**: Initial RO1-style client hooks (`Ro1Layout`, `ChatCooldown`, `FunctionService.HybridAlwaysOpen`): draggable 12-slot top hotbar, level-1 access to stats (`Alt+A`), skills (`Alt+S`), and chat (3 s cooldown).

### Active

- [ ] **Phase 1 — Monsters & NPCs in 3D** (plus rAthena bridge framing/threading hardening and automated test harness): mirror rAthena units (`0x09FD`/`0x09FE`/`0x09FF`/`0x0080`/`0x0086`/`0x0088`) into RO3 3D entities, suppress native RO3 monsters/NPCs on hybrid maps, and map RO1 monster/NPC IDs to matching RO3 models.
- [ ] **Phase 2 — RO1 Combat**: forward normal attacks (`0x0437`), display rAthena damage/HP/death (`0x08C8`/`0x0977`/`0x0080`) in 3D, and bridge player death/respawn.
- [ ] **Phase 3 — RO1 Progression**: sync base/job EXP, levels, HP/SP, and RO1 stat allocation (cap 99, RO1 costs) with RO3 UI without native RO3 stat recalculation overwriting rAthena.
- [ ] **Phase 4 — RO1 Items & Drops**: render floor drops, pick up items, sync inventory/weight/zeny, and use RO1 consumables (potions).
- [ ] **Phase 5 — RO1 NPCs & Dialogues**: bridge rAthena NPC interaction (Kafra teleport/storage, Healer, shops) and dynamic server-driven dialog menus into the RO3 client.
- [ ] **Phase 6 — RO1 Skills**: execute active RO1 skills from the top hotbar with rAthena rules, cast feedback, and effects.

### Out of Scope

- Multi-server / public MMO scaling — personal single-player home deployment only (`BRIEF.md`).
- Rewriting RO1 gameplay formulas inside RO3Emu — rAthena remains the sole rule authority.
- Modifying the untouched original RO3Emu installation (`C:\Ragnarok3\RO3Emu-win-x64`) or modifying game client files outside `ClientTools play`.

## Key Decisions

| Decision | Rationale | Outcome |
|----------|-----------|---------|
| rAthena is gameplay source of truth; RO3Emu is visual translator | Avoids reimplementing RO1 pre-renewal mechanics; cite RO1 packet IDs/fields in hybrid code instead of RO3 client files | Active |
| Two-AI GSD split (Gemini default, Claude specialist) | Cost-effective planning/scaffolding/tables/tests on Gemini; packet discovery, Unity/xLua hooks, GameLoop/Rathena concurrency, and live debugging on Claude via `.planning/handoffs/` | Active |
| Strict `GameLoop` confinement & no mutable `static` state | Preserves RO3Emu testability and avoids cross-thread races (`AGENTS.md`); existing `SessionRegistry.AccountGone` and `RoConnection.Generated` statics must be cleaned up | Pending cleanup (Phase 1) |
| Build verification safety on Windows | Never kill user-launched server/game/rAthena processes; build to `-o <dir>` or ask user to close server if Release exe is locked | Active |

## Constraints

- **Build & Quality (`AGENTS.md`):** Warnings fail the build (`dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release`), no `#pragma warning disable`/`NoWarn`/suppression `!`, `dotnet test tests/Ro3Emu.Tests -c Release --filter "Category!=Slow"`, `dotnet format whitespace --folder`, downward-only `CodeShapeTests` & `.editorconfig` analyzer ratchets.
- **Git (`DIVISAO-IA.md` & `AGENTS.md`):** Short imperative English commit messages, **no tool attribution trailers** (`Co-Authored-By`, etc.). Commit at the end of each plan. One AI edits at a time.
- **Executor marking (`DIVISAO-IA.md`):** Every `PLAN.md` must declare `**Executor:** gemini` or `**Executor:** claude` with a one-sentence reason directly under the title.
- **Client Hooks:** `src/Ro3Emu.ClientHooks` requires `-p:ClientManaged=C:/Games/Ragnarok3/ro3_Data/Managed` and is Claude specialist territory.

---
*Last updated: 2026-12-13 after initial brownfield onboarding*
