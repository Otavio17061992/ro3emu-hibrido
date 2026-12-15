---
gsd_state_version: 1.0
milestone: v1.0
milestone_name: RO1 Gameplay Hybrid (prt_fild08 & Core Loop)
status: in_progress
stopped_at: Phase 4 complete (04-04 Gemini tests & closure); ready for live prt_fild08 check (A5/A6) and Phase 5 planning
last_updated: "2026-12-14T22:55:00-03:00"
progress:
  total_phases: 6
  completed_phases: 4
  total_plans: 15
  completed_plans: 15
---

# Project State

## Project Reference

See: `.planning/PROJECT.md` (updated 2026-12-13)

**Core value:** Authentic RO1 pre-renewal gameplay driven by rAthena, rendered live in RO3's 3D client.
**Current focus:** Phase 4 complete (`ITEM-01`, `ITEM-02`, `ITEM-03`) — `prt_fild08` core hunting loop ready; Phase 5 (RO1 NPCs & Dialogues) next
**AI work split:** `docs/hybrid/DIVISAO-IA.md` (Gemini default, Claude specialist via `.planning/handoffs/`)

## Current Position

Phase: 4 of 6 complete — Phase 5 (RO1 NPCs & Dialogues) ready for research & planning
Plans: 15 of 15 executed across Phases 1–4
Status: Phase 4 closed (`04-01`..`04-04` verified)
Last activity: 2026-12-14 — Gemini executed `04-04` (FakeRathenaServer Phase 4 extensions, RathenaProtocolTests, HybridInventoryTests loopback suite: 182/182 targeted, 1970/1970 Category!=Slow, format clean) and closed Phase 4

Progress: [███████░░░] 67% (4 of 6 phases complete; 15/15 plans complete)

## Completed Phases

| Phase | Plans | Requirements | Completed |
|-------|-------|--------------|-----------|
| 1. Monsters & NPCs in 3D (+ Bridge Hardening) | 5/5 | `BRDG-01`..`BRDG-04`, `UNIT-01`..`UNIT-04` | 2026-12-13 |
| 2. RO1 Combat | 3/3 | `COMB-01`..`COMB-03` | 2026-12-14 |
| 3. RO1 Progression | 3/3 | `PROG-01`, `PROG-02` | 2026-12-14 |
| 4. RO1 Items & Drops | 4/4 | `ITEM-01`..`ITEM-03` | 2026-12-14 |

## Pending Handoffs

- None. (`.planning/handoffs/2026-12-14-phase4-ro1-items-drops.md` is `Status: feito`.)

## Next Action

1. Optional live playtest in `prt_fild08` (restarting `Ro3Emu.Server.exe` with the latest Phase 4 build) to confirm A5 (`400024` pickup box click → `32700`/`31029` → `0x0362`) and A6 (bag & shortcut-bar potion use with `ItemCd = 0`).
2. Start **Phase 5: RO1 NPCs & Dialogues** (`NPC-01`, `NPC-02`, `NPC-03`) research & planning with Gemini.
