# Phase 3: RO1 Progression - Research

**Researched:** 2026-12-14
**Domain:** rAthena (`PACKETVER 20200401`) ↔ RO3Emu (.NET 10) Hybrid Progression, EXP, Level-Up & Stat Allocation Bridge (`PROG-01`, `PROG-02`)
**Confidence:** HIGH (RO3Emu progression/`AutoSync`/`CharacterStatsService` internals, client config tables `BasePointConfig`/`BaseLvConfig`/`JobLvConfig`/`AttributeConfig`, `PACKETVER 20200401` packet structs from `pp_out.txt`/`pp_packetdb_out.txt`, and live login packet sequence from `map_sequence.txt` verified directly from disk; a small set of rAthena `map.hpp`/`clif.cpp`/`common/packets.hpp` constants & behaviors are tagged `[ASSUMED]` for Claude to verify in `C:\Ragnarok\2_Server`)

## Summary

Phase 3 mirrors authoritative RO1 pre-renewal character progression (Base/Job Level, Base/Job EXP, Status Points, STR..LUK base+bonus, derived combat stats, HP/SP) from rAthena (`PACKETVER 20200401`) into the RO3 client (`5066` `RoleBaseInfoSync`, `5067` `BaseAttrSync`, `31008` `OnePropertyChange`, `31048` `AOIAttrChange`, `31322` `GetRewardNotify`), and bridges RO3's `Alt+A` stat allocation (`31500` `AllocateAttrPoints`) to rAthena (`0x00BB` `CZ_STATUS_CHANGE`) with RO1 cap 99 and RO1 step costs while completely isolating RO3's `StatCalculator` / `CharacterStatsService` / SQLite `RoleProgress` from overwriting rAthena's numbers.

Direct inspection of the codebase and live capture uncovered **four critical architectural facts** that shape the plan:

1. **Initial Base/Job levels come from the Char Server (`CHARACTER_INFO`), NOT `0x00B0` on map login.** In the live rAthena `PACKETVER 20200401` login capture `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\RathenaProbe\bin\Release\net10.0\map_sequence.txt:8-62]`, rAthena blasts `0x00BD` (44 B), `0x0141`×6 (14 B), `0x00B0` (8 B for HP/MaxHP/SP/MaxSP/ATK/MATK/DEF/MDEF/HIT/FLEE/CRIT/ASPD/SkillPoint/Weight), and `0x0ACB`×4 (12 B for 64-bit `BaseExp`, `NextBaseExp`, `JobExp`, `NextJobExp`), **without** sending `SP_BASELEVEL (11)` or `SP_JOBLEVEL (55)` until a level-up occurs. `RathenaPlayer.ReadCharListAsync` currently reads `Job` (`o + 64`) and `Level` (`o + 72`) from the 155-byte `CHARACTER_INFO` entry `[VERIFIED: src/Ro3Emu.Server/Rathena/RathenaPlayer.cs:311-312]`, so it must also extract `JobLevel` (expected at `o + 24`, flagged `[ASSUMED]` for Claude to verify in `common/packets.hpp`).
2. **RO3's `RoleBaseInfo` (`5066`) has no `NextBaseExp`/`NextJobExp` fields — the client divides by its own `BaseLvConfig`/`JobLvConfig`.** Verified in `MG_Common.proto:927-957` `[VERIFIED: src/Ro3Emu.Server/Protos/romsg/MG_Common.proto:927-957]` and `BaseLvConfig.json` (`Lv 1 = 5`, `Lv 10 = 16,200`) vs RO1 (`Lv 1 = 9`, `Lv 10 = 544`). Scaling `RoleBaseInfo.Exp` / `RoleBaseInfo.JobExp` proportionally into RO3's `BaseExpNeed` / `JobExpNeed` makes the HUD EXP bar show the **exact RO1 percentage**, while emitting `31322 GetRewardNotify` (`ItemId.BaseExp = 100`, `ItemId.JobExp = 101`, `RewardType = { 1 }`) with the **true, unscaled RO1 EXP delta** floats authentic `"+N Base EXP"` / `"+N Job EXP"` numbers on kills without any Unity/xLua client hooks.
3. **RO3's `BasePointConfig` caps stat step cost at `4` (from stat 23..99), whereas RO1 pre-renewal scales `floor((v - 1) / 10) + 2` up to `11`.** Verified in `BasePointConfig.json` `[VERIFIED: c:\Ragnarok3\ro3emu-hibrido-data\config\BasePointConfig.json:1]`. Furthermore, RO3 `31500 AllocateAttrPointReq` sends **six absolute target values** (potentially multi-point batches or `-` decreases) and `31501` requests a full reset. The hybrid handler must enforce RO1 rules server-side (cap 99, no decreases, exact RO1 batch cost <= rAthena `StatusPoints`, refuse `31501`/`31504` with `ErrorCodes.FeatureUnavailable`), forward `0x00BB` to rAthena, and reconcile authoritatively when `0x00BC`/`0x00B0`/`0x0141`/`0x00BE` arrive.
4. **Overlaying the three RO3 source-of-truth builders (`BuildBaseInfo`, `BuildAttr`, `CharacterStatsService.Sheet`) eliminates every possible overwrite path.** Adding a single `IHybridProgression` interface (`Game/Character/IHybridProgression.cs`) and `HybridProgression` singleton (`Rathena/HybridProgression.cs`) — mirroring Phase 2's `IHybridCombat` / `HybridCombat` pattern — keeps Phase 2's `HybridCombat.GetVitals` / death / revive pipeline 100% intact, bypasses `CharacterStatsService`'s `BuildStats` and `StatsMemo` completely in hybrid mode, adds only ~6–10 net lines to `CharacterService` (currently ~2,365 / 2,500 lines), adds zero constructor dependencies to `Game/` services, brings `HybridSync` to 12 / 14 dependencies (below `ManyDependencies = 15`), and leaves `HookOrderTests` untouched.

**Primary recommendation:** Follow Phase 2's exact clean boundary — keep all RO1 progression packet parsing, state caching, EXP/stat coalescing, and `0x00BB` forwarding inside `src/Ro3Emu.Server/Rathena/` (`RathenaProtocol`, `RathenaEvents`, `RathenaPlayer`, `Ro1StatRules`, `HybridProgression`, `HybridSync`) behind a thin `IHybridProgression` interface in `src/Ro3Emu.Server/Game/Character/IHybridProgression.cs`, wired inside `HybridSync.Initialize()` only when `link.Enabled` is `true`, and never persist hybrid rAthena progression into RO3's SQLite `RoleProgress`.

---

## Project Constraints (from AGENTS.md & DIVISAO-IA.md)

Extracted from `AGENTS.md` `[VERIFIED: AGENTS.md:1-77]`, `docs/hybrid/DIVISAO-IA.md` `[VERIFIED: docs/hybrid/DIVISAO-IA.md:1-62]`, and `docs/hybrid/BRIEF.md` `[VERIFIED: docs/hybrid/BRIEF.md:57-65]`:

- **Source of rules:** In `src/Ro3Emu.Server/Rathena/` and the hybrid hooks it calls, **rAthena is the source of truth**; cite RO1 packet IDs and field offsets instead of RO3 client files. Never reimplement RO1 combat/EXP tables or write hybrid progression to SQLite `RoleProgress`.
- **GameLoop & static safety:** All mutable game/session state changes run strictly on `GameLoop`. Never introduce mutable `static` fields (tests run multiple hosts in one process).
- **Build & Analyzer ratchets:**
  - `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release` must pass with **zero warnings** (warnings fail the build; no `#pragma warning disable`, `NoWarn`, or `!` suppressions).
  - `dotnet test tests/Ro3Emu.Tests -c Release --filter "Category!=Slow"` must pass, including `CodeShapeTests` and `HookOrderTests`.
  - `dotnet format whitespace --folder` before commit.
  - Keep methods under ~40 lines (CI ratchet: `MaxMethodLines = 80`, `MethodsOver80Lines = 65` downward-only `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:14,21]`).
  - Keep `Game/` classes <= 2,500 lines (`MaxGameClassLines = 2500`, `ClassesOver2500LinesInGame = 0` `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:18,25]`). `CharacterService` is currently **~2,365 lines** (~135 lines headroom); `CharacterStatsService` is **~598 lines**.
  - Constructor dependency ratchets: `ManyDependencies = 15` (`ClassesWith15OrMoreDependencies = 25`), `MaxClassDependencies = 20` (`ClassesOver20Dependencies = 0`) `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:16-17,23-24]`. `HybridSync` currently has **11** deps (12 after adding `HybridProgression` — safe under 15!). `CharacterService` has **5**, `CharacterStatsService` has **4**, `RoleSessionService` has **19** (do NOT add deps to `RoleSessionService`!).
  - Zero numeric `SendGameAsync` calls (`NumericSendGameCalls = 0` `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:34]`), zero numeric stat indexers (`NumericStatIndexers = 0` `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:30]`), zero `DateTime.UtcNow`/`Environment.TickCount64` in `Game/` (`SystemClockCallsInGame = 0` `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:35]`), zero new `Role!` null-forgiving accesses (`RoleNullForgiving = 954` `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:26]`), no lines over 200 chars (`LinesOver200Chars = 0` `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:27]`).
  - `CA1707` (no underscores in public/internal identifiers), `CA1848` (`[LoggerMessage]` source-generated logging).
  - `HookOrderTests` isolation: `HybridSync.Initialize()` MUST return early on `if (!link.Enabled) return;` before assigning any hybrid hooks or subscribing to events `[VERIFIED: src/Ro3Emu.Server/Rathena/HybridSync.cs:25]`.
- **Windows process safety:** Never kill user-launched server, Unity game, or rAthena processes; compile with `-o <tempdir>` if the Release executable is locked.
- **Git & AI division (`DIVISAO-IA.md`):** Every `PLAN.md` declares `**Executor:** gemini` or `**Executor:** claude` with a one-sentence rationale. Claude handles new rAthena packet parsing (`0x00BD`/`0x00B0`/`0x00B1`/`0x0ACB`/`0x00BE`/`0x00BB`/`0x00BC`/`0x0141`/`0x019B`), `HybridProgression` `GameLoop` sync, and `CharacterStatsService` isolation; Gemini handles `FakeRathenaServer` progression extensions, automated unit/integration tests, and CI verification. Short imperative English commit messages with **no tool attribution trailers**.

---

<phase_requirements>
## Phase Requirements

| ID | Description | Research Support |
|----|-------------|------------------|
| **PROG-01** | Parse rAthena character status/EXP/parameter packets (`0x00BD`, `0x00B0`, `0x00B1`, `0x0ACB`, `0x00BE`) and mirror Base/Job level, Base/Job EXP, HP/MaxHP, SP/MaxSP, and status points into RO3 (`5066`, `5067`, `31008`, `31048`). | Exact `PACKETVER 20200401` layouts verified from `pp_out.txt`, `packet_lengths_20200401.txt`, and live login capture `map_sequence.txt`: `0x00BD` (44 B), `0x00B0` (8 B), `0x00B1` (8 B), `0x0ACB` (12 B 64-bit EXP), `0x00BE` (5 B), `0x0141` (14 B base+bonus stat pairs), `0x019B` (10 B effect), plus initial `JobLevel` from `CHARACTER_INFO` (`0x099D`). Tick-coalesced `HybridProgression.PublishAsync` updates `5066` (with proportionally scaled EXP bar + unscaled `31322` float EXP gain), `5067`, `31008`, and `31048` while keeping Phase 2's `HybridCombat` vitals/death path intact. |
| **PROG-02** | Bridge RO3 attribute point allocation (`31500` `AllocateAttrPoints`) to rAthena (`CZ_STATUS_CHANGE` `0x00BB`) with RO1 cap (99) and RO1 point costs, preventing native `CharacterStatsService` from overwriting rAthena's authoritative values. | Verified `0x00BB` (`CZ_STATUS_CHANGE`, 5 B: `statusId` u16 at 2, `amount` u8 at 4) from `pp_packetdb_out.txt:12102`, `0x00BC` (`ZC_STATUS_CHANGE_ACK`, 6 B) from `pp_out.txt:25712-25718`, RO3 `AllocateAttrPointReq`/`Rsp` from `MG_Player.proto:13-22`, and RO3's flat-4 `BasePointConfig` mismatch. `IHybridProgression` intercepts `31500`, validates cap 99 / no decreases / RO1 pre-renewal step cost `floor((v-1)/10)+2` against rAthena `StatusPoints`, forwards `0x00BB`, refuses `31501`/`31504` (`FeatureUnavailable`), and overlays `CharacterStatsService.Sheet` (bypassing `BuildStats` and `StatsMemo`) plus `BuildBaseInfo` and `BuildAttr`. |
</phase_requirements>

---

## Architectural Responsibility Map

| Capability | Primary Tier | Secondary Tier | Rationale |
|------------|-------------|----------------|-----------|
| Authoritative Base/Job level, EXP tables, level-up rolls, status points, RO1 stat cost enforcement, cap 99, derived combat stat formulas (ATK/MATK/DEF/MDEF/HIT/FLEE/CRIT/ASPD/MaxHP/MaxSP), MariaDB persistence | **rAthena Map & Char Server** (Authoritative Gameplay Engine) | — | Core hybrid rule (`BRIEF.md`): rAthena owns all RO1 pre-renewal progression rules and persistent character data. |
| TCP framing, `CHARACTER_INFO` `JobLevel` extraction, `0x00BB` outbound encoding, `0x00BD`/`0x00B0`/`0x00B1`/`0x0ACB`/`0x00BE`/`0x00BC`/`0x0141`/`0x019B` decoding into immutable events | **Rathena Bridge I/O** (`RathenaPlayer` / `RathenaProtocol` / `RathenaEvents`) | — | Background reader/writer threads per player enqueue `RathenaEvent`s onto a lock-free queue; never touch `GameSession` or RO3 services off-loop. |
| Per-account progression state cache, tick-coalesced `5066`/`5067`/`31008`/`31048`/`31322` emission, RO1→RO3 EXP bar scaling, `31500`/`31501`/`31504` interception, `StatSheet` overlay | **RO3Emu GameLoop Translator** (`HybridProgression`, `Ro1StatRules`, `HybridSync`) | `CharacterService`, `CharacterStatsService` (thin `IHybridProgression` delegates only) | Single-threaded `GameLoop` owns all session state and RO3 wire publishing (`AGENTS.md`); keeping translation in `Rathena/` keeps `Game/` services thin and prevents `StatCalculator`/`StatsMemo` from overwriting rAthena. |
| HUD Base/Job level & EXP bars, floating `"+N EXP"` toasts, level-up popup/VFX, `Alt+A` stat window & derived stat sheet | **RO3 Unity Client** (Renderer) | — | Pure presentation driven by standard RO3 messages (`5066`, `5067`, `31008`, `31048`, `31322`, `31500`). No mandatory `Ro3Emu.ClientHooks` changes required for Phase 3. |

---

## Standard Stack

Phase 3 requires **zero new external packages** — it builds exclusively on `.NET 10`, `Google.Protobuf` (`Romsg`), `System.Buffers.Binary`, and the existing `Rathena/` + `Game/Character/` infrastructure.

### Core (Existing In-Repo)
| Component | Location | Purpose |
|-----------|----------|---------|
| `RathenaProtocol` (`RoPacketTable`, `RoConnection`, `Pkt`) | `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs` | Little-endian `PACKETVER 20200401` packet framing & read/write helpers `[VERIFIED: src/Ro3Emu.Server/Rathena/RathenaProtocol.cs:13-265]` |
| `RathenaPlayer` & `RathenaEvents` | `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`, `RathenaEvents.cs` | Per-account TCP reader/writer and `GameLoop` event queue `[VERIFIED: src/Ro3Emu.Server/Rathena/RathenaPlayer.cs:12-674]` |
| `HybridCombat` & `IHybridCombat` | `src/Ro3Emu.Server/Rathena/HybridCombat.cs`, `Game/Combat/IHybridCombat.cs` | Reference pattern for thin `Game/` interface + `Rathena/` singleton; owns `SP_HP..SP_MAXSP` & death/revive `[VERIFIED: src/Ro3Emu.Server/Rathena/HybridCombat.cs:24-362]` |
| `HybridSync` | `src/Ro3Emu.Server/Rathena/HybridSync.cs` | `IStartupInitializer` + `IGameTicker` draining `RathenaPlayer` queues on `GameLoop` `[VERIFIED: src/Ro3Emu.Server/Rathena/HybridSync.cs:12-247]` |
| `CharacterService` & `CharacterStatsService` | `src/Ro3Emu.Server/Game/Character/CharacterService*.cs`, `CharacterStatsService.cs` | RO3 `5066`/`5067`/`31008`/`31048`/`31500`/`31501`/`31504` handlers and `StatSheet` builder `[VERIFIED: src/Ro3Emu.Server/Game/Character/CharacterStatsService.cs:13-416]` |
| `FakeRathenaServer` | `tests/Ro3Emu.Tests/Fixtures/FakeRathenaServer.cs` | Loopback TCP fake rAthena Login/Char/Map server for deterministic tests `[VERIFIED: tests/Ro3Emu.Tests/Fixtures/FakeRathenaServer.cs:15-548]` |

### Package Legitimacy Audit
No external packages are installed in Phase 3 (`N/A`).

---

## Exact `PACKETVER 20200401` rAthena Progression Packets

All packet lengths confirmed against `c:\Ragnarok3\ro3emu-hibrido-data\rathena\packet_lengths_20200401.txt` `[VERIFIED: c:\Ragnarok3\ro3emu-hibrido-data\rathena\packet_lengths_20200401.txt:58-59,69-72,189,272,1150]`. Struct field layouts verified directly from preprocessed rAthena headers (`pp_out.txt`, `pp_packetdb_out.txt`) and live capture (`map_sequence.txt`).

### Packet Length Table (Add to `RoPacketTable.Manual` & `FakeRathenaServer`)

| Opcode | Name | Dir | Size | Verified Source |
|--------|------|-----|------|-----------------|
| `0x00BD` | `ZC_STATUS` | S→C | `44` | `packet_lengths_20200401.txt:71`, `pp_out.txt:28281-28311`, `map_sequence.txt:54` |
| `0x00B0` | `ZC_PAR_CHANGE` | S→C | `8` | `packet_lengths_20200401.txt:58`, `pp_out.txt:21847-21852` (already in `Manual`) |
| `0x00B1` | `ZC_LONGPAR_CHANGE` | S→C | `8` | `packet_lengths_20200401.txt:59`, `pp_out.txt:21854-21859` (already in `Manual`) |
| `0x0ACB` | `ZC_LONGLONGPAR_CHANGE` | S→C | `12` | `packet_lengths_20200401.txt:1150`, `pp_out.txt:21892-21897`, `map_sequence.txt:49-52` |
| `0x00BE` | `ZC_STATUS_CHANGE` | S→C | `5` | `packet_lengths_20200401.txt:72`, `pp_out.txt:21861-21866` |
| `0x00BB` | `CZ_STATUS_CHANGE` | C→S | `5` | `packet_lengths_20200401.txt:69`, `pp_packetdb_out.txt:12102` |
| `0x00BC` | `ZC_STATUS_CHANGE_ACK` | S→C | `6` | `packet_lengths_20200401.txt:70`, `pp_out.txt:25712-25718` |
| `0x0141` | `ZC_COUPLESTATUS` | S→C | `14` | `packet_lengths_20200401.txt:189`, `pp_out.txt:21883-21889`, `map_sequence.txt:9-14` |
| `0x019B` | `ZC_NOTIFY_EFFECT` | S→C | `10` | `packet_lengths_20200401.txt:272`, `pp_out.txt:28492-28497` |

### Exact Byte Layouts

#### 1. `0x00BD` — `PACKET_ZC_STATUS` (44 bytes, S→C) `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:28281-28311]`
Verbatim struct:
```cpp
struct PACKET_ZC_STATUS {
	int16 packetType;             // 0..1   (0x00BD)
	uint16 point;                 // 2..3   free status points (live Novice: 0x0030 = 48)
	uint8 str;                    // 4      base STR
	uint8 standardStr;            // 5      needed points to raise STR by 1 (uSTR)
	uint8 agi;                    // 6      base AGI
	uint8 standardAgi;            // 7      uAGI
	uint8 vit;                    // 8      base VIT
	uint8 standardVit;            // 9      uVIT
	uint8 int_;                   // 10     base INT
	uint8 standardInt;            // 11     uINT
	uint8 dex;                    // 12     base DEX
	uint8 standardDex;            // 13     uDEX
	uint8 luk;                    // 14     base LUK
	uint8 standardLuk;            // 15     uLUK
	int16 attPower;               // 16..17 status/weapon ATK (ATK1)
	int16 refiningPower;          // 18..19 equip/refine ATK (ATK2)
	int16 max_mattPower;          // 20..21 max MATK (MATK1)
	int16 min_mattPower;          // 22..23 min MATK (MATK2)
	int16 itemdefPower;           // 24..25 equip DEF (DEF1)
	int16 plusdefPower;           // 26..27 VIT soft DEF (DEF2)
	int16 mdefPower;              // 28..29 equip MDEF (MDEF1)
	int16 plusmdefPower;          // 30..31 INT soft MDEF (MDEF2)
	int16 hitSuccessValue;        // 32..33 HIT
	int16 avoidSuccessValue;      // 34..35 FLEE (FLEE1)
	int16 plusAvoidSuccessValue;  // 36..37 Perfect Dodge (FLEE2)
	int16 criticalSuccessValue;   // 38..39 CRIT
	int16 ASPD;                   // 40..41 amotion (ms, e.g. 647 -> RO1 ASPD 135)
	int16 plusASPD;               // 42..43 0 in pre-re
}; // 44 bytes
```

#### 2. `0x00B0` — `PACKET_ZC_PAR_CHANGE` (8 bytes, S→C) `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:21847-21852]`
```cpp
struct PACKET_ZC_PAR_CHANGE {
	int16 PacketType; // 0..1 (0x00B0)
	uint16 varID;     // 2..3 enum _sp
	int32 count;      // 4..7 value
};
```
`enum _sp` values:
- **Verified live from `map_sequence.txt` & `RathenaEvents.cs`:**
  - `SpHp = 5`, `SpMaxHp = 6`, `SpSp = 7`, `SpMaxSp = 8` `[VERIFIED: src/Ro3Emu.Server/Rathena/RathenaEvents.cs:74-77]` (`map_sequence.txt:27-30`)
  - `SpSkillPoint = 12` (`0x0C`) `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\RathenaProbe\bin\Release\net10.0\map_sequence.txt:53]`
  - `SpStr = 13`, `SpAgi = 14`, `SpVit = 15`, `SpInt = 16`, `SpDex = 17`, `SpLuk = 18` (`0x0D..0x12`) `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\RathenaProbe\bin\Release\net10.0\map_sequence.txt:9-14]`
  - `SpWeight = 24` (`0x18`), `SpMaxWeight = 25` (`0x19`) `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\RathenaProbe\bin\Release\net10.0\map_sequence.txt:8,31]`
  - `SpAttack1 = 41` (`0x29`), `SpMatk1 = 43` (`0x2B`), `SpMatk2 = 44` (`0x2C`), `SpDef1 = 45` (`0x2D`), `SpDef2 = 46` (`0x2E`), `SpMdef2 = 48` (`0x30`), `SpHit = 49` (`0x31`), `SpFlee1 = 50` (`0x32`), `SpFlee2 = 51` (`0x33`), `SpCritical = 52` (`0x34`), `SpAspd = 53` (`0x35`) `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\RathenaProbe\bin\Release\net10.0\map_sequence.txt:15-25]`
- **Flagged `[ASSUMED]` for Claude to confirm in `C:\Ragnarok\2_Server\src\map\map.hpp` (`enum _sp`):**
  - `SpStatusPoint = 9`, `SpBaseLevel = 11`, `SpAttack2 = 42` (`0x2A`), `SpMdef1 = 47` (`0x2F`), `SpJobLevel = 55` (`0x37`) `[ASSUMED]`
  - `SpUStr = 32`, `SpUAgi = 33`, `SpUVit = 34`, `SpUInt = 35`, `SpUDex = 36`, `SpULuk = 37` `[ASSUMED]`

#### 3. `0x00B1` — `PACKET_ZC_LONGPAR_CHANGE` (8 bytes, S→C) `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:21854-21859]`
```cpp
struct PACKET_ZC_LONGPAR_CHANGE {
	int16 PacketType; // 0..1 (0x00B1)
	uint16 varID;     // 2..3 SP_BASEEXP=1, SP_JOBEXP=2, SP_ZENY=20, SP_NEXTBASEEXP=22, SP_NEXTJOBEXP=23
	int32 amount;     // 4..7 signed 32-bit value
};
```
In `PACKETVER 20200401`, EXP uses `0x0ACB` (64-bit), while `0x00B1` is used for Zeny (Phase 4) and legacy EXP fallbacks. Parse `0x00B1` for `SpBaseExp/SpJobExp/SpNextBaseExp/SpNextJobExp` into `PlayerExpChangedEvent` as a defensive fallback.

#### 4. `0x0ACB` — `PACKET_ZC_LONGLONGPAR_CHANGE` (12 bytes, S→C) `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:21892-21897]`
```cpp
struct PACKET_ZC_LONGLONGPAR_CHANGE {
	int16 PacketType; // 0..1 (0x0ACB)
	uint16 varID;     // 2..3 1=SP_BASEEXP, 2=SP_JOBEXP, 22(0x16)=SP_NEXTBASEEXP, 23(0x17)=SP_NEXTJOBEXP
	int64 amount;     // 4..11 signed 64-bit value (needs Pkt.I64 / Pkt.W64 helper)
};
```
Verified live in `map_sequence.txt:49-52`: `CB0A 0100 ...` (`SP_BASEEXP = 0`), `CB0A 1600 0900...` (`SP_NEXTBASEEXP = 9`), `CB0A 0200 ...` (`SP_JOBEXP = 0`), `CB0A 1700 0A00...` (`SP_NEXTJOBEXP = 10`) `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\RathenaProbe\bin\Release\net10.0\map_sequence.txt:49-52]`.

#### 5. `0x00BE` — `PACKET_ZC_STATUS_CHANGE` (5 bytes, S→C) `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:21861-21866]`
```cpp
struct PACKET_ZC_STATUS_CHANGE {
	int16 PacketType; // 0..1 (0x00BE)
	uint16 statusID;  // 2..3 SP_USTR(32)..SP_ULUK(37)
	uint8 value;      // 4    needed points for next +1
};
```

#### 6. `0x0141` — `PACKET_ZC_COUPLESTATUS` (14 bytes, S→C) `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:21883-21889]`
```cpp
struct PACKET_ZC_COUPLESTATUS {
	int16 PacketType;    // 0..1   (0x0141)
	uint32 statusType;   // 2..5   SP_STR(13)..SP_LUK(18) — NOTE: 4-byte uint32, NOT uint16!
	int32 defaultStatus; // 6..9   base allocated stat
	int32 plusStatus;    // 10..13 bonus stat (job bonus + gear + buffs)
};
```
Verified live in `map_sequence.txt:9-14,55-60` (`4101 0D000000 01000000 0000...`).

#### 7. `0x00BB` — `CZ_STATUS_CHANGE` (5 bytes, C→S) `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_packetdb_out.txt:12102]`
Verbatim `packetdb` line:
```cpp
packetdb_addpacket(0x00bb,5,clif_parse_StatusUp,2,4,0);
```
- offset `0..1`: `0x00BB` (`uint16`)
- offset `2..3`: `statusId` (`uint16`: `SP_STR=13 .. SP_LUK=18`)
- offset `4`: `amount` (`uint8`: `1`) — `[ASSUMED]` confirm in `clif_parse_StatusUp` whether sending `1` per increment (in a loop for `delta` points) is safest regardless of `amount` clamping in rAthena.

#### 8. `0x00BC` — `PACKET_ZC_STATUS_CHANGE_ACK` (6 bytes, S→C) `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:25712-25718]`
```cpp
struct PACKET_ZC_STATUS_CHANGE_ACK {
	int16 packetType; // 0..1 (0x00BC)
	uint16 sp;        // 2..3 SP_STR(13)..SP_LUK(18)
	uint8 ok;         // 4    1 = success, 0 = failed
	uint8 value;      // 5    new base stat value
};
```

#### 9. `0x019B` — `PACKET_ZC_NOTIFY_EFFECT` (10 bytes, S→C) `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:28492-28497]`
```cpp
struct PACKET_ZC_NOTIFY_EFFECT {
	int16 packetType; // 0..1 (0x019B)
	uint32 aid;       // 2..5
	uint32 effectId;  // 6..9 (0 = Base Level Up, 1 = Job Level Up [ASSUMED])
};
```

#### 10. `CHARACTER_INFO` inside `0x099D` / `0x0B72` (155 bytes/entry, Char Server)
Currently parsed in `RathenaPlayer.cs:311-312` `[VERIFIED: src/Ro3Emu.Server/Rathena/RathenaPlayer.cs:311-312]`:
```csharp
for (int o = 4; o + 155 <= d.Length; o += 155) // CHARACTER_INFO, PACKETVER 20200401
    chars.Add(new CharEntry(Pkt.U32(d, o), Pkt.Str(d, o + 88, 24), d[o + 118], Pkt.U16(d, o + 64), Pkt.U16(d, o + 72)));
```
- `o + 0`: `uint32 GID` (`Cid`)
- `o + 24`: `int32 joblevel` (`[ASSUMED]` — byte math: `4 (GID) + 8 (exp) + 4 (zeny) + 8 (jobexp) = 24`, followed by `4 (joblevel) + 20 (5×state/virtue/honor) + 2 (jobpoint) + 4 (hp) + 4 (maxhp) + 2 (sp) + 2 (maxsp) + 2 (speed) = 64` which hits `Job` at `o + 64` exactly! Claude must confirm against `C:\Ragnarok\2_Server\src\common\packets.hpp`.)
- `o + 64`: `uint16 Job`
- `o + 72`: `uint16 Level` (`BaseLevel`)
- `o + 88`: `char[24] Name`
- `o + 118`: `uint8 Slot`

Extend `RathenaChar` (in `RathenaLink.cs:9`) with `int JobLevel = 1` (default `1` so existing callers/tests stay source-compatible) and update `Character` on `SP_BASELEVEL`/`SP_JOBLEVEL` `0x00B0` updates as well.

---

## RO3 Wire Protocol & Config Findings

### 1. RO3 Protobuf Messages Verified Verbatim

- **`5066` `RoleBaseInfoSync`** (`RoleBaseInfo`, `MG_Common.proto:927-957` `[VERIFIED: src/Ro3Emu.Server/Protos/romsg/MG_Common.proto:927-957]`):
  - `int32 career = 4;` — **keep `session.Progress.Career` in Phase 3** (changing Career changes 3D model `EntityTemplateID` and `SkillService.CurrentAttack`; RO1 job→RO3 career mapping belongs to Phase 6).
  - `int32 level = 5;` — rAthena `BaseLevel` (clamped `>= 1`). Raising `level` in `5066` triggers RO3's built-in level-up popup/VFX automatically (`CharacterService.Progression.cs:56` `[VERIFIED: src/Ro3Emu.Server/Game/Character/CharacterService.Progression.cs:56]`).
  - `int32 jobLevel = 8;` — rAthena `JobLevel` (clamped `>= 1`).
  - `int64 exp = 9;` — **scaled** to RO3's `BaseLvConfig[level]._iBaseExp` so the HUD EXP bar matches rAthena's exact `BaseExp / NextBaseExp` percentage.
  - `int64 jobExp = 10;` — **scaled** to RO3's `JobLvConfig[rank * 100 + jobLevel]._iJobeExp` when `> 0`, else raw `ro1JobExp`.
- **`5067` `BaseAttrSync`** (`BaseAttrInfo` / `PlanBaseProperty`, `MG_Common.proto:876-890` `[VERIFIED: src/Ro3Emu.Server/Protos/romsg/MG_Common.proto:876-890]`):
  - `BaseAttrInfo`: `map<int32, PlanBaseProperty> allPlanBaseProperty = 1; int32 curPlanIndex = 2; int32 allAttrPoints = 3;`
  - `PlanBaseProperty`: `map<int32, int32> baseProperty = 1;` (keys `1..6` = STR, AGI, VIT, INT, DEX, LUK), `int32 attrPoints = 3;` (rAthena free status points), `int32 usedAttrPoints = 4;` (RO1 spent points).
  - `PowerService.FillPlans` (`PowerService.cs:304-306`) runs automatically inside `CharacterService.SyncAsync` to fill `plan.Power` — harmless and compatible.
- **`31500` `AllocateAttrPoints`** (`MG_Player.proto:13-22` `[VERIFIED: src/Ro3Emu.Server/Protos/romsg/MG_Player.proto:13-22]`):
  - `AllocateAttrPointReq { int32 planIndex = 1; map<int32, int32> points = 2; }` — sends **absolute target values** for keys `1..6` (may be a partial map or all 6 keys, may include multi-point deltas or `-` decreases!).
  - `AllocateAttrPointRsp { int32 result = 1; int32 planIndex = 2; PlanBaseProperty planBaseProperty = 3; }`
- **`31501` `ResetAttrPoints`** (`MG_Player.proto:45-53`) & **`31504` `ChangeStatPlan`** (`MG_Player.proto:24-32`):
  - Refuse in hybrid mode with `ErrorCodes.FeatureUnavailable` (`28`). On `31504` refusal, echo `DestPlanIndex = 0` and `Flag = 1` (the client Lua writes `curPlanIndex` unconditionally from the reply `[VERIFIED: src/Ro3Emu.Server/Game/Character/CharacterService.RoleOperations.cs:101-103]`).
- **`31008` `OnePropertyChange`** (`MG_Common.proto:892-895`) & **`31048` `AOIAttrChange`** (`MG_Entity.proto:69-78`):
  - Emitted by `CharacterStatsService.SendStatsAsync(session, showChange)` `[VERIFIED: src/Ro3Emu.Server/Game/Character/CharacterStatsService.cs:358-376]`.
  - When `showChange == true`, adds `AttrModTypeBase = 0` to `OnePropertyChange.AttrModTypes` so the client floats changed attributes (`"STR +1"`, `"HP +37"`).
  - `SelfProperties = [1, 2, 3, 4, 5, 6, 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113, 114, 115, 116, Hp(2000), Sp(2001), Lv(2002)]` `[VERIFIED: src/Ro3Emu.Server/Game/Character/CharacterStatsService.cs:23]`.
  - `AoiProperties = [MaxHp(101), Hp(2000), MaxSp(102), Sp(2001), Speed(113), Lv(2002), 2003]` `[VERIFIED: src/Ro3Emu.Server/Game/Character/CharacterStatsService.cs:24]`.
- **`31322` `GetRewardNotify`** (`MG_Common.proto:1039-1047`):
  - Used by `CharacterService.AddExpAsync` (`CharacterService.Progression.cs:102-106`) with `ItemId.BaseExp = 100`, `ItemId.JobExp = 101` `[VERIFIED: src/Ro3Emu.Server/Game/Character/ItemId.cs:7-8]` and `RewardType = { 1 }` (`ManifestType Float`) to float `"+N Base EXP"` / `"+N Job EXP"`.

### 2. RO1 → RO3 `AttributeConfig` Property Mapping

Verified against `c:\Ragnarok3\ro3emu-hibrido-data\config\AttributeConfig.json` and `AttributeId.cs` `[VERIFIED: src/Ro3Emu.Server/Game/Character/AttributeId.cs:5-53]`:

| RO3 ID | Constant / Variable | `dt` | RO1 Source | Sheet `Data` | Sheet `Base` |
|--------|---------------------|------|------------|--------------|--------------|
| `1..6` | `str..luk` | `0` | `0x00BD` / `0x0141 (13..18)` / `0x00BC` | `BaseStat + BonusStat` | `BaseStat` |
| `101` | `AttributeId.MaxHp` | `0` | `0x00B0 (SP_MAXHP=6)` via `HybridCombat.GetVitals` | `MaxHp` | `MaxHp` |
| `102` | `AttributeId.MaxSp` | `0` | `0x00B0 (SP_MAXSP=8)` via `HybridCombat.GetVitals` | `MaxSp` | `MaxSp` |
| `103` | `AttributeId.Atk` | `0` | `0x00BD` / `0x00B0 (41, 42)` | `Atk1 + Atk2` | `Atk1` |
| `104` | `AttributeId.Matk` | `0` | `0x00BD` / `0x00B0 (43, 44)` | `Matk1` (max MATK) | `Matk2` (min MATK) |
| `105` | `AttributeId.Def` | `0` | `0x00BD` / `0x00B0 (45, 46)` | `Def1 + Def2` | `Def1 + Def2` |
| `106` | `AttributeId.Mdef` | `0` | `0x00BD` / `0x00B0 (47, 48)` | `Mdef1 + Mdef2` | `Mdef1 + Mdef2` |
| `109` | `AttributeId.Hit` | `0` | `0x00BD` / `0x00B0 (49)` | `Hit` | `Hit` |
| `110` | `AttributeId.Flee` | `0` | `0x00BD` / `0x00B0 (50)` | `Flee1` | `Flee1` |
| `111` | `AttributeId.Cri` | `0` | `0x00BD` / `0x00B0 (52)` | `Crit` | `Crit` |
| `113` | `AttributeId.Speed` | `0` | **Keep `RoleSessionService.DefaultSpeed` (`700`)** | `700` | `700` |
| `115` | `AttributeId.BaseAspd` | `2` | `0x00BD.ASPD` / `0x00B0 (53)` (`amotion` ms) | `Clamp((2000 - amotion) / 10, 1, 190)` | same `[ASSUMED]` |
| `2000` | `AttributeId.Hp` | `0` | `0x00B0 (SP_HP=5)` via `HybridCombat.GetVitals` | `Clamp(Hp, 0, MaxHp)` | `0` |
| `2001` | `AttributeId.Sp` | `0` | `0x00B0 (SP_SP=7)` via `HybridCombat.GetVitals` | `Clamp(Sp, 0, MaxSp)` | `0` |
| `2002` | `AttributeId.Level` | `0` | `CHARACTER_INFO.level` / `0x00B0 (SP_BASELEVEL=11)` | `BaseLevel` | `BaseLevel` |

*Note on `CodeShapeTests.NumericStatIndexers = 0`:* `CollectNumericStatIndexers` checks indexers on variables named `stats`, `baseStats`, etc. inside `Game/` `[VERIFIED: tests/Ro3Emu.Tests/CodeShapeTests.cs:535-552]`. Always use `AttributeId.*` constants (and define `Str = 1..Luk = 6` constants in `Ro1StatRules` or `HybridProgression`) — never numeric literals on `sheet[...]`.

---

## Architecture Patterns

### System Architecture Diagram

```mermaid
flowchart LR
    subgraph RO3["RO3 Unity Client"]
        C1["31500 AllocateAttrPointReq\n31501 ResetAttrPointReq\n31504 PlanAttrPointChangeReq"]
        C2["5066 RoleBaseInfoSync\n5067 BaseAttrSync\n31008 OnePropertyChange\n31048 AOIAttrChange\n31322 GetRewardNotify (+EXP)"]
    end

    subgraph Game["RO3Emu Game/ (Thin Delegates)"]
        CS["CharacterService\n(HybridProgression property;\nBuildBaseInfo / BuildAttr overlay;\nAllocate / Reset / ChangePlan delegate)"]
        CSS["CharacterStatsService.Sheet\n(HybridProgression.BuildStats\nbypasses BuildStats & StatsMemo;\nApplyHpSp still reads HybridVitals)"]
    end

    subgraph Bridge["RO3Emu Rathena/ (GameLoop)"]
        HP["HybridProgression\n(Per-account progression cache,\nRO1 cost/cap-99 validator,\ncoalesced 5066/5067/31008/31048/31322)"]
        HC["HybridCombat (Phase 2)\n(Owns SP_HP..SP_MAXSP,\nHybridVitals, Death/Revive)"]
        HS["HybridSync.Drain()\n(Drains ConcurrentQueue on GameLoop;\ncoalesces login & level-up bursts)"]
    end

    subgraph IO["RathenaPlayer (TCP Reader/Writer)"]
        OUT["Outbound Channel\n0x00BB CZ_STATUS_CHANGE"]
        IN["Inbound Reader\n0x099D CHARACTER_INFO (BaseLv/JobLv)\n0x00BD ZC_STATUS / 0x0141 COUPLE\n0x00B0 PAR / 0x00B1 / 0x0ACB EXP\n0x00BE U* / 0x00BC ACK / 0x019B FX"]
    end

    subgraph RA["rAthena Server (PACKETVER 20200401)"]
        MAP["Authoritative RO1\nEXP, Levels, Status Points,\nCap 99 & Derived Stats"]
    end

    C1 --> CS --> HP --> OUT --> MAP
    MAP --> IN --> HS
    HS --> HC
    HS --> HP
    HP --> CS
    HP --> CSS
    HC --> CSS
    CS --> C2
    CSS --> C2
```

### Pattern 1: Thin `Game/` Interface + `Rathena/` Singleton (`IHybridProgression`)
**What:** Mirror Phase 2's `Game/Combat/IHybridCombat.cs` + `Rathena/HybridCombat.cs` separation.
**Files:**
- `src/Ro3Emu.Server/Game/Character/IHybridProgression.cs` (new, ~30 lines):
  ```csharp
  namespace Ro3Emu.Server.Game;

  public interface IHybridProgression
  {
      bool OwnsProgression(GameSession s);
      void ApplyBaseInfo(GameSession s, RoleBaseInfo info);
      BaseAttrInfo? BuildAttr(GameSession s);
      StatSheet? BuildStats(GameSession s);
      Task<bool> TryAllocateAsync(GameSession s, AllocateAttrPointReq req);
      Task<bool> TryResetStatsAsync(GameSession s, ResetAttrPointReq? req);
      Task<bool> TryChangeStatPlanAsync(GameSession s, PlanAttrPointChangeReq req);
  }
  ```
- Wired in `HybridSync.Initialize()` **after** `if (!link.Enabled) return;`:
  ```csharp
  characterService.HybridProgression = progression;
  ```
- `CharacterStatsService.Sheet` (5 lines at top, right before memo lookup):
  ```csharp
  if (character.HybridProgression?.BuildStats(session) is { } hybrid)
  {
      readsHp = false;
      ApplyHpSp(session, hybrid);
      return hybrid;
  }
  ```
- `CharacterService.Sync.cs`:
  - `BuildBaseInfo(GameSession session)` becomes an instance method (update 1 external call in `CharacterInventoryService.cs:74` to `character.BuildBaseInfo(session)`), calling `HybridProgression?.ApplyBaseInfo(session, info);` before returning `info`.
  - `BuildAttr(GameSession session)` returns `HybridProgression.BuildAttr(session)` when non-null.
  - Note: because `PowerService.Tick` and `CharacterService.Login` call `BuildBaseInfo` and `BuildAttr`, **no periodic RO3 task can ever clobber rAthena's numbers**.
- `CharacterService.Progression.cs` & `RoleOperations.cs`:
  - Top of `AllocateAsync`: `if (HybridProgression is { } hp && await hp.TryAllocateAsync(session, req)) return;`
  - Top of `ResetStatsAsync`: `if (HybridProgression is { } hp && await hp.TryResetStatsAsync(session, req)) return;`
  - Top of `ChangeStatPlanAsync`: `if (HybridProgression is { } hp && await hp.TryChangeStatPlanAsync(session, req)) return;`

### Pattern 2: Tick-Coalesced Publishing in `HybridSync.Drain`
**What:** On login and level-up, rAthena sends 10–25 progression packets in a single TCP burst.
**How:**
- Track `ProgressionDirty` flags inside `HybridSync.SelfChange` (or `HybridProgression.ProgressionChange` struct): `BaseInfo`, `StatPlan`, `Stats`, `ShowStatChange`, `BaseExpGain`, `JobExpGain`.
- `Dispatch` routes:
  - `StatusFullEvent`, `CoupleStatusEvent`, `StatusNeededChangedEvent`, `StatusUpAckEvent`, `PlayerParamChangedEvent`, `PlayerExpChangedEvent`, `UnitEffectEvent` → `progression.Apply*(...)`.
  - `PlayerVitalsChangedEvent` (`SpHp..SpMaxSp`) stays routed to `combat.ApplyVitals(...)` unchanged!
  - `PlayerDisconnectedEvent` / `CleanupAccount` clears `progression.Clear(account)`.
- At the end of `Drain`:
  - If progression changed (and/or combat vitals changed), post `progression.PublishAsync(session, change)` on `GameLoop` (`loop.PostOwned`):
    1. Always sync `5066` (`RoleBaseInfoSync`) if `BaseInfo` changed and `5067` (`BaseAttrSync`) if `StatPlan` changed (`AutoSync` is safe even during `SceneLoading`, and deduplicates identical snapshots automatically!).
    2. If `!session.SceneLoading && session.ReceivesMessages`:
       - If `BaseExpGain > 0 || JobExpGain > 0`, send `31322` (`GetRewardNotify`) with `ItemId.BaseExp` / `ItemId.JobExp` and `RewardType = { 1 }`.
       - If `Stats` changed, call `character.SendStatsAsync(session, change.ShowStatChange)`.
    3. If `session.SceneLoading`, mark `PendingStatsRefresh = true` on `AccountProgressionState`; `OnSceneLoadedAsync` calls `character.RefreshStatsAsync(session)` once `30005 SceneLoaded` completes!

### Pattern 3: Pure RO1 Pre-Renewal Rules (`Rathena/Ro1StatRules.cs`)
**What:** Pure, deterministic, stateless helper class (easy to unit test thoroughly):
- `MaxStat = 99`
- `StepCost(int current)`: for `current` in `1..98`, returns `(current - 1) / 10 + 2` (`1..10 → 2`, `11..20 → 3`, ..., `81..90 → 10`, `91..98 → 11`).
- `RaiseCost(int from, int to)`: sums `StepCost(v)` for `v = from .. to - 1`.
- `TotalSpent(ReadOnlySpan<int> baseStats)`: sums `RaiseCost(1, s)` across all 6 stats.
- `ScaleExp(long ro1Exp, long ro1Next, long ro3Need)`:
  - If `ro1Next <= 0 || ro3Need <= 0`: return `Math.Max(0, ro1Exp)`.
  - If `ro1Exp <= 0`: return `0`.
  - If `ro1Exp >= ro1Next`: return `ro3Need`.
  - `long scaled = (long)Math.Floor((double)ro1Exp / ro1Next * ro3Need);`
  - If `scaled == 0 && ro3Need > 1`: `scaled = 1;` (show tiny sliver for non-zero EXP).
  - Return `Math.Clamp(scaled, 0, Math.Max(0, ro3Need - 1))`.
- `AmotionToAspd(int amotion)`: `Math.Clamp((2000 - amotion) / 10, 1, 190)` (returns `135` for Novice `amotion = 647`).

### Anti-Patterns to Avoid
- **Writing rAthena levels/EXP/stats into SQLite `RoleProgress`:** Pollutes RO3's persistent DB, fights `RoleStore` revision vectors / economy receipts, and causes stale values on reconnect. Keep SQLite `RoleProgress` untouched; overlay wire views via `IHybridProgression`.
- **Blocking `GameLoop` waiting for `0x00BC` after `31500`:** Never `await` a TCP reply inside `AllocateAsync` while holding `Character.StateLock`. Validate against RO1 rules locally, send `0x00BB`, reply `AllocateAttrPointRsp` immediately (matching `HybridCombat.TryCastAsync`/`TryReviveAsync`), and reconcile authoritatively when `0x00BC`/`0x00B0`/`0x0141`/`0x00BE` arrive.
- **Mapping RO1 `SP_SPEED` (`150` ms/cell) to RO3 `AttributeId.Speed` (`700`):** RO1 speed is inverted (lower = faster) and ~5× smaller numerically; writing `150` makes the player crawl at 1.5 m/s. Keep RO3 `DefaultSpeed` (`700`).
- **Breaking `PlayerVitalsChangedEvent` / `TryParseParChangePacket`:** Phase 2 tests (`RathenaProtocolTests.cs:249`, `HybridCombatTests.cs`) assert on `PlayerVitalsChangedEvent`. Keep `SpHp..SpMaxSp` routing to `PlayerVitalsChangedEvent` / `HybridCombat.ApplyVitals` and emit a separate `PlayerParamChangedEvent` for progression `0x00B0` varIds.
- **Changing `RoleBaseInfo.Career` in Phase 3:** Changing Career swaps the 3D model and `SkillService.CurrentAttack`, breaking normal attacks until RO1 job/skill mapping exists (Phase 6).

---

## Don't Hand-Roll

| Problem | Don't Build | Use Instead | Why |
|---------|-------------|-------------|-----|
| Incremental `5066` / `5067` protobuf diffs | Custom `*Increment` builders | `CharacterService.SyncAsync` (`AutoSync.Changes` / `AutoSync.Full`) | Handles version numbers, `syncAllMark`, map entry `all/inc/del` wrappers, and `PowerService.FillPlans` automatically `[VERIFIED: src/Ro3Emu.Server/Game/Core/AutoSync.cs:52-66]`. |
| Player HP/SP/death/revive tracking | Duplicate `SP_HP..SP_MAXSP` state in `HybridProgression` | Existing `HybridCombat.ApplyVitals` + `GetVitals` | Already handles HP→0 death, HP>0 revive, same-tick warp race (`PendingReviveClear`), and `30112`/`31024`/`31049` `[VERIFIED: src/Ro3Emu.Server/Rathena/HybridCombat.cs:259-349]`. |
| `31008` + `31048` stat broadcast | Manual `OnePropertyChange` / `AOIAttrChange` construction | `CharacterService.SendStatsAsync(session, showChange)` | Automatically tracks `SentPropertyIds`, refreshes `EntityProperties`, sets `AttrModTypeBase = 0`, and broadcasts `31048` to viewers `[VERIFIED: src/Ro3Emu.Server/Game/Character/CharacterStatsService.cs:358-376]`. |
| Level-up VFX/notification | Custom VFX packet | `5066` `RoleBaseInfo.Level` / `JobLevel` increment | RO3 client plays level-up VFX & popup automatically when `5066` raises `Level` or `JobLevel`. |

---

## Common Pitfalls

### Pitfall 1: RO3 `BasePointConfig` Caps Stat Cost at 4 (UI Allows Unaffordable Batches)
**What goes wrong:** At STR 30 with 20 free status points, the RO3 `Alt+A` UI lets the player click `+` 5 times (`5 × 4 = 20`) and sends `31500 { Points: { 1: 35 } }`, even though RO1 charges `4 + 5 + 5 + 5 + 5 = 24` points.
**Why it happens:** RO3 client's `BasePointConfig.json` has `_iStatusPoint = 4` flat from stat 23 through 100 `[VERIFIED: c:\Ragnarok3\ro3emu-hibrido-data\config\BasePointConfig.json:1]`.
**How to avoid:** Validate the entire requested batch against `Ro1StatRules.RaiseCost(current, target)` and `st.StatusPoints` BEFORE sending any `0x00BB`. If `totalCost > st.StatusPoints`, send ZERO `0x00BB` packets and reply `AllocateAttrPointRsp { Result = ErrorCodes.StatPointsShort, PlanIndex = req.PlanIndex, PlanBaseProperty = authoritativePlan }`.
**Warning signs:** Partial allocations where STR stops at 34 instead of 35 or `0x00BC ok=0` spam.

### Pitfall 2: `0x0141` (`ZC_COUPLESTATUS`) `statusType` Is 4 Bytes (`uint32`), Not 2 Bytes
**What goes wrong:** Reading `Pkt.U16(d, 2)` and `Pkt.I32(d, 4)` shifts every field by 2 bytes and corrupts `defaultStatus` and `plusStatus`.
**Why it happens:** Unlike `0x00B0` (`uint16 varID`), `PACKET_ZC_COUPLESTATUS` defines `uint32 statusType` at offset 2, `int32 defaultStatus` at offset 6, and `int32 plusStatus` at offset 10 `[VERIFIED: c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:21883-21889]`.
**How to avoid:** Parse `Pkt.U32(d, 2)`, `Pkt.I32(d, 6)`, `Pkt.I32(d, 10)` and verify with a `RathenaProtocolTests` unit test against the live bytes from `map_sequence.txt:9` (`4101 0D000000 01000000 00000000`).

### Pitfall 3: Login EXP Snapshot Mistaken for Kill EXP Gain (Fake `"+N EXP"` Toast on Login)
**What goes wrong:** On login, `0x0ACB` sends the character's existing `BaseExp` (e.g. `12,345`); diffing against initial `0` triggers a spurious `31322` `"+12345 Base EXP"` floating toast.
**Why it happens:** `AccountProgressionState` starts with `BaseExp = 0` before the first `0x0ACB` arrives.
**How to avoid:** Track `bool HasBaseExp` / `bool HasJobExp`. On the first `0x0ACB`/`0x00B1` for each, record the baseline without accumulating `BaseExpGain`/`JobExpGain`. Only emit `31322` on positive deltas *after* the baseline is established, and handle level-up wraparound (`newLevel > oldLevel` → `delta = Math.Max(0, oldNext - oldExp) + newExp`) vs death EXP loss (`newLevel == oldLevel && newExp < oldExp` → delta = 0).

### Pitfall 4: `StatsMemo` Serving Stale RO3 Stats or Failing `VerifyStatsCache`
**What goes wrong:** `CharacterStatsService.Sheet` caches `BuildStats` for 3 s in `session.StatsMemo` and `VerifyMemo` calls `Environment.FailFast` if inputs drift `[VERIFIED: src/Ro3Emu.Server/Game/Character/CharacterStatsService.Memo.cs:168-177]`.
**Why it happens:** If hybrid stats were patched *after* `StatsMemo` or mixed into `raw`, memo verification or 3 s staleness could overwrite rAthena stats.
**How to avoid:** Return `HybridProgression.BuildStats(session)` at the very top of `CharacterStatsService.Sheet` before `StatsMemo` is read or written, then call `ApplyHpSp(session, hybrid)`.

### Pitfall 5: `0x00BD` Overwriting Bonus Stats from `0x0141`
**What goes wrong:** In `map_sequence.txt:9-14,54-60`, rAthena sends `0x0141` (base + bonus) *before* `0x00BD` (base only), and sometimes `0x0141` again after. If `0x00BD` zeroed `BonusStats`, gear/job bonuses could flicker to 0.
**How to avoid:** `ApplyStatusFull` (`0x00BD`) updates `BaseStats[0..5]`, `NeededPoints[0..5]`, `StatusPoints`, and derived stats, leaving `BonusStats[0..5]` intact for `ApplyCoupleStatus` (`0x0141`) to maintain.

### Pitfall 6: `CodeShapeTests` Class Line & Dependency Ratchets
**What goes wrong:** `CharacterService` is ~2,365 / 2,500 lines (`MaxGameClassLines = 2500`), `HybridSync` is 11 / 14 deps (`ManyDependencies = 15`), and `RoleSessionService` is 19 / 20 deps.
**How to avoid:** Keep all hybrid logic in `Rathena/HybridProgression.cs` and `Rathena/Ro1StatRules.cs` (outside `Game/`, so not subject to `MaxGameClassLines`, and with <= 6 deps). Keep `CharacterService` additions to ~6 lines of thin delegation and zero new ctor parameters.

---

## Code Examples

### Pure `0x00BD` & `0x0ACB` Parsers (in `RathenaPlayer.cs`)
```csharp
// Source: c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:28281-28311 (PACKET_ZC_STATUS, 44 bytes)
internal static StatusFullEvent? TryParseStatusPacket(byte[] d)
{
    if (d.Length < 44 || Pkt.U16(d, 0) != 0x00BD) return null;
    return new StatusFullEvent(
        StatusPoints: Pkt.U16(d, 2),
        Str: d[4], NeededStr: d[5], Agi: d[6], NeededAgi: d[7], Vit: d[8], NeededVit: d[9],
        Int: d[10], NeededInt: d[11], Dex: d[12], NeededDex: d[13], Luk: d[14], NeededLuk: d[15],
        Atk1: Pkt.I16(d, 16), Atk2: Pkt.I16(d, 18), Matk1: Pkt.I16(d, 20), Matk2: Pkt.I16(d, 22),
        Def1: Pkt.I16(d, 24), Def2: Pkt.I16(d, 26), Mdef1: Pkt.I16(d, 28), Mdef2: Pkt.I16(d, 30),
        Hit: Pkt.I16(d, 32), Flee1: Pkt.I16(d, 34), Flee2: Pkt.I16(d, 36), Crit: Pkt.I16(d, 38),
        Aspd: Pkt.I16(d, 40));
}

// Source: c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt:21892-21897 (PACKET_ZC_LONGLONGPAR_CHANGE, 12 bytes)
internal static PlayerExpChangedEvent? TryParseLongLongParChangePacket(byte[] d) =>
    d.Length < 12 || Pkt.U16(d, 0) != 0x0ACB ? null : new PlayerExpChangedEvent(Pkt.U16(d, 2), Pkt.I64(d, 4));
```

### Outbound `0x00BB` (`CZ_STATUS_CHANGE`) Sender (in `RathenaPlayer.cs`)
```csharp
// Source: c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_packetdb_out.txt:12102 (packetdb_addpacket(0x00bb,5,clif_parse_StatusUp,2,4,0))
public void RaiseStat(ushort statusId, byte amount = 1)
{
    if (!Alive || amount == 0) return;
    var p = Pkt.Make(5, 0x00BB);
    Pkt.W16(p, 2, statusId);
    p[4] = amount;
    Send(p);
}
```

### Thin `CharacterStatsService.Sheet` Isolation (in `CharacterStatsService.cs`)
```csharp
// Source: src/Ro3Emu.Server/Game/Character/CharacterStatsService.cs:103-136
private StatSheet Sheet(GameSession session, bool fresh, out bool readsHp)
{
    if (character.HybridProgression?.BuildStats(session) is { } hybrid)
    {
        readsHp = false;
        ApplyHpSp(session, hybrid);
        return hybrid;
    }
    // ... existing native RO3 pipeline untouched ...
}
```

---

## Assumptions Log

All claims tagged `[ASSUMED]` below must be verified by **Claude** against `C:\Ragnarok\2_Server` (which is outside Gemini's sandbox) or live client play before/during execution:

| # | Claim | Section | Risk if Wrong | How Claude Verifies |
|---|-------|---------|---------------|---------------------|
| A1 | `enum _sp` values not seen in Novice `map_sequence.txt`: `SP_STATUSPOINT = 9`, `SP_BASELEVEL = 11`, `SP_USTR..SP_ULUK = 32..37`, `SP_ATTACK2 = 42`, `SP_MDEF1 = 47`, `SP_JOBLEVEL = 55` | Exact Packet Layouts (`0x00B0`, `0x00BE`) | Wrong varID breaks level-up, status points, or `0x00BE` parsing | Read `enum _sp` in `C:\Ragnarok\2_Server\src\map\map.hpp` |
| A2 | `CHARACTER_INFO` (155 B in `0x099D`/`0x0B72`) has `int32 joblevel` at byte offset `o + 24` | Exact Packet Layouts (`CHARACTER_INFO`) | Initial Job Level on login shows wrong number until first job level-up | Read `struct CHARACTER_INFO` in `C:\Ragnarok\2_Server\src\common\packets.hpp` / `char_clif.cpp` |
| A3 | `clif_parse_StatusUp` (`0x00BB`) accepts `amount = 1` per packet cleanly in a tight loop for batch allocations (`delta` packets), or supports `amount = delta` directly | Exact Packet Layouts (`0x00BB`) | Sending `amount > 1` might be clamped to 1 or rejected; sending `delta` single-point packets is safest | Read `clif_parse_StatusUp` in `C:\Ragnarok\2_Server\src\map\clif.cpp` and `pc_statusup` in `pc.cpp` |
| A4 | `0x019B` (`ZC_NOTIFY_EFFECT`) uses `effectId = 0` for Base Level Up and `effectId = 1` for Job Level Up | Exact Packet Layouts (`0x019B`) | Low (RO3 level-up VFX is driven by `5066`, not `0x019B`) | Read `clif_misceffect` / `pc_gainexp` in `C:\Ragnarok\2_Server\src\map\clif.cpp` / `pc.cpp` |
| A5 | RO3 `AttributeId.BaseAspd` (`115`, `_iDataType = 2`) displays `(2000 - amotion) / 10` (e.g., `135`) cleanly in the character stat panel, and `Matk` (`104`) displays `max_mattPower` | RO1 → RO3 Property Mapping | Cosmetic display scaling mismatch in character details panel | Live visual check in `Alt+A` details tab against rAthena `@stats` |
| A6 | When `31500 AllocateAttrPointReq` returns `ErrorCodes.StatPointsShort` (`200`) with the current authoritative `PlanBaseProperty` (e.g., when RO3's flat-4 UI lets the user try to spend more than RO1 allows), the RO3 client reverts the `Alt+A` preview cleanly without locking the button | `PROG-02` / Pitfall 1 | Client `Alt+A` preview could stay out of sync until reopened unless `5067` is also re-sent | Live check in `Alt+A`; optionally resend `5067` on refusal or add optional `ClientHooks` patch on `Lua_CFG_BasePointConfig` |

---

## Open Questions

1. **Optional `Ro3Emu.ClientHooks` patch for `Lua_CFG_BasePointConfig`? (RESOLVED)**
   - What we know: Server-side validation in `HybridProgression.TryAllocateAsync` already enforces RO1 cap 99 and RO1 costs (`2..11`) and prevents overspending. However, inside the Unity `Alt+A` window *before* clicking Confirm, RO3's client Lua displays its local `BasePointConfig` cost (`4` flat from stat 23..99).
   - Resolution (locked in Plan `03-02`): Phase 3 stays **server-only** (no `ClientHooks` build coupling). `HybridProgression.TryAllocateAsync` rejects RO1-unaffordable batches with `ErrorCodes.StatPointsShort` (`200`) + authoritative `PlanBaseProperty` and re-sends `5067` (`BaseAttrSync`) so `Alt+A` reverts cleanly. An optional `Lua_CFG_BasePointConfig` client hook can be added later only if live play shows the pre-confirm UI preview feels jarring above stat 30.
2. **RO3 Rank 2 `JobLvConfig` rows 1..14 having `_iJobeExp = 0`? (RESOLVED)**
   - What we know: In `JobLvConfig.json`, Novice (rank 1, career 1000) has valid `_iJobeExp > 0` for JobLv 1..10 (`101..110`), while 1st job (rank 2) has `_iJobeExp = 0` for JobLv 1..14 and `_iMaxJobLv = 40`.
   - Resolution (locked in Plan `03-02` & `03-03`): `Ro1StatRules.ScaleExp(ro1Exp, ro1Next, ro3Need)` returns `Math.Max(0, ro1Exp)` whenever `ro3Need <= 0 || ro1Next <= 0` (unit-tested in `03-03`), while Novice JobLv 1..10 scales proportionally into RO3's HUD bar.

---

## Environment Availability

| Dependency | Required By | Available | Version | Fallback |
|------------|------------|-----------|---------|----------|
| `.NET SDK` (`dotnet`) | Build & unit/integration tests | ✓ | `11.0.101` (builds `net10.0`) | — |
| `packet_lengths_20200401.txt` & `map_calibration.json` | Live hybrid server runtime | ✓ | In `C:\Ragnarok3\ro3emu-hibrido-data\rathena\` | `FakeRathenaServer.CreateHybridDataDir` generates synthetic files for tests |
| `C:\Ragnarok\2_Server` source | Verifying assumptions A1–A4 | ✗ (outside Gemini sandbox; accessible to Claude) | rAthena pre-re `20200401` | Claude verifies A1–A4 at start of Plan 03-01 |

---

## Validation Architecture

Skipped per `.planning/config.json` (`workflow.nyquist_validation: false` `[VERIFIED: .planning/config.json:11]`). Full automated test coverage is planned explicitly in Plan 03-03 (`RathenaProtocolTests` + `HybridProgressionTests` + `CodeShapeTests` + `HookOrderTests`).

---

## Security Domain

Applicable ASVS categories for this local single-player bridge:

| ASVS Category | Applies | Standard Control |
|---------------|---------|------------------|
| V2 Authentication | no | Handled in Phase 0 (`SdkEndpoints` / `RathenaLink`) |
| V3 Session Management | no | Handled by `SessionRegistry` / `RoleHandover` |
| V4 Access Control | yes | Only sessions with an active `RathenaPlayer` owned by `s.Account` can invoke hybrid stat allocation; `RouteAdmission.Role` enforces role ownership |
| V5 Input Validation | yes | Validate `AllocateAttrPointReq`: `PlanIndex == 0`, stat keys strictly in `1..6`, `target >= current`, `target <= 99`, exact RO1 batch cost `<= st.StatusPoints`, reject while dead/loading; validate inbound rAthena packet lengths (`d.Length >= expected`) before parsing |
| V6 Cryptography | no | Loopback local-network bridge; no crypto changes |

### Known Threat Patterns for `.NET 10` / Loopback Protocol Bridge

| Pattern | STRIDE | Standard Mitigation |
|---------|--------|---------------------|
| Out-of-bounds stat key / negative delta / cap bypass in `31500` | Tampering | Strict key `1..6`, `current <= target <= 99`, and `totalCost <= st.StatusPoints` checks before emitting any `0x00BB`; rAthena remains final authority |
| Integer overflow in EXP scaling (`ro1Exp * ro3Need`) | Tampering / DoS | Compute scaling in `double` (`(double)ro1Exp / ro1Next * ro3Need`) with clamping, never `long * long` |
| Truncated / malformed rAthena frame | Denial of Service | Pure `TryParse*` methods check `d.Length >= size` and exact opcode before `BinaryPrimitives` reads |

---

## Recommended Plan Breakdown (Gemini vs Claude per `docs/hybrid/DIVISAO-IA.md`)

Mirrors Phase 2's proven 3-plan split (`02-01` Claude → `02-02` Claude → `02-03` Gemini):

| Plan | Executor | Scope | Why This Executor |
|------|----------|-------|-------------------|
| **03-01** | `claude` | Verify A1–A4 in `C:\Ragnarok\2_Server`; extend `RathenaProtocol` (`Pkt.I64`/`W64`, `Manual` lengths), `RathenaEvents` (`enum _sp` + 7 progression event records), `RathenaChar` (`JobLevel`), and `RathenaPlayer` (`CHARACTER_INFO` `JobLevel`, `RaiseStat` `0x00BB`, `HandleProgressionPacket`, pure `TryParse*` methods). | New rAthena `PACKETVER 20200401` packet layouts and `C:\Ragnarok\2_Server` header verification (`DIVISAO-IA.md`). |
| **03-02** | `claude` | Add `Ro1StatRules`, `Game/Character/IHybridProgression.cs`, `Rathena/HybridProgression.cs` (per-account `GameLoop` state, coalesced `5066`/`5067`/`31008`/`31048`/`31322` publisher, `31500`/`31501`/`31504` interception, `StatSheet` overlay), wire `HybridSync` (12 deps), `CoreComposition`, and thin delegates in `CharacterService*` (~6 lines) & `CharacterStatsService` (5 lines). | `Rathena/` `GameLoop` session state sync, `AutoSync` / `CharacterStatsService` isolation, and live packet reconciliation (`DIVISAO-IA.md`). |
| **03-03** | `gemini` | Extend `FakeRathenaServer` with progression packet builders/senders (`0x00BD`, `0x0141`, `0x00BE`, `0x00BC`, `0x00B1`, `0x0ACB`, `0x019B`, `CHARACTER_INFO` `JobLevel`) and inbound `0x00BB` capture; add `RathenaProtocolTests` parser + `Ro1StatRules` tests; add end-to-end `HybridProgressionTests` covering `PROG-01`, `PROG-02`, RO1 cost/cap enforcement, non-hybrid isolation, and full CI verification (`dotnet build`, `dotnet test`, `CodeShapeTests`, `HookOrderTests`, `dotnet format`). | Automated tests, loopback fake fixtures, and verification following established Phase 1/2 patterns (`DIVISAO-IA.md`). |

---

## Sources

### Primary (HIGH confidence — Verified In-Repo & Local Files)
- `src/Ro3Emu.Server/Game/Character/CharacterService.cs`, `CharacterService.Progression.cs`, `CharacterService.Sync.cs`, `CharacterService.Login.cs`, `CharacterService.RoleOperations.cs`, `CharacterStatsService.cs`, `CharacterStatsService.Memo.cs`, `StatCalculator.cs`, `AttributeId.cs`, `ItemId.cs`, `PowerService.cs` — RO3 progression, `AutoSync`, `StatSheet`, `StatsMemo`, and `31500`/`31501`/`31504` handlers.
- `src/Ro3Emu.Server/Protos/romsg/MG_Common.proto:871-969,1039-1047`, `MG_Player.proto:13-53`, `MG_Entity.proto:69-78` — exact protobuf schemas.
- `src/Ro3Emu.Server/Rathena/HybridCombat.cs`, `HybridSync.cs`, `RathenaEvents.cs`, `RathenaPlayer.cs`, `RathenaProtocol.cs`, `RathenaLink.cs` — existing Phase 1/2 hybrid architecture.
- `c:\Ragnarok3\ro3emu-hibrido-data\rathena\packet_lengths_20200401.txt` — generated `PACKETVER 20200401` packet sizes.
- `c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt` & `pp_packetdb_out.txt` — preprocessed rAthena C++ packet structs and `packetdb_addpacket(0x00bb, ...)`.
- `c:\Ragnarok3\ro3-rathena-bridge\RathenaProbe\bin\Release\net10.0\map_sequence.txt` — live rAthena `PACKETVER 20200401` login packet sequence capture.
- `c:\Ragnarok3\ro3emu-hibrido-data\config\BasePointConfig.json`, `BaseLvConfig.json`, `JobLvConfig.json`, `AttributeConfig.json` — RO3 client progression & attribute tables.
- `tests/Ro3Emu.Tests/CodeShapeTests.cs`, `HookOrderTests.cs`, `RathenaProtocolTests.cs`, `HybridCombatTests.cs`, `Fixtures/FakeRathenaServer.cs` — CI ratchets and test infrastructure.

---

## Metadata

**Confidence breakdown:**
- Standard stack & RO3Emu internals: **HIGH** — every file, protobuf field, config table, and CI ratchet read directly.
- rAthena `PACKETVER 20200401` packet structs: **HIGH** — verified from preprocessed `pp_out.txt`, `pp_packetdb_out.txt`, `packet_lengths_20200401.txt`, and live `map_sequence.txt`; remaining `enum _sp` / `CHARACTER_INFO` / `clif_parse_StatusUp` details isolated in Assumptions Log A1–A4 for Claude.
- Architecture & pitfalls: **HIGH** — directly aligns with Phase 2's validated `IHybridCombat`/`HybridCombat` pattern.

**Research date:** 2026-12-14
**Valid until:** 2027-01-13 (stable brownfield codebase & fixed `PACKETVER 20200401`)
