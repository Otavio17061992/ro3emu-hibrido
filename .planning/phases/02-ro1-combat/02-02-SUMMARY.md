# Plan 02-02 Summary: HybridCombat, Mirror Corpse/HP Extensions & Thin Game/ Delegates

**Executor:** claude
**Completed:** 2026-12-13
**Commit:** `95e5389` (Bridge RO1 normal attacks, mob HP, death and respawn to the RO3 client)
**Requirements:** `COMB-01`, `COMB-02`, `COMB-03`

## What was built

### `Rathena/HybridWorldMirror.cs`

- **`HybridTickBatch`** adds `UseSkills`, `SkillHits`, `AttrChanges` and `StateChanges`. `SendBatchAsync` sends them after moves and facings, in the order 31100 → 31101 → 31048 → 31049.
- **New members:**
  - `MirroredUnitSnapshot`.
  - `TryGetUnit`: a corpse counts as `Dead`.
  - `TryGetAliveMonster`.
  - `UpdateMonsterHp`: a 31048 with **101 and 2000** together.
  - `SetFacing`.
  - `TickCorpses`.
- **0x0080 type 1 on a live mob:**
  - stops the mob and sets Hp to 0;
  - sends 31048 Hp=0 and 31049 `EntityState.Dead`;
  - sends 31037 leave after `NPCConfig._iBodyRemainTime`, clamped to 1.5–2.5 s (default 2 s, marked inferred).
- **Other cases:**
  - Other vanish types, and NPCs, leave at once (Phase 1 behaviour).
  - If the AID comes back while its body is still on the ground, the body leaves first and the unit then enters anew.
  - `FlushSnapshotAsync` never sends corpses.

### `Game/Combat/IHybridCombat.cs`

New interface with `OwnsCombat`, `OnLock`, `TryCastAsync`, `TryInterruptAsync`, `OnWalked` and `TryReviveAsync`.

### `Rathena/HybridCombat.cs`

9 dependencies, all state per account and on the game loop.

- **31102 (cast):**
  - Not a hybrid session: returns false, so native combat runs.
  - Dead or loading: `SkillBadState`.
  - A skill that is not the normal attack: `FeatureUnavailable` (skills are Phase 6).
  - Target that is not a live mirrored mob: `SkillTargetInvalid`.
  - Otherwise it sends `CastSkillRsp{Result 0, SessionId}` and `player.Attack(aid)`. 0x0437 is deduplicated: it is resent only for a new target, or after 500 ms.
- **31124 (interrupt):** always replies `SkillInterruptResp{IsInterruptSucc = hadActive}` and clears the hold. A `NxtSkill` in the request goes back through `TryCastAsync`.
- **31013 (revive):** alive gets `TargetAlive`. Dead gets `player.Respawn()` (0x00B2) and an ack with result 0. Nothing local changes until rAthena answers.
- **`ApplyAction` (0x08C8):**
  - Source and target are the player itself or a mirrored unit on the same scene.
  - A miss is damage 0, or type 11. Types 10 and 13 are criticals.
  - The hit is split by `div`, or into 2 when `damage2 > 0`.
  - The skill is the player's `skills.CurrentAttack`, or the mob template's `NormalSkill`. The show point is `combat.HitEffect(ScriptShow)`, else `DefaultHitEffect`.
  - `skillMs` is srcSpeed clamped to 150–2000.
  - 31100 and 31101 share `SessionId` and `RootCtxGuid`.
- **Vitals (0x00B0), synchronous on the loop:**
  - `ApplyVitals` updates the cache and `CurrentHp/CurrentSp`. HP 0 enters the dead state; HP > 0 while dead revives.
  - `ApplySelfDied` handles 0x0080 type 1 on the player itself.
  - `ApplyResurrected` handles 0x0148.
  - Each returns a `HybridLifeChange`.
- **`PublishAsync(life, maximaChanged)`:**
  - `RefreshStatsAsync` when a maximum changed, else `SetHpSpAsync(null, null)`.
  - On death: 31024 Dead + 31049 Dead + 30112 `BDead = true` (countdown 30 s).
  - On revive: 31024 Alive + 31049 Alive + 30112 `BDead = false`.
  - Nothing is sent while the scene is loading.
- **Revive with a warp, or during loading:** sets `PendingReviveClear`. `OnSceneLoadedAsync` then sends 30112 `BDead = false` after 30005 SceneLoaded; it sends `BDead = true` if the player is still dead.
- **`GetVitals`:** hands rAthena's HP/MaxHP/SP/MaxSP to `CharacterStatsService`. It returns null before the first 0x00B0.

### Changes in `Game/` (no new constructor dependencies)

- **`CombatService`:**
  - `public IHybridCombat? Hybrid`.
  - `CastAsync`, `InterruptAsync` and `PlayerWalked` forward on the same line.
  - `Lock` → `OnLock`.
  - `RegenAsync` returns when `OwnsCombat`.
  - The class is now **2,500 / 2,500** lines, so the real headroom was smaller than the plan said.
- **Revive interception moved:** it now lives in `Game/Messages/WorldMessages.ReliveAsync` (`combat.Hybrid.TryReviveAsync`) instead of inside `CombatService.ReviveAsync`, to stay within the 2,500 lines.
- **`CharacterService.HybridVitals`:** delegate property.
- **`CharacterStatsService.ApplyHpSp`:** now an instance method. With `HybridVitals`, it sets `sheet` and `sheet.Base` for MaxHp/MaxSp, and Hp/Sp clamped to them.
- **`WorldCoreService.ItemReviveAsync`:** in hybrid mode, 31019 replies `FeatureUnavailable` and spends no items.

### `Rathena/HybridSync.cs`

- Takes `HybridCombat`, `CombatService` and `CharacterService` (11 dependencies).
- `Initialize`, after `if (!link.Enabled) return;`, sets `combatService.Hybrid` and `characterService.HybridVitals`.
- **`Drain`:**
  1. Dequeues the tick's events into a list and computes `warpPending` first.
  2. `Dispatch` handles them in queue order.
  3. Ticks the movements and corpses.
  4. Posts, in order: the batch (`hybrid aoi`), then `PublishAsync` (`hybrid vitals`), then the warp (`hybrid warp`).
- A disconnect, `CleanupAccount` and `OnSceneLoadedAsync` each call into `HybridCombat` (`Clear`, or the scene-loaded flush).

### `Composition/CoreComposition.cs`

`AddSingleton<Rathena.HybridCombat>()`.

## Verification

- Release build (`-o obj/verify-02-02`): 0 C# warnings, 0 errors. The protoc warnings of a `--no-incremental` build (3,669) are the same as before the change.
- CodeShape, HookOrder, RathenaProtocol and HybridBridge tests: 51/51, including `NoGameClassExceeds2500Lines`.
- `Category!=Slow`: 1,838 passed, 2 failed. Both pass when run alone:
  - `SkillBuildSwitchTests.AResetPlanTakesItsBuildAgain`;
  - `ProfessionTalentEffectTests.BlitzBeats...`, whose 150 ms wall-clock windows make it flaky under load (5/5 alone).
- `dotnet format whitespace`: clean.
- **Not tested live in the game:** assumptions A5 and A6 (the client accepts 31100/31101 for our swings without waiting on another reply, and the corpse and revive panel look right).

## Notes for 02-03 (Gemini)

- **Main entry points:** `HybridCombat.ApplyAction`, `ApplyVitals` and `PublishAsync` are what `HybridSync.Drain` calls.
- **Tests through the full pipeline:** the fake rAthena should send 0x08C8, 0x0977, 0x00B0, 0x0080 type 1, 0x0148 and 0x0091 to the real socket.
- **Expected client messages:**
  - 0x08C8 between the player and a mob → 31100 + 31101 with the same `SessionId`.
  - 0x0977 → one 31048 with properties 101 and 2000.
  - 0x0080 type 1 on a mob → 31048 Hp 0 + 31049 Dead, then a 31037 leave after 1.5–2.5 s (advance the `FakeTimeProvider`).
- **31102:** gets an immediate `CastSkillRsp{Result 0}`, and the fake receives `0x0437` with target at offset 2 and byte 7 at offset 6. Repeating on the same target within 500 ms does not resend.
- **Attack hold:** after `Attack`, `Ro3Walked` with `stop` or within `AttackChaseCells` (4) of the target sends no `0x035F`. A walk further away sends `0x035F` and ends the hold. The hold is also released when the target vanishes. There is no timer.
- **Respawn:**
  - 31013 while dead → the fake receives `0x00B2` with byte 0.
  - The fake then answers 0x00B0 SP_HP > 0 + 0x0091 in the same burst → 30112 `BDead = false` after 30005 on the destination.
  - A same-map respawn (no scene load) publishes 31024/31049 Alive and 30112 `BDead = false` straight away.
- **Interrupt:** 31124 without an active attack replies `IsInterruptSucc = false`. It sends nothing to rAthena (RO1 has no "stop attack" in this flow), so rAthena keeps attacking until the player walks more than 2 cells away.
