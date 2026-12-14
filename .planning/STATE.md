---
gsd_state_version: 1.0
milestone: v1.0
milestone_name: RO1 Gameplay Hybrid (prt_fild08 & Core Loop)
status: awaiting_claude_handoff
stopped_at: Phase 3 planned and verified (0 blockers; 03-01 & 03-02 Claude, 03-03 Gemini); handoff ready for Claude
last_updated: "2026-12-14T01:05:00-03:00"
progress:
  total_phases: 6
  completed_phases: 2
  total_plans: 11
  completed_plans: 8
---

# Project State

## Project Reference

See: `.planning/PROJECT.md` (updated 2026-12-13)

**Core value:** Authentic RO1 pre-renewal gameplay driven by rAthena, rendered live in RO3's 3D client.
**Current focus:** Phase 3 — RO1 Progression (`PROG-01`, `PROG-02`)
**AI work split:** `docs/hybrid/DIVISAO-IA.md` (Gemini default, Claude specialist via `.planning/handoffs/`)

## Current Position

Phase: 3 of 6 (RO1 Progression)
Plans: 3 created (`03-01`..`03-03`), 0 completed
Status: Planned & verified (0 blockers) — awaiting Claude execution of `03-01` and `03-02`
Last activity: 2026-12-14 — Closed Phase 2 (`fa2461f`), researched & planned Phase 3 (`03-RESEARCH.md`, `03-01`..`03-03`)

Progress: [███░░░░░░░] 33% (2 of 6 phases complete)

## Phase 3 Execution Order (Gemini ↔ Claude Split)

| Plan | Wave | Executor | Scope | Status |
|------|------|----------|-------|--------|
| `03-01-PLAN.md` | 1 | **claude** | rAthena `PACKETVER 20200401` progression packets (`0x00BD`/`0x00B0`/`0x00B1`/`0x0ACB`/`0x00BE`/`0x00BB`/`0x00BC`/`0x0141`/`0x019B` + `JobLevel` from `0x099D`), `CA1707`-clean `Sp*` constants, 6 events, `RaiseStat`, 7 pure parsers | Pending (handoff) |
| `03-02-PLAN.md` | 2 | **claude** | `Ro1StatRules`, `IHybridProgression`, `HybridProgression`, `HybridSync` (12 deps, gated on `link.Enabled`), thin `CharacterService.Hybrid` & `CharacterStatsService.Sheet` hooks preserving Phase 2 `HybridCombat.GetVitals`, `5066`/`5067`/`31008`/`31322`/`31500`/`31501`/`31504` | Pending (handoff) |
| `03-03-PLAN.md` | 3 | **gemini** | `FakeRathenaServer` progression extensions + `RathenaProtocolTests` + `HybridProgressionTests` + full `Category!=Slow` & `CodeShapeTests` verification | Waiting on `03-02` |

## Pending Handoffs

- `.planning/handoffs/2026-12-14-phase3-ro1-progression.md` (`Status: pendente`) — Claude executes Plans `03-01` and `03-02`.

## Next Action

User opens Claude Code and executes `.planning/handoffs/2026-12-14-phase3-ro1-progression.md`. Once Claude finishes and marks `Status: feito`, Gemini executes Plan `03-03` to add automated loopback progression tests and close Phase 3.
