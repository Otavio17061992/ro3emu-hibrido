---
gsd_state_version: 1.0
milestone: v1.0
milestone_name: RO1 Gameplay Hybrid (prt_fild08 & Core Loop)
status: awaiting_claude_handoff
stopped_at: Plan 01-02 complete; handoff pending for Claude (Plans 01-01 and 01-03)
last_updated: "2026-12-13T18:18:00-03:00"
progress:
  total_phases: 6
  completed_phases: 0
  total_plans: 5
  completed_plans: 1
---

# Project State

## Project Reference

See: `.planning/PROJECT.md` (updated 2026-12-13)

**Core value:** Authentic RO1 pre-renewal gameplay driven by rAthena, rendered live in RO3's 3D client.
**Current focus:** Phase 1 — Monsters & NPCs in 3D (+ Bridge Hardening)
**AI work split:** `docs/hybrid/DIVISAO-IA.md` (Gemini default, Claude specialist via `.planning/handoffs/`)

## Current Position

Phase: 1 of 6 (Monsters & NPCs in 3D + Bridge Hardening)
Plans: 1 of 5 completed (`01-02` done)
Status: Awaiting Claude execution of Plans `01-01` and `01-03`
Last activity: 2026-12-13 — Completed Plan `01-02` (`HybridModelMap.cs` + `HybridModelMapTests.cs`)

Progress: [██░░░░░░░░] 20%

## Phase 1 Execution Order (Gemini ↔ Claude Split)

| Plan | Wave | Executor | Scope | Status |
|------|------|----------|-------|--------|
| `01-02-PLAN.md` | 1 | **gemini** | RO1→RO3 monster/NPC model map (`HybridModelMap.cs` + tests) | **Done** (`UNIT-04`) |
| `01-01-PLAN.md` | 1 | **claude** | `RoConnection` EOF/framing + `PACKETVER 20200401` unit parsing + `RathenaEvents` + split `ConnectAsync` | Pending (handoff) |
| `01-03-PLAN.md` | 2 | **claude** | `GameLoop` `IGameTicker` sync, `HybridUid`, per-session `HybridWorldMirror` (`31037`/`31081`/`31014`/`Resync`), remove static `AccountGone` | Pending (handoff) |
| `01-04-PLAN.md` | 3 | **gemini** | Native RO3 monster/MVP/NPC suppression, travel blocks, `HybridPoint` nav-null fallback, `FunctionService.HybridMode`, split `SdkEndpoints.Map` | Waiting on `01-03` |
| `01-05-PLAN.md` | 4 | **gemini** | Loopback `FakeRathenaServer` + full `RathenaProtocolTests` & `HybridBridgeTests` + full `CodeShapeTests`/`AnalyzerBaseline` check | Waiting on `01-04` |

## Pending Handoffs

- `.planning/handoffs/2026-12-13-phase1-protocol-and-mirror.md` (`Status: pendente`) — Claude executes Plans `01-01` and `01-03`.

## Next Action

User opens Claude Code and executes `.planning/handoffs/2026-12-13-phase1-protocol-and-mirror.md`. Once Claude finishes and marks `Status: feito`, Gemini resumes with Plans `01-04` and `01-05`.
