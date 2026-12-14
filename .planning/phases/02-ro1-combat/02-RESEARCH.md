# Phase 2: RO1 Combat - Research

**Researched:** 2026-12-14
**Domain:** rAthena (`PACKETVER 20200401`) ↔ RO3Emu (.NET 10) Hybrid Combat Bridge (`COMB-01`, `COMB-02`, `COMB-03`)
**Confidence:** HIGH (RO3Emu combat/revive internals and `PACKETVER 20200401` server→client packet layouts verified directly from source; specific rAthena `clif.cpp` enum values and live RO3 client cast-ack edge cases flagged explicitly for Claude verification)

## Summary

Phase 2 bridges normal-attack combat, monster damage/HP/death visuals, and player damage/death/respawn between rAthena pre-renewal (`PACKETVER 20200401`) and the RO3 3D client without running native RO3 combat formulas or `AttackLoop` timers.

The root cause of the client displaying **"Alvo inválido"** (`ErrorCodes.SkillTargetInvalid = 3022`) when attacking a mirrored hybrid Poring is completely clear in `SkillCastingService.Casting.cs:538-550` `[VERIFIED: src/Ro3Emu.Server/Game/Combat/SkillCastingService.Casting.cs:462,538-550]`: `HybridWorldMirror` intentionally renders rAthena monsters per-session via `31037` (`AoIViewChangeData`) under `HybridUid.Base` (`(1L << 50) | (1L << 49)`) without inserting them into `World.Map(sceneId)`. When the player clicks a Poring, the client sends `31029` (`LockEnemyReq`) and then `31102` (`CastSkillReq`); `ValidateTarget` calls `FindMonster(s.WorldScene, req.TargetId)` against `_world.Map(sceneId)`, gets `null`, and rejects the cast with `ErrorCodes.SkillTargetInvalid`.

**Primary recommendation:** Keep all new hybrid combat logic in `src/Ro3Emu.Server/Rathena/` (a new `HybridCombat : IHybridCombat` singleton + extensions to `RathenaPlayer`, `RathenaEvents`, `RathenaProtocol`, `HybridWorldMirror`, and `HybridSync`), wired into `CombatService` via a single `public IHybridCombat? Hybrid { get; set; }` property (interface in `Game/Combat/IHybridCombat.cs`, adding <= +8 net lines to stay safely below `CombatService*.cs`'s live 2,490 / 2,500 ceiling), `CharacterService`/`CharacterStatsService` (`HybridVitals`), and `WorldCoreService` (`_combat.Hybrid?.OwnsCombat(s)`) initialized inside `HybridSync.Initialize()` only when `RathenaLink.Enabled` is `true`. This preserves `CombatService`'s 10-line headroom under `MaxGameClassLines = 2500`, adds zero constructor dependencies to heavy `Game/` services, and keeps `HookOrderTests` completely untouched.

---

## Project Constraints (from AGENTS.md & DIVISAO-IA.md)

Extracted from `AGENTS.md` `[VERIFIED: AGENTS.md:1-77]`, `docs/hybrid/DIVISAO-IA.md` `[VERIFIED: docs/hybrid/DIVISAO-IA.md:1-62]`, and `docs/hybrid/BRIEF.md` `[VERIFIED: docs/hybrid/BRIEF.md:57-65]`:

- **Source of rules:** In `src/Ro3Emu.Server/Rathena/` and the hybrid hooks it calls, **rAthena is the source of truth**; cite RO1 packet IDs and field offsets instead of RO3 client files. Never reimplement RO1 damage/hit/crit formulas inside RO3Emu.
- **GameLoop & static safety:** All mutable game/session state changes run strictly on `GameLoop`. Never introduce mutable `static` fields (tests run multiple hosts in one process).
- **Build & Analyzer ratchets:**
  - `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release` must pass with **zero warnings** (warnings fail the build; no `#pragma warning disable`, `NoWarn`, or `!` suppressions).
  - `dotnet test tests/Ro3Emu.Tests -c Release --filter "Category!=Slow"` must pass, including `CodeShapeTests` and `HookOrderTests`.
  - `dotnet format whitespace --folder` before commit.
  - Keep methods under ~40 lines (hard CI ratchet: `MaxMethodLines = 80`, `MethodsOver80Lines = 65` downward-only `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:14,21]`).
  - Keep `Game/` classes <= 2,500 lines (`CombatService*.cs` is currently **2,490 lines** — only **10 lines** below the ceiling! `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:18,25]`).
  - Never add constructor dependencies to classes near `ManyDependencies = 15` / `MaxClassDependencies = 20` (`WorldCoreService` already has **19** dependencies `[VERIFIED: src/Ro3Emu.Server/Game/Core/WorldCoreService.cs:106-109]`).
  - Never pass numeric message ID literals to `SendGameAsync` (`NumericSendGameCalls = 0` `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:34]`); reuse `CombatService.UseSkill`, `CombatService.UseInSkill`, `CombatService.SkillHit`, `CombatService.AoiAttrChange`, `CombatService.EntityBaseChange`, `CombatService.Relive`, `CombatService.ReviveInfo`, `WorldCoreService.LifeStatus`, `CharacterService.OnePropertyChange`.
  - Never call `DateTime.UtcNow` / `Environment.TickCount64` inside `Game/` (`SystemClockCallsInGame = 0` `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:35]`); use `GameLoop` or `TimeProvider`.
  - Never add `Role!` null-forgiving accesses (`RoleNullForgiving = 954` downward-only `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:26]`).
- **Windows process safety:** Never kill user-launched server, Unity game, or rAthena processes; compile with `-o <tempdir>` if the Release executable is locked.
- **Git & AI division:** Every `PLAN.md` declares `**Executor:** gemini` or `**Executor:** claude` with a one-sentence rationale. Claude handles new RO1 packet parsing, RO3 combat visual contracts, and `GameLoop`/`Rathena` session sync; Gemini handles `FakeRathenaServer` extensions, automated unit/integration tests, and verification. Short imperative English commit messages with **no attribution trailers**.

---

<phase_requirements>
## Phase Requirements

| ID | Description | Research Support |
|----|-------------|------------------|
| **COMB-01** | Intercept RO3 target lock (`31029`) and normal attack requests (`31102`) in hybrid mode and forward `CZ_REQUEST_ACT2` (`0x0437`, attack/continuous attack) to rAthena while suppressing native RO3 damage formulas and `AttackLoop` timers. | Root cause of `ErrorCodes.SkillTargetInvalid (3022)` isolated in `SkillCastingService.Casting.cs:538-550`. Interception delegates (`HybridLock`, `HybridCast`, `HybridInterrupt`, `HybridOwnsCombat`) on `CombatService` bypass `SkillCastingService` and native `AttackLoop`/`RegenAsync` cleanly. Arrival-stop `0x035F` race vs `0x0437` documented with hold-window mitigation in `RathenaPlayer`. |
| **COMB-02** | Translate rAthena combat actions (`ZC_NOTIFY_ACT3` `0x08C8`), mob HP updates (`0x0977`), and unit death (`0x0080` vanish type 1) into RO3 combat visuals (`31100` `UseInSkill`, `31101` `SkillHit`, `31048` `AoiAttrChange`, `31049` `EntityBaseChange`) showing swings, damage numbers, HP bars, and death animations. | Verified exact `PACKETVER 20200401` structs: `0x08C8` (34 B), `0x0977` (14 B), `0x0080` (7 B) from `pp_out.txt` and `packet_lengths_20200401.txt`. Mapped every field (including dual-wield `damage2`, Double Attack `div`, crit/miss `type`, `0x0977` sending both `101` MaxHp and `2000` Hp, and delayed corpse `31037` LeaveAoi after `31048`+`31049` on `VanishType == 1`). |
| **COMB-03** | Sync player damage taken, player death state, and respawn (`CZ_RESTART` `0x00B2`) between rAthena and RO3 (`31013` `Relive`), keeping map/position authoritative from rAthena. | Verified `0x00B0` (8 B), `0x00B2` (3 B), `0x00B3` (3 B), `0x0148` (8 B) and RO3 death/revive wire sequence (`31008`+`31048`, `31024` `PlayerLifeStatusNotify`, `31049` `EntityBaseChange`, `30112` `SyncClientPlayerReviveInfoNtf`, `31013` `EntityReliveAck`). Designed `CharacterService.HybridVitals` override so RO1 `MaxHp`/`MaxSp` are never clamped to RO3 Lv1 Novice maxima, plus `CombatService.HybridRevive` forwarding `0x00B2` type `0` and letting rAthena's `0x0091`/`0x00B0`/`0x0148` drive respawn map, position, HP, and alive transition. |
</phase_requirements>

---

## Architectural Responsibility Map

| Capability | Primary Tier | Secondary Tier | Rationale |
|------------|-------------|----------------|-----------|
| Attack target resolution, damage/crit/miss/flee rolls, ASPD pacing, mob HP, player HP/SP, death, save-point respawn | **rAthena Map Server** (Authoritative Gameplay Engine) | — | Core hybrid rule (`BRIEF.md`): rAthena owns all RO1 pre-renewal combat formulas, timers, and world state. |
| TCP framing, `0x0437`/`0x00B2` outbound encoding, `0x08C8`/`0x0977`/`0x0080`/`0x00B0`/`0x00B3`/`0x0148`/`0x0139` decoding, arrival-stop hold | **Rathena Bridge I/O** (`RathenaPlayer` / `RathenaProtocol`) | — | Background reader/writer threads per player enqueue immutable `RathenaEvent`s onto a thread-safe queue; never touch `GameSession` or RO3 services off-loop. |
| RO3 combat interception (`31029`/`31102`/`31124`/`31013`), RO1→RO3 visual translation (`31100`/`31101`/`31048`/`31049`/`31008`/`31024`/`30112`), mirrored corpse timers, vitals cache | **RO3Emu GameLoop Translator** (`HybridCombat`, `HybridWorldMirror`, `HybridSync`) | `CombatService`, `CharacterStatsService`, `WorldCoreService` (thin delegates only) | Single-threaded `GameLoop` owns all session state and RO3 packet emission (`AGENTS.md`); keeping translation in `Rathena/` keeps `Game/` services thin and clean. |
| 3D swing animations, floating damage/crit/miss text, HP bars, death fall & revive dialog UI | **RO3 Unity Client** (Renderer) | — | Pure presentation driven by standard RO3 protobuf messages (`31100`, `31101`, `31048`, `31049`, `31024`, `30112`). No `Ro3Emu.ClientHooks` changes anticipated unless live testing reveals a client-side gate. |

---

## Standard Stack

Phase 2 requires **zero new external packages** — it builds exclusively on the existing `.NET 10` server, `Google.Protobuf` (`Romsg`), `System.Buffers.Binary`, and the Phase 1 `Rathena/` infrastructure.

### Core (Existing In-Repo)
| Component | Location | Purpose |
|-----------|----------|---------|
| `RathenaProtocol` (`RoPacketTable`, `RoConnection`, `Pkt`) | `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs` | Little-endian RO1 `PACKETVER 20200401` packet framing & read/write helpers `[VERIFIED: src/Ro3Emu.Server/Rathena/RathenaProtocol.cs:13-257]` |
| `RathenaPlayer` & `RathenaEvents` | `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`, `RathenaEvents.cs` | Per-account map-server TCP reader/writer and `GameLoop` event queue `[VERIFIED: src/Ro3Emu.Server/Rathena/RathenaPlayer.cs:12-512]` |
| `HybridWorldMirror` & `HybridUid` | `src/Ro3Emu.Server/Rathena/HybridWorldMirror.cs`, `HybridUid.cs` | Per-session mirrored RO1 mobs/NPCs, UID namespace `0x0006_0000_0000_0000 \| aid`, `HybridTickBatch` `[VERIFIED: src/Ro3Emu.Server/Rathena/HybridUid.cs:10-26]` |
| `HybridSync` | `src/Ro3Emu.Server/Rathena/HybridSync.cs` | `IStartupInitializer` + `IGameTicker` draining `RathenaPlayer` queues at 20 Hz on `GameLoop` `[VERIFIED: src/Ro3Emu.Server/Rathena/HybridSync.cs:12-79]` |
| `FakeRathenaServer` | `tests/Ro3Emu.Tests/Fixtures/FakeRathenaServer.cs` | Loopback TCP fake rAthena Login/Char/Map fixture for deterministic integration tests `[VERIFIED: tests/Ro3Emu.Tests/Fixtures/FakeRathenaServer.cs:15-424]` |

### Package Legitimacy Audit
No external packages are installed in Phase 2 (`N/A`).

---

## Architecture Patterns

### System Architecture Diagram

```mermaid
flowchart LR
    subgraph RO3["RO3 Unity Client"]
        C1["31029 LockEnemyReq\n31102 CastSkillReq\n31124 SkillInterruptReq"]
        C2["31013 EntityReliveReq"]
        C3["31100 UseInSkill\n31101 SkillHit\n31048/31008 HP & SP\n31049/31024/30112 Death/Revive\n31037 Corpse LeaveAoi"]
    end

    subgraph Game["RO3Emu Game/ (Thin Delegates)"]
        CS["CombatService\n(HybridLock, HybridCast,\nHybridInterrupt, HybridRevive,\nHybridOwnsCombat)"]
        CHS["CharacterStatsService\n(HybridVitals override)"]
        WCS["WorldCoreService\n(HybridOwnsCombat gates 31019)"]
    end

    subgraph Bridge["RO3Emu Rathena/ (GameLoop)"]
        HC["HybridCombat\n(Outbound intercept +\nInbound visual translator +\nVitals & Death/Revive state)"]
        HWM["HybridWorldMirror\n(MirroredUnit HP/Dead +\nCorpse expire timer +\nHybridTickBatch)"]
        HS["HybridSync.Tick()\n(Drains ConcurrentQueue\nat 20 Hz on GameLoop)"]
    end

    subgraph IO["RathenaPlayer (TCP Reader/Writer)"]
        OUT["Outbound Channel\n0x0437 CZ_REQUEST_ACT2\n0x00B2 CZ_RESTART\n0x035F (with AttackHold)"]
        IN["Inbound Reader\n0x08C8 ZC_NOTIFY_ACT\n0x0977 ZC_NOTIFY_MONSTER_HP\n0x0080 ZC_NOTIFY_VANISH\n0x00B0 ZC_PAR_CHANGE\n0x00B3 / 0x0148 / 0x0139 / 0x0091"]
    end

    subgraph RA["rAthena Map Server (PACKETVER 20200401)"]
        MAP["Authoritative RO1\nCombat, Mob HP, Player HP/SP,\nDeath & Save-Point Respawn"]
    end

    C1 --> CS --> HC --> OUT --> MAP
    C2 --> CS
    MAP --> IN --> HS
    HS --> HWM
    HS --> HC
    HC --> CHS
    HWM --> C3
    HC --> C3
```

### Component Responsibilities & Recommended Structure

```
src/Ro3Emu.Server/
├── Rathena/
│   ├── RathenaProtocol.cs       # Add 0x08C8, 0x0977, 0x00B0, 0x00B1, 0x00B3, 0x0139, 0x013A, 0x0148 to Manual()
│   ├── RathenaEvents.cs         # Add CombatActionEvent, MonsterHpEvent, PlayerParChangeEvent, PlayerResurrectedEvent, AttackRangeFailEvent
│   ├── RathenaPlayer.cs         # Add Attack(), Restart(), AttackHold guard in FollowRo3(), parse new inbound combat packets
│   ├── HybridWorldMirror.cs     # Expose TryGetMonster / SetHp / MarkDead + delayed corpse LeaveAoi + batch 31100/31101/31048/31049
│   ├── HybridCombat.cs          # NEW: Outbound 31029/31102/31124/31013 interception + inbound 0x08C8/0x0977/0x00B0/0x0148 translation + per-account vitals
│   └── HybridSync.cs            # Wire delegates in Initialize() (only when link.Enabled); dispatch new events in Drain(); flush vitals/revive on SceneLoaded
├── Game/
│   ├── Combat/CombatService.cs  # ~15 lines: thin nullable delegates (HybridOwnsCombat, HybridLock, HybridCast, HybridInterrupt, HybridRevive) + RegenAsync skip
│   ├── Character/CharacterService.cs & CharacterStatsService.cs  # ~10 lines: HybridVitals delegate applied in ApplyHpSp()
│   └── Core/WorldCoreService.Revive.cs  # ~2 lines: refuse 31019 ItemRevive when combat.HybridOwnsCombat?.Invoke(s) == true
└── Composition/
    └── CoreComposition.cs       # Register services.AddSingleton<Rathena.HybridCombat>()
```

---

### Deep Dive 1: Why the Client Showed "Alvo inválido" (Exact Trace)

Verified verbatim from the codebase:

1. **Mirrored entities live outside `World`:**
   `HybridWorldMirror.cs:21-22` `[VERIFIED: src/Ro3Emu.Server/Rathena/HybridWorldMirror.cs:21-26]`:
   > "the mirror is per session (never a shared map unit: native combat and AI must not see them)."
   Each mob is sent via `31037` (`AoIViewChangeData`) with `Uuid = (ulong)HybridUid.FromAid(aid)` (`Base = (1L << 50) | (1L << 49)`, `[VERIFIED: src/Ro3Emu.Server/Rathena/HybridUid.cs:12-15]`), `EntityType = 1`, `EntityCamp = (int)(template?.Camp ?? 3)` `[VERIFIED: src/Ro3Emu.Server/Rathena/HybridWorldMirror.cs:314-316]`.
2. **Target lock (`31029`) succeeds silently:**
   `WorldMessages.cs:175` routes `CombatService.LockEnemy` (`31029`) to `CombatService.Lock` `[VERIFIED: src/Ro3Emu.Server/Game/Combat/CombatService.cs:554-558]`, which only sets `s.Combat.LockTarget = req.EnemyId` (no reply).
3. **Normal attack (`31102`) hits native `ValidateTarget` and fails with `3022`:**
   - `CharacterMessages.cs:62-74` routes `CombatService.UseSkill` (`31102`, `CastSkillReq`) to `combat.CastAsync(session, cast)` `[VERIFIED: src/Ro3Emu.Server/Game/Messages/CharacterMessages.cs:62-74]`.
   - `SkillCastingService.CastCoreAsync` calls `ValidateTarget(s, row.Value, req, origin, ...)` `[VERIFIED: src/Ro3Emu.Server/Game/Combat/SkillCastingService.Casting.cs:129-130]`.
   - `ValidateTarget` looks up the target exclusively in native `World`:
     ```csharp
     // src/Ro3Emu.Server/Game/Combat/SkillCastingService.Casting.cs:462,538-550
     internal MonsterUnit? FindMonster(long sceneId, long uid) => _world.Map(sceneId).WithUid(uid).OfType<MonsterUnit>().FirstOrDefault(m => !m.Dead);
     ...
     var monster = FindMonster(s.WorldScene, req.TargetId);
     ...
     if (release == 1)
     {
         if (monster != null && CanHitMonster(s, monster) && Relation(row, false, race: monster.Template.Race)) targetPosition = monster.Pos;
         ...
         else return ErrorCodes.SkillTargetInvalid; // 3022
     }
     ```
   - Because `req.TargetId` is a `HybridUid` not present in `_world.Map(sceneId)`, `monster` is `null`, `ValidateTarget` returns `ErrorCodes.SkillTargetInvalid` (`3022`, `[VERIFIED: src/Ro3Emu.Server/Game/Core/ErrorCodes.cs:397]`), and `RefuseCastAsync` sends `31102` `CastSkillRsp { Result = 3022 }` + `31103` `SkillEndNotify { Type = Interrupted, Result = 3022 }` `[VERIFIED: src/Ro3Emu.Server/Game/Combat/SkillCastingService.Casting.cs:320-332]`.
4. **How RO3 chooses normal-attack `SkillId` per job/weapon:**
   `SkillService.CurrentAttack(session)` (`src/Ro3Emu.Server/Game/Character/SkillService.cs:591-608`) resolves the active normal attack row from `JobAttackConfig` (weapon subtype + mount + career chain), falling back to `NormalAttack(p.Career)` (`JobConfig._kSkillNormalID[0]`, default `1000001` `[VERIFIED: src/Ro3Emu.Server/Game/Character/SkillService.cs:80-92]`). `SkillConfig.IsNormalAttack(GameData)` returns `true` when `_iIsNormalAtk == 1` OR when `Id` is in `JobAttackConfig` (which covers Archer's `1300001` where `_iIsNormalAtk == 0` `[VERIFIED: src/Ro3Emu.Server/Data/Config/Tables/SkillConfig.cs:45-50]`). Under synthetic test data (`SkillConfig.json` absent), fall back to `req.SkillId == skills.CurrentAttack(session)` (`1000001`).

---

### Deep Dive 2: Exact `PACKETVER 20200401` rAthena Combat Packets

All server→client (`ZC_*`) struct layouts below were verified verbatim against the preprocessed rAthena `PACKETVER 20200401` structs in `c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt` and `struct_lengths_20200401.txt` / `c:\Ragnarok3\ro3emu-hibrido-data\rathena\packet_lengths_20200401.txt`.

#### Outbound (RO3Emu → rAthena Map Server)

| Packet ID | Name | Size | Wire Layout (LE) | Provenance & Notes |
|-----------|------|------|------------------|--------------------|
| **`0x0437`** | `CZ_REQUEST_ACT2` (`clif_parse_ActionRequest`) | **7 B** | `[0..1]` `uint16 0x0437`<br>`[2..5]` `uint32 targetID`<br>`[6]` `uint8 action` (`0` single attack, `7` continuous attack) | `[VERIFIED: ro3-rathena-bridge/PacketTable/pp_packetdb_out.txt:13186]` `packetdb_addpacket(0x0437,7,clif_parse_ActionRequest,2,6,0);`. **Note:** `packet_lengths_20200401.txt:748` says `0x0437 5` because `gen.exe` did not include `clif_shuffle.hpp` (same reason `0x035F` says `6` there while live `PACKETVER 20200401` uses `0x035F` = 5 B `WalkToXY`). **`[ASSUMED]` for `PACKETVER 20200401` active shuffle table & action `0`/`7`:** Claude MUST confirm `0x0437` and `action` byte values in `C:\Ragnarok\2_Server\src\map\clif_shuffle.hpp` and `clif.cpp` (`clif_parse_ActionRequest`). |
| **`0x00B2`** | `CZ_RESTART` (`clif_parse_Restart`) | **3 B** | `[0..1]` `uint16 0x00B2`<br>`[2]` `uint8 type` (`0` = respawn at save point; `1` = char select — NEVER send `1`) | `[VERIFIED: ro3-rathena-bridge/PacketTable/pp_packetdb_out.txt:12098]` `packetdb_addpacket(0x00b2,3,clif_parse_Restart,2,0);`. **`[ASSUMED]` for `type=0`:** Claude confirm `clif_parse_Restart` in `clif.cpp`. |

#### Inbound (rAthena Map Server → RO3Emu)

| Packet ID | Name | Size | Wire Layout (LE) | Provenance & Exact C Struct |
|-----------|------|------|------------------|-----------------------------|
| **`0x08C8`** | `PACKET_ZC_NOTIFY_ACT` / `packet_damage` | **34 B** | `[0..1]` `int16 packetType`<br>`[2..5]` `uint32 srcID`<br>`[6..9]` `uint32 targetID`<br>`[10..13]` `uint32 serverTick`<br>`[14..17]` `int32 srcSpeed` (`attackMT`, ms)<br>`[18..21]` `int32 dmgSpeed` (`attackedMT`, ms)<br>`[22..25]` `int32 damage`<br>`[26]` `uint8 isSPDamage`<br>`[27..28]` `int16 div` (`count`)<br>`[29]` `uint8 type` (`action`)<br>`[30..33]` `int32 damage2` (`leftDamage`) | `[VERIFIED: ro3-rathena-bridge/PacketTable/pp_out.txt:21550,22962-22984,28785-28798]` & `[VERIFIED: ro3emu-hibrido-data/rathena/packet_lengths_20200401.txt:885]` (`0x08C8 34`). Supersedes `0x008A` / `0x02E1` in `PACKETVER 20200401` (`damageType = 0x8c8`). |
| **`0x0977`** | `packet_monster_hp` | **14 B** | `[0..1]` `int16 PacketType`<br>`[2..5]` `uint32 GID`<br>`[6..9]` `int32 HP`<br>`[10..13]` `int32 MaxHP` | `[VERIFIED: ro3-rathena-bridge/PacketTable/pp_out.txt:21720,22017-22022]` & `[VERIFIED: ro3emu-hibrido-data/rathena/packet_lengths_20200401.txt:959]` (`0x0977 14`). |
| **`0x0080`** | `PACKET_ZC_NOTIFY_VANISH` | **7 B** | `[0..1]` `int16 packetType`<br>`[2..5]` `uint32 gid`<br>`[6]` `uint8 type` (`0` out of sight, `1` died, `2` logout, `3` teleport, `4` trick dead) | `[VERIFIED: ro3-rathena-bridge/PacketTable/pp_out.txt:27976-27981]` & `[VERIFIED: src/Ro3Emu.Server/Rathena/RathenaPlayer.cs:398-402]`. Already in `RoPacketTable.Manual`. |
| **`0x00B0`** | `PACKET_ZC_PAR_CHANGE` | **8 B** | `[0..1]` `int16 PacketType`<br>`[2..3]` `uint16 varID`<br>`[4..7]` `int32 count` | `[VERIFIED: ro3-rathena-bridge/PacketTable/pp_out.txt:21847-21852]` & `[VERIFIED: ro3emu-hibrido-data/rathena/packet_lengths_20200401.txt:58]` (`0x00B0 8`). |
| **`0x00B1`** | `PACKET_ZC_LONGPAR_CHANGE` | **8 B** | `[0..1]` `int16 PacketType`<br>`[2..3]` `uint16 varID`<br>`[4..7]` `int32 amount` | `[VERIFIED: ro3-rathena-bridge/PacketTable/pp_out.txt:21854-21859]` & `[VERIFIED: ro3emu-hibrido-data/rathena/packet_lengths_20200401.txt:59]` (`0x00B1 8`). |
| **`0x00B3`** | `PACKET_ZC_RESTART_ACK` | **3 B** | `[0..1]` `int16 packetType`<br>`[2]` `uint8 type` | `[VERIFIED: ro3-rathena-bridge/PacketTable/pp_out.txt:27970-27974]` & `[VERIFIED: ro3emu-hibrido-data/rathena/packet_lengths_20200401.txt:61]` (`0x00B3 3`). |
| **`0x0148`** | `PACKET_ZC_RESURRECTION` | **8 B** | `[0..1]` `int16 packetType`<br>`[2..5]` `uint32 gid`<br>`[6..7]` `int16 type` | `[VERIFIED: ro3-rathena-bridge/PacketTable/pp_out.txt:28331-28336]` & `[VERIFIED: ro3emu-hibrido-data/rathena/packet_lengths_20200401.txt:196]` (`0x0148 8`). |
| **`0x0139`** | `PACKET_ZC_ATTACK_FAILURE_FOR_DISTANCE` | **16 B** | `[0..1]` `int16 PacketType`<br>`[2..5]` `uint32 targetAID`<br>`[6..7]` `int16 targetXPos`<br>`[8..9]` `int16 targetYPos`<br>`[10..11]` `int16 xPos`<br>`[12..13]` `int16 yPos`<br>`[14..15]` `int16 currentAttRange` | `[VERIFIED: ro3-rathena-bridge/PacketTable/pp_out.txt:26912-26921]` & `[VERIFIED: ro3emu-hibrido-data/rathena/packet_lengths_20200401.txt:183]` (`0x0139 16`). |
| **`0x013A`** | `PACKET_ZC_ATTACK_RANGE` | **4 B** | `[0..1]` `int16 PacketType`<br>`[2..3]` `int16 currentAttRange` | `[VERIFIED: ro3-rathena-bridge/PacketTable/pp_out.txt:21877-21881]` & `[VERIFIED: ro3emu-hibrido-data/rathena/packet_lengths_20200401.txt:184]` (`0x013A 4`). |

**`RoPacketTable.Manual` update required:** Currently `RoPacketTable.Manual` (`src/Ro3Emu.Server/Rathena/RathenaProtocol.cs:32-70`) does NOT include `0x08C8`, `0x0977`, `0x00B0`, `0x00B1`, `0x00B3`, `0x0139`, `0x013A`, or `0x0148`. Add them to `Manual()` so both live streams and `RoPacketTable.Empty` unit tests frame them deterministically.

#### Enum Values to Confirm Against `C:\Ragnarok\2_Server\src\map\` (`[ASSUMED]`)

Claude MUST verify these enum constants in `C:\Ragnarok\2_Server\src\map\clif.hpp`, `clif.cpp`, `map.hpp`, and `pc.cpp`:
1. **`0x08C8` `type` (`e_damage_type` in `clif.hpp`):**
   - Combat damage types to render: `0` (`DMG_NORMAL`), `4` (`DMG_ENDURE`), `5` (`DMG_SPLASH`), `6` (`DMG_SKILL`), `7` (`DMG_REPEAT`), `8` (`DMG_MULTI_HIT` — e.g. Double Attack), `9` (`DMG_MULTI_HIT_ENDURE`), `10` (`DMG_CRITICAL`), `11` (`DMG_LUCY_DODGE` — Lucky Dodge / Perfect Dodge), `13` (`DMG_MULTI_HIT_CRITICAL`).
   - Non-combat action types to **IGNORE**: `1` (pickup item), `2` (sit down), `3` (stand up).
   - Confirm how miss/flee is encoded in `clif_damage` (`damage == 0 && damage2 == 0` vs negative damage) and how dual-wield (`damage` + `damage2`, relevant for `admin`/`PancadaSan` Assassin Cross!) sets `div` and `type`.
2. **`0x00B0` `varID` (`SP_*` in `map.hpp`):**
   - `SP_HP = 5`, `SP_MAXHP = 6`, `SP_SP = 7`, `SP_MAXSP = 8`.
3. **Player death & respawn packet sequence (`pc_dead`, `pc_respawn`, `clif_parse_Restart` in `pc.cpp`/`clif.cpp`):**
   - Confirm whether `pc_dead` sends `0x00B0 (SP_HP=0)` and/or `0x0080 (aid, type=1)` to `SELF`.
   - Confirm whether `0x00B2 (type=0)` triggers `0x00B0 (SP_HP>0)` + `0x0091` (even when save point is on the same map) + `0x0148` (`ZC_RESURRECTION`) and/or `0x00B3` (`ZC_RESTART_ACK`).

---

### Deep Dive 3: Outbound Interception & Arrival-Stop Race (`COMB-01`)

1. **Interception point — `CombatService` thin delegates:**
   - `CombatService.Lock(GameSession s, LockEnemyReq req)` (`CombatService.cs:554-558`): keep `s.Combat.LockTarget = req.EnemyId;`, then call `HybridLock?.Invoke(s, req.EnemyId);`.
   - `CombatService.CastAsync(GameSession s, CastSkillReq request)` (`CombatService.cs:118`):
     If `HybridCast is { } hybrid && await hybrid(s, request)` return immediately — `SkillCastingService.CastAsync`, `ValidateTarget`, `StartCastAsync`, `AttackLoop`, and native damage/costs/cooldowns **never execute**.
   - `CombatService.InterruptAsync(GameSession s, SkillInterruptReq? req = null)` (`CombatService.cs:119`):
     If `HybridInterrupt is { } hybrid && await hybrid(s, req)` return immediately.
   - `CombatService.RegenAsync(GameSession s)` (`CombatService.cs:1249`):
     At top: `if (HybridOwnsCombat?.Invoke(s) == true) return;` so native RO3 5-second regeneration never fights rAthena's authoritative HP/SP.
2. **Inside `HybridCombat.TryCastAsync(GameSession s, CastSkillReq req)`:**
   - If `s.Account is not { } account || link.Player(account) is not { } player`: return `false` (non-hybrid fallback).
   - If `s.Role == null || s.Dead || s.SceneLoading`: call `combat.RefuseCastAsync(s, req, ErrorCodes.SkillBadState, 0)` and return `true`.
   - **Normal attack check:** `bool isNormal = SkillConfig.Get(data, req.SkillId) is { } row ? row.IsNormalAttack(data) : req.SkillId == skills.CurrentAttack(s);`
     - If `!isNormal`: in Phase 2 (active RO1 skills are Phase 6), refuse with `ErrorCodes.FeatureUnavailable` (or `ErrorCodes.SkillTargetInvalid`) via `combat.RefuseCastAsync` so native RO3 active skills do not spend SP or apply fake buffs. Return `true`.
   - **Target validation:** If `!HybridUid.IsHybrid(req.TargetId)` or `!mirror.TryGetAliveMonster(account, HybridUid.ToAid(req.TargetId), out var target)`:
     refuse with `ErrorCodes.SkillTargetInvalid` and return `true`.
   - **Acknowledge RO3 client cast request:** Send `CastSkillRsp { Result = 0, SessionId = combat.NextSessionId(), IsAutoCast = req.IsAutoCast }` on `CombatService.UseSkill` (`31102`) so the client clears `SetLocalSkillCacheInfo` (`SkillCastingService.Casting.cs:927-928`).
   - **Send `0x0437` to rAthena (deduplicated):**
     Call `player.Attack(target.Aid, continuous: true)` (`0x0437`, 7 bytes, `action = 7`). If the player is already continuously attacking `target.Aid` (e.g. client held-key re-sends `31102` every 200 ms), throttle redundant `0x0437` frames (e.g. re-send only if target changed, player moved/interrupted, or >500 ms elapsed since last `0x0437` with no `0x08C8`).
3. **CRITICAL — Arrival-Stop `0x035F` Race & RO3-vs-RO1 Range Gap:**
   - In RO3, melee normal attack range is ~2.0–3.0 m (`_iDistanceMax` + `DamageRadius`), and the client sends `31102` while still walking and then sends `WalkReq { BStop = true }` ~13 ms later (`[VERIFIED: src/Ro3Emu.Server/Game/Combat/SkillCastingService.Casting.cs:492-494]`).
   - In rAthena, melee attack range is **1 cell** (= 1 m). When rAthena receives `0x0437` (action 7) from 2–3 cells away, `unit_attack` automatically walks the character into melee range (`unit_walktobl`) and begins swinging — **UNLESS** a `0x035F` (`CZ_REQUEST_MOVE2`) arrives right after, which **cancels** `unit_attack`!
   - **Fix (same pattern as `PortalHoldMs` in `RathenaPlayer.cs:48-49, 95`):**
     In `RathenaPlayer.Attack(uint targetAid, bool continuous)`, record `_attackFrom = currentCell` and `_attackHoldUntilMs = Environment.TickCount64 + AttackHoldMs` (e.g. 600 ms). In `FollowRo3(int x, int y, bool stop)`, ignore `stop: true` (or tiny drift `<= 2` cells from `_attackFrom`) while `now < _attackHoldUntilMs`; any deliberate walk away (`> 2` cells) clears `_attackHoldUntilMs` and immediately sends `0x035F` to cancel continuous attack in rAthena.
   - If rAthena sends `0x0139` (`ZC_ATTACK_FAILURE_FOR_DISTANCE`), log it and (if still targeting that AID) optionally issue a walk toward `(targetXPos, targetYPos)` or let the RO3 player step closer.

---

### Deep Dive 4: Inbound Combat Visuals & Monster Death (`COMB-02`)

1. **`HybridTickBatch` ordering (`HybridWorldMirror.cs:10-18, 229-249`):**
   Extend `HybridTickBatch` with `UseSkills` (`List<UseInSkillInfo>`), `SkillHits` (`List<SkillHitInfo>`), `AttrChanges` (`List<AOIAttrChange>`), and `StateChanges` (`List<EntityBase>`).
   Emit in exact visual order in `SendBatchAsync`:
   1. Re-entered `Leaves` (`31037`) if any
   2. `Enters` / immediate `Leaves` (`31037`)
   3. `Moves` (`31081`) & `Faces` (`31014`)
   4. `UseSkills` (`31100`) — swing animations first
   5. `SkillHits` (`31101`) — floating damage/crit/miss tied by matching `SessionId` & `RootCtxGuid`
   6. `AttrChanges` (`31048`) — updated mob HP/MaxHP
   7. `StateChanges` (`31049`) — mob `EntityState.Dead`
   Because rAthena often delivers `0x08C8` + `0x0977` + `0x0080(type=1)` in a single TCP read, batch ordering guarantees the client always sees swing → damage number → HP 0 → death animation!
2. **`0x08C8` → `31100` (`UseInSkillInfo`) + `31101` (`SkillHitInfo`):**
   - Send directly via `session.SendGameAsync(CombatService.UseInSkill, ...)` and `session.SendGameAsync(CombatService.SkillHit, ...)` — do **NOT** call `SkillCastingService.SendCastTimelineAsync` or `SendMonsterTimelineAsync`, because those reject missing `SkillConfig` rows (breaking synthetic tests) and expect shared `World` `MonsterUnit` instances `[VERIFIED: src/Ro3Emu.Server/Game/Combat/SkillCastingService.Protocol.cs:210-217,258-264]`.
   - **Damage / HitResult / Split mapping (`MG_Skill.proto:6-18, 142-179` `[VERIFIED: src/Ro3Emu.Server/Protos/romsg/MG_Skill.proto:6-18,142-179]`):**
     - `long dmg = Math.Max(0L, ev.Damage) + Math.Max(0L, ev.Damage2);`
     - `bool miss = ev.Action == 11 || dmg <= 0;`
     - `DamageHitResult hitResult = miss ? DamageHitResult.Miss : ev.Action is 10 or 13 ? DamageHitResult.Critical : DamageHitResult.Normal;`
     - `int split = miss ? 1 : Math.Max(1, ev.Div > 1 ? ev.Div : (ev.Damage > 0 && ev.Damage2 > 0 ? 2 : 1));`
     - `UseInSkillInfo`: `SrcID`, `SkillID`, `TargetId`, `TargetPos`, `Face`, `SessionId = sid`, `ChantMs = 0`, `SkillMs = Math.Clamp(ev.SrcSpeed > 0 ? ev.SrcSpeed : 500, 150, 2000)`, `StartTime = now`, `PlayAct = true`.
     - `SkillHitInfo`: `SrcID`, `SkillId`, `ShowPoint` (`combat.HitEffect(scriptShow)` for player, `CombatService.DefaultHitEffect = 1000002` for mob `[VERIFIED: src/Ro3Emu.Server/Game/Combat/CombatService.cs:81,571-582]`), `Split = split`, `SessionId = sid`, `RootCtxGuid = sid`, `SrcElement = 1` (or mob element), `Dsts = { new DamageInfo { DstID, Damage = miss ? 0 : dmg, DamageType = DamageType.Damage, HitResult = hitResult, DstElement, IsDead } }`.
   - **Mob `SkillID` fallback:** Use `monsters.Template((int)mob.TemplateId)?.NormalSkill` when `> 0`; fallback to Poring's `NormalSkill` if loaded, else `1000001`.
3. **`0x0977` (`ZC_NOTIFY_MONSTER_HP`) → `31048` (`AOIAttrChange`):**
   - Update `MirroredUnit.Hp` and `MirroredUnit.MaxHp`.
   - **Send BOTH `Idx = 101` (`MaxHp`) AND `Idx = 2000` (`Hp`)** in `AOIAttrChange`! Unhurt mobs enter via `0x09FE`/`0x09FF` with `Hp = -1, MaxHp = -1`, which `HybridWorldMirror` initializes to `UnknownHp = 100` `[VERIFIED: src/Ro3Emu.Server/Rathena/HybridWorldMirror.cs:34,138-139]`. Sending only `2000` without `101` causes the RO3 HP bar to clamp against `100` instead of the mob's real RO1 `MaxHp`.
4. **`0x0080` (`ZC_NOTIFY_VANISH`) with `VanishType == 1` (Mob Died):**
   - Look at `MonsterService.KillAsync` (`src/Ro3Emu.Server/Game/Combat/MonsterService.cs:1043-1075`) and `MonsterUnit.StateChange()` (`src/Ro3Emu.Server/Maps/MonsterUnit.cs:231-239`):
     1. If `m.Moving`: emit `BuildMoveStop(m, now)` so the dying mob does not slide.
     2. Set `m.Dead = true; m.Hp = 0; m.Moving = false;` and set `m.CorpseRemoveMs = now + corpseDelayMs` (where `corpseDelayMs` reads `NPCConfig.Get(data, m.TemplateId)?.BodyRemainTime`, clamped to `1500..2500 ms`, default `2000 ms`).
     3. Emit `31048` (`AOIAttrChange` with `Idx = 2000, Data = 0`) + `31049` (`EntityBase` with `Uuid = (ulong)m.Uid`, `NotifyType = Base`, `State = EntityState.Dead`, `EntityTemplateID = (ulong)m.TemplateId`, `EntityCamp = m.Camp`, `ElementType = m.Element`).
     4. On subsequent `HybridSync.Tick()`, `HybridWorldMirror.TickCorpses(session, batch)` removes expired corpses and adds `(ulong)m.Uid` to `batch.Leaves` (`31037` `LeaveAoi`).
     5. While dead (awaiting corpse removal), `TryGetAliveMonster` excludes the unit so the player cannot target a corpse; if a warp/disconnect/same-AID re-entry occurs, immediately drop the corpse entry and emit `LeaveAoi` if live.
   - For `VanishType != 1` (`0` out of sight, `2` logout, `3` teleport): keep immediate `31037` `LeaveAoi` as in Phase 1.

---

### Deep Dive 5: Player Vitals, Death & Respawn (`COMB-03`)

1. **Authoritative RO1 Player Vitals (`0x00B0` `ZC_PAR_CHANGE`):**
   - `RathenaPlayer` parses `0x00B0` (`varId = Pkt.U16(d, 2)`, `value = Pkt.I32(d, 4)`) and queues `PlayerParChangeEvent(varId, value)` for `SP_HP (5)`, `SP_MAXHP (6)`, `SP_SP (7)`, `SP_MAXSP (8)` (and can also pass through other `varId`s cleanly for Phase 3).
   - `HybridCombat` maintains per-account `HybridVitals(long Hp, long MaxHp, long Sp, long MaxSp, bool HasHp, bool HasMaxHp, bool HasSp, bool HasMaxSp)` on `GameLoop`.
   - **Prevent RO3 `MaxHp`/`MaxSp` clamping:** Add a thin nullable delegate on `CharacterService`:
     ```csharp
     public Func<GameSession, (long Hp, long MaxHp, long Sp, long MaxSp)?>? HybridVitals { get; set; }
     ```
     In `CharacterStatsService.ApplyHpSp` (`src/Ro3Emu.Server/Game/Character/CharacterStatsService.cs:139-144`), when `character.HybridVitals?.Invoke(session) is { } v`:
     - Set `sheet[MaxHp] = v.MaxHp; sheet[MaxSp] = v.MaxSp; sheet[Hp] = Math.Clamp(v.Hp, 0, v.MaxHp); sheet[Sp] = Math.Clamp(v.Sp, 0, v.MaxSp);`
     - When `0x00B0` updates vitals on `GameLoop`: update `session.CurrentHp`/`session.CurrentSp`, update `session.EntityProperties` via `character.Refresh(session)`, and (if `!session.SceneLoading && !session.HoldsOwn(CharacterService.AoiAttrChange)`) send `31008` (`OnePropertyChange`) and `31048` (`AOIAttrChange`) carrying `101` (`MaxHp`), `2000` (`Hp`), `102` (`MaxSp`), `2001` (`Sp`).
     - When `Scene.Loaded` (`30005`) fires: flush latest vitals (and if player entered dead, send `30112` `BDead = true`).
2. **Player Death Detection & Notification:**
   - Triggered when `0x00B0` sets `SP_HP == 0` (while `MaxHp > 0` and `!session.Dead`) OR when `0x0080` arrives with `Aid == player.Character.AccountId && VanishType == 1`.
   - Exact RO3 sequence (matching `CombatService.cs:957-976, 1031-1048` `[VERIFIED: src/Ro3Emu.Server/Game/Combat/CombatService.cs:957-976,1031-1048]`):
     1. Set `session.Dead = true; session.CurrentHp = 0; session.Attack = null;` and clear hybrid continuous attack state.
     2. Send `31008` + `31048` (`Hp = 0`).
     3. Send `31024` (`WorldCoreService.LifeStatus`): `PlayerLifeStatusNotify { EntityId = role.Id, PlayerLifeStatus = EPlayerLifeStatus.Dead }` (`MG_Common.proto:587-593`).
     4. Send `31049` (`CombatService.EntityBaseChange`): `EntityBase { Uuid = (ulong)role.Id, EntityTemplateID = (ulong)role.Career, EntityCamp = 1, State = EntityState.Dead, PlayerLifeStatus = EPlayerLifeStatus.Dead, NotifyType = EntityBase.Types.NotifyType.Base }`.
     5. Send `30112` (`CombatService.ReviveInfo`): `SyncClientPlayerReviveInfoNtf { BDead = true, ReviveTime = loop.NowSec + 30, SceneEntry = session.SceneEntry }`.
3. **Player Respawn (`31013` → `0x00B2` → rAthena Save Point):**
   - `WorldMessages.cs:36-64, 180` routes `31013` (`EntityReliveReq`) to `CombatService.ReviveAsync(session, req)` `[VERIFIED: src/Ro3Emu.Server/Game/Messages/WorldMessages.cs:36-64,180]`.
   - Add `public Func<GameSession, EntityReliveReq, Task<bool>>? HybridRevive { get; set; }` on `CombatService.ReviveAsync`:
     - If `!session.Dead`: reply `31013` `EntityReliveAck { Result = ErrorCodes.TargetAlive, EntityID = (ulong)role.Id }` and return `true`.
     - If `session.Dead`: call `player.Restart(type: 0)` (sends 3-byte `0x00B2 { type = 0 }`) and reply `31013` `EntityReliveAck { Result = 0, EntityID = (ulong)role.Id }`. Do **NOT** locally set `session.Dead = false` or teleport to RO3's `map.Revive`!
   - Also gate `WorldCoreService.ItemReviveAsync` (`31019`, `WorldCoreService.Revive.cs:119`) with `if (_combat.HybridOwnsCombat?.Invoke(s) == true)` → refuse with `ErrorCodes.FeatureUnavailable` so RO3 bag items are not consumed.
   - **rAthena Respawn Completion (`0x00B0 SP_HP > 0` / `0x0148 ZC_RESURRECTION` / `0x0091 ZC_NPCACK_MAPMOVE`):**
     - When `session.Dead == true` and `0x00B0` restores `SP_HP > 0` OR `0x0148` arrives for `Character.AccountId`:
       1. Set `session.Dead = false;` immediately on `GameLoop` (crucially, **before** any `PlayerWarpedEvent` `0x0091` in the same tick runs `ApplyWarpAsync` → `EnterSceneAsync`, so `SelfEntity` on the destination map already carries `State = Alive`!).
       2. If `!session.SceneLoading`: send `31024` (`Alive`), `31049` (`Alive`), `31008`+`31048` (restored RO1 HP/SP), and `30112` (`SyncClientPlayerReviveInfoNtf { BDead = false, SceneEntry = session.SceneEntry }`).
       3. If `session.SceneLoading` (mid-warp to save point): mark `pendingReviveClear = true` and emit `30112` (`BDead = false`) in `OnSceneLoadedAsync` after `30005` so the client is guaranteed to dismiss the death UI overlay.

---

### Deep Dive 6: Code-Shape & Hook-Order Constraints

Verified from `CodeShapeTests.cs` `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:14-41]` and current source files:

| Class | Current Ctor Deps | Limit | Current Lines (Game/) | Limit | Phase 2 Impact |
|-------|-------------------|-------|----------------------|-------|----------------|
| `CombatService` | 12 | 15 (soft) / 20 (hard) | **2,490** (15 files) | 2,500 | **0 new ctor deps**, single `IHybridCombat? Hybrid` property + compact 1-line guards (**+4..+8 lines**, safe: `<= 2,498 <= 2,500`) |
| `SkillCastingService` | 13 | 15 / 20 | 2,222 (9 files) | 2,500 | **0 changes needed** if intercepted at `CombatService.CastAsync`/`InterruptAsync`! |
| `WorldCoreService` | **19** | 20 (hard) | 1,071 (6 files) | 2,500 | **0 new ctor deps**, **~2 lines** in `ItemReviveAsync` reading existing `_combat.HybridOwnsCombat` |
| `CharacterStatsService` | 4 | 15 / 20 | 545 (2 files) | 2,500 | **0 new ctor deps**, **~8 lines** reading `character.HybridVitals` |
| `HybridSync` | 8 | 15 / 20 | Outside `Game/` | — | +1 dep (`HybridCombat`) → **9 deps** (well under 15) |
| `HybridCombat` (NEW) | ~8–9 | 15 / 20 | Outside `Game/` | — | (`RathenaLink`, `HybridWorldMirror`, `CombatService`, `CharacterService`, `SkillService`, `MonsterService`, `GameData`, `GameLoop`, `TimeProvider`, `ILogger<HybridCombat>` = **10 deps**, well under 15) |

**`HookOrderTests` safety:** `HookOrderTests` runs with `TestServer.StartSyntheticAsync()` where `RathenaLink.Enabled == false` `[VERIFIED: tests/Ro3Emu.Tests/HookOrderTests.cs:20-44]`. Because `HybridSync.Initialize()` returns immediately when `!link.Enabled` `[VERIFIED: src/Ro3Emu.Server/Rathena/HybridSync.cs:24]`, and all new wiring uses nullable `Func`/`Action` delegate properties (NOT `OrderedHook`/`AsyncHook`/`List<Delegate>`), `HookOrderTests` and `ExposedHookLists = 0` are 100% unaffected.

---

## Don't Hand-Roll

| Problem | Don't Build | Use Instead | Why |
|---------|-------------|-------------|-----|
| RO1 combat formulas (ATK, DEF, HIT/FLEE, CRIT, ASPD, Double Attack, element) | Local damage/hit/crit calculation in RO3Emu | rAthena `0x08C8` (`ZC_NOTIFY_ACT`) + `0x0977` (`ZC_NOTIFY_MONSTER_HP`) | Core hybrid invariant (`BRIEF.md`); avoids duplicating pre-renewal math and drifting from rAthena. |
| Auto-attack timer loop in RO3Emu | Reusing or cloning `CombatService`'s `AttackLoop` | rAthena continuous attack `0x0437` (`action = 7`) | rAthena natively paces swings by exact RO1 `amotion`/`adelay`, handles target movement, and stops cleanly on death/walk. |
| Native `World` registration of mirrored mobs | Adding `MonsterUnit` stubs to `World.Map(sceneId)` | Per-session `HybridWorldMirror` + `HybridCombat` delegates | Putting hybrid mobs into `World` activates native `MonsterService` AI, aggro, leashing, rewards, and cross-session leakage. |
| Custom RO3 combat packet serialization | Raw byte encoding of RO3 packets | Existing `Romsg` protobuf types (`UseInSkillInfo`, `SkillHitInfo`, `DamageInfo`, `AOIAttrChange`, `EntityBase`, `PlayerLifeStatusNotify`, `SyncClientPlayerReviveInfoNtf`, `EntityReliveAck`) | Already compiled and battle-tested in RO3Emu. |
| Local revive destination lookup | Teleporting to `worldData.Map(scene).Revive` on `31013` | `0x00B2` (`CZ_RESTART` type 0) → rAthena `0x0091` + `0x00B0` + `0x0148` | rAthena owns the character's RO1 save point (e.g. Prontera Kafra) and pre-renewal 50% HP respawn rule. |

---

## Common Pitfalls

### Pitfall 1: Arrival-Stop `0x035F` Cancelling `0x0437` Continuous Attack
**What goes wrong:** Player clicks a Poring from 6 m away; the RO3 client walks to 2.5 m, sends `31102` (`CastSkillReq`), and 13 ms later sends `WalkReq { BStop = true }`. Forwarding that stop as `0x035F` to rAthena immediately cancels rAthena's `unit_attack` / `unit_walktobl` approach, so the character stands next to the Poring without swinging.
**How to avoid:** Add an `AttackHoldMs` (e.g., 600 ms) / `AttackHoldCells` (2 cells) guard in `RathenaPlayer.FollowRo3`, mirroring the proven `PortalHoldMs` pattern (`RathenaPlayer.cs:48-49, 95`). Any deliberate walk away (`> 2` cells) clears the hold and sends `0x035F` to cancel the attack.
**Warning signs:** `0x0437` is sent in logs, followed within 50 ms by `0x035F` to nearly the same cell, and zero `0x08C8` packets arrive.

### Pitfall 2: `0x08C8` Carries Non-Combat Actions (`1` Pickup, `2` Sit, `3` Stand)
**What goes wrong:** Treating every `0x08C8` packet as an attack causes sitting down, standing up, or looting to play a sword swing and pop a "MISS" floating text on the player!
**How to avoid:** Explicitly allow-list attack `type` values (`0, 4, 5, 6, 7, 8, 9, 10, 11, 13` — confirmed against `clif.hpp`) and ignore `1, 2, 3`.
**Warning signs:** Sitting or picking up triggers `31100`/`31101` with `TargetId == 0` or `SrcID == TargetId`.

### Pitfall 3: `0x0977` Updating `2000` (Hp) Without `101` (MaxHp)
**What goes wrong:** Unhurt RO1 mobs arrive via `0x09FE`/`0x09FF` with `Hp = -1, MaxHp = -1`, so `HybridWorldMirror` initially sets `MaxHp = 100, Hp = 100`. On the first hit, `0x0977` reveals the real `HP = 45, MaxHP = 50` (or `HP = 4900, MaxHP = 5000`). Sending only `Idx = 2000` in `31048` makes the RO3 HP bar display wrong proportions (e.g. full bar at 4900/100 or 90% at 45/100).
**How to avoid:** Always emit both `AoIProperty { Idx = 101, Data = maxHp, BaseData = maxHp }` and `AoIProperty { Idx = 2000, Data = hp, BaseData = hp }` in `31048` on `0x0977`.

### Pitfall 4: Player RO1 MaxHP Clamped to RO3 Lv1 Novice MaxHP
**What goes wrong:** `CharacterStatsService.SetHpSpAsync` clamps `session.CurrentHp` to `stats[MaxHp]`. On `admin` (`PancadaSan`, Lv99 Assassin Cross with thousands of RO1 HP) or even a Lv10 Novice, RO3's unbridged stat sheet computes a tiny `MaxHp`, truncating the player's HP bar and breaking `0x00B0` sync.
**How to avoid:** Wire `CharacterService.HybridVitals` into `CharacterStatsService.ApplyHpSp` so `101`/`102`/`2000`/`2001` reflect rAthena's authoritative `0x00B0` values, and skip `CombatService.RegenAsync` in hybrid mode.

### Pitfall 5: `0x0080` Type `1` Sending Immediate `LeaveAoi` (No Death Animation)
**What goes wrong:** Phase 1's `HybridWorldMirror.OnUnitVanished` immediately deletes the unit and sends `31037` `LeaveAoi`. On `VanishType == 1` (mob died), the monster pops out of existence instantaneously instead of falling over.
**How to avoid:** On `VanishType == 1`, stop movement, send `31048` (`Hp = 0`) + `31049` (`EntityState.Dead`), keep the dead unit only as a timed corpse (~2 s / `BodyRemainTime`), and emit `31037` `LeaveAoi` when the corpse timer expires on `GameLoop`.

### Pitfall 6: Dual-Wield Left-Hand Damage (`damage2`) and Synthetic Test `SkillConfig` Gate
**What goes wrong:** (a) Ignoring `damage2` at offset 30 of `0x08C8` drops half of `PancadaSan`'s (Assassin Cross) damage numbers. (b) Calling `SkillCastingService.SendCastTimelineAsync` silently drops `31100` under synthetic test data because `SkillConfig.json` is absent in `tests/Ro3Emu.Tests/Fixtures/GameData/config/`.
**How to avoid:** Sum `Math.Max(0, damage) + Math.Max(0, damage2)` (with `Split = 2` when both hands hit), and emit `31100`/`31101` directly via `session.SendGameAsync` from `HybridWorldMirror`/`HybridCombat`.

### Pitfall 7: `CombatService` Exceeding 2,500 Lines (`CodeShapeTests`)
**What goes wrong:** Putting hybrid combat translation logic (or even 6 separate delegate properties) inside `CombatService.cs` pushes `CombatService*.cs` (currently **2,490 lines**, only 10 lines of headroom) over `MaxGameClassLines = 2500`, failing `NoGameClassExceeds2500Lines`.
**How to avoid:** Keep all hybrid logic in `src/Ro3Emu.Server/Rathena/HybridCombat.cs` implementing `IHybridCombat` (`Game/Combat/IHybridCombat.cs`), and add only a single `public IHybridCombat? Hybrid { get; set; }` property plus compact 1-line forwarding guards (+4..+8 net lines total) to `CombatService.cs`.

---

## Code Examples

### 1. Parsing `0x08C8`, `0x0977`, `0x00B0`, `0x0148` in `RathenaPlayer.cs`

```csharp
// Source: ro3-rathena-bridge/PacketTable/pp_out.txt:21847-21852, 22017-22022, 22962-22984, 28331-28336, 28785-28798
case 0x08C8 when d.Length >= 34: // ZC_NOTIFY_ACT / packet_damage
    Enqueue(new CombatActionEvent(
        SrcId: Pkt.U32(d, 2), TargetId: Pkt.U32(d, 6), ServerTick: Pkt.U32(d, 10),
        SrcSpeed: Pkt.I32(d, 14), DmgSpeed: Pkt.I32(d, 18), Damage: Pkt.I32(d, 22),
        IsSpDamage: d[26] != 0, Div: Pkt.I16(d, 27), Action: d[29], Damage2: Pkt.I32(d, 30)));
    break;
case 0x0977 when d.Length >= 14: // packet_monster_hp
    Enqueue(new MonsterHpEvent(Pkt.U32(d, 2), Pkt.I32(d, 6), Pkt.I32(d, 10)));
    break;
case 0x00B0 when d.Length >= 8: // ZC_PAR_CHANGE
    Enqueue(new PlayerParChangeEvent(Pkt.U16(d, 2), Pkt.I32(d, 4)));
    break;
case 0x0148 when d.Length >= 8: // ZC_RESURRECTION
    Enqueue(new PlayerResurrectedEvent(Pkt.U32(d, 2), Pkt.I16(d, 6)));
    break;
case 0x0139 when d.Length >= 16: // ZC_ATTACK_FAILURE_FOR_DISTANCE
    Enqueue(new AttackRangeFailEvent(Pkt.U32(d, 2), Pkt.I16(d, 6), Pkt.I16(d, 8), Pkt.I16(d, 10), Pkt.I16(d, 12), Pkt.I16(d, 14)));
    break;
```

### 2. Outbound `0x0437` and `0x00B2` in `RathenaPlayer.cs`

```csharp
// CZ_REQUEST_ACT2 (0x0437, 7 B: packetType, uint32 targetID, uint8 action [0=single, 7=continuous])
public void Attack(uint targetAid, bool continuous = true)
{
    if (!Alive) return;
    long cur = Interlocked.Read(ref _lastWalk);
    if (cur >= 0) Interlocked.Exchange(ref _attackFrom, cur);
    Interlocked.Exchange(ref _attackHoldUntilMs, Environment.TickCount64 + AttackHoldMs);
    var p = Pkt.Make(7, 0x0437);
    Pkt.W32(p, 2, targetAid);
    p[6] = (byte)(continuous ? 7 : 0);
    Send(p);
}

// CZ_RESTART (0x00B2, 3 B: packetType, uint8 type [0=save point])
public void Restart(byte type = 0)
{
    if (!Alive) return;
    var p = Pkt.Make(3, 0x00B2);
    p[2] = type;
    Send(p);
}
```

### 3. Thin Delegate Interception in `CombatService.cs`

```csharp
// Source: matches SceneService.HybridOwnsTravel pattern (src/Ro3Emu.Server/Game/Core/SceneService.cs:540-550)
public Func<GameSession, bool>? HybridOwnsCombat { get; set; }
public Action<GameSession, long>? HybridLock { get; set; }
public Func<GameSession, CastSkillReq, Task<bool>>? HybridCast { get; set; }
public Func<GameSession, SkillInterruptReq?, Task<bool>>? HybridInterrupt { get; set; }
public Func<GameSession, EntityReliveReq, Task<bool>>? HybridRevive { get; set; }
```

---

## Assumptions Log

| # | Claim | Section | Risk if Wrong |
|---|-------|---------|---------------|
| A1 | In `PACKETVER 20200401` (`C:\Ragnarok\2_Server\src\map\clif_shuffle.hpp`), `CZ_REQUEST_ACT2` (`clif_parse_ActionRequest`) is packet `0x0437` (7 bytes, `targetID` at 2, `action` at 6) with `action = 0` (single) and `action = 7` (continuous). | Deep Dive 2 | Attacks silently ignored or disconnect map server; **Claude must verify in `clif_shuffle.hpp` / `clif.cpp` before coding.** |
| A2 | `0x08C8` `type` byte matches standard rAthena `e_damage_type` (`0` normal, `1` pickup, `2` sit, `3` stand, `4` endure, `5` splash, `6` skill, `7` repeat, `8` multi-hit, `9` multi-hit endure, `10` crit, `11` lucky dodge, `13` multi-hit crit), and miss/flee sends `damage == 0 && damage2 == 0`. | Deep Dive 2 & 4 | Wrong crit/miss visual or spurious swing animations on sit/pickup; **Claude must verify in `clif.hpp` / `clif_damage`.** |
| A3 | `0x00B0` (`ZC_PAR_CHANGE`) uses `SP_HP = 5`, `SP_MAXHP = 6`, `SP_SP = 7`, `SP_MAXSP = 8`. | Deep Dive 2 & 5 | Wrong stat mapped to HP/SP bars; **Claude must verify in `C:\Ragnarok\2_Server\src\map\map.hpp`.** |
| A4 | `CZ_RESTART` (`0x00B2`, `type = 0`) on a dead player triggers rAthena `pc_respawn` → `0x00B0` (`SP_HP > 0`) + `0x0091` (warp to save point, even on same map) and/or `0x0148` (`ZC_RESURRECTION`) / `0x00B3` (`ZC_RESTART_ACK`). | Deep Dive 2 & 5 | Player could stay stuck in `Dead` state or fail to warp on same-map respawn; **Claude must verify in `clif_parse_Restart` / `pc_respawn` (`clif.cpp` / `pc.cpp`).** |
| A5 | When RO3 client receives `31102` `CastSkillRsp { Result = 0 }` and `31100` (`UseInSkillInfo`) + `31101` (`SkillHitInfo`) arrive asynchronously ~30–100 ms later from rAthena's `0x08C8`, the client renders swings/damage smoothly without requiring an immediate synthetic `31100` on `31102` or a `31103` `SkillEndNotify`. | Deep Dive 3 & 4 | Client could freeze in cast state or re-spam `31102`; **Claude must verify live in the RO3 client and adjust `CastSkillRsp` / `SkillEndNotify` if needed.** |
| A6 | Sending `31100` and `31101` in the same `HybridTickBatch` (same tick, back-to-back) renders both the swing animation and the floating damage number on the RO3 client without dropping the hit reaction. | Deep Dive 4 | Floating damage or swing animation could be skipped if client expects a non-zero delay between `31100` and `31101`; **Claude verify live in-game.** |

---

## Open Questions (RESOLVED)

1. **Client auto-attack loop behavior when server drives `31100` from rAthena `0x08C8` — RESOLVED:**
   - What we know: In native RO3Emu, `SkillCastingService` sends `CastSkillRsp` + `UseInSkillInfo` (`31100`) immediately on `31102`, then repeats `31100` via `AttackLoop` on tick (`CombatService.cs:1182-1208`).
   - Resolution: `HybridCombat.TryCastAsync` replies `CastSkillRsp { Result = 0, SessionId = combat.NextSessionId(), IsAutoCast = req.IsAutoCast }` and deduplicates/throttles repeated `31102` requests for the same `ActiveTargetAid` (re-sending `0x0437` at most every 500 ms unless target changed or interrupted), while `TryInterruptAsync` always answers `31124` with `SkillInterruptResp` and forwards `req.NxtSkill`. Claude verifies live Unity client timing (Assumption A5) during Plan 02-02.
2. **Range gap when player clicks a mob from RO3's ~2.5 m reach vs RO1's 1-cell reach — RESOLVED:**
   - What we know: rAthena's `unit_attack` walks the rAthena character into melee range automatically if `0x035F` does not cancel it, sending `0x0087` (`ZC_NOTIFY_PLAYERMOVE`) back.
   - Resolution: `RathenaPlayer` arms a `TimeProvider`-backed `AttackHoldMs` (600 ms) / `AttackHoldCells` (2 cells) guard on `Attack()` so RO3's arrival `WalkReq { BStop = true }` never sends `0x035F` to cancel `unit_attack`, while deliberate walks `> 2` cells cancel immediately. Inbound `0x0139` (`AttackFailedDistanceEvent`) is parsed and debug-logged while RO3's mirrored mob movement naturally lets the client re-approach.

---

## Environment Availability

| Dependency | Required By | Available | Version | Fallback |
|------------|------------|-----------|---------|----------|
| `.NET SDK` (`dotnet`) | Build & unit/integration tests | ✓ | `11.0.101` | — |
| `packet_lengths_20200401.txt` & `pp_out.txt` | Packet struct verification | ✓ | `PACKETVER 20200401` | — |
| `FakeRathenaServer` loopback fixture | Automated Phase 2 tests (`dotnet test`) | ✓ | In-repo (`tests/Ro3Emu.Tests/Fixtures/FakeRathenaServer.cs`) | — |
| Live rAthena (`C:\Ragnarok\2_Server`) & RO3 Unity client (`C:\Games\Ragnarok3`) | Live UAT & `clif.cpp` verification | Local host (Claude / User) | Pre-renewal `20200401` | Synthetic loopback tests for CI |

---

## Security Domain

Personal, single-player, local-network deployment (`BRIEF.md`), with standard defensive hygiene:

### Applicable ASVS Categories
| ASVS Category | Applies | Standard Control |
|---------------|---------|------------------|
| V2 Authentication | No (already handled in Phase 0 / `SdkEndpoints`) | Existing rAthena `0x0064` check |
| V3 Session Management | Yes (session ownership on `GameLoop`) | Validate `session.Account`, `session.Role != null`, `sessions.IsWinner(session)` before sending or acting on combat packets |
| V4 Access Control | Yes (target isolation) | Only accept `HybridUid.IsHybrid(req.TargetId)` that exists in that session's own `HybridWorldMirror` alive-monster map; reject NPCs and corpses |
| V5 Input Validation | Yes | Validate inbound packet minimum lengths (`d.Length >= 34` for `0x08C8`, `>= 14` for `0x0977`, `>= 8` for `0x00B0`/`0x0148`, `>= 16` for `0x0139`); clamp `SkillMs` (`150..2000`), `Damage >= 0`, `Split >= 1`, `CorpseDelayMs` (`1500..2500`); never forward `0x00B2` with `type != 0` |
| V6 Cryptography | No | — |

### Known Threat Patterns
| Pattern | STRIDE | Standard Mitigation |
|---------|--------|---------------------|
| Truncated / malformed rAthena combat frame crashing reader | Denial of Service | Enforce exact fixed lengths in `RoPacketTable.Manual` + `d.Length >= N` guards in `RathenaPlayer.HandlePacket` |
| Stale target UID / corpse attack spam | Tampering / DoS | Verify alive monster in per-session `HybridWorldMirror`; deduplicate/throttle outbound `0x0437` |
| Off-loop mutation of `GameSession` / `Dead` / `CurrentHp` | Tampering / Race Condition | Enqueue immutable `RathenaEvent` records from reader thread; mutate `GameSession` exclusively in `HybridSync.Drain` on `GameLoop` |

---

## Recommended Plan Breakdown (Gemini vs Claude per `DIVISAO-IA.md`)

A clean **3-plan** wave structure aligns tightly with `docs/hybrid/DIVISAO-IA.md`:

| Plan | Wave | Executor | Scope & Rationale |
|------|------|----------|-------------------|
| **02-01-PLAN.md** | 1 | **claude** | **rAthena Combat Protocol & Outbound/Inbound Events (`COMB-01`, `COMB-02`, `COMB-03`):** Verify `0x0437`, `0x08C8` `e_damage_type`, `0x00B0` `SP_*`, and `0x00B2`/`0x00B3`/`0x0148` against `C:\Ragnarok\2_Server\src\map\`. Update `RoPacketTable.Manual`, `RathenaEvents.cs`, and `RathenaPlayer.cs` (`Attack()` with `AttackHoldMs` guard, `Restart()`, parsing `0x08C8`/`0x0977`/`0x00B0`/`0x00B3`/`0x0148`/`0x0139`). *Why Claude:* New RO1 packet formats/enums + reader/writer thread state in `RathenaPlayer.cs`. |
| **02-02-PLAN.md** | 2 | **claude** | **`HybridCombat`, `HybridWorldMirror` Combat/Corpse Sync & Thin `Game/` Delegates (`COMB-01`, `COMB-02`, `COMB-03`):** Create `HybridCombat.cs`, extend `HybridWorldMirror` (`TryGetAliveMonster`, HP/MaxHP `31048`, delayed corpse `31048`+`31049`→`31037`, combat batch ordering), wire thin delegates in `CombatService`, `CharacterService`/`CharacterStatsService`, `WorldCoreService.Revive.cs`, `HybridSync`, and `CoreComposition`. Confirm live visual behavior (`31100`/`31101`/`31048`/`31049`/`31024`/`30112`/`31013`) in `prt_fild08`. *Why Claude:* `GameLoop` session state sync, RO3 combat visual payload contract, and live combat debugging. |
| **02-03-PLAN.md** | 3 | **gemini** | **`FakeRathenaServer` Combat Extensions & Automated Combat Integration Tests (`COMB-01`, `COMB-02`, `COMB-03`):** Extend `FakeRathenaServer` (`0x0437` & `0x00B2` receivers, `BuildCombatAction` `0x08C8`, `BuildMonsterHp` `0x0977`, `BuildParChange` `0x00B0`, `BuildResurrection` `0x0148`, updated synthetic `packet_lengths_20200401.txt`). Add unit tests in `RathenaProtocolTests.cs` and end-to-end tests in `HybridBridgeTests.cs` covering: lock+normal-attack → `0x0437` (no `SkillTargetInvalid`, arrival-stop hold, no native `AttackLoop`), `0x08C8` normal/crit/miss/dual-wield → `31100`+`31101`, `0x0977` → `31048` (101+2000), `0x0080` type 1 → `31048`+`31049`+delayed `31037`, mob hitting player → `0x00B0` HP drop → death (`31024`+`31049`+`30112`) → `31013` → `0x00B2` → `0x0091`+`0x00B0` respawn, and `CodeShapeTests` + `HookOrderTests` green. *Why Gemini:* Automated test harness and verification following established Phase 1 `FakeRathenaServer` / `HybridBridgeTests` patterns. |

---

## Sources

### Primary (HIGH confidence — Read Directly This Session)
- `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs:13-257` — `RoPacketTable`, `RoConnection`, `Pkt`
- `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs:12-512` — map reader/writer, `PortalHoldMs`, `FollowRo3`, `HandlePacket`
- `src/Ro3Emu.Server/Rathena/RathenaEvents.cs:1-65` — `RathenaUnitKind`, `RathenaUnit`, `RathenaEvent` hierarchy
- `src/Ro3Emu.Server/Rathena/HybridWorldMirror.cs:10-330` — `HybridTickBatch`, `MirroredUnit`, `BuildEntity`, `OnUnitVanished`
- `src/Ro3Emu.Server/Rathena/HybridSync.cs:12-180` — `Initialize`, `Drain`, `ApplyWarpAsync`, `OnSceneLoadedAsync`
- `src/Ro3Emu.Server/Rathena/HybridUid.cs:10-26` — `Base`, `FromAid`, `IsHybrid`, `ToAid`
- `src/Ro3Emu.Server/Game/Combat/CombatService.cs:35-1285` — message IDs, `Lock`, `MonsterAttackAsync`, `PlayerDiesAsync`, `PublishLifeStateAsync`, `ReviveAsync`, `Tick`, `RegenAsync`
- `src/Ro3Emu.Server/Game/Combat/SkillCastingService.Casting.cs:50-1044` — `CastAsync`, `CastCoreAsync`, `ValidateTarget`, `RefuseCastAsync`, `InterruptAsync`
- `src/Ro3Emu.Server/Game/Combat/SkillCastingService.Protocol.cs:210-265` — `SendCastTimelineAsync`, `SendMonsterTimelineAsync`
- `src/Ro3Emu.Server/Game/Combat/CombatEffectsService.Effects.cs:250-552` — `SkillHitInfo`, `DamageInfo`, hit publication, monster death
- `src/Ro3Emu.Server/Game/Combat/MonsterService.cs:127-224, 1031-1084` — `NormalAttack`, `Hp()`, `KillAsync`
- `src/Ro3Emu.Server/Maps/MonsterUnit.cs:202-240` — `Entity()`, `StateChange()`
- `src/Ro3Emu.Server/Game/Character/CharacterService.cs:18-85, 225-260` & `CharacterStatsService.cs:103-145, 355-394` — `OnePropertyChange`, `ApplyHpSp`, `SetHpSpAsync`
- `src/Ro3Emu.Server/Game/Character/SkillService.cs:72-92, 591-620` & `Data/Config/Tables/SkillConfig.cs:37-50` — `CurrentAttack`, `IsNormalAttack`
- `src/Ro3Emu.Server/Game/Core/WorldCoreService.cs:72-111` & `WorldCoreService.Revive.cs:119-189` — `LifeStatus`, `ItemReviveAsync`, 19 ctor deps
- `src/Ro3Emu.Server/Game/Messages/WorldMessages.cs:36-64, 175-181` & `CharacterMessages.cs:62-74` — `31029`, `31102`, `31013` routes
- `src/Ro3Emu.Server/Protos/romsg/MG_Skill.proto:6-232`, `MG_Entity.proto:11-26, 69-78, 265-355`, `MG_Common.proto:587-593, 1312-1318`, `MG_Player.proto:133-135`
- `tests/Ro3Emu.Tests/CodeShapeTests.cs:14-41`, `HookOrderTests.cs:16-45`, `Fixtures/FakeRathenaServer.cs:15-424`, `HybridBridgeTests.cs:10-300`
- `c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt` (`21550`, `21720`, `21847-21895`, `22017-22022`, `22962-22984`, `26912-26921`, `27970-27981`, `28331-28336`, `28785-28798`), `pp_packetdb_out.txt` (`12098`, `13186`), `struct_lengths_20200401.txt`, and `c:\Ragnarok3\ro3emu-hibrido-data\rathena\packet_lengths_20200401.txt`

### Secondary (Requires Claude Verification Against Live rAthena Source)
- `C:\Ragnarok\2_Server\src\map\clif_shuffle.hpp`, `clif.hpp`, `clif.cpp`, `map.hpp`, `pc.cpp` — exact `0x0437` shuffle entry, `e_damage_type` values, `SP_*` constants, and `pc_dead`/`pc_respawn` packet ordering (logged in Assumptions Log A1–A4).

---

## Metadata

**Confidence breakdown:**
- Standard stack & RO3Emu combat internals: **HIGH** — every file, message ID, protobuf schema, and ratchet verified directly from source.
- rAthena `PACKETVER 20200401` inbound packet sizes & layouts: **HIGH** — verified from preprocessed `pp_out.txt` and `struct_lengths_20200401.txt`.
- rAthena enum constants (`e_damage_type`, `SP_*`, `0x0437` shuffle) & live Unity client `31102`/`31100` timing: **MEDIUM** — standard rAthena values documented and explicitly flagged for Claude confirmation in Plan 02-01 / 02-02.

**Research date:** 2026-12-14
**Valid until:** 2027-01-13 (30 days; stable local rAthena `20200401` + frozen RO3 client protocol)
