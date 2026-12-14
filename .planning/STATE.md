---
gsd_state_version: 1.0
milestone: v1.0
milestone_name: RO1 Gameplay Hybrid (prt_fild08 & Core Loop)
status: phase_4_planned
stopped_at: Phase 4 researched and planned (04-01..04-04); ready for Gemini to execute Plan 04-01 (HybridItemMap)
last_updated: "2026-12-14T16:00:00-03:00"
progress:
  total_phases: 6
  completed_phases: 3
  total_plans: 15
  completed_plans: 11
---

# Project State

## Project Reference

See: `.planning/PROJECT.md` (updated 2026-12-13)

**Core value:** Authentic RO1 pre-renewal gameplay driven by rAthena, rendered live in RO3's 3D client.
**Current focus:** Phase 4 — RO1 Items & Drops (`ITEM-01`, `ITEM-02`, `ITEM-03`)
**AI work split:** `docs/hybrid/DIVISAO-IA.md` (Gemini default, Claude specialist via `.planning/handoffs/`)

## Current Position

Phase: 4 of 6 (RO1 Items & Drops)
Plans: 4 created (`04-01`..`04-04`), 0 completed (0/4)
Status: Planned — `04-01` (Gemini: `HybridItemMap`) ready to execute first, then Claude handoff for `04-02` + `04-03`
Last activity: 2026-12-14 — Researched Phase 4 (`04-RESEARCH.md`) and created Plans `04-01`..`04-04`

Progress: [█████░░░░░] 50% (3 of 6 phases complete; 11/15 plans complete)

## Phase 4 Execution Order (Gemini ↔ Claude Split)

| Plan | Wave | Executor | Scope | Status |
|------|------|----------|-------|--------|
| `04-01-PLAN.md` | 1 | **gemini** | `HybridItemMap` (RO1→RO3 item mapping table, per-type safe fallbacks, `<DataDir>/rathena/item_map.json`, `DropNpcTemplateId`, `CoreComposition` registration, `HybridItemMapTests`) | Next |
| `04-02-PLAN.md` | 2 | **claude** | Verify `A1`–`A4` in `C:\Ragnarok\2_Server\src\`; `PACKETVER 20200401` drop/inventory/use protocol (`0x0ADD`/`0x00A1`/`0x0362`/`0x0B08`–`0x0B0B`/`0x0A37`/`0x07FA`/`0x00AF`/`0x0439`/`0x01C8` 15B override), `RathenaChar.Money`, pure `TryParse*` parsers | Pending |
| `04-03-PLAN.md` | 3 | **claude** | Verify `A5`–`A6` in RO3 client; `HybridUid` floor-item & item GUIDs, `IHybridInventory`, `HybridInventory` (`31037`/`32700` drops, `5009`/`5007`/`31322` bag/equip/zeny/weight, `31323`/`31336`/`31337`/`31314`/`31301`/`31400`), `HybridSync` (14 deps) | Pending |
| `04-04-PLAN.md` | 4 | **gemini** | `FakeRathenaServer` item/drop extensions, `RathenaProtocolTests`, `HybridInventoryTests` loopback suite, full CI verification & Phase 4 closure | Pending |

## Pending Handoffs

- None yet (will create Claude handoff for `04-02` + `04-03` right after Gemini commits `04-01`).

## Next Action

Gemini executes Plan `04-01` (`HybridItemMap` + `HybridItemMapTests`), commits it, and then creates the Claude handoff for Plans `04-02` + `04-03`.
