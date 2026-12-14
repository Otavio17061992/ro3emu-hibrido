---
gsd_state_version: 1.0
milestone: v1.0
milestone_name: RO1 Gameplay Hybrid (prt_fild08 & Core Loop)
status: executing
stopped_at: Claude executed 02-01 (25001c6) and 02-02 (95e5389); 02-03 (Gemini) next
last_updated: "2026-12-13T22:10:00-03:00"
progress:
  total_phases: 6
  completed_phases: 1
  total_plans: 8
  completed_plans: 7
---

# Project State

## Project Reference

See: `.planning/PROJECT.md` (updated 2026-12-13)

**Core value:** Authentic RO1 pre-renewal gameplay driven by rAthena, rendered live in RO3's 3D client.
**Current focus:** Phase 2 — RO1 Combat (`COMB-01`, `COMB-02`, `COMB-03`)
**AI work split:** `docs/hybrid/DIVISAO-IA.md` (Gemini default, Claude specialist via `.planning/handoffs/`)

## Current Position

Phase: 2 of 6 (RO1 Combat)
Plans: 3 created (`02-01`..`02-03`), 2 completed (2/3)
Status: `02-01` and `02-02` done by Claude — awaiting Gemini's `02-03` (combat tests)
Last activity: 2026-12-13 — Claude executed `02-01` (`25001c6`) and `02-02` (`95e5389`); see `02-01-SUMMARY.md` / `02-02-SUMMARY.md`

Progress: [██░░░░░░░░] 17% (1 of 6 phases complete)

## Phase 2 Execution Order (Gemini ↔ Claude Split)

| Plan | Wave | Executor | Scope | Status |
|------|------|----------|-------|--------|
| `02-01-PLAN.md` | 1 | **claude** | rAthena `PACKETVER 20200401` combat packets (`0x0437`/`0x08C8`/`0x0977`/`0x00B0`/`0x00B2`/`0x00B3`/`0x0148`/`0x0139`/`0x013A`), `RathenaEvents` combat constants/records, `Attack()`/`Respawn()` + `AttackHoldMs` on `TimeProvider` | Done (`25001c6`) |
| `02-02-PLAN.md` | 2 | **claude** | `IHybridCombat` + `HybridCombat.cs`, `HybridWorldMirror` HP/death/corpse sync, `HybridSync` tick dispatch & same-tick revive+warp `PendingReviveClear`, thin `CombatService.Hybrid` / `WorldCoreService.Revive` / `CharacterStatsService` hooks | Done (`95e5389`) |
| `02-03-PLAN.md` | 3 | **gemini** | `FakeRathenaServer` combat extensions + `RathenaProtocolTests` + `HybridCombatTests` + full `Category!=Slow` & `CodeShapeTests` verification | Next |

## Pending Handoffs

- None for Claude: `.planning/handoffs/2026-12-13-phase2-ro1-combat.md` is `Status: feito`.

## Next Action

Gemini executes Plan `02-03` (automated loopback combat tests, notes in `02-02-SUMMARY.md`) and closes Phase 2; then a live check in `prt_fild08` (attack a Poring, die, respawn).
