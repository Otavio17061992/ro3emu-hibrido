---
phase: 03-ro1-progression
plan: 02
executor: claude
status: complete
requirements: [PROG-01, PROG-02]
---

# 03-02 Summary — HybridProgression, RO1 stat allocation, stat sheet isolation

## What was built
- `Rathena/Ro1StatRules.cs`: `StepCost` / `RaiseCost` / `TotalSpent` (pre-renewal `PC_STATUS_POINT_COST`,
  cap 99 from `conf/battle/player.conf max_parameter`), overflow-safe `ScaleExp`, `AmotionToAspd`, `AttrStr..AttrLuk`.
- `Game/Character/IHybridProgression.cs`: thin nullable boundary (mirrors `IHybridCombat`).
- `Rathena/HybridProgression.cs` + `HybridProgression.Sync.cs` (3 ctor deps: link, CharacterService, logger):
  per-account cache on the loop; `Apply*` for 0x00BD / 0x0141 / 0x00BE / 0x00BC / 0x00B0+0x0ACB / 0x019B;
  `PublishAsync` (5066, 5067 with forced resync, 31322 real EXP gain, stat sheet or `PendingStatsRefresh` while
  loading); `OnSceneLoadedAsync` / `OnSceneResyncAsync`; 31500 / 31501 / 31504 handlers.
- Wiring: `CoreComposition` registers it; `HybridSync` (12 deps) sets `characterService.Hybrid` after the
  `link.Enabled` gate, dispatches the six events, posts one progression publish per tick, clears on disconnect and
  account cleanup, flushes on Scene.Loaded / Scene.Resync.
- Game hooks: `CharacterService.Hybrid` property; `BuildBaseInfo` is now an instance method calling
  `Hybrid?.ApplyBaseInfo` (CharacterInventoryService forwarder updated); `BuildAttr`, `AllocateAsync`,
  `ResetStatsAsync`, `ChangeStatPlanAsync` delegate first; `CharacterStatsService.Sheet` returns
  `Hybrid.BuildStats` before the memo and still runs `ApplyHpSp` (Phase 2 vitals stay authoritative).

## Deviations from the plan
- **31500 sends one 0x00BB per stat with the full amount** instead of one per point. A3 confirmed `pc_statusup`
  honors amount > 1 (all-or-nothing cost check via `pc_need_status_point`), and one packet per point could overflow the
  bounded outbound channel (128, DropOldest) on a large batch.
- `ApplyUnitEffect` is static (it needs no state); HybridSync calls `HybridProgression.ApplyUnitEffect`.
- `ProgressionChange` gained `ForceStatPlanResync` (the plan used it in `ApplyStatusAck` without listing it).
- `BuildAttr` returns plan 0 even before 0x00BD (cache defaults 1/0 points), so RO3's 48 starting points never show.

## Verification
- Release build 0 warnings (`-o obj/verify-03-02`).
- CodeShape | HookOrder | RathenaProtocol | HybridBridge | HybridCombat | Character: 99 pass / 34 skipped (client data).
- Full `Category!=Slow`: 1867 pass, 0 fail. `dotnet format whitespace --verify-no-changes` clean.

## Notes for 03-03
- Loopback test flow: send 0x00BD then 0x0ACB SP_BASEEXP (baseline, expect **no** 31322), then a higher 0x0ACB
  (expect 31322 with item 100 = delta), then 0x00B0 SP_BASELEVEL + 0x0ACB + 0x0ACB SP_NEXTBASEEXP (wraparound gain).
- 31500 tests: decrease or > 99 → `ErrorCodes.Parameter` + forced 5067; cost > points → `StatPointsShort`, no 0x00BB;
  valid → 0x00BB per stat with `amount = wanted - current`, reply `Result 0` with projected `AttrPoints`.
- 31501 → `ResetAttrPointResp FeatureUnavailable`; 31504 → `PlanAttrPointChangeResq FeatureUnavailable, Dest 0, Flag 1`.
- `BuildStats` is null until 0x00BD/0x0141/derived 0x00B0 arrive, so Phase 2 tests (no 0x00BD) keep RO3's sheet + vitals.
- Stat sheet: Matk Data = max matk (Matk1), Base = min matk (Matk2); Speed is always `RoleSessionService.DefaultSpeed`.
