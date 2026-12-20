# Roadmap: RO3Emu Hybrid

## Overview

Six vertical gameplay phases following `docs/hybrid/BRIEF.md`, progressing from seeing rAthena's living world in 3D (Phase 1) to hunting in `prt_fild08` with authentic RO1 combat, progression, and drops/potions (Phases 2–4), and then completing the classic RO1 loop with NPCs/Kafras (Phase 5) and active skills (Phase 6). Every phase mixes **Gemini** (planning, data tables, known-pattern code, tests, docs) and **Claude** (RO1 packet discovery, `Rathena/` concurrency/GameLoop sync, `Ro3Emu.ClientHooks`, live debugging) per `docs/hybrid/DIVISAO-IA.md`.

## Phases

- [x] **Phase 1: Monsters & NPCs in 3D (+ Bridge Hardening)** — Harden the rAthena TCP/GameLoop bridge, suppress native RO3 field entities on hybrid maps, and mirror rAthena monsters and NPCs into 3D with RO1→RO3 model mappings.
- [x] **Phase 2: RO1 Combat** — Bridge normal attacks (`0x0437`), rAthena damage/HP/death (`0x08C8`, `0x0977`, `0x0080`), and player death/respawn into 3D combat visuals.
- [x] **Phase 3: RO1 Progression** — Sync authoritative RO1 Base/Job EXP, levels, HP/SP, and stat allocation (cap 99, RO1 costs) with the RO3 character window.
- [x] **Phase 4: RO1 Items & Drops** — Render and pick up rAthena floor drops, sync RO1 inventory/weight/zeny, and use RO1 potions/consumables.
- [x] **Phase 5: RO1 NPCs & Dialogues** — Bridge rAthena NPC clicks, dynamic server-driven dialogues/menus, Kafra teleport/storage, Healer, and NPC shops.
- [ ] **Phase 6: RO1 Skills** — Sync RO1 skill trees and execute targeted/ground skills from the RO1 top hotbar using rAthena rules and visual feedback.

- [ ] **Phase 7: RO1 Equipment Window (Alt+E)** — An RO1-style equipment window: all 10 RO1 wear slots (3 headgear, weapon, shield, armor, garment, shoes, 2 accessories) with item name and refine `+N`, drag-and-drop equip/unequip, drag out of the bag to drop, and no RO3-only actions.

## Phase Details

### Phase 1: Monsters & NPCs in 3D (+ Bridge Hardening)
**Goal**: Enter Prontera and `prt_fild08` and see only rAthena's live monsters and NPCs spawning, walking, and vanishing accurately in 3D, backed by a race-free, tested rAthena↔GameLoop bridge.
**Depends on**: Validated foundation (login, synced walking, RO1 warps, initial RO1 HUD)
**Requirements**: `BRDG-01`, `BRDG-02`, `BRDG-03`, `BRDG-04`, `UNIT-01`, `UNIT-02`, `UNIT-03`, `UNIT-04`
**Success Criteria** (what must be TRUE):
  1. Entering `prt_fild08` or Prontera shows zero native RO3 field monsters/NPCs, while warp portals and reconnect resync (`31037`) remain functional.
  2. rAthena monsters and NPCs (`0x09FF`/`0x09FE`/`0x09FD`) appear at calibrated grounded 3D positions using a disjoint hybrid UID range (`< 2^53`), move smoothly on `0x0086`/`0x0088`, and disappear cleanly on `0x0080`.
  3. Common Prontera and `prt_fild08` RO1 mobs/NPCs map to visually appropriate RO3 models via an editable data table (with safe fallback for unmapped IDs).
  4. Disconnecting rAthena cleanly exits `ReadLoopAsync` without CPU busy-loop, unknown packets never silently corrupt framing, and `Rathena/*` has automated unit/integration tests via a fake loopback rAthena server passing under `dotnet test --filter "Category!=Slow"`.
**AI Split Expectation**:
  - **Claude**: `RoConnection` framing/EOF fix, `RathenaPlayer` `PACKETVER 20200401` unit packet parsing (`0x09FD/0x09FE/0x09FF/0x0080/0x0086/0x0088`), `GameLoop` tick-batched sync, hybrid UID namespace & AOI mirroring.
  - **Gemini**: Codebase/config lookup for RO3 `NPCConfig` models, RO1→RO3 monster/NPC mapping table, native entity suppression wiring once contract is set, fake loopback rAthena test suite, docs.
**Plans:** 5 plans

Plans:
- [x] 01-01-PLAN.md — Protocol framing hardening, instance `RoPacketTable`, `PACKETVER 20200401` unit parsing, and `ConnectAsync` split (`**Executor:** claude`)
- [x] 01-02-PLAN.md — Extensible RO1→RO3 monster/NPC `NPCConfig` model mapping table + unit tests (`**Executor:** gemini`)
- [x] 01-03-PLAN.md — `GameLoop` tick-batched sync, `SessionRegistry` cleanup, warp/walk fixes, disjoint `HybridUid`, and per-session AOI mirroring (`**Executor:** claude`)
- [x] 01-04-PLAN.md — Native RO3 field monster/MVP/NPC suppression, unbridged travel blocking, `FunctionService` gating, and `SdkEndpoints.Map` shape fix (`**Executor:** gemini`)
- [x] 01-05-PLAN.md — Loopback `FakeRathenaServer` fixture and automated unit/integration test suite (`**Executor:** gemini`)

### Phase 2: RO1 Combat
**Goal**: Attack rAthena monsters in `prt_fild08` with normal attacks and observe authentic RO1 hits, misses, damage numbers, HP drain, monster death, and player death/respawn in 3D.
**Depends on**: Phase 1
**Requirements**: `COMB-01`, `COMB-02`, `COMB-03`
**Success Criteria** (what must be TRUE):
  1. Clicking/attacking a hybrid monster sends `0x0437` to rAthena and does not run native RO3 damage calculations.
  2. rAthena attack results (`0x08C8`), monster HP updates (`0x0977`), and monster deaths (`0x0080` type 1) render attack animations, floating damage, HP bar updates, and death visuals in RO3.
  3. Monsters hitting the player reduce player HP authoritatively; player death allows respawning via rAthena (`0x00B2`) at the RO1 save point in both servers.
**AI Split Expectation**:
  - **Claude**: `0x0437`/`0x08C8`/`0x0977`/`0x00B2` packet handling, minimal RO3 `31100`/`31101`/`31048`/`31049` visual payload discovery, `CombatService`/`SkillCastingService` hybrid interception.
  - **Gemini**: Automated combat bridge tests using loopback rAthena fixture, verification docs.
**Plans:** 3 plans

Plans:
- [x] 02-01-PLAN.md — rAthena `PACKETVER 20200401` combat protocol (`0x0437`/`0x08C8`/`0x0977`/`0x00B0`/`0x00B2`/`0x00B3`/`0x0148`/`0x0139`), immutable combat events, `Attack`/`Respawn`, `AttackHoldMs` guard, and pure parsers (`**Executor:** claude`)
- [x] 02-02-PLAN.md — `HybridCombat`, `HybridWorldMirror` HP/corpse-delay/batch extensions, `HybridSync` dispatch, `CoreComposition`, and ultra-thin `Game/` delegates (`**Executor:** claude`)
- [x] 02-03-PLAN.md — `FakeRathenaServer` combat extensions, `RathenaProtocolTests` parser/hold tests, `HybridCombatTests` end-to-end suite, and full CI verification (`**Executor:** gemini`)

### Phase 3: RO1 Progression
**Goal**: Killing monsters in `prt_fild08` grants RO1 Base/Job EXP and level-ups that appear accurately in the RO3 HUD, and allocating stats in `Alt+A` applies RO1 costs up to cap 99 on rAthena.
**Depends on**: Phase 2
**Requirements**: `PROG-01`, `PROG-02`
**Success Criteria** (what must be TRUE):
  1. Base/Job level, Base/Job EXP, HP/MaxHP, SP/MaxSP, and available status points in RO3 match rAthena after login, combat, and level-up.
  2. Spending stat points in `Alt+A` sends `0x00BB` to rAthena, enforces RO1 stat costs and cap 99, and updates reflected stats without native `CharacterStatsService` overwriting them.
**AI Split Expectation**:
  - **Claude**: rAthena status/EXP packet mapping (`0x00BD`/`0x00B0`/`0x00B1`/`0x0ACB`/`0x00BB`) into RO3 `5066`/`5067`/`31008`/`31048` and isolating native `StatSheet` recalc.
  - **Gemini**: Unit tests for RO1 stat/EXP sync and progression edge cases.
**Plans:** 3 plans

Plans:
- [x] 03-01-PLAN.md — rAthena `PACKETVER 20200401` progression protocol (`0x00BD`/`0x00BE`/`0x00BC`/`0x0141`/`0x0ACB`/`0x019B`/`0x00BB`, `CHARACTER_INFO` `JobLevel`, `Sp*` constants, 6 immutable events, `RaiseStat`, and 7 pure parsers) (`**Executor:** claude`)
- [x] 03-02-PLAN.md — `Ro1StatRules`, `IHybridProgression`, `HybridProgression` (`5066`/`5067`/`31008`/`31048`/`31322` coalesced sync, `31500`/`31501`/`31504` RO1 rules, `CharacterStatsService.Sheet` isolation), `HybridSync` & `CoreComposition` wiring (`**Executor:** claude`)
- [x] 03-03-PLAN.md — `FakeRathenaServer` progression extensions (`0x00BB` capture & packet builders), `RathenaProtocolTests` parser/`Ro1StatRules` tests, `HybridProgressionTests` end-to-end suite, and full CI verification (`**Executor:** gemini`)

### Phase 4: RO1 Items & Drops
**Goal**: Complete the `prt_fild08` hunting loop: see monster drops on the ground, pick them up into the RO3 bag, see RO1 weight/zeny, and drink RO1 potions to recover HP/SP.
**Depends on**: Phase 3
**Requirements**: `ITEM-01`, `ITEM-02`, `ITEM-03`
**Success Criteria** (what must be TRUE):
  1. Floor drops from rAthena (`0x0ADD`) appear in 3D at the drop cell, can be clicked to send `0x0362`, and disappear on `0x00A1`.
  2. rAthena inventory items, quantities, weight, and zeny synchronize cleanly to the RO3 inventory UI using an RO1→RO3 item mapping table.
  3. Using a potion in RO3 (`31323`) sends `0x0439` to rAthena, consuming the item and applying rAthena's HP/SP recovery.
**AI Split Expectation**:
  - **Claude**: Ground-drop 3D entity/click design (repurposed interactable entity vs client hook) and `PACKETVER 20200401` inventory/drop/use packets.
  - **Gemini**: RO1→RO3 item ID mapping table (potions, `prt_fild08` drops, beginner gear), unit tests.
**Plans:** 4 plans

Plans:
- [x] 04-01-PLAN.md — Extensible RO1→RO3 item mapping table (`HybridItemMap` + `<DataDir>/rathena/item_map.json` overrides + `HybridItemMapTests`) (`**Executor:** gemini`)
- [x] 04-02-PLAN.md — rAthena `PACKETVER 20200401` drop, inventory, zeny/weight, and consumable protocol (`0x0ADD`/`0x00A1`/`0x0362`/`0x0B08`–`0x0B0B`/`0x0A37`/`0x07FA`/`0x00AF`/`0x0439`/`0x01C8` 15B override + `RathenaChar.Money` + pure `TryParse*` parsers) (`**Executor:** claude`)
- [x] 04-03-PLAN.md — `HybridUid` floor-item/item-GUID helpers, `IHybridInventory`, `HybridInventory` (`31037`/`32700` drops, `5009`/`5007`/`31322` bag/equip/zeny/weight sync, `31323`/`31336`/`31337`/`31314`/`31301`/`31400` hooks), `HybridSync` (14 deps), and live client verification (`**Executor:** claude`)
- [x] 04-04-PLAN.md — `FakeRathenaServer` item/drop extensions, `RathenaProtocolTests` parser tests, `HybridInventoryTests` loopback suite, and full CI closure (`**Executor:** gemini`)

### Phase 5: RO1 NPCs & Dialogues
**Goal**: Interact with classic rAthena NPCs (Kafra, Healer, shops) in 3D with dynamic server-driven dialogues, menus, teleport/storage, and buy/sell transactions.
**Depends on**: Phase 4
**Requirements**: `NPC-01`, `NPC-02`, `NPC-03`
**Success Criteria** (what must be TRUE):
  1. Clicking a hybrid NPC in 3D opens its rAthena script (`0x0090`).
  2. Arbitrary rAthena dialog text, Next/Close buttons, and dynamic menus (`0x00B4`–`0x00B9`) render and respond interactively in the RO3 client.
  3. Kafra teleport/storage, Healer full restore, and NPC buy/sell work end-to-end against rAthena.
**AI Split Expectation**:
  - **Claude**: Mandatory lead for `src/Ro3Emu.ClientHooks` dynamic dialog UI hook and rAthena NPC/shop/storage packets.
  - **Gemini**: Packet fixture tests, NPC/shop mapping data, documentation.
**Plans:** 5 plans

Plans:
- [x] 05-01-PLAN.md — Shared linked `77020`/`77021` `HybridNpcProtocol.cs` codec (top-level sealed DTOs, `long Zeny`, `‹`/`›` + `^RRGGBB` converter, 1-based colon-menu parser), `HybridItemMap.ResolveName(int, GameData?)` + `item_names.json`, `HybridBridges` DI refactor (`HybridSync` 14 → 11 deps), and unit tests (`**Executor:** gemini`)
- [x] 05-02-PLAN.md — Verify `A1`–`A4` in rAthena source and implement `PACKETVER 20200401` NPC/Shop/Storage `RoPacketTable.Manual`, `RathenaEvents.cs` (`InvTypeStorage = 2`), and `RathenaPlayer.Npc.cs` senders + length-clamped `Encoding.Latin1` pure `TryParse*` parsers (`**Executor:** claude`)
- [x] 05-03-PLAN.md — Server `HybridWorldMirror.TryGetNpc` (`CleanNpcName`), `HybridInventory.GetBagSlotsSnapshot` (`WearState != 0`), `HybridNpc` (`32700` `Order=-90`, `77021` `IMessageModule`, `77020` state machine, `CloseSession` & `CloseAndPublishAsync`), and `HybridSync` wiring (`invType == 2` routing, 11 deps) (`**Executor:** claude`)
- [x] 05-04-PLAN.md — `Ro3Emu.ClientHooks` (`ServerImAdapter` `77020`/`77021`, `LuaPatches` `Action 53`/`39` hybrid guard, `Ro1NpcUi` Dialog/Shop/Storage overlay, optional `HybridCombat.NpcLocked`) and live Prontera verification (`A5`–`A8`) (`**Executor:** claude`)
- [x] 05-05-PLAN.md — `FakeRathenaServer` Phase 5 fixtures, `RathenaProtocolTests` parser tests, `HybridNpcTests` loopback suite (`NPC-01`..`NPC-03` + non-hybrid isolation), `AnalyzerBaseline` & full CI verification, and Phase 5 closure (`**Executor:** gemini`)

### Phase 6: RO1 Skills
**Goal**: Cast active RO1 skills directly from the F1–F12 top hotbar with rAthena cast times, SP costs, cooldowns, and effects.
**Depends on**: Phase 5
**Requirements**: `SKIL-01`, `SKIL-02`
**Success Criteria** (what must be TRUE):
  1. Character's rAthena skill list (`0x010F`) appears and can be bound to the RO1 top shortcut bar.
  2. Casting targeted (`0x0438`) and ground (`0x0366`) skills executes on rAthena and displays cast/effect/damage feedback in 3D without RO3 client/server validation blocks.
**AI Split Expectation**:
  - **Claude**: rAthena skill packet protocol, `SkillCastingService` bypass, and any `ClientHooks` overrides for RO3 client cast validation.
  - **Gemini**: RO1→RO3 skill visual mapping table, unit tests, final verification docs.
**Plans:** 5 plans

Plans:
- [x] 06-01-PLAN.md — Shared linked `77023`/`77024` `HybridSkillProtocol.cs` codec (top-level sealed DTOs, Unity `NoStdLib`-safe), `HybridSkillMap.cs` (~90+ RO1 skills, `0x09CA` ground NPCs, bijective 6-slot fallback pools, `skill_map.json`), `HybridUid` skill-unit helpers (`2L << 32`), `IHybridSkills`, and unit tests (`**Executor:** gemini`)
- [ ] 06-02-PLAN.md — Verify `A1`–`A4` in rAthena source and implement `RoPacketTable.ManualSkills`, `RathenaEvents.cs` skill events (16 types)/constants, `RathenaPlayer.Skills.cs` senders (`0x0438`, `0x0366`, `0x0112`, `0x011B`) + 18 clamped `Encoding.Latin1` pure `TryParse*` parsers, plus inert `SkillService.Hybrid` (`31151`..`31160` incl. `31157`) / `HybridTickBatch` / `BulletEffect` seams (`**Executor:** claude`)
- [ ] 06-03-PLAN.md — Server `HybridSkills` (`5025` bijective 6-slot `WhellSkills` + `skill_bars.json`, `77024`/`77023` `IMessageModule`, `31102`/`31124` active skill bridge, full `0x0B1A`..`0x011C` visuals & `0x09CA`/`0x0120` ground units), `HybridLooks` `A4` self-buffs + glow dedup, `HybridCombat` `LastLockedTargetAid`, `HybridBridges` (7 deps) & `HybridSync` (11 deps) (`**Executor:** claude`)
- [ ] 06-04-PLAN.md — `Ro3Emu.ClientHooks` (`ServerImAdapter` `77023`/`77024`, `HybridSkillGuard` + `LuaPatches` pre-check bypass & `Alt+S` guard, `Ro1SkillUi` reusing `Ro1NpcUi.Host` raycast blocker + `0x011C` warp picker, `prebuilt/client` & stamp rebuild) and live Prontera/`prt_fild08` verification (`A5`–`A8`) (`**Executor:** claude`)
- [ ] 06-05-PLAN.md — `FakeRathenaServer` Phase 6 fixtures, `RathenaProtocolTests` parser tests, `HybridSkillsTests` loopback suite (`SKIL-01`, `SKIL-02`, glow dedup, ground units, zero SQLite mutation, non-hybrid isolation), `AnalyzerBaseline` & full CI verification, and Phase 6 closure (`**Executor:** gemini`)

### Phase 7: RO1 Equipment Window (Alt+E)
**Goal**: Alt+E opens an equipment window that shows the character exactly as rAthena wears it: the 10 RO1 slots, each with its icon, name and refine level, equipped and removed by RO1 rules. Target look: the user's mockup in `.planning/phases/07-ro1-equipment-window/07-CONTEXT.md`.
**Depends on**: Phase 4 (bag, equip/unequip/drop bridge); Phase 6 not required
**Requirements**: `EQW-01`..`EQW-05` (in 07-CONTEXT.md)
**Success Criteria** (what must be TRUE):
  1. All 10 RO1 slots are visible, headgear included (RO3's window has 8 grids and no headgear), and each worn item shows its RO1 name and `+N` refine from rAthena.
  2. Equipping (double click or drag onto a slot) and unequipping (drag off or double click) go through rAthena (`0x0998`/`0x00AB`) and refusals show RO1's reason.
  3. Dragging an item out of the bag onto the world drops it (`0x0363`), as in RO1; dropping onto a window does nothing.
  4. RO3-only actions (Encantar, Fusão e desmonte, appearance plans) are hidden in hybrid mode; "Descartar" stays.
  5. Upper/mid/lower headgear show on the 3D model where an RO3 piece fits (inferred mapping table), otherwise only in the window.
**AI Split Expectation**:
  - **Claude**: client UI hooks (`Ro3Emu.ClientHooks`: new slots, labels, drag-out, hidden actions), server wire for refine/name/slot data, live debugging.
  - **Gemini**: RO1 headgear → RO3 visual mapping table, item names table, tests, docs, verification.
**Plans:** 4 planned (see 07-CONTEXT.md), not yet written as PLAN.md

## Progress

| Phase | Plans Complete | Status | Completed |
|-------|----------------|--------|-----------|
| 1. Monsters & NPCs in 3D (+ Bridge Hardening) | 5/5 | Complete | 2026-12-13 |
| 2. RO1 Combat | 3/3 | Complete | 2026-12-14 |
| 3. RO1 Progression | 3/3 | Complete | 2026-12-14 |
| 4. RO1 Items & Drops | 4/4 | Complete | 2026-12-14 |
| 5. RO1 NPCs & Dialogues | 5/5 | Complete | 2026-12-19 |
| 6. RO1 Skills | 1/5 | In progress (06-02..06-04 Claude handoff) | - |
| 7. RO1 Equipment Window (Alt+E) | 0/4 | Not started | - |
