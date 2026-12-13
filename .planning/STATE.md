---
gsd_state_version: 1.0
milestone: v1.0
milestone_name: RO1 Gameplay Hybrid (prt_fild08 & Core Loop)
status: ready_to_plan
stopped_at: Brownfield onboarding complete; ready for Phase 1 discussion/planning
last_updated: "2026-12-13T17:35:00-03:00"
progress:
  total_phases: 6
  completed_phases: 0
  total_plans: 0
  completed_plans: 0
---

# Project State

## Project Reference

See: `.planning/PROJECT.md` (updated 2026-12-13)

**Core value:** Authentic RO1 pre-renewal gameplay driven by rAthena, rendered live in RO3's 3D client.
**Current focus:** Phase 1 — Monsters & NPCs in 3D (+ Bridge Hardening)
**AI work split:** `docs/hybrid/DIVISAO-IA.md` (Gemini default, Claude specialist via `.planning/handoffs/`)

## Current Position

Phase: 1 of 6 (Monsters & NPCs in 3D + Bridge Hardening)
Plan: Not yet planned
Status: Onboarded — codebase mapped, PROJECT/REQUIREMENTS/ROADMAP initialized
Last activity: 2026-12-13 — Completed brownfield codebase map (7 docs) and initialized `.planning/`

Progress: [░░░░░░░░░░] 0%

## Key Findings From Onboarding (Must Inform Phase 1)

1. **Critical bugs in existing `Rathena/*` bridge** (`.planning/codebase/CONCERNS.md`):
   - `RoConnection.FillAsync` conflates EOF with timeout → 100% CPU infinite busy-loop on rAthena disconnect.
   - Unknown packet IDs (`len == 0`) drain buffer after 300 ms → TCP stream desync; variable packets lack `len >= 4` check.
   - `0x09FF`/`0x09FE`/`0x09FD` unit name parsing uses broken `d.Length - 24` offset; `0x0086` (`ZC_NOTIFY_MOVE`) is not yet handled.
   - Cross-thread races between `RathenaPlayer.ReadLoopAsync` and `GameLoop` (`_lastWalk`, `Character`, off-loop `PostOwned`, `AccountGone` invoked under `SessionRegistry._sync`).
   - Process-wide mutable statics (`SessionRegistry.AccountGone`, `RoConnection.Generated`) violate multi-host test isolation.
2. **RO3 UID namespace constraint**: Client stores unit UIDs in IEEE-754 `double` (`< 2^53`), and bits `1L << 40` through `1L << 52` are all already claimed by upstream RO3 systems — Phase 1 must choose a verified disjoint sub-range.
3. **Code-shape & baseline checks**: `RathenaPlayer.ConnectAsync` is 110 lines (> 80-line ratchet) and `RoleSessionService` is at 19/20 constructor deps. Run `dotnet test tests/Ro3Emu.Tests -c Release --filter "Category!=Slow"` early to verify current baseline health.
4. **Pending handoffs**: None yet in `.planning/handoffs/`.

## Accumulated Decisions

- Keep the 6-phase roadmap aligned 1:1 with `docs/hybrid/BRIEF.md`, incorporating bridge hardening and test harness as Phase 1 prerequisites (`BRDG-01`..`BRDG-04`).
- Follow `docs/hybrid/DIVISAO-IA.md` strictly: mark every `PLAN.md` with `**Executor:** gemini` or `**Executor:** claude`; stop and write a handoff file when reaching a `claude` plan.

## Next Action

Run `/gsd-discuss-phase 1` (or `/gsd-plan-phase 1`) with Gemini to align Phase 1 design decisions (UID sub-range, RO1→RO3 model mapping scope, native NPC/portal handling, test baseline check) and split Phase 1 plans cleanly between Gemini and Claude.
