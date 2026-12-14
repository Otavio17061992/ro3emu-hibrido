---
phase: 03-ro1-progression
plan: 01
executor: claude
status: complete
requirements: [PROG-01, PROG-02]
---

# 03-01 Summary — rAthena progression protocol & player events

## What was built
- `RathenaProtocol.cs`: `RoPacketTable.Manual` frames 0x00BD (44), 0x00BE (5), 0x00BC (6), 0x0141 (14), 0x0ACB (12),
  0x019B (10); `Pkt.I64` / `Pkt.W64`.
- `RathenaEvents.cs`: `Sp*` progression constants, `EffectBaseLevelUp`/`EffectJobLevelUp`, `IsTrackedProgressionParam`,
  and the records `FullStatusLoadedEvent`, `CoupleStatusChangedEvent`, `StatusUpgradeCostChangedEvent`,
  `StatusChangeAckEvent`, `StatParamChangedEvent`, `UnitEffectEvent`. `PlayerVitalsChangedEvent` untouched.
- `RathenaLink.cs`: `RathenaChar(..., int JobLevel = 1)`.
- `RathenaPlayer.cs`: JobLevel from CHARACTER_INFO; `RaiseStat` (0x00BB); seven pure `TryParse*` parsers;
  `HandleProgressionPacket` (reached from the `default:` of `HandleCombatPacket`, so 0x00B0 vitals keep their Phase 2
  route; non-vital 0x00B0 becomes `StatParamChangedEvent`). SP_BASELEVEL / SP_JOBLEVEL also update `Character`.

## rAthena assumptions verified (C:\Ragnarok\2_Server\src)
- **A1** `map/map.hpp enum _sp`: all expected values hold (BASEEXP 1, JOBEXP 2, STATUSPOINT 9, BASELEVEL 11,
  SKILLPOINT 12, STR..LUK 13..18, NEXTBASEEXP 22, NEXTJOBEXP 23, WEIGHT 24, MAXWEIGHT 25, USTR..ULUK 32..37,
  41..53, JOBLEVEL 55). rAthena names 41/42 `SP_ATK1`/`SP_ATK2` (the plan's `SpAttack1/2` keep the plan's names).
- **A2** `common/packets.hpp CHARACTER_INFO`: GID 4, exp int64, money 4, jobexp int64 (PACKETVER >= 20170830), then
  `int32 joblevel` at **o + 24**. Job (o+64) and level (o+72) offsets of Phase 1 confirmed by the same layout.
- **A3** `clif_packetdb.hpp parseable_packet(0x00bb,5,clif_parse_StatusUp,2,4)`; `pc.cpp pc_statusup` **honors
  amount > 1** (capped by `pc_maxparameterincrease`), refuses with 0x00BC ok=0, and on success sends 0x00BE (SP_U*),
  0x00B0 SP_STATUSPOINT, 0x00BC ok=1 value (and 0x0141 only if value > 255). `status_calc_pc` also sends derived stats.
- **A4** `clif.hpp e_notify_effect`: NOTIFYEFFECT_BASE_LEVEL_UP 0, NOTIFYEFFECT_JOB_LEVEL_UP 1, sent by
  `clif_misceffect` (0x019B, AREA) from pc.cpp level-up.
- Routing (clif.cpp `clif_updatestatus`): EXP/NEXT*EXP go as **0x0ACB** (PACKETVER >= 20170830), zeny as 0x00B1,
  STR..LUK as 0x0141 (base, battle-base bonus), levels/points/derived as 0x00B0. 0x00BD ASPD field is `amotion`.

## Verification
- Release build 0 warnings; RathenaProtocol | HybridBridge | HybridCombat | CodeShape | HookOrder: 78/78; format clean.

## Notes for 03-03
- Parser tests: build frames with `Pkt.Make` and assert each `TryParse*` (short/wrong-opcode → null).
- 0x00BD offsets: Matk1 = max_mattPower (20), Matk2 = min_mattPower (22); Flee2 is already `flee2 / 10`, Crit `cri / 10`.
- `RaiseStat` sends one 0x00BB per call; rAthena would accept an amount > 1, but 03-02 sends one per point.
