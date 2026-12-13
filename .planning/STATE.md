---
gsd_state_version: 1.0
milestone: v1.0
milestone_name: RO1 Gameplay Hybrid (prt_fild08 & Core Loop)
status: ready_to_execute
stopped_at: Phase 1 planned and verified (5 plans: 3 Gemini, 2 Claude)
last_updated: "2026-12-13T18:05:00-03:00"
progress:
  total_phases: 6
  completed_phases: 0
  total_plans: 5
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
Plans: 5 created (`01-01`..`01-05`), 0 completed
Status: Planned — ready for Wave 1 execution
Last activity: 2026-12-13 — Researched and planned Phase 1 (`01-RESEARCH.md`, `01-01-PLAN.md`..`01-05-PLAN.md`)

Progress: [░░░░░░░░░░] 0%

## Phase 1 Execution Order (Gemini ↔ Claude Split)

| Plan | Wave | Executor | Scope | Status |
|------|------|----------|-------|--------|
| `01-02-PLAN.md` | 1 | **gemini** | RO1→RO3 monster/NPC model map (`HybridModelMap.cs` + tests) — file-disjoint, can run immediately | Pending |
| `01-01-PLAN.md` | 1 | **claude** | `RoConnection` EOF/framing + `PACKETVER 20200401` unit parsing + `RathenaEvents` + split `ConnectAsync` | Pending (handoff) |
| `01-03-PLAN.md` | 2 | **claude** | `GameLoop` `IGameTicker` sync, `HybridUid`, per-session `HybridWorldMirror` (`31037`/`31081`/`31014`/`Resync`), remove static `AccountGone` | Pending (handoff after `01-01` & `01-02`) |
| `01-04-PLAN.md` | 3 | **gemini** | Native RO3 monster/MVP/NPC suppression, travel blocks, `HybridPoint` nav-null fallback, `FunctionService.HybridMode`, split `SdkEndpoints.Map` | Pending |
| `01-05-PLAN.md` | 4 | **gemini** | Loopback `FakeRathenaServer` + full `RathenaProtocolTests` & `HybridBridgeTests` + full `CodeShapeTests`/`AnalyzerBaseline` check | Pending |

## Baseline Test Snapshot (2026-12-13, commit `add6878`)

- `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release`: **0 warnings, 0 errors**.
- `dotnet test tests/Ro3Emu.Tests -c Release --filter "Category!=Slow"`: **1,781 passed, 2 failed** (1,731 `[ClientDataFact]` skipped):
  1. `CodeShapeTests.MethodsOver80LinesOnlyGoDown` (65 → 67): `RathenaPlayer.ConnectAsync` (111 lines → fixed in `01-01`) and `SdkEndpoints.Map` (90 lines → fixed in `01-04`).
  2. `RoleObligationsTests.ARefusedPaymentStaysPendingAndTheTickPaysItExactlyOnce` (`KeyNotFoundException: 'casual-battle/7/1'`).

## Pending Handoffs

- None written yet — recommended flow: Gemini executes `01-02` now, commits, then writes a handoff in `.planning/handoffs/` for Claude to execute `01-01` and `01-03` in one Claude session!

## Next Action

Execute Plan `01-02` (`**Executor:** gemini`) to build and test `HybridModelMap.cs`, then create the handoff for Claude to execute Plans `01-01` and `01-03`.
