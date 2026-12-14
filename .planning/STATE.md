---
gsd_state_version: 1.0
milestone: v1.0
milestone_name: RO1 Gameplay Hybrid (prt_fild08 & Core Loop)
status: awaiting_claude_handoff
stopped_at: Phase 2 planned and verified (3 plans: 02-01 & 02-02 Claude, 02-03 Gemini); handoff ready for Claude
last_updated: "2026-12-13T22:10:00-03:00"
progress:
  total_phases: 6
  completed_phases: 1
  total_plans: 8
  completed_plans: 5
---

# Project State

## Project Reference

See: `.planning/PROJECT.md` (updated 2026-12-13)

**Core value:** Authentic RO1 pre-renewal gameplay driven by rAthena, rendered live in RO3's 3D client.
**Current focus:** Phase 2 — RO1 Combat (`COMB-01`, `COMB-02`, `COMB-03`)
**AI work split:** `docs/hybrid/DIVISAO-IA.md` (Gemini default, Claude specialist via `.planning/handoffs/`)

## Current Position

Phase: 2 of 6 (RO1 Combat)
Plans: 3 created (`02-01`..`02-03`), 0 completed
Status: Planned & verified (PASS) — awaiting Claude execution of `02-01` and `02-02`
Last activity: 2026-12-13 — Claude fixed Prontera south portal & F1 Hide-HUD (`5bc40d4`, `186c173`); Gemini researched, planned, and verified Phase 2

Progress: [██░░░░░░░░] 17% (1 of 6 phases complete)

## Phase 2 Execution Order (Gemini ↔ Claude Split)

| Plan | Wave | Executor | Scope | Status |
|------|------|----------|-------|--------|
| `02-01-PLAN.md` | 1 | **claude** | rAthena `PACKETVER 20200401` combat packets (`0x0437`/`0x08C8`/`0x0977`/`0x00B0`/`0x00B2`/`0x00B3`/`0x0148`/`0x0139`/`0x013A`), `RathenaEvents` combat constants/records, `Attack()`/`Respawn()` + `AttackHoldMs` on `TimeProvider` | Pending (handoff) |
| `02-02-PLAN.md` | 2 | **claude** | `IHybridCombat` + `HybridCombat.cs`, `HybridWorldMirror` HP/death/corpse sync, `HybridSync` tick dispatch & same-tick revive+warp `PendingReviveClear`, thin `CombatService.Hybrid` / `WorldCoreService.Revive` / `CharacterStatsService` hooks | Pending (handoff) |
| `02-03-PLAN.md` | 3 | **gemini** | `FakeRathenaServer` combat extensions + `RathenaProtocolTests` + `HybridCombatTests` + full `Category!=Slow` & `CodeShapeTests` verification | Waiting on `02-02` |

## Pending Handoffs

- `.planning/handoffs/2026-12-13-phase2-ro1-combat.md` (`Status: pendente`) — Claude executes Plans `02-01` and `02-02`.

## Next Action

User opens Claude Code and executes `.planning/handoffs/2026-12-13-phase2-ro1-combat.md`. Once Claude finishes and marks `Status: feito`, Gemini executes Plan `02-03` to add automated loopback combat tests and close Phase 2.
