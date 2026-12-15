# 05-02 Summary — rAthena NPC, shop and storage wire protocol

**Executor:** claude. **Status:** done.

## Files

- `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`: `ManualNpc` (split out of `Manual` to keep it under 80 lines) pins the
  Phase 5 S→C lengths. They equal `packet_lengths_20200401.txt`; pinned so a regenerated table cannot desync them.
- `src/Ro3Emu.Server/Rathena/RathenaEvents.cs`: `InvTypeCart 1`, `InvTypeStorage 2`, `InvTypeGuildStorage 3` and 19 event
  records (`NpcSayEvent` … `StorageClosedEvent`, `ShopBuyResultEvent.Ok/FailMoney/FailWeight/FailCount`).
- `src/Ro3Emu.Server/Rathena/RathenaPlayer.Npc.cs`: senders, `HandleNpcPacket` (called from `HandleInventoryPacket` when no
  inventory event matched) and 17 `internal static TryParse*` parsers.

## Verified in `C:\Ragnarok\2_Server\src\map\` (PACKETVER 20200401, PRERE, `src/custom/defines_pre.hpp`)

### A1 — talking to an NPC
- `0x0090` CZ_CONTACTNPC, 7 bytes: AID 2, type 6 (`packets_struct.hpp` PACKET_CZ_CONTACTNPC).
- Range: `npc.cpp npc_checknear` accepts `AREA_SIZE + 1` cells on the same map: the whole view, so **no walk first**.
- `clif_parse_NpcClicked` **silently ignores** the click while `sd->npc_id != 0` (a dialog still open) or the player is dead.
  A dialog left open server-side therefore blocks every later NPC: the UI must always finish or cancel it.
- Side-effect S→C lengths in `packet_lengths_20200401.txt` are struct-generated and right: `0x01F3 10`, `0x09CB 17`,
  `0x0196 9`, `0x043F 25`, `0x0983 29`, `0x0144 23`, `0x01B3 67`, `0x08D6 6`. No new manual entry needed for them.
- Text: the Prontera scripts (`npc/kafras`, `npc/custom/healer.txt`, `npc/custom/aegis/healer*.txt`) are ASCII English.
  Decoded as Latin-1, like chat.

### A2 — dialog replies and cancel
- `0x00B9` next, 6 bytes: npcId 2. `0x00B8` menu, 7 bytes: npcId 2, choice 6. **A choice of 0, or above the option count,
  gets the player kicked** (`clif_GM_kick`); 255 cancels (`buildin_menu`/`select` end the script).
- `0x0143` input number, 10 bytes: GID 2, value 6. `0x01D5` input text: len 2, GID 4, text from 8 (no NUL needed since
  PACKETVER 20151001; an empty body is dropped, so the sender always adds one NUL byte).
- `0x0146` close, 6 bytes: GID 2. `npc_scriptcont(closing)`: state CLOSE (`close;`/`end;` with a dialog) → END; state STOP
  (`next;` and `close2;`) → **RUN, the script goes on** (it is not a cancel); any other wait (menu, input) → END with a
  console error. Cancel rule for 05-03: menu → `0x00B8 255`; input → `0x0146`; close prompt → `0x0146`; next → no
  cancel exists (the official client has only "Next"): the UI shows Next only.
- `buildin_end` sends `0x00B6` close when a dialog is open (not after `callshop`), so every script ends on a Close button.
- `0x08D6` clear comes from `buildin_clear`; the client also clears the page on the first `0x00B4` after a Next.

### A3 — Kafra storage
- C→S (PACKETVER > 20180307 block of `clif_shuffle.hpp`, which overrides `clif_packetdb.hpp`, included after it in
  `clif.cpp packetdb_readdb`):
  - deposit `0x0364`, 8 bytes: index 2 (bag client index: `clif_parse_MoveToKafra` takes index − 2), amount 4 (≥ 1);
  - withdraw `0x0365`, 8 bytes: index 2 (storage client index: `clif_parse_MoveFromKafra` takes index − 1), amount 4;
  - close `0x0193`, 2 bytes (`clif_packetdb.hpp` ≥ 20050110, never redefined; `0x00F7` is MoveFromKafra 17 bytes since
    20080827). The generated table's `0x0364 6` / `0x0365 41` are the older, unshuffled C→S entries: only C→S, never read.
- S→C: open = `0x0B08`/`0x0B09`/`0x0B0A`/`0x0B0B` with invType 2 (`storage_storageopen` → `clif_storagelist`), then
  `0x00F2` used/max. Storage indexes everywhere are **slot + 1** (`client_storage_index`), the bag's are slot + 2.
- `0x0A0A` amount is the **amount added** (delta; `storage_additem` passes its `amount`), stacking onto an existing index
  or filling a new one. `0x00F6` amount is the **amount removed** (delta); the slot empties when its count reaches 0.
  `0x00F6` with amount 0 is a refused deposit echo (`storage_storageadd` failure, index = bag index): ignore it.
- `0x00F8` closes (after `0x0193`, `storage_storageclose`).

### A4 — shops
- `0x00C4` asks Buy/Sell (shop NPC click). `0x00C5` reply, 7 bytes: GID 2, type 6 (0 buy, 1 sell).
- `0x00C6` buy list, 13-byte entries from 4: price 0, discountPrice 4, itemType 8, itemId 9 (uint32 since 20181121).
- `0x00C7` sell list, 10-byte entries: index 0 (bag client index), price 2, overcharge 6.
- `0x00C8` buy, 6-byte entries: amount 0 (uint16), itemId 2 (uint32). `0x00C9` sell, 4-byte entries: index, amount.
- **Cancel needs no packet**: `npc_shopid` is not the dialog lock (`sd->npc_id`) and is overwritten by the next shop.
- `0x00CA` result: 0 ok, 1 not enough zeny, 2 overweight, 3 too many kinds, 4 stock … (`clif.hpp e_purchase_result`).
  `0x00CB`: 0 ok, 1 failed. Both clear `npc_shopid`, so one buy/sell per list (the list must be asked again).

## Checks

- `dotnet build src/Ro3Emu.Server -c Release`: 0 warnings.
- Tests `Rathena|Hybrid|CodeShape|HookOrder`: 240 passed, 2 skipped, 0 failed.
- `dotnet format whitespace --verify-no-changes` on `src/Ro3Emu.Server/Rathena/`: clean.
