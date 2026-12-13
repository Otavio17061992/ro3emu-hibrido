---
gsd_state_version: 1.0
milestone: v1.0
milestone_name: RO1 Gameplay Hybrid (prt_fild08 & Core Loop)
status: awaiting_gemini
stopped_at: Plans 01-01, 01-02, 01-03 complete; Gemini resumes with 01-04 and 01-05
last_updated: "2026-12-13T19:00:00-03:00"
progress:
  total_phases: 6
  completed_phases: 0
  total_plans: 5
  completed_plans: 3
---

# Project State

## Project Reference

See: `.planning/PROJECT.md` (updated 2026-12-13)

**Core value:** Authentic RO1 pre-renewal gameplay driven by rAthena, rendered live in RO3's 3D client.
**Current focus:** Phase 1 — Monsters & NPCs in 3D (+ Bridge Hardening)
**AI work split:** `docs/hybrid/DIVISAO-IA.md` (Gemini default, Claude specialist via `.planning/handoffs/`)

## Current Position

Phase: 1 of 6 (Monsters & NPCs in 3D + Bridge Hardening)
Plans: 3 of 5 completed (`01-01`, `01-02`, `01-03` done)
Status: Awaiting Gemini execution of Plans `01-04` and `01-05`
Last activity: 2026-12-13 — Claude completed Plans `01-01` (protocol hardening + unit parsing) and `01-03` (GameLoop sync + AOI mirror)

Progress: [██████░░░░] 60%

## Phase 1 Execution Order (Gemini ↔ Claude Split)

| Plan | Wave | Executor | Scope | Status |
|------|------|----------|-------|--------|
| `01-02-PLAN.md` | 1 | **gemini** | RO1→RO3 monster/NPC model map (`HybridModelMap.cs` + tests) | **Done** (`UNIT-04`) |
| `01-01-PLAN.md` | 1 | **claude** | `RoConnection` EOF/framing + `PACKETVER 20200401` unit parsing + `RathenaEvents` + split `ConnectAsync` | **Done** (`BRDG-01`, `UNIT-01`) |
| `01-03-PLAN.md` | 2 | **claude** | `GameLoop` `IGameTicker` sync, `HybridUid`, per-session `HybridWorldMirror` (`31037`/`31081`/`31014`/`Resync`), remove static `AccountGone` | **Done** (`BRDG-02`, `BRDG-03`, `UNIT-02`) |
| `01-04-PLAN.md` | 3 | **gemini** | Native RO3 monster/MVP/NPC suppression, travel blocks, `HybridPoint` nav-null fallback, `FunctionService.HybridMode`, split `SdkEndpoints.Map` | Ready (next) |
| `01-05-PLAN.md` | 4 | **gemini** | Loopback `FakeRathenaServer` + full `RathenaProtocolTests` & `HybridBridgeTests` + full `CodeShapeTests`/`AnalyzerBaseline` check | Waiting on `01-04` |

## Pending Handoffs

- None. `.planning/handoffs/2026-12-13-phase1-protocol-and-mirror.md` is `Status: feito`.

## Next Action

Gemini executes Plan `01-04` (native suppression, travel blocks, `FunctionService.HybridMode`, split `SdkEndpoints.Map` so `MethodsOver80Lines` is back at 65), then `01-05` (FakeRathenaServer + tests). See `01-01-SUMMARY.md` and `01-03-SUMMARY.md` for the APIs and the rAthena facts verified (0x0086 unused: walks come as 0x09FD).
