# Phase 6: RO1 Skills - Research

**Researched:** 2026-12-20
**Domain:** rAthena `PACKETVER 20200401` skill list & point allocation (`0x010F`, `0x0111`, `0x07E1`, `0x010E`, `0x0441`, `0x0112`), targeted & ground-targeted skill execution (`0x0438`, `0x0366`), and cast/hit/heal/buff/ground/cooldown/failure feedback (`0x0B1A`, `0x01B9`, `0x01DE`, `0x0115`, `0x09CB`, `0x0117`, `0x09CA`, `0x0120`, `0x0110`, `0x043D`, `0x043E`, `0x0A27`) bridged into RO3Emu (`5025` `DBSkillData` / `WhellSkills[1..6]`, `31102`/`31100`/`31101`/`31103`/`31113`/`31119`/`31120`/`31037`, `HybridLooks` buff integration, plus `77023`/`77024` `Ro1SkillUi` & `HybridSkillGuard` in `Ro3Emu.ClientHooks`)
**Confidence:** HIGH (all S→C `PACKETVER 20200401` skill structs verified verbatim from `pp_out.txt` and `packet_lengths_20200401.txt`; RO3 `SkillConfig.json`, `SkillTreeConfig.json`, `BuffConfig.json`, `NPCConfig.json`, `SkillService.cs`, `SkillCastingService.*.cs`, `CombatService.cs`, `HybridLooks.cs` (`e034d23..c961864`), `HybridCombat.cs`, `HybridSync.cs`, `Ro1Layout.cs`, and `ServerImAdapter.cs` read verbatim in repo; 8 specific rAthena `clif_shuffle.hpp`/`clif.cpp`/`skill.hpp`/`status.hpp` checks & live Unity/xLua checks isolated in Assumptions Log `A1`–`A8` for Claude)

## Summary

Phase 6 completes the active RO1 gameplay loop (`SKIL-01`, `SKIL-02`): synchronizing the character's authoritative rAthena skill list and skill points (`0x010F`–`0x0112`, `0x07E1`, `0x0441`), binding active skills (at chosen cast level `1..N`) to the RO1 top hotbar (`Ro1Layout` slots 1–6: `1/F1, 2, 3, 4, Q, E`), executing targeted (`0x0438`) and ground-targeted (`0x0366`) skills on rAthena, and rendering authentic RO3 cast bars, projectiles, multi-hit damage, green heals, buff glows/icons, ground AoE effects, persistent skill cells, and cooldown sweeps in 3D without RO3 client or server validation blocks.

Four decisive architectural findings emerged from inspecting the recent commits (`e034d23..c961864`), the RO3 server/client-hook code, `SkillConfig.json`, and `pp_out.txt`:

1. **Build directly on Claude's recent `HybridLooks` (`e034d23..c961864`) and reserve `77023`/`77024` (not `77022`):**
   - Commits `e034d23..c961864` already added `HybridLooks` (`HybridBridges` now has 6 dependencies; `HybridSync` stays at 11), parsed `0x0983`/`0x043F`/`0x0196` (`StatusIconEvent`), added `BuffService.AddDisplayOnlyAsync` (`AttributeMultiplier = 0`), proved that RO3 renders support skill glows via `31101` `SkillHitInfo` using `CombatService.BuffHitEffect(skill.ScriptShow)` with `DamageType.DamageShare` and `Damage = 0` (`HybridLooks.cs:81-91`), AND **claimed custom message ID `77022`** for `HybridTintProtocol` (`HybridTintProtocol.cs:29`).
   - Phase 6 therefore reserves **`77023` (down) / `77024` (up)** for `HybridSkillProtocol.cs`, expands `HybridLooks.Icons` with classic Phase 6 self-buff EFSTs (Endure, Provoke, Improve Concentration, Hiding, Cloaking, Enchant Poison, Energy Coat, Crazy Uproar, Power Thrust, Maximize Power, Sight, Ruwach, Auto Guard, Defender, etc.), and deduplicates the `31101` glow so casting Blessing/Increase AGI does not fire the glow twice in the same tick (`0x09CB` + `0x0983`).
2. **Dual-integrated architecture (RO1 `Alt+S` Skill Window over `77023`/`77024` + Native RO3 `5025` `WhellSkills[1..6]` Hotbar & Native Visual Pipeline) beats pure-native AND pure-custom:**
   - **Why pure-native RO3 `Alt+S` fails:** RO3's `Alt+S` window reads static client-side `SkillTreeConfig` filtered by `Role.Career` (`SkillService.cs:144-154`), enforces RO3 prerequisites (`_kPreSkillRequired`), RO3 max levels (e.g. Mammonite/Angelus capped at 5 instead of RO1's 10), and separate RO3 per-rank skill point pools instead of RO1's single `SP_SKILLPOINT` (`RathenaEvents.SpSkillPoint = 12`). It completely lacks core RO1 skills (`NV_BASIC`, `NV_TRICKDEAD`, `AL_TELEPORT`, `AL_WARP`, `TF_STEAL`, `MG_NAPALMBEAT`, `MC_IDENTIFY`, `MC_VENDING`) and entire RO1 2-2 classes (Sage, Monk, Rogue, Alchemist, Bard, Dancer — none exist in `SkillTreeConfig.json`).
   - **Why native `5025` `WhellSkills[1..6]` + `31102` shines for the hotbar & 3D aiming:** `Ro1Layout.cs:29,167-196` ALREADY reparents RO3's 6 native skill slots (`UI_Com_JoyStickSkillItemWidget0..5`, keys `1/F1, 2, 3, 4, Q, E`) alongside 6 item slots (`5..0`) into the top RO1 bar. Virtually every iconic RO1 1st/2nd/Transcendent skill exists 1:1 in RO3 `SkillConfig.json` with matching icons, targeting indicators (`_iRelease = 1` Lock, `2` FixCircle, `7` DragRect, `8` DragCircle), projectiles (`31120` Fire/Cold/Lightning Bolt, Double Strafe), heal points (`HealEffect`), buff glows (`BuffHitEffect`), and persistent ground skill NPCs (`NPCConfig 1200001..1200020`, `EntityType = 4` for Storm Gust, LoV, Safety Wall, Fire Wall, Quagmire, Meteor Storm, Pneuma!).
   - **Combined design:** A compact IMGUI **`Ro1SkillUi`** (`77023`/`77024`, reusing `Ro1NpcUi`'s `ScreenSpaceOverlay` click-blocker pattern) opens on `Alt+S` to display the authoritative rAthena skill list (`0x010F`), remaining `SP_SKILLPOINT`, `[+]` upgrade buttons (`0x0112`), cast-level selectors (`1..learned`), direct `[Cast]` for utility skills, and `[1]`–`[6]` hotbar slot binding buttons. Binding a skill updates `HybridSkills`'s 6-slot table (persisted to `<DataDir>/rathena/skill_bars.json`), assigns each bound slot a **bijectively distinct** RO3 `SkillConfig` row (via `HybridSkillMap` + 6-entry fallback pools per targeting type so unmapped RO1 skills never collide on `31102`), and pushes `5025` `DBSkillData` so RO3's native top bar draws the icons, aiming reticles, and `31113` cooldown sweeps! A lightweight `HybridSkillGuard` in `Ro3Emu.ClientHooks` relaxes RO3's client-side `_iSkillCondition`/`_kCost`/range pre-checks in hybrid mode so rAthena is the sole cast validator.
3. **Critical `PACKETVER 20200401` struct discoveries verified from `pp_out.txt`:**
   - Cast bar start is **`0x0B1A` (`PACKET_ZC_USESKILL_ACK`, 29 bytes)**, NOT legacy `0x07FB` (`0x07FB` is absent at `PACKETVER 20200401`!).
   - Non-damage/buff/heal skill use is **`0x09CB` (`PACKET_ZC_USE_SKILL`, 17 bytes, `int32 level`)**, NOT legacy `0x011A`.
   - `SKILLDATA` in `0x010F` (`ZC_SKILLINFO_LIST`) and `0x0111` (`ZC_ADD_SKILL`, 39B) is **37 bytes** (`uint16 id`, `int32 inf`, `uint16 level`, `uint16 sp`, `uint16 range2`, `char name[24]`, `uint8 upFlag`), and updates arrive via `0x07E1` (15B) or `0x010E` (11B).
   - Persistent ground skill cells use **`0x09CA` (`packet_skill_entry`, variable `-1`, 23B)** and disappear on `0x0120` (6B); cooldowns use `0x043D` (8B) and `0x043E` (variable `-1`).
   - Outbound C→S `CZ_USE_SKILL2` (`0x0438`) and `CZ_USE_SKILL_TOGROUND2` (`0x0366`) are **shuffled** at `PACKETVER 20200401` (`packet_lengths_20200401.txt` shows unshuffled legacy `0x0438 6` and `0x0366 90`!) and are explicitly flagged in **A1** for Claude to verify in `C:\Ragnarok\2_Server\src\map\clif_shuffle.hpp`.
4. **Zero `CodeShapeTests` pressure:** Adding `HybridSkills` to `HybridBridges` brings `HybridBridges` to 7 dependencies and keeps `HybridSync` at **11 dependencies** (well below `ManyDependencies = 15`); `SkillService` gets a single `public IHybridSkills? Hybrid { get; set; }` property (keeping its 5 constructor deps untouched); `HybridCombat` delegates non-normal `31102` casts through a delegate/property wired in `HybridSync.Initialize()` (keeping its 10 deps untouched); `HybridUid` adds kind bit `2` (`SkillUnitBit = 2L << 32`) cleanly disjoint from units (`0`) and floor items (`1`).

**Primary recommendation:** Split Phase 6 into 4 waves per `docs/hybrid/DIVISAO-IA.md`: **Plan `06-01` (Gemini)** builds the shared linked `HybridSkillProtocol.cs` (`77023`/`77024`), `HybridSkillMap.cs` (~90+ classic RO1 skills → verified RO3 `SkillConfig` groups + ground `NPCConfig` templates + collision-free 6-slot fallback pools + `<DataDir>/rathena/skill_map.json` overrides), `HybridUid` skill-unit helpers, `IHybridSkills`, and unit tests; **Plan `06-02` (Claude)** verifies `A1`–`A4` in `C:\Ragnarok\2_Server\src\map\` and implements `PACKETVER 20200401` skill protocol lengths, events, and `RathenaPlayer.Skills.cs`; **Plan `06-03` (Claude)** implements server `HybridSkills` (`5025` hotbar sync, `77023`/`77024` transport, `31102`/`31124` active skill bridge, `31100`/`31101`/`31103`/`31113`/`31119`/`31120`/`31037` visual renderer, `HybridLooks` buff expansion & glow deduplication) and `Ro3Emu.ClientHooks` (`ServerImAdapter` `77023`/`77024`, `Ro1SkillUi`, `HybridSkillGuard`) with live verification of `A5`–`A8`; **Plan `06-04` (Gemini)** extends `FakeRathenaServer`, adds `RathenaProtocolTests` + `HybridSkillsTests` loopback suite, verifies full CI, and closes Phase 6.

## Project Constraints (from `AGENTS.md` & `docs/hybrid/DIVISAO-IA.md`)

- **AI Work Split (`docs/hybrid/DIVISAO-IA.md:9-18`)**:
  - **Gemini**: research, planning, shared binary protocol codec (`HybridSkillProtocol.cs`), RO1→RO3 skill visual/name/ground-NPC mapping table (`HybridSkillMap.cs`), `HybridUid` + `IHybridSkills`, loopback `FakeRathenaServer` fixtures, unit/integration tests, documentation.
  - **Claude (mandatory specialist)**: confirming `PACKETVER 20200401` rAthena skill opcodes, shuffled C→S layouts, `e_skill_unit_id`, `efst_type`, and failure codes in `C:\Ragnarok\2_Server\src\map\`, implementing `RathenaPlayer.Skills.cs` + `HybridSkills` GameLoop sync + `HybridLooks` deduplication, and ALL `src/Ro3Emu.ClientHooks` work (`Ro1SkillUi`, `HybridSkillGuard`, `ServerImAdapter`, `Ro3Emu.ClientHooks.dll` rebuild & `client-stamp.ps1`, live client verification).
- **Code quality & `CodeShapeTests` (`tests/Ro3Emu.Tests/CodeShapeTests.cs:14-40`)**:
  - `MaxMethodLines = 80` (`MethodsOver80Lines = 65`), `ManyDependencies = 15` (`ClassesWith15OrMoreDependencies = 25`), `MaxClassDependencies = 20` (`ClassesOver20Dependencies = 0`), `MaxGameClassLines = 2500`, `MaxLineLength = 200`, `NumericSendGameCalls = 0`, `NumericRouteMaps = 0`.
  - Zero warnings in `Release` (`dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release`), no `#pragma warning disable` / `NoWarn` / `!` suppressions, `[LoggerMessage]` source-generated logging (`CA1848`), primary constructors when only storing parameters.
  - `Ro3Emu.ClientHooks.csproj` targets Unity Mono `netstandard2.1` (`<Nullable>disable</Nullable>`, no `System.Text.Json`); shared linked `HybridSkillProtocol.cs` must start with `#nullable enable` and use `System.IO.BinaryWriter`/`BinaryReader` + `Encoding.UTF8` only (same pattern as `HybridNpcProtocol.cs` and `HybridTintProtocol.cs`, linked in `Ro3Emu.Server.csproj:33-36`).
  - `HookOrderTests` scans `Ro3Emu.Server.Game*` hook lists only; registering `HybridSkills` as `IMessageModule` (`77024`, gated on `link.Enabled`) does not affect `Snapshots/hook-order.txt`.
  - No new `Task.Delay`, `ServerHost.Create`, or `ClearAllPools` in tests; synthetic data only in `[Fact]` tests.
- **Git & process safety (`AGENTS.md:76-77`, `DIVISAO-IA.md:57-61`)**:
  - One AI edits at a time; short imperative English commits with **no tool attribution trailers**.
  - Never stop user-launched `Ro3Emu.Server`, Unity client, or rAthena processes; use isolated `-o` if the server exe is locked.

## Architectural Responsibility Map

| Capability | Primary Tier | Secondary Tier | Rationale |
|------------|-------------|----------------|-----------|
| rAthena skill list, updates & point allocation (`0x010F`–`0x0112`, `0x07E1`, `0x0441`) | `Rathena/` (`RathenaPlayer.Skills.cs` + `HybridSkills`) | `Rathena/` (`HybridProgression` `SpSkillPoint`) | rAthena is authoritative for learned RO1 skills, prerequisites (`upFlag`), SP costs, ranges, and remaining `SP_SKILLPOINT`; `HybridSkills` owns per-account loop state and never mutates SQLite `RoleProgress.Skills`. |
| RO1 Skill Window (`Alt+S`) & custom transport (`77023` / `77024`) | Shared linked `Ro3Emu.ClientHooks/HybridSkillProtocol.cs` | `Ro3Emu.ClientHooks` (`Ro1SkillUi`, `ServerImAdapter`) & `HybridSkills` (`IMessageModule`) | RO3's native `Alt+S` is career-locked to `SkillTreeConfig` and cannot represent RO1 skills (`NV_BASIC`, `AL_TELEPORT`, 2-2 jobs) or RO1 upgrade/cast-level rules; `77023`/`77024` rides the existing encrypted gate channel right after `HybridTintProtocol` (`77022`). |
| Top hotbar binding (`Ro1Layout` slots 1–6) & native targeting reticles | `Rathena/` (`HybridSkills` via `SkillService.Hybrid` → `5025` `DBSkillData`) | `Rathena/` (`HybridSkillMap` bijective 6-slot mapping + `skill_bars.json`) | Pushing bound RO1 skills into `DBSkillData.SkillWheel.WhellSkills[1..6]` gives native RO3 icons on `Ro1Layout` (`1/F1, 2, 3, 4, Q, E`), native 3D `DragCircle`/`DragRect` ground reticles, native target lock, and native `31113` radial cooldown sweeps. |
| Client-side cast validation bypass | `Ro3Emu.ClientHooks` (`HybridSkillGuard` in `LuaPatches`) | `SkillCastingService` (`31132` `SkillBeAffectedParamExNotify` if needed) | RO3 Lua pre-checks `_iSkillCondition` (weapon subtype), `_kCost` (RO3 SP/HP/item), and range before sending `31102`; relaxing these in hybrid mode guarantees rAthena is the sole authority for skill cast validation. |
| Targeted (`0x0438`) & ground (`0x0366`) skill execution | `Rathena/` (`HybridSkills.TryCastAsync` via `HybridCombat` `31102` delegation) | `Rathena/` (`RathenaLink.ToRathena`, `HybridCombat` `LastLockedTargetAid`) | `HybridCombat.TryCastAsync` routes non-normal `31102` casts to `HybridSkills`, which maps `req.SkillId` → `(Ro1SkillId, CastLevel)` and forwards `0x0438` (unit/self) or `0x0366` (ground cell) to rAthena, clearing active auto-attack holds. |
| 3D visual feedback (cast bar, bullets, hits, heals, buffs, ground AoE, cooldowns, errors) | `Rathena/` (`HybridSkills` + `HybridTickBatch` + `HybridLooks`) | `Game/Combat` (`CombatService.HitEffect`/`HealEffect`/`BuffHitEffect`, `SkillCastingService.BulletEffect`, `BuffService.AddDisplayOnlyAsync`) | Reuses RO3Emu's proven native visual messages (`31100`, `31101`, `31103`, `31113`, `31119`, `31120`, `31037` `SkillObject`) and Claude's `HybridLooks` buff/glow pipeline (`c961864`) with per-tick glow deduplication. |

## Phase Requirements

| ID | Description | Research Support |
|----|-------------|------------------|
| **SKIL-01** | Sync rAthena character skill list (`0x010F` `ZC_SKILLINFO_LIST` and updates) and map RO1 skills to RO3 skill entries/slots usable on the RO1 F1–F12 top hotbar. | Verified `0x010F` (`SKILLDATA` 37B), `0x0111` (39B), `0x07E1` (15B), `0x010E` (11B), `0x0441` (4B) verbatim from `pp_out.txt:25743-25797,27861-27869,28561-28565`; verified `SpSkillPoint = 12` already tracked in `HybridProgression.Sync.cs:28`; verified `Ro1Layout.cs:29,167-196` uses RO3's 6 native skill slots (`WhellSkills[1..6]`, keys `1/F1, 2, 3, 4, Q, E`) + 6 item slots (`5..0`); verified ~90+ classic RO1 skills exist in `SkillConfig.json` for `HybridSkillMap` with collision-free fallback pools; designed `77023`/`77024` `Ro1SkillUi` for `Alt+S` list/upgrade (`0x0112`)/cast-level/binding + `5025` `DBSkillData` hotbar sync. |
| **SKIL-02** | Bridge targeted and ground-targeted skill casts (`0x0438`, `0x0366`) from RO3 to rAthena and render rAthena cast/effect/damage feedback (`0x07FB`, `0x01DE`, etc.) without RO3 client/server validation conflicts. | Verified `HybridCombat.cs:133-138` currently returns `ErrorCodes.FeatureUnavailable` for non-normal `31102` casts; verified `PACKETVER 20200401` cast bar packet is **`0x0B1A` (29B)** (not `0x07FB`), damage hit is `0x01DE` (33B) & knockback `0x0115` (35B), non-damage/heal/buff is `0x09CB` (17B), instant ground visual is `0x0117` (18B), persistent ground unit is `0x09CA` (varlen 23B) / `0x0120` (6B), failure ack is `0x0110` (14B), cooldown is `0x043D` (8B) / `0x043E` (varlen), cast interrupt is `0x01B9` (6B) (`pp_out.txt`); verified RO3 `31100` (`ChantMs`), `31103` (`SkillEnd`), `31120` (`SkillFixTimeBulletNotify`), `31101` (`HitEffect`/`HealEffect`/`BuffHitEffect` + `DamageType.Heal`/`DamageShare`), `31119` (`SkillEffectDisplayNotify`), `31037` (`EntityType = 4` `NPCConfig 1200001..1200020`), and `31113` (`SkillCdNotify`); flagged shuffled `0x0438`/`0x0366` and `HybridSkillGuard` Lua bypass in `A1`/`A7`. |

## Standard Stack

No new external NuGet packages are required; Phase 6 uses the existing .NET 10 server stack (`Ro3Emu.Server`) and Unity Mono `netstandard2.1` client-hook stack (`Ro3Emu.ClientHooks`).

### Key Existing Components Reused
| Component | Location | Role in Phase 6 |
|-----------|----------|-----------------|
| `RoPacketTable` / `Pkt` | `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs:32-123` | Add `ManualSkills(ushort id)` alongside `ManualNpc` so `RoPacketTable.Empty` (tests) and live connections frame every Phase 6 skill packet accurately. |
| `HybridLooks` & `BuffService.Hybrid` | `src/Ro3Emu.Server/Rathena/HybridLooks.cs:23-92`, `src/Ro3Emu.Server/Game/Combat/BuffService.Hybrid.cs:12-20` | Reuse `BuffService.AddDisplayOnlyAsync` + `ShowSkillGlowAsync` (`31101` `BuffHitEffect` + `DamageType.DamageShare`) for support/buff skills; expand `HybridLooks.Icons` with Phase 6 self-buff EFSTs and deduplicate per-tick glows with `HybridSkills`. |
| `HybridCombat` & `HybridTickBatch` | `src/Ro3Emu.Server/Rathena/HybridCombat.cs:125-171`, `src/Ro3Emu.Server/Rathena/HybridWorldMirror.cs:14-27,359-384` | Delegate non-normal `31102` casts from `HybridCombat.TryCastAsync` to `HybridSkills`; extend `HybridTickBatch` with `SkillBullets` (`31120`), `SkillEffects` (`31119`), and `SkillEnds` (`31103`) sent in exact visual order (`31100` → `31120` → `31119` → `31101` → `31103`). |
| `SkillService` | `src/Ro3Emu.Server/Game/Character/SkillService.cs:15-52,669-695,826-1170` | Add `public IHybridSkills? Hybrid { get; set; }` so `SyncAsync`/`Shown` serves `HybridSkills`'s `5025` `DBSkillData` (`WhellSkills[1..6]`) and `31151`/`31153`/`31152`/`31156`/`31159`/`31160` delegate cleanly without writing SQLite `RoleProgress.Skills`. |
| `CombatService` & `SkillCastingService` visual helpers | `src/Ro3Emu.Server/Game/Combat/CombatService.cs:562-593`, `SkillCastingService.Protocol.cs:300-331` | Reuse `combat.HitEffect(scriptShow)`, `combat.HealEffect(scriptShow)`, `combat.BuffHitEffect(scriptShow)`, and expose `combat.BulletEffect(scriptShow)` / `BulletLifeTime` for `31120` projectiles (Fire/Cold/Lightning Bolt, Double Strafe, etc.). |
| `HybridBridges` & `HybridSync` | `src/Ro3Emu.Server/Rathena/HybridBridges.cs:7-21`, `HybridSync.cs:12-16,107-173` | Add `HybridSkills` to `HybridBridges` (6 → 7 deps; `HybridSync` stays at 11 deps); route `SpSkillPoint` and all Phase 6 skill events in `HybridSync.Dispatch` + `SelfChange`. |
| `HybridUid` | `src/Ro3Emu.Server/Rathena/HybridUid.cs:10-32` | Add `SkillUnitBit = 2L << 32`, `FromSkillUnit(uint aid)`, `IsSkillUnit(long uid)` for `0x09CA`/`0x0120` persistent ground skill objects (disjoint from `IsUnit` kind 0 and `IsFloorItem` kind 1). |
| `Ro1Layout`, `Ro1NpcUi.Host`, `ServerImAdapter`, `LuaPatches` | `src/Ro3Emu.ClientHooks/` (`Ro1Layout.cs`, `Ro1NpcUi.Host.cs`, `ServerImAdapter.cs:174-214`, `LuaPatches.cs:120-133`) | Keep `Ro1Layout`'s 6 native skill slots (`1/F1, 2, 3, 4, Q, E`) + 6 item slots (`5..0`); route `77023` down / `77024` up through `ServerImAdapter`; reuse `Ro1NpcUi.Host`'s `ScreenSpaceOverlay` click-blocker for `Ro1SkillUi`; add `HybridSkillGuard` to `LuaPatches`. |

## Exact `PACKETVER 20200401` rAthena Skill Packet Layouts

All byte offsets below are little-endian. Structs tagged `[VERIFIED: pp_out.txt:...]` were read verbatim from `c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt`; unverified `clif_shuffle.hpp` / `clif_packetdb.hpp` / `clif.cpp` / `skill.hpp` details are explicitly tagged `[ASSUMED]` and logged in `A1`–`A4` for Claude.

### 1. Skill List, Updates & Point Allocation (`SKIL-01`)

#### `SKILLDATA` Sub-Struct — **37 bytes** `[VERIFIED: pp_out.txt:25743-25751]`
```c
struct SKILLDATA {
	uint16 id;           // +0  (2B) RO1 skill ID (e_skill)
	int inf;             // +2  (4B) target type bitmask (0=passive, 1=attack, 2=ground, 4=self, 16=support, 32=trap — verify A2)
	uint16 level;        // +6  (2B) learned level
	uint16 sp;           // +8  (2B) SP cost at current level
	uint16 range2;       // +10 (2B) cast range in cells
	char name[(23 + 1)]; // +12 (24B) NUL-terminated internal name (e.g. "SM_BASH")
	uint8 upFlag;        // +36 (1B) 1 = upgradable now with a skill point, 0 = not upgradable
}; // total = 37 bytes
```

#### `0x010F` `PACKET_ZC_SKILLINFO_LIST` (S→C) — **variable (`-1`), 4B header + N × 37B** `[VERIFIED: pp_out.txt:25764-25772 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_SKILLINFO_LIST {
	int16 packetType;      // offset 0 (2B) = 0x010F
	int16 packetLength;    // offset 2 (2B)
	struct SKILLDATA skills[]; // offset 4.. (stride 37B)
};
```

#### `0x0111` `PACKET_ZC_ADD_SKILL` (S→C) — **39 bytes** `[VERIFIED: pp_out.txt:25754-25761 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_ADD_SKILL {
	int16 packetType;      // offset 0 (2B) = 0x0111
	struct SKILLDATA skill; // offset 2..38 (37B)
}; // total = 39 bytes
```

#### `0x07E1` `PACKET_ZC_SKILLINFO_UPDATE2` (S→C) — **15 bytes** `[VERIFIED: pp_out.txt:25788-25797 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_SKILLINFO_UPDATE2 {
	int16 packetType; // offset 0  (2B) = 0x07E1
	uint16 id;        // offset 2  (2B)
	int32 inf;        // offset 4  (4B)
	uint16 level;     // offset 8  (2B)
	uint16 sp;        // offset 10 (2B)
	uint16 range2;    // offset 12 (2B)
	uint8 upFlag;     // offset 14 (1B)
}; // total = 15 bytes
```

#### `0x010E` `PACKET_ZC_SKILLINFO_UPDATE` (S→C) — **11 bytes** `[VERIFIED: pp_out.txt:27861-27869 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_SKILLINFO_UPDATE {
	uint16 packetType; // offset 0  (2B) = 0x010E
	uint16 skillId;    // offset 2  (2B)
	uint16 level;      // offset 4  (2B)
	uint16 sp;         // offset 6  (2B)
	uint16 range2;     // offset 8  (2B)
	bool upFlag;       // offset 10 (1B)
}; // total = 11 bytes (preserves existing inf)
```

#### `0x0441` `PACKET_ZC_SKILLINFO_DELETE` (S→C) — **4 bytes** `[VERIFIED: pp_out.txt:28561-28565 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_SKILLINFO_DELETE {
	uint16 packetType; // offset 0 (2B) = 0x0441
	uint16 skillID;    // offset 2 (2B)
}; // total = 4 bytes
```

#### `0x0112` `CZ_UPGRADE_SKILLLEVEL` (C→S) — **4 bytes** `[VERIFIED: packet_lengths_20200401.txt: 0x0112 4]` (offsets `[ASSUMED]` → **A1**)
- `0..1`: `uint16 0x0112`
- `2..3`: `uint16 skillId`

### 2. Outbound Skill Execution (C→S, `SKIL-02`) — **SHUFFLED OPCODES (`[ASSUMED]` → A1!)**

`packet_lengths_20200401.txt` prints legacy unshuffled packetdb lengths (`0x0438 6`, `0x0366 90`), exactly like `0x0437` (`CZ_REQUEST_ACT2`) and `0x035F` (`CZ_REQUEST_MOVE2`). **Claude MUST verify exact `PACKETVER 20200401` (`> 20180307`) opcodes, byte lengths, and field order (`lv` vs `skillId`) in `C:\Ragnarok\2_Server\src\map\clif_shuffle.hpp` and `clif_packetdb.hpp` in A1:**
- **Targeted / Self Skill (`clif_parse_UseSkillToId`)**: candidate **`0x0438`**, **10 bytes**: `uint16 opcode` (0), `uint16 lv` (2), `uint16 skillId` (4), `uint32 targetId` (6).
- **Ground-Targeted Skill (`clif_parse_UseSkillToPos`)**: candidate **`0x0366`**, **10 bytes**: `uint16 opcode` (0), `uint16 lv` (2), `uint16 skillId` (4), `uint16 x` (6), `uint16 y` (8).

### 3. Inbound Skill Execution, Cast Bar, Ground, Cooldown & Failure Packets (S→C, `SKIL-02`)

#### `0x0B1A` `PACKET_ZC_USESKILL_ACK` (S→C) — **29 bytes** `[VERIFIED: pp_out.txt:25445-25457 & packet_lengths_20200401.txt: 0x0B1A 29]`
```c
struct PACKET_ZC_USESKILL_ACK {
	int16 packetType; // offset 0  (2B) = 0x0B1A (NOTE: NOT legacy 0x07FB!)
	uint32 srcId;     // offset 2  (4B) caster AID
	uint32 dstId;     // offset 6  (4B) target AID (0 for ground skill)
	uint16 x;         // offset 10 (2B) ground cell X (if dstId == 0)
	uint16 y;         // offset 12 (2B) ground cell Y (if dstId == 0)
	uint16 skillId;   // offset 14 (2B) RO1 skill ID
	uint32 element;   // offset 16 (4B) skill element
	uint32 delayTime; // offset 20 (4B) cast time in ms (-> RO3 31100 ChantMs)
	uint8 disposable; // offset 24 (1B)
	uint32 attackMT;  // offset 25 (4B) caster motion time in ms
}; // total = 29 bytes
```

#### `0x01B9` `PACKET_ZC_DISPEL` (S→C) — **6 bytes** `[VERIFIED: pp_out.txt:28325-28329 & packet_lengths_20200401.txt: 0x01B9 6]`
```c
struct PACKET_ZC_DISPEL {
	int16 packetType; // offset 0 (2B) = 0x01B9 (cast interrupted / cancelled)
	uint32 gid;       // offset 2 (4B) caster AID
}; // total = 6 bytes
```

#### `0x01DE` `PACKET_ZC_NOTIFY_SKILL` (S→C) — **33 bytes** `[VERIFIED: pp_out.txt:26151-26164 & packet_lengths_20200401.txt: 0x01DE 33]`
```c
struct PACKET_ZC_NOTIFY_SKILL {
	int16 PacketType; // offset 0  (2B) = 0x01DE
	uint16 SKID;      // offset 2  (2B) RO1 skill ID
	uint32 AID;       // offset 4  (4B) caster AID
	uint32 targetID;  // offset 8  (4B) target AID
	uint32 startTime; // offset 12 (4B)
	int32 attackMT;   // offset 16 (4B) caster motion ms
	int32 attackedMT; // offset 20 (4B) target flinch ms
	int32 damage;     // offset 24 (4B) damage (verify div<0 convention in A2)
	int16 level;      // offset 28 (2B) skill level
	int16 count;      // offset 30 (2B) hit count / div (e.g. Fire Bolt Lv 5 => 5)
	int8 action;      // offset 32 (1B) e_damage_type
}; // total = 33 bytes
```

#### `0x0115` `PACKET_ZC_NOTIFY_SKILL_POSITION` (S→C) — **35 bytes** `[VERIFIED: pp_out.txt:26209-26225 & packet_lengths_20200401.txt: 0x0115 35]`
```c
struct PACKET_ZC_NOTIFY_SKILL_POSITION {
	int16 PacketType; // offset 0  (2B) = 0x0115 (knockback skill hit: Arrow Repel, Magnum Break, Bowling Bash)
	uint16 SKID;      // offset 2  (2B)
	uint32 AID;       // offset 4  (4B)
	uint32 targetID;  // offset 8  (4B)
	uint32 startTime; // offset 12 (4B)
	int32 attackMT;   // offset 16 (4B)
	int32 attackedMT; // offset 20 (4B)
	int16 xPos;       // offset 24 (2B) target knockback X
	int16 yPos;       // offset 26 (2B) target knockback Y
	int16 damage;     // offset 28 (2B) NOTE: int16 (not int32)!
	int16 level;      // offset 30 (2B)
	int16 count;      // offset 32 (2B)
	int8 action;      // offset 34 (1B)
}; // total = 35 bytes
```

#### `0x09CB` `PACKET_ZC_USE_SKILL` (S→C) — **17 bytes** `[VERIFIED: pp_out.txt:26168-26176 & packet_lengths_20200401.txt: 0x09CB 17]`
```c
struct PACKET_ZC_USE_SKILL {
	int16 PacketType; // offset 0  (2B) = 0x09CB (non-damage: Heal, buffs, Provoke, Sight, Hiding, etc.)
	uint16 SKID;      // offset 2  (2B)
	int32 level;      // offset 4  (4B) skill level OR HP healed amount for AL_HEAL/NV_FIRSTAID (verify A2)
	uint32 targetAID; // offset 8  (4B)
	uint32 srcAID;    // offset 12 (4B)
	int8 result;      // offset 16 (1B) 1 = success, 0 = fail
}; // total = 17 bytes
```

#### `0x0117` `PACKET_ZC_NOTIFY_GROUNDSKILL` (S→C) — **18 bytes** `[VERIFIED: pp_out.txt:26189-26198 & packet_lengths_20200401.txt: 0x0117 18]`
```c
struct PACKET_ZC_NOTIFY_GROUNDSKILL {
	int16 PacketType; // offset 0  (2B) = 0x0117 (instant ground AoE visual)
	uint16 SKID;      // offset 2  (2B)
	uint32 AID;       // offset 4  (4B) caster AID
	int16 level;      // offset 8  (2B)
	int16 xPos;       // offset 10 (2B)
	int16 yPos;       // offset 12 (2B)
	uint32 startTime; // offset 14 (4B)
}; // total = 18 bytes
```

#### `0x09CA` `packet_skill_entry` (S→C) — **variable (`-1`), 23 bytes** & `0x0120` `PACKET_ZC_SKILL_DISAPPEAR` — **6 bytes** `[VERIFIED: pp_out.txt:21620,22927-22948,28555-28559 & packet_lengths_20200401.txt]`
```c
struct packet_skill_entry {
	int16 PacketType;    // offset 0  (2B) = 0x09CA
	int16 PacketLength;  // offset 2  (2B) = 23
	uint32 AID;          // offset 4  (4B) ground skill unit GID
	uint32 creatorAID;   // offset 8  (4B) caster AID
	int16 xPos;          // offset 12 (2B)
	int16 yPos;          // offset 14 (2B)
	int32 job;           // offset 16 (4B) e_skill_unit_id (UNT_FIREWALL, UNT_SAFETYWALL, UNT_PNEUMA, ...)
	int8 RadiusRange;    // offset 20 (1B)
	uint8 isVisible;     // offset 21 (1B)
	uint8 level;         // offset 22 (1B)
}; // total = 23 bytes

struct PACKET_ZC_SKILL_DISAPPEAR {
	int16 packetType;    // offset 0 (2B) = 0x0120
	uint32 GID;          // offset 2 (4B)
}; // total = 6 bytes
```

#### `0x0110` `PACKET_ZC_ACK_TOUSESKILL` (S→C) — **14 bytes** `[VERIFIED: pp_out.txt:23941-23954 & packet_lengths_20200401.txt: 0x0110 14]`
```c
struct PACKET_ZC_ACK_TOUSESKILL {
	int16 packetType; // offset 0  (2B) = 0x0110 (skill use failure feedback)
	uint16 skillId;   // offset 2  (2B)
	int32 btype;      // offset 4  (4B) e_useskill_fail
	uint32 itemId;    // offset 8  (4B) missing catalyst item ID (if any)
	uint8 flag;       // offset 12 (1B) 0 = fail
	uint8 cause;      // offset 13 (1B) e_useskill_fail_cause
}; // total = 14 bytes
```

#### `0x043D` `PACKET_ZC_SKILL_POSTDELAY` (S→C) — **8 bytes** & `0x043E` `ZC_SKILL_POSTDELAY_LIST` — **variable (`-1`)** `[VERIFIED: pp_out.txt:26201-26206 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_SKILL_POSTDELAY {
	int16 PacketType; // offset 0 (2B) = 0x043D
	uint16 SKID;      // offset 2 (2B)
	uint32 DelayTM;   // offset 4 (4B) cooldown in ms (-> RO3 31113 SkillCdNotify)
}; // total = 8 bytes
// 0x043E ZC_SKILL_POSTDELAY_LIST: varlen (-1); verify 0x043E vs 0x0985 entry layout in A2!
```

#### `0x0A27` `PACKET_ZC_RECOVERY` (S→C) — **8 bytes** `[VERIFIED: pp_out.txt:28582-28587 & packet_lengths_20200401.txt: 0x0A27 8]`
```c
struct PACKET_ZC_RECOVERY {
	int16 packetType; // offset 0 (2B) = 0x0A27
	uint16 type;      // offset 2 (2B) SP_HP (5) or SP_SP (7)
	int32 amount;     // offset 4 (4B) recovered amount
}; // total = 8 bytes
```

### Required `RoPacketTable.ManualSkills` Additions (`RathenaProtocol.cs`)
Pin all Phase 6 S→C skill packets in `RoPacketTable.ManualSkills` (invoked from `ManualNpc`'s default branch) so `RoPacketTable.Empty` (tests) and live connections never lose framing:
- Skill list & updates: `0x010F => -1`, `0x0111 => 39`, `0x07E1 => 15`, `0x010E => 11`, `0x0441 => 4`.
- Execution & feedback: `0x0B1A => 29`, `0x01B9 => 6`, `0x01DE => 33`, `0x0115 => 35`, `0x09CB => 17`, `0x0117 => 18`, `0x09CA => -1`, `0x0120 => 6`, `0x0110 => 14`, `0x043D => 8`, `0x043E => -1`, `0x0A27 => 8`.
- Auxiliary skill packets (frame cleanly / verify in **A2**): `0x01AC => 6` (`ZC_SKILL_UPDATE`), `0x0215 => 6` (`ZC_SKILLMSG`), `0x01FF => 10` (`ZC_HIGHJUMP`), `0x08D2 => 10` (`ZC_HIGHJUMP` knockback/snap), `0x011E => 3` (`ZC_ACK_REMEMBER_WARPPOINT`), `0x0983 => 29`, `0x043F => 25`, `0x0196 => 9` (already parsed by `RathenaPlayer` for `HybridLooks`, good to pin in `ManualSkills` too so `RoPacketTable.Empty` tests frame them!).

## Architecture Patterns

### System Architecture Diagram

```
RO3 Client (Unity Mono + Ro3Emu.ClientHooks)
  │  1. Alt+S ──► Ro1SkillUi (IMGUI + overlay click-blocker, driven by 77023)
  │     ├── Shows rAthena skills (0x010F), SP_SKILLPOINT, SP cost, cast level
  │     ├── [+] Upgrade ──► 77024 UpUpgradeSkill ──────────────────────────────┐
  │     ├── [1..6] Bind ──► 77024 UpBindSlot ──────────────────────────────────┤
  │     └── [Cast] Direct ──► 77024 UpCastSkill ───────────────────────────────┤
  │                                                                            ▼
  │  2. Ro1Layout Top Bar (Slots 1..6: 1/F1, 2, 3, 4, Q, E; populated via 5025)
  │     ├── Native RO3 icons, target lock, 3D DragCircle/DragRect ground reticle, 31113 CD sweep
  │     ├── HybridSkillGuard relaxes RO3 client _iSkillCondition/_kCost pre-checks
  │     └── Sends 31102 CastSkillReq (SkillId, TargetId, TargetPos) ──────────┐
  │                                                                            ▼
  │                                                      HybridCombat.TryCastAsync
  │                                                        ├── Normal attack -> 0x0437 (Phase 2)
  │                                                        └── Active skill  -> HybridSkills.TryCastAsync
  │                                                                              ├── Lookup bound Ro1SkillId + CastLevel
  │                                                                              ├── Clear auto-attack hold
  │                                                                              ├── Reply 31102 CastSkillRsp { Result=0 }
  │                                                                              └── Send 0x0438 (Target/Self) or 0x0366 (Ground)
  │                                                                                               │
  │                                                                                               ▼
  │                                                                                  RathenaPlayer.Skills.cs
  │                                                                                    ▲  C->S: 0x0112, 0x0438, 0x0366
  │                                                                                    │  S->C: 0x010F, 0x0111, 0x07E1, 0x010E,
  │                                                                                    │        0x0441, 0x0B1A, 0x01B9, 0x01DE,
  │                                                                                    │        0x0115, 0x09CB, 0x0117, 0x09CA,
  │                                                                                    │        0x0120, 0x0110, 0x043D, 0x043E
  │                                                                                    ▼
  │                                                                         HybridSync.Drain (GameLoop)
  │                                                                           ├── Bridges.Skills.Apply*(...)
  │  3. Visuals & State Back to RO3 Client:                                   │     ├── 77023 SkillListSnapshot -> Ro1SkillUi
  │     ├── 5025 DBSkillData (WhellSkills[1..6] icons & bound levels)         │     ├── 5025 DBSkillData -> Ro1Layout bar
  │     ├── 31100 UseInSkillInfo (ChantMs cast bar / swing / ground anim)     │     ├── 31113 SkillCdNotify -> bar CD sweeps
  │     ├── 31103 SkillEndNotify (0x01B9 cast interrupted)                    │     ├── 31120/31101/31119 -> HybridTickBatch
  │     ├── 31120 SkillFixTimeBulletNotify (Bolt / Arrow projectiles)         │     ├── 31037 SkillObject (0x09CA/0x0120)
  │     ├── 31101 SkillHitInfo (Damage / Green Heal / BuffHitEffect glow)     │     └── 0x0110 failure -> Chat notice
  │     ├── 31037 EntityType=4 (Fire Wall, Safety Wall, Pneuma, Storm Gust)   ├── Bridges.Looks (0x0983 buff icon, glow deduped)
  │     └── 31113 SkillCdNotify (rAthena 0x043D/0x043E cooldown sweep)        └── Warp/Death/Disconnect -> Clear casts & ground cells
  ◄────────────────────────────────────────────────────────────────────────────┘
```

### Pattern 1: Shared Linked Binary Protocol (`HybridSkillProtocol.cs`, `77023` / `77024`)
Follows `HybridNpcProtocol.cs` (`77020`/`77021`) and `HybridTintProtocol.cs` (`77022`) verbatim: single file `src/Ro3Emu.ClientHooks/HybridSkillProtocol.cs` with `#nullable enable`, linked into `Ro3Emu.Server.csproj` as `Rathena\HybridSkillProtocol.cs`. Zero Unity or `System.Text.Json` dependencies (`BinaryWriter`/`BinaryReader` + `Encoding.UTF8`).

**Reserved custom message IDs** (free right after `HybridTintProtocol.DownMsgId = 77022`):
- `public const uint DownMsgId = 77023;` (Server → Client skill window state)
- `public const uint UpMsgId = 77024;` (Client → Server upgrade / bind / direct cast)

**Compact frame layout (`byte kind` + payload):**
- **Down (`77023`):**
  - `1 = SkillSnapshot`: `int32 skillPoints`, `ushort skillCount`, repeated `(ushort ro1SkillId, byte targetKind, ushort level, ushort spCost, ushort range, byte upFlag, string displayName)`, `byte slotCount` (6), repeated `(byte slotIndex, ushort ro1SkillId, ushort castLevel)`.
    - `targetKind`: `0 = Passive`, `1 = EnemyTarget`, `2 = Ground`, `3 = Self`, `4 = SupportTarget` (derived from `SKILLDATA.inf` + `HybridSkillMap` override).
    - Sending the complete snapshot on `0x010F`, `0x0111`, `0x07E1`, `0x010E`, `0x0441`, `SpSkillPoint` change, or slot rebind (coalesced once per GameLoop tick!) keeps `Ro1SkillUi` 100% stateless and resilient across reconnects.
  - `2 = SkillNotice`: `string message` (optional short failure/status banner for `0x0110`, also echoed via `GmCommands.ReplyAsync`).
- **Up (`77024`):**
  - `1 = UpUpgradeSkill`: `ushort ro1SkillId` → server validates `skillPoints > 0` & `upFlag != 0` & sends `0x0112`.
  - `2 = UpBindSlot`: `byte slotIndex` (`1..6`), `ushort ro1SkillId` (`0` = clear slot), `ushort castLevel` (`1..learned`) → updates bar binding, saves `<DataDir>/rathena/skill_bars.json`, pushes updated `5025` `DBSkillData` + `77023` `SkillSnapshot`.
  - `3 = UpCastSkill`: `ushort ro1SkillId`, `ushort castLevel` → direct cast from `Ro1SkillUi` (for utility skills like First Aid, Play Dead, Teleport, Blessing, Endure without needing a hotbar slot; uses `LastLockedTargetAid` for offensive skills or self AID for support/self skills).

### Pattern 2: Bijective RO1 → RO3 Skill Mapping (`HybridSkillMap.cs`)
Follows `HybridModelMap.cs` and `HybridItemMap.cs` (`FrozenDictionary`, `Load(string dataDir, ILogger log)` with optional `<DataDir>/rathena/skill_map.json` overrides).

Each `Ro1SkillEntry(int Ro3Group, int Ro3MaxLevel, string Name, Ro1TargetHint TargetHint, bool IsHeal = false, bool IsBuff = false)` maps classic RO1 pre-renewal `e_skill` IDs to **verified** RO3 `SkillConfig` groups read from `SkillConfig.json`:

| RO1 Class | Sample Verified Mappings (`RO1 e_skill` → `RO3 SkillConfig Group`, `maxLv`, `_iRelease`) |
|-----------|-----------------------------------------------------------------------------------------|
| **Novice** | `1 NV_BASIC` (Passive), `142 NV_FIRSTAID` → `10003` (max 1, Self, Heal), `143 NV_TRICKDEAD` → fallback Self |
| **Swordman** | `5 SM_BASH` → `11001` (10, Lock), `6 SM_PROVOKE` → `11004` (10, TargetHint=Enemy), `7 SM_MAGNUM` → `11002` (10, Self), `8 SM_ENDURE` → `11005` (10, Self, Buff) |
| **Knight / Crusader** | `56 KN_PIERCE` → `11120` (10, Lock), `57 KN_BRANDISHSPEAR` → `11108` (10, Lock), `58 KN_SPEARSTAB` → `11109` (10, Lock), `59 KN_SPEARBOOMERANG` → `11110` (5, Lock), `60 KN_TWOHANDQUICKEN` → `11103`, `61 KN_AUTOCOUNTER` → `11105` (5, Self), `62 KN_BOWLINGBASH` → `11104` (10, Ground/Target), `249 CR_AUTOGUARD` → `11408`, `250 CR_SHIELDCHARGE` → `11409`, `251 CR_SHIELDBOOMERANG` → `11418`, `252 CR_REFLECTSHIELD` → `11410`, `253 CR_HOLYCROSS` → `11411`, `254 CR_GRANDCROSS` → `11412`, `257 CR_DEFENDER` → `11415` |
| **Mage / Wizard** | `10 MG_SIGHT` → `12002` (1, Self), `11 MG_NAPALMBEAT` → `12016` (10, Lock), `12 MG_SAFETYWALL` → `12011` (5, Ground), `13 MG_SOULSTRIKE` → `12008` (10, Lock), `14 MG_COLDBOLT` → `12006` (10, Lock), `15 MG_FROSTDIVER` → `12014` (10, Lock), `16 MG_STONECURSE` → `12015` (10, Lock), `17 MG_FIREBALL` → `12012` (10, Lock), `18 MG_FIREWALL` → `12010` (10, Ground), `19 MG_FIREBOLT` → `12004` (10, Lock), `20 MG_LIGHTNINGBOLT` → `12005` (10, Lock), `21 MG_THUNDERSTORM` → `12013` (10, Ground), `80 WZ_FIREPILLAR` → `12105`, `81 WZ_SIGHTRASHER` → `12101`, `83 WZ_METEOR` → `12106`, `84 WZ_JUPITEL` → `12102`, `85 WZ_VERMILION` → `12107`, `88 WZ_FROSTNOVA` → `12103`, `89 WZ_STORMGUST` → `12108`, `90 WZ_EARTHSPIKE` → `12100`, `91 WZ_HEAVENDRIVE` → `12109`, `92 WZ_QUAGMIRE` → `12104` |
| **Archer / Hunter** | `45 AC_CONCENTRATION` → `13006` (10, Self, Buff), `46 AC_DOUBLE` → `13003` (10, Lock), `47 AC_SHOWER` → `13004` (10, Ground), `148 AC_CHARGEARROW` → `13005` (1, Lock), `115 HT_LANDMINE` → `13106`, `121 HT_BLASTMINE` → `13109`, `122 HT_CLAYMORETRAP` → `13107`, `118 HT_FREEZINGTRAP` → `13108`, `129 HT_BLITZBEAT` → `13102`, `130 HT_DETECTING` → `13103` |
| **Acolyte / Priest** | `24 AL_RUWACH` → `14005` (1, Self), `25 AL_PNEUMA` → `14017` (1, Ground), `26 AL_TELEPORT` → fallback Self, `27 AL_WARP` → fallback Ground, `28 AL_HEAL` → `14007` (10, Support, Heal), `29 AL_INCAGI` → `14010` (10, Support, Buff), `30 AL_DECAGI` → `14016` (1, Lock), `33 AL_ANGELUS` → `14015` (5, Self, Buff), `34 AL_BLESSING` → `14001` (10, Support, Buff), `35 AL_CURE` → `14014` (1, Support), `156 AL_HOLYLIGHT` → `14011` (1, Lock), `54 PR_RESURRECTION` → `14112`, `66 PR_IMPOSITIO` → `14119`, `67 PR_SUFFRAGIUM` → `14123`, `68 PR_ASPERSIO` → `14113`, `70 PR_SANCTUARY` → `14115`, `73 PR_KYRIE` → `14117`, `74 PR_MAGNIFICAT` → `14105`, `75 PR_GLORIA` → `14106`, `76 PR_LEXDIVINA` → `14121`, `77 PR_TURNUNDEAD` → `14118`, `78 PR_LEXAETERNA` → `14102`, `79 PR_MAGNUS` → `14109` |
| **Thief / Assassin / SinX** | `50 TF_STEAL` → fallback Target, `51 TF_HIDING` → `15003` (5, Self), `52 TF_POISON` → `15005` (10, Lock), `53 TF_DETOXIFY` → `15007` (1, Support), `149 TF_SPRINKLESAND` → `15006` (1, Lock), `150 TF_BACKSLIDING` → `15104` (1, Self), `135 AS_CLOAKING` → `15112` (5, Self), `136 AS_SONICBLOW` → `15102` (10, Lock), `137 AS_GRIMTOOTH` → `15109` (5, Lock), `138 AS_ENCHANTPOISON` → `15111` (10, Self, Buff), `140 AS_VENOMDUST` → `15106` (10, Ground), `141 AS_SPLASHER` → `15110` (10, Lock), `378 ASC_EDP` → `15211` (5, Self, Buff), `379 ASC_BREAKER` → `15210` (10, Lock), `406 ASC_METEORASSAULT` → `15229` (10, Self) |
| **Merchant / Blacksmith** | `42 MC_MAMMONITE` → `16007` (5, Lock), `153 MC_CARTREVOLUTION` → `16006` (1, Lock), `155 MC_LOUD` → `16008` (1, Self, Buff), `110 BS_HAMMERFALL` → `16104` (5, Ground), `111 BS_ADRENALINE` → `16105` (5, Self, Buff), `113 BS_OVERTHRUST` → `16106` (5, Self, Buff), `114 BS_MAXIMIZE` → `16107` (5, Self, Buff) |

**Collision-free 6-slot fallback pools (so `31102` `req.SkillId` is ALWAYS bijective across slots 1..6):**
- `FallbackTargetGroups` (6 distinct `rel=1` Lock RO3 groups): `[10002, 11001, 12004, 13003, 14011, 15005]`
- `FallbackGroundGroups` (6 distinct `rel=8` DragCircle RO3 groups): `[12013, 13004, 15106, 16104, 12108, 12106]`
- `FallbackSelfGroups` (6 distinct `rel=2` FixCircle RO3 groups): `[10003, 11005, 12002, 14005, 15003, 16008]`
- When binding slot `S`, if `ro1SkillId`'s primary RO3 group is already used by another slot (or unmapped), pick the first unused group from the matching pool! Thus every bound slot `1..6` has a **unique** `SkillConfig` group & row ID in `DBSkillData.SkillWheel.WhellSkills[1..6]`.

**Persistent Ground Skill Objects (`0x09CA` `job` → verified RO3 `NPCConfig` `EntityType = 4`):**
- `UNT_STORMGUST` → `1200001`, `UNT_VERMILION` → `1200002`, `UNT_SAFETYWALL` → `1200003`, `UNT_FIREWALL` → `1200004`, `UNT_QUAGMIRE` → `1200005`, `UNT_METEOR` → `1200014`, `UNT_PNEUMA` → `1200020` (exact `e_skill_unit_id` numeric keys confirmed by Claude in **A3**; unmapped visible `0x09CA` units safely skip spawning or use a subtle fallback).

### Pattern 3: `5025` `DBSkillData` Hotbar Sync (`SkillService.Hybrid`)
- Add `public IHybridSkills? Hybrid { get; set; }` on `SkillService` (wired in `HybridSync.Initialize()`), matching `CharacterService.Hybrid` (`IHybridProgression`) and `CharacterService.HybridItems` (`IHybridInventory`).
- When `Hybrid?.BuildSkillData(session) is { } hybridData`, `SkillService.SyncAsync` sends `hybridData` directly as `5025` (`CharacterService.SyncAsync(session, SkillDataSync, hybridData)`), NEVER loading or modifying SQLite `skill_plans` or `RoleProgress.Skills`!
- In `HybridSkills.BuildSkillData(GameSession session)`:
  - Sets `CurrentAtkSkillId` and `SkillWheel.AtkSkillId` to `skills.CurrentAttack(session)` (so normal attacks keep working identically to Phase 2).
  - Populates `SkillWheel.WhellSkills[1..6]` with each bound slot's `(BoundRo3SkillConfigId, Enable = true)` (leaving unbound slots empty — or defaulting slot 1 to the career's normal attack if no skills are bound yet, matching `SkillService.cs:529`).
  - Adds every bound skill's RO3 group + normal attack group to `SkillList` and `SkillAssignPlans[0].SkillAssigns[group]` with `SkillLevel = clampedRo3Level`, plus `SkillAssignPlans[0].SkillPoints[1] = st.SkillPoints`!
  - Intercepts `31151` (`PlanUpdate`), `31153` (`SkillLoad`), `31152` (`SwitchPlan`), `31156` (`SkillReset`), `31159` (`QueueUpdate`), `31160` (`SwitchGenre`) in `SkillService` when `Hybrid?.OwnsSkills(session) == true` (returning `ErrorCodes.FeatureUnavailable` or handling `31153` unload gracefully) so native RO3 skill mutations never collide with rAthena.
- **Auto-populate convenience:** On the first `0x010F` for a character with no saved `skill_bars.json` entry, automatically bind slot 1 to the career normal attack and slots 2..6 to the first up to 5 active (`inf != 0 && level > 0`) RO1 skills so the player sees usable skills on the top bar immediately upon login!

### Pattern 4: Targeted & Ground Cast Bridge (`31102` → `0x0438` / `0x0366`)
In `HybridCombat.TryCastAsync` (`HybridCombat.cs:133-138`):
- Normal attacks (`row.IsNormalAttack(data)`) stay in `HybridCombat` (`0x0437`).
- Non-normal skills delegate to `ActiveSkillCast?.Invoke(s, req)` (wired to `HybridSkills.TryCastAsync` in `HybridSync.Initialize()`).
- `HybridSkills.TryCastAsync(GameSession s, CastSkillReq req)`:
  1. Looks up `req.SkillId` in the account's active slot bindings (`BoundRo3SkillConfigId`, falling back to matching RO3 group) → resolves `(ro1SkillId, castLevel, inf, targetHint)`. If not found or `castLevel <= 0`, calls `combat.RefuseCastAsync(s, req, ErrorCodes.SkillNotLearned, 0)`.
  2. Clears auto-attack hold (`player.ClearAttackHold()`) so rAthena doesn't resume auto-attacking or fight walk holds.
  3. Replies `31102` `CastSkillRsp { Result = 0, SessionId = combat.NextSessionId(), IsAutoCast = req.IsAutoCast }` immediately (client waits on `31102` reply before accepting the next input).
  4. Determines dispatch mode from `inf` / `targetHint`:
     - **Ground skill (`(inf & InfGround) != 0`):** Converts `req.TargetPos` (or fallback `s.Position`) via `link.ToRathena(player.Character.Map, pos.X, pos.Z)` and calls `player.UseSkillOnGround(ro1SkillId, castLevel, cellX, cellY)` (`0x0366`).
     - **Self skill (`(inf & InfSelf) != 0`):** Calls `player.UseSkillOnTarget(ro1SkillId, castLevel, player.Character.AccountId)` (`0x0438`).
     - **Support skill (`(inf & InfSupport) != 0`):** If `req.TargetId` is a valid allied player / undead target (or `0` / self), defaults to `player.Character.AccountId` (self-cast Heal/Blessing/IncAGI works with zero extra clicks!), and calls `player.UseSkillOnTarget(...)` (`0x0438`).
     - **Enemy targeted skill (`(inf & InfAttack) != 0`):** Uses `req.TargetId` if `HybridUid.IsUnit(req.TargetId)` and alive monster in `HybridWorldMirror`; otherwise falls back to `HybridCombat.LastLockedTargetAid(account)` (crucial for skills like `SM_PROVOKE` whose RO3 row has `rel=2`!). If no valid target exists, sends a short notice (`"Select a target first"`) and does not spam rAthena.

### Pattern 5: Coalesced Visual Feedback & `HybridLooks` Coordination
Every S→C skill event updates per-account state on `GameLoop` and appends visuals to `HybridTickBatch` (sent in strict order: `Enters/Leaves` → `Moves` → `Faces` → `UseSkills (31100)` → `SkillBullets (31120)` → `SkillEffects (31119)` → `SkillHits (31101)` → `SkillEnds (31103)` → `AttrChanges (31048)` → `StateChanges (31049)`):
- **`0x0B1A` (`SkillCastStartedEvent`):** Resolves `src` (self or mirrored unit) and `dst`/ground `Vec3`, allocates a `SessionId` stored in `st.ActiveCasts[ev.SrcId]`, and adds `UseInSkillInfo { SrcID, SkillID = ro3RowId, TargetId, TargetPos, Face, SessionId, ChantMs = (int)ev.DelayTime, SkillMs = Math.Clamp((int)ev.AttackMt, 200, 2000), StartTime = loop.NowMs, PlayAct = true }` to `batch.UseSkills`.
- **`0x01B9` (`CastInterruptedEvent`):** Removes `st.ActiveCasts[ev.Aid]` and adds `SkillEndNotify { SrcID = uid, SessionId = sid, Type = Interrupted, ClearEffect = true }` to `batch.SkillEnds`.
- **`0x01DE` / `0x0115` (`SkillDamageEvent`):** Resolves `ro3RowId` via `HybridSkillMap`. Consumes `st.ActiveCasts[ev.SrcId]` if present (so cast-time spells reuse their cast `SessionId` without replaying a duplicate cast bar!); for instant skills, adds `31100` `UseInSkillInfo` (`ChantMs = 0`, `PlayAct = true`). If `combat.BulletEffect(skill.ScriptShow) > 0`, adds `31120` `SkillFixTimeBulletNotify` (`Split = Math.Max(1, Math.Abs(ev.Count))`). Adds `31101` `SkillHitInfo` (`ShowPoint = combat.HitEffect(skill.ScriptShow)`, `Split = Math.Max(1, Math.Abs(ev.Count))`, `DamageType = DamageType.Damage`, `Damage`, `HitResult`). On `0x0115`, also snaps target position in `HybridWorldMirror`!
- **`0x09CB` (`SkillUsedNoDamageEvent`):** When `ev.Result != 0`, emits `31100` (if not already casting). For Heal skills (`AL_HEAL`, `NV_FIRSTAID`), emits `31101` with `ShowPoint = combat.HealEffect(skill.ScriptShow)`, `DamageType = DamageType.Heal`, `Damage = Math.Max(1, ev.Val)`. For Buff/Support skills, emits `31101` with `ShowPoint = combat.BuffHitEffect(skill.ScriptShow)` (`DamageType = DamageType.DamageShare`, `Damage = 0`) and marks `st.GlowedThisTick.Add(ro3Group)` so `HybridLooks.ApplyStatusAsync` skips its duplicate `ShowSkillGlowAsync` for the same buff group on that tick!
- **`0x0117` (`GroundSkillUsedEvent`):** Converts `(ev.X, ev.Y)` to grounded `Vec3`, emits `31100` aimed at `TargetPos` (if not already casting) + optional `31119` `SkillEffectDisplayNotify` (`EffectType = DisplayGfx`) at `TargetPos`.
- **`0x09CA` / `0x0120` (`GroundSkillUnitEnteredEvent` / `GroundSkillUnitVanishedEvent`):** Mirrors mapped persistent ground cells (`Fire Wall`, `Safety Wall`, `Pneuma`, `Storm Gust`, `Quagmire`, `LoV`, `Meteor Storm`) as `EntityBase` (`Uuid = HybridUid.FromSkillUnit(ev.Aid)`, `EntityType = 4`, `EntityTemplateID = npcId`) in `31037`, replayed on `Scene.Loaded`/`Scene.Resync` and cleared on `0x0120`, warp, scene leave, or disconnect!
- **`0x043D` / `0x043E` (`SkillCooldownEvent`):** Maps `ro1SkillId` to its bound RO3 `SkillConfig` group (mode `0`) and sends `31113` `SkillCdNotify { Uuid = role.Id, Infos = { new SkillCdInfo { SkillId = ro3Group, SkillMode = 0, CdStartTimestampMs = now, CdEndTimestampMs = now + delayMs } } }`.
- **`0x0110` (`SkillFailedEvent`):** Translates `btype`/`cause` to a concise RO1 message (`"Not enough SP"`, `"Skill on cooldown"`, `"Out of range"`, `"Missing required item/catalyst"`, `"Invalid weapon or state"`, etc.) and sends via `GmCommands.ReplyAsync` + clears any stale `ActiveCasts[me]`!

### Anti-Patterns to Avoid
- **Never write rAthena skills or hotbars into SQLite `RoleProgress.Skills` or `skill_plans` blob:** Keep all hybrid skill state in `HybridSkills` (and slot bindings in `<DataDir>/rathena/skill_bars.json`), matching `HybridProgression` and `HybridInventory`.
- **Never bind two different RO1 skills to the exact same RO3 `SkillConfig` ID on `WhellSkills[1..6]`:** `31102` only sends `SkillId`, not the slot index — always enforce bijective RO3 IDs across the 6 slots via `HybridSkillMap`'s fallback pools.
- **Never reuse `77022` for skills:** `77022` is already owned by `HybridTintProtocol` (`ColorTint`); Phase 6 uses `77023` (down) and `77024` (up).
- **Never emit duplicate `31101` buff glows on self-cast Blessing/Increase AGI:** `0x09CB` and `0x0983` arrive in the same tick; coordinate `HybridSkills` and `HybridLooks` so the glow plays once (while NPC Healer `sc_start`-only buffs without `0x09CB` still trigger `HybridLooks.ShowSkillGlowAsync`).
- **Never trust legacy unshuffled lengths in `packet_lengths_20200401.txt` for C→S `0x0438` or `0x0366`:** Verify both against `clif_shuffle.hpp` in **A1**.
- **Never leave active casts or `0x09CA` ground skill entities orphaned across map warp, death, or disconnect:** Clear both in `HybridSync` on `PlayerWarpedEvent`, `PlayerDisconnectedEvent`, `HybridLifeChange.Died`, `OnSceneLeavingAsync`, and `CleanupAccount`.

## Don't Hand-Roll

| Problem | Don't Build | Use Instead | Why |
|---------|-------------|-------------|-----|
| 3D ground-AoE aiming reticle & terrain raycast | Custom Unity mouse-to-terrain raycast + decal projector | Native RO3 `WhellSkills` (`5025`) with `_iRelease = 8` (`DragCircle`) / `7` (`DragRect`) | RO3 already renders crisp 3D ground circles/rectangles, respects terrain height, and sends exact `TargetPos` in `31102`. |
| Projectile flights & multi-hit floating numbers | Custom Unity projectile mover | Native `31120` `SkillFixTimeBulletNotify` (`Split = count`) + `31101` `SkillHitInfo` (`Split = count`) | RO3 automatically launches `Split` falling Fire/Cold/Lightning Bolts or Double Strafe arrows and splits damage words cleanly. |
| Buff icons, timers & support skill glows | Custom IMGUI buff bar or particle spawner | Existing `HybridLooks` + `BuffService.AddDisplayOnlyAsync` + `CombatService.BuffHitEffect` (`c961864`) | Already proven live in commits `e034d23..c961864` with zero stat side-effects (`AttributeMultiplier = 0`). |
| Persistent ground AoE meshes (Fire Wall, Safety Wall, Pneuma, Storm Gust) | Custom Unity VFX prefabs | Native `31037` `EntityBase` with `EntityType = 4` and RO3 `NPCConfig 1200001..1200020` (`HybridUid.FromSkillUnit`) | RO3 already ships the exact 3D models/particles for classic RO1 ground skills as `SkillObject` NPCs. |
| Click-through blocking on `Ro1SkillUi` | Raw IMGUI without raycast blocker | Same `ScreenSpaceOverlay` transparent raycast `Image` pattern from `Ro1NpcUi.Host.cs` | Prevents clicking skill upgrade/bind buttons from walking the 3D character behind the window. |

## Common Pitfalls

### Pitfall 1: Parsing `0x07FB` Instead of `0x0B1A` for Cast Bars
**What goes wrong:** Using legacy `0x07FB` (25B) instead of `0x0B1A` (29B) at `PACKETVER 20200401` means cast bars never appear (`0x0B1A` is silently ignored or triggers unknown packet disconnect in `RoPacketTable.Empty`!).
**How to avoid:** Verified verbatim from `pp_out.txt:25445-25457`: `HEADER_ZC_USESKILL_ACK = 0x0b1a` (29 bytes, `delayTime` at offset 20, `attackMT` at offset 25).

### Pitfall 2: Shuffled C→S `0x0438` & `0x0366` Opcodes / Field Order
**What goes wrong:** `packet_lengths_20200401.txt` lists legacy unshuffled `0x0438 6` and `0x0366 90`. Sending the wrong opcode, length, or swapped `(skillId, lv)` vs `(lv, skillId)` causes rAthena to drop the skill cast or disconnect the player!
**How to avoid:** Claude verifies exact `clif_shuffle.hpp` / `clif_packetdb.hpp` entries for `clif_parse_UseSkillToId`, `clif_parse_UseSkillToPos`, and `clif_parse_SkillUp` in **A1** before coding `RathenaPlayer.Skills.cs`.

### Pitfall 3: RO3 Client Pre-Cast Checks Silently Blocking Active Skills
**What goes wrong:** Even with `5025` `WhellSkills` populated, RO3's client Lua (`LC_Skill_ActionPreCheck` / `LC_Skill_Function.CheckSkillPreCondition`) checks RO3's `_iSkillCondition` (weapon subtype, e.g. Spear for Pierce/Brandish, Shield for Guard), RO3's `_kCost` (e.g. Mammonite Zeny/item cost, Increase AGI HP cost, different SP cost), and RO3's `_iDistanceMax` BEFORE sending `31102` — causing clicks on the hotbar to do nothing or show an RO3 error!
**How to avoid:** Add `HybridSkillGuard` in `Ro3Emu.ClientHooks` (and/or `31132` `SkillBeAffectedParamExNotify` overrides) in Plan `06-03` (**A7**) so hybrid-mode client casts always reach the server and let rAthena decide.

### Pitfall 4: `0x01DE` vs `0x0115` Damage Field Width (`int32` vs `int16`)
**What goes wrong:** `0x01DE` (`PACKET_ZC_NOTIFY_SKILL`, 33B) stores `damage` as **`int32`** at offset 24, whereas `0x0115` (`PACKET_ZC_NOTIFY_SKILL_POSITION`, 35B, knockback skills!) stores `xPos` (`int16` at 24), `yPos` (`int16` at 26), and `damage` as **`int16`** at offset 28 (`pp_out.txt:26217-26219`)! Reading `0x0115` with `0x01DE`'s offsets produces garbage damage and wrong hit counts.
**How to avoid:** Use separate pure parsers `TryParseSkillDamagePacket` (`0x01DE`) and `TryParseSkillKnockbackPacket` (`0x0115`) tested with exact byte vectors in `RathenaProtocolTests`.

### Pitfall 5: Auto-Attack `AttackHold` / `FollowRo3` Fighting Ground & Cast-Time Skills
**What goes wrong:** Casting a cast-time spell (`Fire Bolt`, `Storm Gust`) while `RathenaPlayer._attackTarget` is set, or having a trailing `WalkReq` sent mid-cast (`FollowRo3`), can immediately interrupt the cast on rAthena (`unit_walktoxy` cancels casting!).
**How to avoid:** Call `player.ClearAttackHold()` before sending `0x0438`/`0x0366`, and ensure a `BStop` walk report right after pressing a skill does not send a redundant `0x035F` that cancels an active cast (`HybridCombat` / `RathenaPlayer` already suppresses identical-cell `FollowRo3` via `_lastWalk == cell`).

### Pitfall 6: `HybridSync` Constructor Dependency Cap
**What goes wrong:** Adding `HybridSkills` directly to `HybridSync`'s constructor would push it closer to `ManyDependencies = 15`.
**How to avoid:** Add `HybridSkills` to `HybridBridges` (6 → 7 deps), keeping `HybridSync` at **11 deps** and `HybridCombat` at **10 deps**.

## Assumptions Log (for Claude to Confirm in `C:\Ragnarok\2_Server\src\map\` & Live Client)

| # | Claim | Section | Risk if Wrong |
|---|-------|---------|---------------|
| **A1** | `[ASSUMED]` In `C:\Ragnarok\2_Server\src\map\clif_shuffle.hpp` & `clif_packetdb.hpp` (`PACKETVER 20200401`, `> 20180307`): `clif_parse_UseSkillToId` is `0x0438` (10B: `uint16 lv` at 2, `uint16 skillId` at 4, `uint32 targetId` at 6); `clif_parse_UseSkillToPos` is `0x0366` (10B: `uint16 lv` at 2, `uint16 skillId` at 4, `uint16 x` at 6, `uint16 y` at 8); `clif_parse_SkillUp` is `0x0112` (4B: `uint16 skillId` at 2); and `clif_parse_UseSkillMap` is `0x011B` (20B). | Exact Packets (`C→S`) / Pitfall 2 | Wrong shuffled opcode or swapped `(lv, skillId)` offsets causes rAthena to drop casts/upgrades or disconnect the player with framing errors. |
| **A2** | `[ASSUMED]` In `C:\Ragnarok\2_Server\src\map\clif.cpp`, `clif.hpp` & `skill.hpp` (`PACKETVER 20200401`): (a) `SKILLDATA.inf` bitmask values are `INF_PASSIVE_SKILL=0, INF_ATTACK_SKILL=1, INF_GROUND_SKILL=2, INF_SELF_SKILL=4, INF_SUPPORT_SKILL=16, INF_TRAP_SKILL=32`; (b) in `0x01DE` (`clif_skill_damage`), `damage` is total damage across `abs(count)` hits (verify `count < 0` vs `count > 0`); (c) in `0x09CB` (`clif_skill_nodamage`), `level` holds healed HP for `AL_HEAL`/`NV_FIRSTAID` (and confirm whether `0x0A27` `ZC_RECOVERY` is also emitted on Heal); (d) confirm whether login/map-enter cooldown list is `0x043E` (entry stride 6B: `uint16 skillId, uint32 delayMs`) or `0x0985`; (e) confirm `e_useskill_fail` (`btype`) / `cause` codes in `0x0110`; (f) confirm `0x011C` (`ZC_WARPLIST`) packet length in `packetdb` so casting `AL_TELEPORT` never breaks framing. | Exact Packets (`S→C`) / Pattern 5 | Wrong `div` sign doubles or divides damage display; unframed `0x011C` or `0x0985` breaks `RoConnection`; wrong `0x0110` codes print misleading error text. |
| **A3** | `[ASSUMED]` In `C:\Ragnarok\2_Server\src\map\skill.hpp` (`enum e_skill_unit_id`): verify exact numeric IDs for `UNT_SAFETYWALL`, `UNT_FIREWALL`, `UNT_WARP_WAITING`, `UNT_WARP_ACTIVE`, `UNT_SANCTUARY`, `UNT_MAGNUS`, `UNT_PNEUMA`, `UNT_QUAGMIRE`, `UNT_VENOMDUST`, `UNT_STORMGUST`, `UNT_VERMILION`, `UNT_METEOR`, `UNT_LANDMINE`, `UNT_BLASTMINE`, `UNT_CLAYMORETRAP`, `UNT_FREEZINGTRAP` and confirm `0x09CA` `packet_skill_entry` length is 23 bytes at `PACKETVER 20200401`. | Pattern 2 (`0x09CA`) | Wrong `UNT_*` IDs map Fire Wall/Safety Wall/Pneuma to the wrong 3D `SkillObject` NPC template. |
| **A4** | `[ASSUMED]` In `C:\Ragnarok\2_Server\src\map\status.hpp` (`enum efst_type`): verify exact numeric EFST values for Phase 6 self-buffs (`EFST_PROVOKE`, `EFST_ENDURE`, `EFST_TWOHANDQUICKEN`, `EFST_CONCENTRATION`, `EFST_HIDING`, `EFST_CLOAKING`, `EFST_ENCHANTPOISON`, `EFST_SIGHT`, `EFST_RUWACH`, `EFST_ENERGYCOAT`, `EFST_LOUD`, `EFST_OVERTHRUST`, `EFST_MAXIMIZE`, `EFST_EDP`, `EFST_AUTOGUARD`, `EFST_REFLECTSHIELD`, `EFST_DEFENDER`, `EFST_TRICKDEAD`) before adding them to `HybridLooks.Icons`, and confirm `0x09CB` + `0x0983` ordering on self-cast Blessing/Increase AGI for glow deduplication. | Summary / Pattern 5 (`HybridLooks`) | Wrong EFST ID displays the wrong RO3 buff icon or misses self-buff icons; missing deduplication flashes the Blessing/IncAGI glow twice. |
| **A5** | `[ASSUMED]` In live RO3 client: sending `5025` `DBSkillData` whose `SkillWheel.WhellSkills[1..6]` contains RO3 `SkillConfig` IDs from ANY career (e.g. Mage `1200405`, Acolyte `1400705`, Archer `1300401`, Assassin `1510205`, or fallback groups) alongside those groups in `SkillList` and `SkillAssignPlans[0].SkillAssigns` renders their icons in `Ro1Layout`'s top bar (`1/F1, 2, 3, 4, Q, E`), activates native lock/ground reticles, and sends `31102` `CastSkillReq` regardless of `Role.Career`. | Pattern 2 & 3 (`SKIL-01`) | If RO3's bar filters `WhellSkills` by `Role.Career`, either `ClientHooks` must bypass the career filter or `RoleBaseInfo.Career` must also reflect the rAthena job line. |
| **A6** | `[ASSUMED]` In live RO3 client: pressing `Alt+S` (or clicking the Skill HUD button) can be intercepted cleanly in `Ro3Emu.ClientHooks` when hybrid skill state (`77023`) is active, toggling `Ro1SkillUi` (IMGUI + `ScreenSpaceOverlay` click-blocker from `Ro1NpcUi.Host`) without opening RO3's native static skill tree behind it. | Pattern 1 (`Ro1SkillUi`) | Without intercepting `Alt+S`, RO3's native skill tree opens on top of `Ro1SkillUi` (or both open simultaneously). |
| **A7** | `[ASSUMED]` In RO3 client Lua (`LC_Skill_ActionPreCheck`, `LC_Skill_Function.CheckSkillPreCondition`, `LC_Skill_Function.SendSkill`): `HybridSkillGuard` (Lua delegate wrap in `LuaPatches`, plus optional `31132` `SkillBeAffectedParamExNotify` `SkillCost=0` / `SkillCanUse=1`) cleanly bypasses RO3 weapon-subtype (`_iSkillCondition`), RO3 SP/HP/item cost (`_kCost`), and range/target-relation client blocks so every click on `WhellSkills[1..6]` sends `31102` (including self-casting `AL_HEAL` / `AL_BLESSING` with no ally targeted). | Pattern 4 / Pitfall 3 (`SKIL-02`) | Unbypassed client pre-checks silently swallow hotbar presses for Spear/Katar/Shield/Zeny/Heal skills before `31102` ever reaches the server. |
| **A8** | `[ASSUMED]` In live RO3 client (`prt_fild08` & Prontera): `31100` (`ChantMs` from `0x0B1A`) draws the cast bar, `31103` (`Interrupted` from `0x01B9`) cancels it cleanly, `31120` + `31101` renders projectiles + multi-hit damage + green `DamageType.Heal` numbers, `31037` (`EntityType = 4`, `NPCConfig 1200001..1200020`) renders persistent ground cells from `0x09CA`, and `31113` draws radial cooldown sweeps from `0x043D`. | Pattern 5 (`SKIL-02`) | Missing `ShowPoint`/`BulletEffect` or mismatched `EntityType` would leave ground skills or cast bars invisible until adjusted in live play. |

## Environment Availability

| Dependency | Required By | Available | Version | Fallback |
|------------|------------|-----------|---------|----------|
| .NET SDK (`dotnet`) | Server build, `HybridSkillProtocolTests`, `HybridSkillMapTests`, `HybridSkillsTests`, `CodeShapeTests` | ✓ | `11.0.101` (targets `net10.0`) | — |
| RO3 Client Managed DLLs (`C:\Games\Ragnarok3\ro3_Data\Managed`) | Building `Ro3Emu.ClientHooks.csproj` (`ClientTools play`) | ✓ (host path exists; reserved for Claude per `DIVISAO-IA.md`) | Pinned RO3 PC client | Claude Code executes Plan `06-03` (`Ro3Emu.ClientHooks`) |
| rAthena Source & Live Server (`C:\Ragnarok\2_Server\src\map`) | Confirming `A1`–`A4` and live playtest (`A5`–`A8`) | ✓ (host path exists; reserved for Claude per `DIVISAO-IA.md`) | `PACKETVER 20200401` | Claude Code executes Plans `06-02` & `06-03`; Gemini tests against loopback `FakeRathenaServer` in Plan `06-04` |

## Security Domain

`security_enforcement` is enabled by default in `.planning/config.json` (absent = enabled).

### Applicable ASVS Categories

| ASVS Category | Applies | Standard Control |
|---------------|---------|------------------|
| V2 Authentication | No | Reuses existing authenticated `GameSession` + `RathenaLink` account binding. |
| V3 Session Management | Yes | `HybridSkills` scopes all per-account state strictly on `GameLoop` by `session.Account`, clears state/casts/ground units on disconnect/logout/warp, and uses `routes.AdmitRole(id => id == HybridSkillProtocol.UpMsgId)` so a client can only act on its own role. |
| V4 Access Control | Yes | Every `77024` upgrade checks `link.Enabled`, active `RathenaPlayer`, `st.SkillPoints > 0`, and `skill.UpFlag != 0`; every `77024` bind validates `slotIndex` (`1..6`), learned `ro1SkillId`, and `1 <= castLevel <= skill.Level`; every `31102` cast validates living, non-loading session and forwards to rAthena which enforces authoritative SP, cooldown, range, weapon, catalyst, and permission rules. |
| V5 Input Validation | Yes | `HybridSkillProtocol` pure `TryDecode*` decoders enforce strict buffer bounds, string length caps, `slotIndex in 1..6`, finite `TargetPos` coordinates (`CombatService.Finite`) before `ToRathena`, and `castLevel` clamped to `1..learned`; `skill_map.json` / `skill_bars.json` loaders safely validate JSON and ignore malformed entries without crashing. |
| V6 Cryptography | No | Custom `77023`/`77024` frames travel inside the existing RSA/stream-encrypted `GameGateServer` connection. |

### Known Threat Patterns for Hybrid Skill Bridge

| Pattern | STRIDE | Standard Mitigation |
|---------|--------|---------------------|
| Forged/malformed `77024` binary payload crashing `GameLoop` | Denial of Service | Bounds-checked `TryDecodeUp` returning `false` on truncated/invalid kinds without throwing. |
| Client spoofing unlearned skill ID, level above learned, or NaN/Infinity ground coordinates in `31102`/`77024` | Tampering / Elevation | `HybridSkills` validates learned skill & clamps `castLevel` to `1..skill.Level`, checks `CombatService.Finite(pos)` before `ToRathena`, and rAthena authoritatively rejects unauthorized casts with `0x0110`. |
| Unbounded `skill_bars.json` or `ActiveCasts` / ground unit growth | Denial of Service | Fixed 6-slot array per account, bounded ground-unit map cleared on warp/scene-leave/disconnect, and `MaxSkills = 512` cap in `HybridSkillProtocol`. |

## Recommended Plan Breakdown (Gemini ↔ Claude Split per `DIVISAO-IA.md`)

| Plan | Wave | Executor | Scope |
|------|------|----------|-------|
| **`06-01-PLAN.md`** | 1 | **gemini** | Create shared linked `src/Ro3Emu.ClientHooks/HybridSkillProtocol.cs` (`77023`/`77024` binary codecs + `SkillTargetKind` constants) and link in `Ro3Emu.Server.csproj`; create `src/Ro3Emu.Server/Rathena/HybridSkillMap.cs` (~90+ verified classic RO1→RO3 `SkillConfig` mappings, display names, target hints, `0x09CA` ground `NPCConfig` templates, 6-slot collision-free fallback pools, `<DataDir>/rathena/skill_map.json` overrides); add `HybridUid.FromSkillUnit`/`IsSkillUnit` (`2L << 32`) and `IHybridSkills`; add `HybridSkillProtocolTests` and `HybridSkillMapTests`. |
| **`06-02-PLAN.md`** | 2 | **claude** | Verify `A1`–`A4` in `C:\Ragnarok\2_Server\src\map\`; add `RoPacketTable.ManualSkills` (`0x010F`, `0x0111`, `0x07E1`, `0x010E`, `0x0441`, `0x0B1A`, `0x01B9`, `0x01DE`, `0x0115`, `0x09CB`, `0x0117`, `0x09CA`, `0x0120`, `0x0110`, `0x043D`, `0x043E`, `0x0A27`, `0x011C`, `0x01AC`, `0x0215`, `0x01FF`, `0x08D2`, `0x0983`, `0x043F`, `0x0196`) to `RathenaProtocol.cs`; add immutable skill events & `Inf*`/`UseSkillFail*` constants to `RathenaEvents.cs`; implement `RathenaPlayer.Skills.cs` C→S senders (`UpgradeSkill`, `UseSkillOnTarget`, `UseSkillOnGround`) and pure bounds-checked `TryParse*` parsers wired into `RathenaPlayer`. |
| **`06-03-PLAN.md`** | 3 | **claude** | Implement server `HybridSkills` (`IHybridSkills`, `IMessageModule` `77024`, `5025` `WhellSkills[1..6]` sync + `skill_bars.json`, `31102` active cast delegation from `HybridCombat` + `LastLockedTargetAid`, `0x0B1A`/`0x01B9`/`0x01DE`/`0x0115`/`0x09CB`/`0x0117`/`0x09CA`/`0x0120`/`0x043D`/`0x043E`/`0x0110` visual rendering via `HybridTickBatch`, `HybridLooks` EFST expansion & per-tick glow deduplication), wire `HybridBridges` (7 deps; `HybridSync` stays 11) + `CoreComposition` + `SkillService.Hybrid`; implement `Ro3Emu.ClientHooks` (`ServerImAdapter` `77023`/`77024`, `Ro1SkillUi` IMGUI + click-blocker on `Alt+S`, `HybridSkillGuard` in `LuaPatches`), rebuild `prebuilt/client/Ro3Emu.ClientHooks.dll`, and verify `A5`–`A8` live in Prontera & `prt_fild08`. |
| **`06-04-PLAN.md`** | 4 | **gemini** | Extend `FakeRathenaServer` with Phase 6 C→S captures (`0x0112`, `0x0438`, `0x0366`) and S→C builders (`0x010F`, `0x0111`, `0x07E1`, `0x010E`, `0x0441`, `0x0B1A`, `0x01B9`, `0x01DE`, `0x0115`, `0x09CB`, `0x0117`, `0x09CA`, `0x0120`, `0x0110`, `0x043D`, `0x043E`); add `RathenaProtocolTests` Phase 6 parser tests and `HybridSkillsTests` loopback integration suite (`SKIL-01` & `SKIL-02`, glow deduplication, warp/death/disconnect cleanup, non-hybrid isolation); verify `CodeShapeTests`, `HookOrderTests`, `Category!=Slow`, `dotnet format whitespace --folder --verify-no-changes`, and close Phase 6. |

## Sources

### Primary (HIGH confidence)
- `c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt` — preprocessed `PACKETVER 20200401` rAthena structs (`skill_entryType = 0x9ca` `:21620`, `packet_skill_entry` `:22927-22948`, `PACKET_ZC_ACK_TOUSESKILL` `0x0110` `:23941-23954`, `PACKET_ZC_USESKILL_ACK` `0x0B1A` `:25445-25457`, `SKILLDATA` & `PACKET_ZC_ADD_SKILL` `0x0111` & `PACKET_ZC_SKILLINFO_LIST` `0x010F` & `PACKET_ZC_SKILLINFO_UPDATE2` `0x07E1` `:25743-25797`, `PACKET_ZC_NOTIFY_SKILL` `0x01DE` & `PACKET_ZC_USE_SKILL` `0x09CB` & `PACKET_ZC_NOTIFY_GROUNDSKILL` `0x0117` & `PACKET_ZC_SKILL_POSTDELAY` `0x043D` & `PACKET_ZC_NOTIFY_SKILL_POSITION` `0x0115` `:26151-26225`, `PACKET_ZC_SKILLINFO_UPDATE` `0x010E` `:27861-27869`, `PACKET_ZC_DISPEL` `0x01B9` `:28325-28329`, `PACKET_ZC_SKILL_DISAPPEAR` `0x0120` & `PACKET_ZC_SKILLINFO_DELETE` `0x0441` & `PACKET_ZC_SKILL_UPDATE` `0x01AC` & `PACKET_ZC_HIGHJUMP` `0x01FF` & `PACKET_ZC_RECOVERY` `0x0A27` `:28555-28587`, `PACKET_ZC_SKILLMSG` `0x0215` `:29399-29403`).
- `c:\Ragnarok3\ro3emu-hibrido-data\rathena\packet_lengths_20200401.txt` — confirmed S→C opcode sizes and exposed unshuffled legacy C→S `0x0438 6` / `0x0366 90` for **A1**.
- `c:\Ragnarok3\ro3emu-hibrido\src\Ro3Emu.Server\Rathena\` (`HybridLooks.cs`, `HybridBridges.cs`, `HybridCombat.cs`, `HybridSync.cs`, `HybridWorldMirror.cs`, `HybridProgression.cs`, `HybridProgression.Sync.cs`, `HybridItemMap.cs`, `HybridUid.cs`, `RathenaProtocol.cs`, `RathenaEvents.cs`, `RathenaPlayer.cs`, `RathenaLink.cs`).
- `c:\Ragnarok3\ro3emu-hibrido\src\Ro3Emu.Server\Game\` (`Character/SkillService.cs`, `Character/FunctionService.cs`, `Combat/CombatService.cs`, `Combat/CombatService.Chant.cs`, `Combat/BuffService.Hybrid.cs`, `Combat/CombatEffectsService.Effects.cs`, `Combat/CombatEffectsService.SupportSkills.cs`, `Combat/SkillCastingService.Protocol.cs`, `Combat/SkillCastingService.Casting.cs`, `Combat/SkillCastingService.SkillConditions.cs`, `Combat/SkillRelease.cs`, `Combat/IHybridCombat.cs`, `Core/RoleSessionService.cs`, `Messages/CharacterMessages.cs`, `Messages/WorldMessages.cs`).
- `c:\Ragnarok3\ro3emu-hibrido\src\Ro3Emu.Server\Protos\romsg\` (`MG_Skill.proto`, `MG_SkillGrowth.proto`) & `Data/Config/Tables/SkillConfig.cs` & `Composition/CoreComposition.cs` & `Ro3Emu.Server.csproj`.
- `c:\Ragnarok3\ro3emu-hibrido\src\Ro3Emu.ClientHooks\` (`Ro1Layout.cs`, `HybridTintProtocol.cs`, `ServerImAdapter.cs`, `LuaPatches.cs`, `Ro3Emu.ClientHooks.csproj`).
- `c:\Ragnarok3\ro3emu-hibrido-data\config\` (`SkillConfig.json`, `SkillTreeConfig.json`, `JobConfig.json`, `BuffConfig.json`, `NPCConfig.json`).
- `c:\Ragnarok3\ro3emu-hibrido\.planning\phases\05-ro1-npcs-dialogues\` (`05-RESEARCH.md`, `05-04-SUMMARY.md`) & `tests/Ro3Emu.Tests/CodeShapeTests.cs`.

## Metadata

**Confidence breakdown:**
- Standard stack, `HybridLooks` integration & `77023`/`77024` transport: **HIGH** — verified verbatim against `HybridLooks.cs` (`e034d23..c961864`), `HybridTintProtocol.cs` (`77022`), `ServerImAdapter.cs`, `SkillService.cs`, and `Ro1Layout.cs`.
- S→C `PACKETVER 20200401` skill packet layouts (`0x010F`, `0x0111`, `0x07E1`, `0x010E`, `0x0441`, `0x0B1A`, `0x01B9`, `0x01DE`, `0x0115`, `0x09CB`, `0x0117`, `0x09CA`, `0x0120`, `0x0110`, `0x043D`, `0x0A27`): **HIGH** — verified verbatim from `pp_out.txt` (caught `0x0B1A` 29B vs `0x07FB`, `0x09CB` 17B vs `0x011A`, `0x0115` `int16` damage vs `0x01DE` `int32` damage, and 37B `SKILLDATA`).
- C→S shuffled opcodes (`0x0438`/`0x0366`), `UNT_*`/`efst_type` IDs & live Unity/xLua pre-cast guard details: **MEDIUM** — explicitly isolated in Assumptions Log `A1`–`A8` for Claude to confirm in `C:\Ragnarok\2_Server\src\map\` and live client before coding Plans `06-02`/`06-03`.
- Architecture & `CodeShapeTests` compliance: **HIGH** — `HybridBridges` (7 deps), `HybridSync` (11 deps), `HybridCombat` (10 deps), `SkillService` (5 deps) stay well under `ManyDependencies = 15`.

**Research date:** 2026-12-20
**Valid until:** 2027-01-20 (stable rAthena `PACKETVER 20200401` and pinned RO3 client build)
