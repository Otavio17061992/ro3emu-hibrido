# Plan 02-01 Summary: rAthena PACKETVER 20200401 Combat Protocol & Player Events

**Executor:** claude
**Completed:** 2026-12-13
**Commit:** `25001c6` (Frame rAthena combat packets and add attack and respawn requests)
**Requirements:** `COMB-01`, `COMB-02`, `COMB-03` (wire layer)

## Assumptions verified in rAthena (`C:\Ragnarok\2_Server\src\map\`, `custom/defines_pre.hpp`: `PACKETVER 20200401`, `PRERE`)

- **A1:** `clif_shuffle.hpp` has no shuffle after 20180307. In the `#elif PACKETVER > 20180307` block, `0x0437` is `clif_parse_ActionRequest` (7 bytes, target at offset 2, action at 6) and `0x035F` is the walk. `clif_parse_ActionRequest_sub` accepts only action `DMG_NORMAL 0` (one hit) and `DMG_REPEAT 7` (continuous).
- **A2:** `packets.hpp` `PACKET_ZC_NOTIFY_ACT` 0x08C8 is 34 bytes (`PACKETVER >= 20131223`).
  - Field offsets: srcID 2, targetID 6, serverTick 10, srcSpeed 14, dmgSpeed 18, damage 22, isSPDamage 26, div 27 (uint16), type 29, damage2 30.
  - `clif.hpp` `e_damage_type`: 0 normal, 1 pickup, 2 sit, 3 stand, 4 endure, 5 splash, 6 single, 7 repeat, 8 multi-hit, 9 multi-hit endure, 10 critical, 11 lucky dodge, 12 touch, 13 multi-hit critical, 14 splash endure.
  - A miss is `DMG_NORMAL` with damage 0. `damage2` is the dual-wield left hand.
- **A3:** In `map.hpp` `enum _sp`: `SP_HP 5`, `SP_MAXHP 6`, `SP_SP 7`, `SP_MAXSP 8`. `PACKET_ZC_PAR_CHANGE` 0x00B0 is 8 bytes: varID u16 at 2, count i32 at 4.
- **A4:** Death and respawn:
  - **Death:** `status_damage` → `clif_clearunit_area(CLR_DEAD)`. That sends 0x0080 type 1 to AREA, and AREA includes the player itself. HP 0 also arrives through `clif_updatestatus SP_HP`.
  - **Respawn:** `clif_parse_Restart` type 0 → `pc_respawn` → `pc_setrestartvalue(3)` → `status_heal`, which sends 0x00B0 SP_HP > 0. Then `pc_setpos` sends 0x0091.
  - **0x0148:** `ZC_RESURRECTION` (gid u32, type i16) is sent only by `status_revive`, or when `pc_respawn`'s warp fails.
  - **0x00B3:** `ZC_RESTART_ACK` belongs to char-select, not to respawn.
- **0x0977 `ZC_HP_INFO`:** 14 bytes (`clif_monster_hp_bar`). It is sent only with the `monster_hp_bars_info` config.

## What was built

- **`RathenaProtocol.cs`:** `RoPacketTable.Manual` now has 0x08C8 34, 0x0977 14, 0x00B0 8, 0x00B1 8, 0x00B3 3, 0x0139 16, 0x013A 4 and 0x0148 8.
- **`RathenaEvents.cs`:**
  - `public static class RathenaEvents` holds `SpHp/SpMaxHp/SpSp/SpMaxSp` and `ActAttackOnce/ActAttackRepeat`, plus `DmgCritical 10`, `DmgLuckyDodge 11` and `DmgMultiHitCritical 13`.
  - `IsCombatAction(byte)` returns true for 0, 4–11, 13 and 14.
  - New records: `ActionPerformedEvent`, `MonsterHpUpdatedEvent`, `PlayerVitalsChangedEvent`, `UnitResurrectedEvent`, `AttackFailedDistanceEvent`.
- **`RathenaPlayer.cs`:**
  - Pure parsers `TryParseActionPacket`, `TryParseMonsterHpPacket` and `TryParseParChangePacket`.
  - `HandleCombatPacket` takes the `default:` branch of `HandlePacket`:
    - 0x0977 also updates `Units[aid]`;
    - 0x00B0 is queued only for the 4 vitals;
    - 0x00B3 and 0x013A are framed and ignored.
  - `Attack(aid, continuous = true)` sends 0x0437 with action 7 or 0.
  - `Respawn()` sends 0x00B2 with type 0, which is hardcoded.
  - `ClearAttackHold()`.
  - `ShouldSuppressWalkForAttack(stop, cellsToTarget, radius)` is a pure function.
  - **Changed after a live test:** the first version was a 600 ms timed hold around the last sent cell, and it let RO3 position reports cancel the attack depending on where the mob stood (rAthena `unit_walktoxy` flag 4 → `unit_stop_attack`). It is now tied to the target, with no timer. While a continuous attack runs (`_attackTarget`), no stop is forwarded, and no walk within `max(AttackChaseCells = 4, starting distance + 1)` cells of the target either. A walk further away ends the attack and is sent at once. A target that died or vanished, an interrupt, death, `Respawn` or `0x0091` all release it.
  - All hold windows (portal and attack) and the walk throttle now use the `TimeProvider` of `RathenaLink.Clock`, so `FakeTimeProvider` controls them in tests.
- **`RathenaLink.cs`:** optional `TimeProvider? clock` parameter, exposed as `internal Clock`. DI injects the host's clock.

## Verification

- Release build (`-o obj/verify-02-01`): 0 warnings, 0 errors.
- CodeShape, HookOrder, RathenaProtocol and HybridBridge tests: 51/51.
- `dotnet format whitespace`: clean.
