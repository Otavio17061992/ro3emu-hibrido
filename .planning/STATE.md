---
gsd_state_version: 1.0
milestone: v1.0
milestone_name: RO1 Gameplay Hybrid (prt_fild08 & Core Loop)
status: in_progress
stopped_at: Phase 6 Wave 1 (06-01) committed (7b3690a) + TCP NoDelay fix (87e3f24); handed off Waves 2-4 (06-02..06-04) to Claude
last_updated: "2026-12-20T02:30:00-03:00"
progress:
  total_phases: 7
  completed_phases: 5
  total_plans: 25
  completed_plans: 21
---

# Project State

## Project Reference

See: `.planning/PROJECT.md` (updated 2026-12-13)

**Core value:** Authentic RO1 pre-renewal gameplay driven by rAthena, rendered live in RO3's 3D client.
**Current focus:** Phase 6 — RO1 Skills (`SKIL-01`, `SKIL-02`)
**AI work split:** `docs/hybrid/DIVISAO-IA.md` (Gemini default, Claude specialist via `.planning/handoffs/`)

## Current Position

Phase: 6 of 7 (RO1 Skills) — In Progress (1/5 plans complete; Waves 2–4 handed off to Claude)
Plans: 25 total across Phases 1–6 (21/25 executed)
Status: Waiting on Claude handoff `.planning/handoffs/2026-12-20-phase6-ro1-skills.md` (`06-02`..`06-04`)
Last activity: 2026-12-20 — Gemini enabled `TcpClient.NoDelay = true` (`87e3f24`), completed & verified `06-01-PLAN.md` (`7b3690a`, 212/212 targeted tests, 0 warnings), and created Claude handoff `.planning/handoffs/2026-12-20-phase6-ro1-skills.md`

Progress: [████████░░] 84% (5 of 7 phases complete; 21/25 plans complete)

## Phase 6 Execution Order (Gemini ↔ Claude Split)

| Plan | Wave | Executor | Scope | Status |
|------|------|----------|-------|--------|
| `06-01-PLAN.md` | 1 | **gemini** | Shared linked `HybridSkillProtocol.cs` (`77023`/`77024`, top-level sealed DTOs, Unity `NoStdLib`-safe), `HybridSkillMap.cs` (147 RO1 skills, `0x09CA` ground NPCs `1200001..1200020`, collision-free 6-slot fallback pools, `skill_map.json`), `HybridUid` kind-2 skill-unit helpers (`2L << 32`), `IHybridSkills`, and unit tests | **Done (`7b3690a`)** |
| `06-02-PLAN.md` | 2 | **claude** | Verify `A1`–`A4` in `C:\Ragnarok\2_Server\src\map\`; `RoPacketTable.ManualSkills`, 18 S→C skill opcodes / 16 event types, `RathenaPlayer.Skills.cs` senders & `TryParse*` parsers, `SkillService.Hybrid` (guarding `31151`–`31160` incl. `31157`), `HybridTickBatch` (`31120`/`31119`/`31103`), and `SkillCastingService` bullet seams | Handoff pending |
| `06-03-PLAN.md` | 3 | **claude** | `HybridCombat` active-skill seams & `HybridLooks` `A4` self-buffs + symmetric `TryClaimGlow`, `HybridSkills` (`5025` bijective `WhellSkills[1..6]`, `skill_bars.json`, `77024`/`77023`, `31102`/`31124`, full `0x0B1A`..`0x011C` visuals & `0x09CA`/`0x0120` ground units), `HybridBridges` (7 deps), `HybridSync` (11 deps), `CoreComposition` | Handoff pending |
| `06-04-PLAN.md` | 4 | **claude** | Verify `A5`–`A8` live; `Ro3Emu.ClientHooks` (`ServerImAdapter` `77023`/`77024`, `HybridSkillGuard` + `LuaPatches` pre-check & `Alt+S` guard, `Ro1SkillUi` reusing `Ro1NpcUi.Host` raycast blocker, `prebuilt/client` rebuild) + live Prontera/`prt_fild08` verification | Handoff pending |
| `06-05-PLAN.md` | 5 | **gemini** | `FakeRathenaServer` Phase 6 fixtures, `RathenaProtocolTests`, `HybridSkillsTests` loopback suite (with synthetic `SkillConfig`/`BuffConfig`/`Lua_Config_EffectData`), `AnalyzerBaseline` & full CI verification, and Phase 6 closure | Pending |

## Pending Handoffs

- `.planning/handoffs/2026-12-20-phase6-ro1-skills.md` (`Status: pendente`, Gemini → Claude for Phase 6 Waves 2–4: `06-02`, `06-03`, `06-04`).
- `.planning/handoffs/2026-12-15-ro1-bag-drag-discard.md` (`Status: pendente`, Claude → Gemini planning note folded into Phase 7 `07-CONTEXT.md`).

## Next Action

Claude executes `.planning/handoffs/2026-12-20-phase6-ro1-skills.md` (`06-02`, `06-03`, `06-04`), then hands back to Gemini for `06-05-PLAN.md` (loopback tests & Phase 6 closure).
