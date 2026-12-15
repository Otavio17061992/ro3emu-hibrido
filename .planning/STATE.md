---
gsd_state_version: 1.0
milestone: v1.0
milestone_name: RO1 Gameplay Hybrid (prt_fild08 & Core Loop)
status: in_progress
stopped_at: Phase 5 planned and verified (05-01..05-05); ready to execute 05-01 (Gemini)
last_updated: "2026-12-15T02:41:00-03:00"
progress:
  total_phases: 6
  completed_phases: 4
  total_plans: 20
  completed_plans: 15
---

# Project State

## Project Reference

See: `.planning/PROJECT.md` (updated 2026-12-13)

**Core value:** Authentic RO1 pre-renewal gameplay driven by rAthena, rendered live in RO3's 3D client.
**Current focus:** Phase 5 — RO1 NPCs & Dialogues (`NPC-01`, `NPC-02`, `NPC-03`)
**AI work split:** `docs/hybrid/DIVISAO-IA.md` (Gemini default, Claude specialist via `.planning/handoffs/`)

## Current Position

Phase: 5 of 6 (RO1 NPCs & Dialogues) — Planned (5 plans verified, 0/5 executed)
Plans: 20 total across Phases 1–5 (15/20 executed)
Status: Ready to execute `05-01-PLAN.md` (Gemini)
Last activity: 2026-12-15 — Gemini researched, planned, and verified Phase 5 (`05-RESEARCH.md`, `05-01-PLAN.md`..`05-05-PLAN.md`, 0 blockers/0 warnings)

Progress: [███████░░░] 67% (4 of 6 phases complete; 15/20 plans complete)

## Phase 5 Execution Order (Gemini ↔ Claude Split)

| Plan | Wave | Executor | Scope | Status |
|------|------|----------|-------|--------|
| `05-01-PLAN.md` | 1 | **gemini** | Shared linked `HybridNpcProtocol.cs` (`77020`/`77021` binary codec for `netstandard2.1` + `.NET 10`, `^RRGGBB` converter, 1-based colon-menu parser), `HybridItemMap.ResolveName` + `item_names.json`, `HybridBridges` DI refactor (`HybridSync` 14 → 11 deps), unit tests | Pending |
| `05-02-PLAN.md` | 2 | **claude** | Verify `A1`–`A4` in `C:\Ragnarok\2_Server\src\map\`; Phase 5 lengths in `RathenaProtocol.cs`, events + `InvTypeStorage = 2` in `RathenaEvents.cs`, `RathenaPlayer.Npc.cs` senders & `TryParse*` parsers | Pending |
| `05-03-PLAN.md` | 3 | **claude** | `HybridWorldMirror.TryGetNpc`, `HybridInventory.GetBagSlotsSnapshot`, `HybridNpc` (`INpcInteractionHandler` `Order = -90`, `IMessageModule` `77021`, `77020` dialog/shop/storage state machine, auto-close on warp/death/disconnect/scene-leave), `HybridBridges`/`HybridSync`/`CoreComposition` wiring | Pending |
| `05-04-PLAN.md` | 4 | **claude** | Verify `A5`–`A8` live; `Ro3Emu.ClientHooks` (`ServerImAdapter` `77020`/`77021`, `LuaPatches` `Action 53`/`39` suppression on hybrid UIDs, `Ro1NpcUi` Dialog/Shop/Storage overlay with click-through & hotkey guards) + live Prontera smoke test | Pending |
| `05-05-PLAN.md` | 5 | **gemini** | `FakeRathenaServer` Phase 5 captures & builders, `RathenaProtocolTests`, `HybridNpcTests` loopback suite, `AnalyzerBaseline`, full CI verification & Phase 5 closure | Pending |

## Pending Handoffs

- None yet (handoff for `05-02` + `05-03` + `05-04` will be created after Gemini commits `05-01`).

## Next Action

Execute `05-01-PLAN.md` (Gemini), commit, then generate `.planning/handoffs/2026-12-15-phase5-ro1-npcs-dialogues.md` for Claude (`05-02`..`05-04`).
