---
gsd_state_version: 1.0
milestone: v1.0
milestone_name: RO1 Gameplay Hybrid (prt_fild08 & Core Loop)
status: in_progress
stopped_at: Phase 6 planned and verified (06-01..06-05, 0 blockers/0 warnings); ready to execute 06-01 (Gemini)
last_updated: "2026-12-20T01:30:00-03:00"
progress:
  total_phases: 7
  completed_phases: 5
  total_plans: 25
  completed_plans: 20
---

# Project State

## Project Reference

See: `.planning/PROJECT.md` (updated 2026-12-13)

**Core value:** Authentic RO1 pre-renewal gameplay driven by rAthena, rendered live in RO3's 3D client.
**Current focus:** Phase 6 — RO1 Skills (`SKIL-01`, `SKIL-02`)
**AI work split:** `docs/hybrid/DIVISAO-IA.md` (Gemini default, Claude specialist via `.planning/handoffs/`)

## Current Position

Phase: 6 of 7 (RO1 Skills) — Planned (5 plans verified, 0/5 executed)
Plans: 25 total across Phases 1–6 (20/25 executed)
Status: Ready to execute `06-01-PLAN.md` (Gemini)
Last activity: 2026-12-20 — Gemini researched, planned, and verified Phase 6 (`06-RESEARCH.md`, `06-01-PLAN.md`..`06-05-PLAN.md`, 0 blockers / 0 warnings, 124/124 `SkillConfig.json` mappings verified)

Progress: [████████░░] 80% (5 of 7 phases complete; 20/25 plans complete)

## Phase 6 Execution Order (Gemini ↔ Claude Split)

| Plan | Wave | Executor | Scope | Status |
|------|------|----------|-------|--------|
| `06-01-PLAN.md` | 1 | **gemini** | Shared linked `HybridSkillProtocol.cs` (`77023`/`77024`, top-level sealed DTOs, Unity `NoStdLib`-safe), `HybridSkillMap.cs` (147 RO1 skills, `0x09CA` ground NPCs `1200001..1200020`, collision-free 6-slot fallback pools, `skill_map.json`), `HybridUid` kind-2 skill-unit helpers (`2L << 32`), `IHybridSkills`, and unit tests | Pending |
| `06-02-PLAN.md` | 2 | **claude** | Verify `A1`–`A4` in `C:\Ragnarok\2_Server\src\map\`; `RoPacketTable.ManualSkills`, 18 S→C skill opcodes / 16 event types, `RathenaPlayer.Skills.cs` senders & `TryParse*` parsers, `SkillService.Hybrid` (guarding `31151`–`31160` incl. `31157`), `HybridTickBatch` (`31120`/`31119`/`31103`), and `SkillCastingService` bullet seams | Pending |
| `06-03-PLAN.md` | 3 | **claude** | `HybridCombat` active-skill seams & `HybridLooks` `A4` self-buffs + symmetric `TryClaimGlow`, `HybridSkills` (`5025` bijective `WhellSkills[1..6]`, `skill_bars.json`, `77024`/`77023`, `31102`/`31124`, full `0x0B1A`..`0x011C` visuals & `0x09CA`/`0x0120` ground units), `HybridBridges` (7 deps), `HybridSync` (11 deps), `CoreComposition` | Pending |
| `06-04-PLAN.md` | 4 | **claude** | Verify `A5`–`A8` live; `Ro3Emu.ClientHooks` (`ServerImAdapter` `77023`/`77024`, `HybridSkillGuard` + `LuaPatches` pre-check & `Alt+S` guard, `Ro1SkillUi` reusing `Ro1NpcUi.Host` raycast blocker, `prebuilt/client` rebuild) + live Prontera/`prt_fild08` verification | Pending |
| `06-05-PLAN.md` | 5 | **gemini** | `FakeRathenaServer` Phase 6 fixtures, `RathenaProtocolTests`, `HybridSkillsTests` loopback suite (with synthetic `SkillConfig`/`BuffConfig`/`Lua_Config_EffectData`), `AnalyzerBaseline` & full CI verification, and Phase 6 closure | Pending |

## Pending Handoffs

- `.planning/handoffs/2026-12-15-ro1-bag-drag-discard.md` (`Status: pendente`, Claude → Gemini planning note folded into Phase 7 `07-CONTEXT.md`).
- Phase 6 Claude handoff (`06-02`..`06-04`) will be generated once Gemini commits `06-01`.

## Next Action

Execute `06-01-PLAN.md` (Gemini), commit, then generate `.planning/handoffs/2026-12-20-phase6-ro1-skills.md` for Claude (`06-02`..`06-04`).
