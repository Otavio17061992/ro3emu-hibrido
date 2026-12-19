---
gsd_state_version: 1.0
milestone: v1.0
milestone_name: RO1 Gameplay Hybrid (prt_fild08 & Core Loop)
status: in_progress
stopped_at: Phase 5 complete (05-05 Gemini loopback tests & CI closure); ready for live Prontera NPC test and Phase 6 or Phase 7 planning
last_updated: "2026-12-19T01:40:00-03:00"
progress:
  total_phases: 7
  completed_phases: 5
  total_plans: 20
  completed_plans: 20
---

# Project State

## Project Reference

See: `.planning/PROJECT.md` (updated 2026-12-13)

**Core value:** Authentic RO1 pre-renewal gameplay driven by rAthena, rendered live in RO3's 3D client.
**Current focus:** Phase 5 complete (`NPC-01`, `NPC-02`, `NPC-03`) — ready for live Prontera NPC playtest and planning Phase 6 (RO1 Skills) or Phase 7 (RO1 Equipment Window Alt+E)
**AI work split:** `docs/hybrid/DIVISAO-IA.md` (Gemini default, Claude specialist via `.planning/handoffs/`)

## Current Position

Phase: 5 of 7 complete — Phase 6 (RO1 Skills) and Phase 7 (RO1 Equipment Window Alt+E) ready for planning
Plans: 20 of 20 executed across Phases 1–5
Status: Phase 5 closed (`05-01`..`05-05` verified, 2,018/2,018 `Category!=Slow` tests green)
Last activity: 2026-12-19 — Gemini executed `05-05` (`FakeRathenaServer` Phase 5 fixtures, `RathenaProtocolTests`, `HybridNpcTests` loopback suite: 227/227 targeted, 2,018/2,018 `Category!=Slow`, 0 warnings, format clean) and closed Phase 5

Progress: [███████░░░] 71% (5 of 7 phases complete; 20/20 plans complete)

## Completed Phases

| Phase | Plans | Requirements | Completed |
|-------|-------|--------------|-----------|
| 1. Monsters & NPCs in 3D (+ Bridge Hardening) | 5/5 | `BRDG-01`..`BRDG-04`, `UNIT-01`..`UNIT-04` | 2026-12-13 |
| 2. RO1 Combat | 3/3 | `COMB-01`..`COMB-03` | 2026-12-14 |
| 3. RO1 Progression | 3/3 | `PROG-01`, `PROG-02` | 2026-12-14 |
| 4. RO1 Items & Drops | 4/4 | `ITEM-01`..`ITEM-03` | 2026-12-14 |
| 5. RO1 NPCs & Dialogues | 5/5 | `NPC-01`..`NPC-03` | 2026-12-19 |

## Pending Handoffs

- `.planning/handoffs/2026-12-15-ro1-bag-drag-discard.md` (`Status: pendente`, Claude → Gemini planning note folded into Phase 7 `07-CONTEXT.md`).
- `.planning/handoffs/2026-12-15-phase5-ro1-npcs-dialogues.md` (`Status: feito (código)` — live Prontera smoke test A6/A7/A8 with user).

## Next Action

1. Live playtest in Prontera with the latest Phase 5 build (Kafra save/teleport/storage, Healer, Tool Dealer buy & sell) to confirm A6/A7/A8 in the RO3 client.
2. Choose next phase to plan with Gemini: **Phase 6: RO1 Skills** (`SKIL-01`, `SKIL-02`) or **Phase 7: RO1 Equipment Window (Alt+E)** (`EQW-01`..`EQW-05` from `07-CONTEXT.md`).
