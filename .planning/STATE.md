---
gsd_state_version: 1.0
milestone: v1.0
milestone_name: RO1 Gameplay Hybrid (prt_fild08 & Core Loop)
status: in_progress
stopped_at: Phase 5 plan 05-01 completed by Gemini (dd0cb58); handed off 05-02..05-04 to Claude
last_updated: "2026-12-15T03:02:00-03:00"
progress:
  total_phases: 6
  completed_phases: 4
  total_plans: 20
  completed_plans: 16
---

# Project State

## Project Reference

See: `.planning/PROJECT.md` (updated 2026-12-13)

**Core value:** Authentic RO1 pre-renewal gameplay driven by rAthena, rendered live in RO3's 3D client.
**Current focus:** Phase 5 — RO1 NPCs & Dialogues (`NPC-01`, `NPC-02`, `NPC-03`)
**AI work split:** `docs/hybrid/DIVISAO-IA.md` (Gemini default, Claude specialist via `.planning/handoffs/`)

## Current Position

Phase: 5 of 6 (RO1 NPCs & Dialogues) — 1/5 plans complete (`05-01` done)
Plans: 20 total across Phases 1–5 (16/20 executed)
Status: Handed off Waves 2–4 (`05-02`, `05-03`, `05-04`) to Claude Code
Last activity: 2026-12-15 — Gemini completed `05-01` (`dd0cb58`: `HybridNpcProtocol.cs` dual-target `77020`/`77021` codec, `HybridItemMap.ResolveName` + `item_names.json`, `HybridBridges` DI refactor dropping `HybridSync` 14 → 11 deps, 98/98 targeted tests, `ClientHooks` build green) and prepared Claude handoff

Progress: [████████░░] 80% (4 of 6 phases complete; 16/20 plans complete)

## Phase 5 Execution Order (Gemini ↔ Claude Split)

| Plan | Wave | Executor | Scope | Status |
|------|------|----------|-------|--------|
| `05-01-PLAN.md` | 1 | **gemini** | Shared linked `HybridNpcProtocol.cs` (`77020`/`77021` binary codec for `netstandard2.1` + `.NET 10`, `^RRGGBB` converter, 1-based colon-menu parser), `HybridItemMap.ResolveName` + `item_names.json`, `HybridBridges` DI refactor (`HybridSync` 14 → 11 deps), unit tests | Done (`dd0cb58`) |
| `05-02-PLAN.md` | 2 | **claude** | Verify `A1`–`A4` in `C:\Ragnarok\2_Server\src\map\`; Phase 5 lengths in `RathenaProtocol.cs`, events + `InvTypeStorage = 2` in `RathenaEvents.cs`, `RathenaPlayer.Npc.cs` senders & `TryParse*` parsers | Pending (handoff) |
| `05-03-PLAN.md` | 3 | **claude** | `HybridWorldMirror.TryGetNpc`, `HybridInventory.GetBagSlotsSnapshot`, `HybridNpc` (`INpcInteractionHandler` `Order = -90`, `IMessageModule` `77021`, `77020` dialog/shop/storage state machine, auto-close on warp/death/disconnect/scene-leave), `HybridBridges`/`HybridSync`/`CoreComposition` wiring | Pending (handoff) |
| `05-04-PLAN.md` | 4 | **claude** | Verify `A5`–`A8` live; `Ro3Emu.ClientHooks` (`ServerImAdapter` `77020`/`77021`, `LuaPatches` `Action 53`/`39` suppression on hybrid UIDs, `Ro1NpcUi` Dialog/Shop/Storage overlay with click-through & hotkey guards) + live Prontera smoke test | Pending (handoff) |
| `05-05-PLAN.md` | 5 | **gemini** | `FakeRathenaServer` Phase 5 captures & builders, `RathenaProtocolTests`, `HybridNpcTests` loopback suite, `AnalyzerBaseline`, full CI verification & Phase 5 closure | Pending |

## Pending Handoffs

- `.planning/handoffs/2026-12-15-phase5-ro1-npcs-dialogues.md` (`Status: pendente`) — Plans `05-02`, `05-03`, and `05-04` for Claude Code.

## Next Action

User opens Claude Code and runs: `executa o handoff .planning/handoffs/2026-12-15-phase5-ro1-npcs-dialogues.md`. Once Claude completes `05-02`..`05-04`, return to Gemini for Plan `05-05` and Phase 5 closure.
