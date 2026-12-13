# Onboarding Summary

**Date:** 2026-12-13
**Repository:** `c:\Ragnarok3\ro3emu-hibrido` (base commit `46dc1bc`)

## Artifacts Created

### Codebase Map (`.planning/codebase/`)
- `STACK.md` (102 lines) — `.NET 10` server/tools, SQLite WAL, Unity/xLua client hooks, package inventory
- `INTEGRATIONS.md` (138 lines) — rAthena `PACKETVER 20200401`, RO3 Unity client, Phonest/HTTP/GM endpoints, calibration files
- `ARCHITECTURE.md` (279 lines) — Full layered architecture, hybrid bridge data flow, and Phase 1–6 RO3Emu hook points
- `STRUCTURE.md` (207 lines) — Solution layout, directory tree, key files
- `CONVENTIONS.md` (220 lines) — `AGENTS.md` rules, analyzer/shape ratchets, hybrid vs 1:1 rule, AI work split
- `TESTING.md` (243 lines) — `Ro3Emu.Tests`, synthetic data vs `[ClientDataFact]`, `BotCli`, build-lock workarounds
- `CONCERNS.md` (234 lines) — Critical bugs in `Rathena/*` (EOF busy-loop, framing desync, `d.Length - 24` name bug, cross-thread races), UID `< 2^53` collision risks, and Claude handoff boundaries

### Project Setup (`.planning/`)
- `config.json` — GSD workflow config with hybrid Gemini/Claude metadata
- `PROJECT.md` — Vision, validated baseline, active 6-phase scope, decisions, constraints
- `REQUIREMENTS.md` — 21 requirements (`BRDG-01..04`, `UNIT-01..04`, `COMB-01..03`, `PROG-01..02`, `ITEM-01..03`, `NPC-01..03`, `SKIL-01..02`) mapped to phases & expected executors
- `ROADMAP.md` — 6-phase roadmap matching `docs/hybrid/BRIEF.md`
- `STATE.md` — Live project state and Phase 1 critical findings
- `handoffs/README.md` — Handoff queue directory for Gemini → Claude transitions

## Recommended Next Steps

1. **(Optional quick check)** Run baseline tests (`dotnet test tests/Ro3Emu.Tests -c Release --filter "Category!=Slow"`) to confirm whether commit `54c7e9d` left any ratchet/test regressions.
2. **Plan Phase 1:** Run `/gsd-discuss-phase 1` or `/gsd-plan-phase 1` to produce executable `PLAN.md` files tagged with `**Executor:** gemini` and `**Executor:** claude`.
