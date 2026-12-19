# Requirements: RO3Emu Hybrid

**Defined:** 2026-12-13
**Core Value:** Authentic RO1 pre-renewal gameplay driven by rAthena, rendered live in RO3's 3D client.
**Near-Term Target:** Hunt in `prt_fild08` with RO1 rules (Phases 1–4 core loop).

## v1 Requirements (Hybrid Gameplay Roadmap)

### Bridge Hardening & Test Harness (Phase 1 Prerequisites)

- [x] **BRDG-01**: Fix `RoConnection` EOF busy-loop (`FillAsync` distinguishes socket EOF from read timeout) and harden packet framing (validate variable-length `len >= 4`, fail/log safely on unknown packet IDs instead of corrupting stream, remove static `RoConnection.Generated` and static `SessionRegistry.AccountGone`).
- [x] **BRDG-02**: Marshal all inbound `RathenaPlayer` events onto `GameLoop` cleanly via a thread-safe per-player queue drained on tick (eliminating off-loop `PostOwned` races, `_lastWalk`/`Character` races, and `SessionRegistry._sync` lock-held disposal).
- [x] **BRDG-03**: Fix `RathenaLink.Ro3Walked` reverse map lookup (use authoritative `player.Character.Map` instead of lossy `_rathenaMapOfScene`), fix `HybridSync` same-map warp during `SceneLoading` and grounded Y fallback, and gate hybrid overrides cleanly when `RathenaLink.Enabled` is false.
- [x] **BRDG-04**: Add automated unit/integration tests for `RathenaProtocol`, `RathenaLink`, `RathenaPlayer`, and `HybridSync` using a fake loopback TCP rAthena fixture in `tests/Ro3Emu.Tests` (synthetic data, runs in `dotnet test` without live rAthena or Unity).

### Phase 1: Monsters & NPCs in 3D

- [x] **UNIT-01**: Parse rAthena `PACKETVER 20200401` unit packets accurately — `0x09FF` (idle), `0x09FE` (spawn), `0x09FD` (walking), `0x0080` (vanish), `0x0086` (`ZC_NOTIFY_MOVE`), `0x0088` (`ZC_STOPMOVE`) — including correct variable-length name offset handling (replacing broken `d.Length - 24` parsing).
- [x] **UNIT-02**: Maintain a disjoint hybrid entity UID namespace below $2^{53}$ (non-overlapping with all existing RO3 `1L << 40..52` ranges) and spawn, move, update, and despawn rAthena monsters and NPCs in RO3 AOI (`31037` enter/leave, `31081` movement, `31014` facing), including replay on reconnect (`SceneService.Resync`).
- [x] **UNIT-03**: Suppress native RO3 field monsters and native RO3 NPCs on calibrated hybrid maps while preserving warp visuals/reconnect `31037` invariants and blocking remaining unbridged RO3 travel paths (`30012`, `30131`, `30016`, etc.) in hybrid mode.
- [x] **UNIT-04**: Provide an extensible RO1 mob/NPC class ID → RO3 `NPCConfig` model mapping table (covering `prt_fild08`, Prontera, and common early-game monsters/NPCs, with safe fallback model for unmapped IDs).

### Phase 2: RO1 Combat

- [x] **COMB-01**: Intercept RO3 target lock (`31029`) and normal attack requests (`31102`) in hybrid mode and forward `CZ_REQUEST_ACT2` (`0x0437`, attack/continuous attack) to rAthena while suppressing native RO3 damage formulas and `AttackLoop` timers.
- [x] **COMB-02**: Translate rAthena combat actions (`ZC_NOTIFY_ACT3` `0x08C8`), mob HP updates (`0x0977`), and unit death (`0x0080` vanish type 1) into RO3 combat visuals (`31100` `UseInSkill`, `31101` `SkillHit`, `31048` `AoiAttrChange`, `31049` `EntityBaseChange`) showing swings, damage numbers, HP bars, and death animations.
- [x] **COMB-03**: Sync player damage taken, player death state, and respawn (`CZ_RESTART` `0x00B2`) between rAthena and RO3 (`31013` `Relive`), keeping map/position authoritative from rAthena.

### Phase 3: RO1 Progression

- [x] **PROG-01**: Parse rAthena character status/EXP/parameter packets (`0x00BD`, `0x00B0`, `0x00B1`, `0x0ACB`, `0x00BE`) and mirror Base/Job level, Base/Job EXP, HP/MaxHP, SP/MaxSP, and status points into RO3 (`5066`, `5067`, `31008`, `31048`).
- [x] **PROG-02**: Bridge RO3 attribute point allocation (`31500` `AllocateAttrPoints`) to rAthena (`CZ_STATUS_CHANGE` `0x00BB`) with RO1 cap (99) and RO1 point costs, preventing native `CharacterStatsService` from overwriting rAthena's authoritative values.

### Phase 4: RO1 Items & Drops

- [x] **ITEM-01**: Parse rAthena floor item packets (`0x0ADD` enter, `0x00A1` disappear) and render clickable/interactable ground drops in RO3, forwarding pickup clicks to rAthena (`CZ_ITEM_PICKUP` `0x0362`).
- [x] **ITEM-02**: Parse rAthena inventory, weight, and zeny packets (`PACKETVER 20200401` inventory lists, `0x00A0` add, `0x00AF`/`0x07FA` remove, parameter updates for weight/zeny) and sync mapped RO1 items into the RO3 bag UI (`5009`/`5007`).
- [x] **ITEM-03**: Bridge RO3 item usage (`31323` `ItemUse`) to rAthena (`CZ_USE_ITEM` `0x0439`) so RO1 potions/consumables heal HP/SP and decrement quantity via rAthena.

### Phase 5: RO1 NPCs & Dialogues

- [x] **NPC-01**: Forward RO3 clicks on hybrid rAthena NPCs to rAthena (`CZ_CONTACTNPC` `0x0090`) without failing native `worldData.Npc` checks.
- [x] **NPC-02**: Bridge dynamic server-authored rAthena NPC dialogues and menus (`0x00B4` say, `0x00B5` next, `0x00B6` close, `0x00B7` menu, `0x00B8` choose, `0x00B9` next ack) into the RO3 client UI (via client hook or dialog bridge).
- [x] **NPC-03**: Support core RO1 utility NPCs: Kafra (teleport & storage), Healer, and basic NPC buy/sell shops.

### Phase 6: RO1 Skills

- [ ] **SKIL-01**: Sync rAthena character skill list (`0x010F` `ZC_SKILLINFO_LIST` and updates) and map RO1 skills to RO3 skill entries/slots usable on the RO1 F1–F12 top hotbar.
- [ ] **SKIL-02**: Bridge targeted and ground-targeted skill casts (`0x0438`, `0x0366`) from RO3 to rAthena and render rAthena cast/effect/damage feedback (`0x07FB`, `0x01DE`, etc.) without RO3 client/server validation conflicts.

## Traceability

| Requirement | Phase | Expected Primary Executor | Status |
|-------------|-------|---------------------------|--------|
| BRDG-01 | Phase 1 | Claude (protocol/framing) + Gemini (tests) | Complete (01-01, 01-05) |
| BRDG-02 | Phase 1 | Claude (Rathena/GameLoop threading) | Complete (01-03, 01-05) |
| BRDG-03 | Phase 1 | Gemini / Claude | Complete (01-03, 01-04, 01-05) |
| BRDG-04 | Phase 1 | Gemini (test harness & unit tests) | Complete (01-05) |
| UNIT-01 | Phase 1 | Claude (RO1 packet layouts) | Complete (01-01, 01-05) |
| UNIT-02 | Phase 1 | Claude (GameLoop/AOI sync & UIDs) | Complete (01-03, 01-05) |
| UNIT-03 | Phase 1 | Gemini (suppression following pattern) / Claude (edge cases) | Complete (01-04, 01-05) |
| UNIT-04 | Phase 1 | Gemini (RO1→RO3 monster/NPC mapping table) | Complete (01-02) |
| COMB-01 | Phase 2 | Claude (RO1 `0x0437` + combat hook) | Complete (02-01, 02-02, 02-03) |
| COMB-02 | Phase 2 | Claude (RO1 `0x08C8`/`0x0977` → RO3 `31100`/`31101`) | Complete (02-01, 02-02, 02-03) |
| COMB-03 | Phase 2 | Claude + Gemini (tests) | Complete (02-01, 02-02, 02-03) |
| PROG-01 | Phase 3 | Claude (packet/sync contract) + Gemini (wiring/tests) | Complete (03-01, 03-02, 03-03) |
| PROG-02 | Phase 3 | Claude + Gemini | Complete (03-01, 03-02, 03-03) |
| ITEM-01 | Phase 4 | Claude (ground-drop visual/click design + packets) | Complete (04-01, 04-02, 04-03, 04-04) |
| ITEM-02 | Phase 4 | Claude (inventory packets) + Gemini (item mapping table) | Complete (04-01, 04-02, 04-03, 04-04) |
| ITEM-03 | Phase 4 | Gemini / Claude | Complete (04-01, 04-02, 04-03, 04-04) |
| NPC-01 | Phase 5 | Claude (NPC click hook & `INpcInteractionHandler`) | Complete (05-01..05-05) |
| NPC-02 | Phase 5 | Claude (mandatory: `Ro3Emu.ClientHooks` dynamic dialog UI) | Complete (05-01..05-05) |
| NPC-03 | Phase 5 | Claude (Kafra/shop packets) + Gemini (tests/docs) | Complete (05-01..05-05) |
| SKIL-01 | Phase 6 | Claude (skill list packets) + Gemini (skill mapping table) | Pending |
| SKIL-02 | Phase 6 | Claude (cast/ground packets + client hooks) | Pending |

**Coverage:**
- Total v1 requirements: 21
- Mapped to phases: 21
- Unmapped: 0

---
*Requirements defined: 2026-12-13*
