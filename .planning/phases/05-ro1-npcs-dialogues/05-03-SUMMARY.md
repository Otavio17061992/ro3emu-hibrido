# 05-03 Summary — server `HybridNpc`, 77020 / 77021 and `HybridSync` wiring

**Executor:** claude. **Status:** done.

## Files

- `Rathena/HybridNpc.cs`: per-account state (dialog, shop, storage), `INpcInteractionHandler` (Order −90),
  `TryTalkByUid`, `CloseSession`, `CloseAndPublishAsync`, `Clear`, `OnBagChanged`, `Apply` (all Phase 5 events + storage
  lists), dialog appliers.
- `Rathena/HybridNpc.Transport.cs`: shop/storage appliers, `PublishAsync` (77020), `IMessageModule` 77021
  (`AdmitRole`), `HandleClientMessageAsync`.
- `Rathena/HybridNpc.Answers.cs`: validation of every 77021 answer against the open window, then the rAthena packet.
- `Rathena/HybridWorldMirror.cs`: `TryGetNpc(account, aid, out snapshot, out name)` (rAthena name without `#…` →
  NPCConfig name → "NPC"; monsters and dead units refused).
- `Rathena/HybridInventory.Sync.cs`: `BagSlotSnapshot`, `GetBagSlotsSnapshot(account)` (`Equipped = WearState != 0`),
  `GetZeny(account)`. The bag still ignores lists whose invType is not 0.
- `Rathena/HybridBridges.cs` (5 deps, `Npc`), `Rathena/HybridSync.cs` (still 11 deps), `Composition/CoreComposition.cs`
  (singleton + `INpcInteractionHandler` + `IMessageModule`).

## Behaviour (for 05-04 and the 05-05 tests)

### Click
- 32700 with `HybridUid.IsUnit(npcUid)` → `TryTalkByUid`: account, alive, not loading, live player, the mirrored NPC on
  the session's scene → `0x0090`; reply `NpcInteractionRsp{Result 0 | NpcMissing}`; always handled (returns true).
  Floor drops stay with `HybridInventory` (−100). Native NPCs (not hybrid uids) are untouched.
- Live log of 2026-12-15 already shows the F key / click on a mirrored NPC sending **32700** (interaction 10002701), so A5
  needs no 31029 path.

### Dialog (77020 `DownDialogState`)
- `0x00B4` appends a line (a different npcId opens a fresh page under that NPC's name); after any answer the page clears
  on the next line (`ClearOnNextSay`, as the RO1 client). Mode while text only: `DialogModeNone`.
- `0x00B5` → Next, `0x00B7` → Menu (`ParseMenuOptions`, 1-based), `0x0142`/`0x01D4` → InputInt/InputStr, `0x08D6` clears
  the page, `0x01B3` cut-ins are dropped (no RO1 pictures in RO3, inferred).
- `0x00B6` → Close **only while a dialog is open** for that npc: `buildin_end` sends it after a Healer's heal or after
  `openstorage` with nothing shown (inferred: no window to close).
- Body = lines joined with `\n`, then `ConvertRo1ColorTags`.

### Answers (77021)
| Up | Accepted when | Sent to rAthena |
|---|---|---|
| DialogNext | dialog open, same npc, mode Next | `0x00B9` |
| DialogClose | mode Menu | `0x00B8` choice 255 |
| DialogClose | mode Close / InputInt / InputStr | `0x0146` |
| DialogClose | mode Next or None | refused (no cancel exists; Next page has only Next) |
| DialogMenu | mode Menu, choice 255 or one of the options | `0x00B8` (255 = close) |
| DialogInputInt / Str | that mode | `0x0143` / `0x01D5` |
| ShopSelectMode 0/1 | shop at Prompt, same npc | `0x00C5` |
| ShopSelectMode 255 | any shop stage, same npc (0 for callshop) | nothing (A4) |
| ShopBuy | Buy list open, every item in it, amount > 0 | `0x00C8` |
| ShopSell | Sell list open, every index in it, amount ≤ count | `0x00C9` |
| StorageDeposit | storage open, bag slot unworn with that many | `0x0364` |
| StorageWithdraw | storage open, storage slot with that many | `0x0365` |
| StorageClose | storage open | `0x0193` |

Closing answers clear the server state at once and send `DownCloseAll`.

### Shops
- `0x00C4` → `DownShopPrompt` (the dialog that led to it is dropped). `0x00C6`/`0x00C7` → `DownShopBuyList` /
  `DownShopSellList` (names via `HybridItemMap.ResolveName`, sell counts from the bag, zeny from `GetZeny`); a list without
  a prompt first (callshop) keeps npcId 0.
- `0x00CA`/`0x00CB` → `DownShopResult` with an English message and **the shop ends** (rAthena clears `npc_shopid` on
  every result). The client closes the shop window on a result.

### Storage
- invType 2 lists (`0x0B08`..`0x0B0B`) are staged and committed on End (open); `0x00F2` sets used/max; `0x0A0A` adds
  (delta), `0x00F6` removes (delta; amount 0 ignored); `0x00F8` closes (`DownCloseAll`). Any bag change while open
  re-sends `DownStorageState` (deposit pane). Indexes in the message are rAthena client indexes (storage slot + 1,
  bag slot + 2) and go back unchanged.

### Lifecycle
- Warp (`0x0091`), death, rAthena disconnect → `CloseSession` (everything else of that tick dropped, only `CloseAll`).
- Scene left (`OnSceneLeavingAsync`, after its same-scene guard) → `CloseAndPublishAsync`. Account gone → `Clear`.

## Checks
- `dotnet build src/Ro3Emu.Server -c Release`: 0 warnings. `dotnet format whitespace --verify-no-changes`: clean.
- Tests `Category!=Slow`: 1993 passed, 0 failed (`CodeShapeTests`, `HookOrderTests` included).
