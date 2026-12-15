# Phase 5: RO1 NPCs & Dialogues - Research

**Researched:** 2026-12-15
**Domain:** rAthena `PACKETVER 20200401` NPC interaction (`0x0090`), dynamic script dialogues/menus/inputs (`0x00B4`–`0x00B9`, `0x0142`–`0x0146`, `0x01D4`–`0x01D5`, `0x08D6`, `0x01B3`), NPC buy/sell shops (`0x00C4`–`0x00CB`), and Kafra storage (`0x00F2`, `0x0B08`–`0x0B0B` `invType=2`, `0x0A0A`, `0x00F6`, `0x00F8`) bridged into RO3Emu (`32700` + custom `77020`/`77021` `Ro3Emu.ClientHooks` overlay)
**Confidence:** HIGH (S→C and core C→S packet structs verified verbatim from preprocessed `PACKETVER 20200401` headers in `pp_out.txt` and `packet_lengths_20200401.txt`; RO3 `NPCConfig`/`NPCInteractConfig`/`ActionConfig`, `ServerImAdapter`, `VoiceClip` linked-file pattern, `ShopService`, and `MG_Pack.proto` verified in repo; 8 specific rAthena C→S shuffled opcodes & live Unity/xLua checks flagged in Assumptions Log `A1`–`A8` for Claude)

## Summary

Phase 5 completes classic RO1 town gameplay (`NPC-01`, `NPC-02`, `NPC-03`): clicking any mirrored rAthena NPC in 3D opens its rAthena script (`CZ_CONTACTNPC` `0x0090`), renders arbitrary server-authored dialogues, Next/Close controls, dynamic menus, and number/text inputs in the RO3 client, and makes **Kafra (save, teleport, storage)**, **Healer**, and **NPC buy/sell shops** work end-to-end against rAthena.

Three decisive architectural findings emerged from inspecting the codebase and RO3 client tables:

1. **Why clicking Prontera NPCs currently does nothing (`NPC-01`) — and the hidden native-dialogue trap:** All mapped NPC templates in `HybridModelMap.DefaultNpcs` (`100001`, `100019`, `100026`, `100027`, `100034`, `100091`, `100182`) already have `_iCheckOnlyClient = 0` and `_iInteractionMode = [1]` in `NPCInteractConfig.json`, so clicking them **already sends `32700` (`NpcInteractionReq`)** to the server. Currently `HybridInventory.TryInteractAsync` ignores non-floor-items (`HybridInventory.cs:188`), and `SceneService.InteractAsync` rejects them with `ErrorCodes.NpcMissing` because `worldData.Npc(req.NpcUid)` is null for hybrid UIDs (`SceneService.cs:410-412`). Crucially, however, their `NPCInteractConfig._iEXECAction` is `[["53", "<id>"]]` (`ActionConfig 53` = `NPCInteractDialogue`; and Kafra `100001` also lists `9` → `ActionConfig 39` = `CapraTeleport`). Simply replying `32700 Result = 0` would make RO3's Lua open its **native static dialogue / Kafra panel** on top of rAthena's script! Therefore, `HybridNpc` (`INpcInteractionHandler`, `Order = -90`) must intercept `32700` for hybrid NPCs and reply `Result = 0`, **paired with a `Ro3Emu.ClientHooks` Lua guard** that suppresses native `NPCInteractDialogue` / `CapraTeleport` when `HybridUid.IsHybrid(npcUid)`.
2. **RO3 has NO native dynamic dialogue, NO native NPC sell shop, and NO native Kafra warehouse — a single `ClientHooks` RO1 UI overlay over `77020`/`77021` solves all three cleanly:**
   - RO3 dialogues (`ClientNpcInteractReq` `31208` / `DialogueActionTriggerReq` `31207`, `MG_Common.proto:1054-1066`) are static `dialogID` config lookups.
   - RO3 `ShopService` (`MG_Shop.proto:12-171`, `ShopService.cs:13-26`) is strictly static `ShopCommodityConfig` buy-only with zero sell messages.
   - RO3 `MG_StorageHole.proto` / `DBStoragePack` (`MG_DB.proto:408-437`) is **equipment card-slot storage**, not a Kafra item warehouse (`MG_Pack.proto:164-173` has no warehouse pack).
   - Meanwhile, `ServerImAdapter.cs` (`160-190`) + `VoiceTicketService.cs` (`13-40`) + `VoiceClip.cs` (`1-368`, linked into both `Ro3Emu.ClientHooks` and `Ro3Emu.Server.csproj:33-34`) already establish the exact custom raw-message channel (`77010`–`77019` taken → **`77020` down / `77021` up** free!) using zero-dependency binary framing (critical because `Ro3Emu.ClientHooks.csproj` targets Unity Mono `netstandard2.1` with **no** `System.Text.Json`).
3. **Protocol & `CodeShapeTests` traps caught early:**
   - At `PACKETVER 20200401`, `0x00C6` (`PACKET_ZC_PC_PURCHASE_ITEMLIST`) uses **13-byte** entries (`uint32 itemId`, not legacy 11-byte), `0x00C8` (`PACKET_CZ_PC_PURCHASE_ITEMLIST`) uses **6-byte** entries (`uint32 itemId`, not legacy 4-byte), and `0x0A0A` (`PACKET_ZC_ADD_ITEM_TO_STORE`) is **57 bytes** (not legacy `0x01C4`). C→S storage move/close opcodes (`0x0364`/`0x0365`/`0x0193` vs `0x00F7`) are subject to `clif_shuffle.hpp` and are explicitly flagged in **A3** for Claude to verify in `C:\Ragnarok\2_Server\src\map\`.
   - `HybridSync` is currently at **14 constructor dependencies** (`HybridSync.cs:12-16`), right at the `CodeShapeTests.ManyDependencies = 15` ratchet (`CodeShapeTests.cs:16,23`). Grouping the hybrid domain bridges into a cohesive `HybridBridges` DI singleton drops `HybridSync` to **11 dependencies**, leaving full headroom for both Phase 5 (`HybridNpc`) and Phase 6 (`HybridSkills`).

**Primary recommendation:** Split Phase 5 into 4 waves following `docs/hybrid/DIVISAO-IA.md`: **Plan 05-01 (Gemini)** builds the shared linked `HybridNpcProtocol.cs` (`77020`/`77021` binary codec, `^RRGGBB` color formatter, colon-menu parser preserving 1-based RO1 indices), enriches `HybridItemMap` with RO1 item display names (`ResolveName` + Prontera shop catalog + `item_names.json` overrides), refactors `HybridSync` via `HybridBridges` (14 → 11 deps), and adds unit tests; **Plan 05-02 (Claude)** verifies `A1`–`A4` in `C:\Ragnarok\2_Server\src\map\` and implements the `PACKETVER 20200401` NPC/Shop/Storage protocol, events, and `RathenaPlayer.Npc.cs` senders/parsers; **Plan 05-03 (Claude)** implements `HybridNpc` (`32700` `INpcInteractionHandler` + `77021` `IMessageModule` + `HybridInventory.GetBagSlotsSnapshot` + auto-close lifecycle) and `Ro3Emu.ClientHooks` (`ServerImAdapter` `77020` hook, native `Action 53`/`39` suppression on hybrid NPCs, `Ro1NpcUi` Dialog/Shop/Storage overlay) with live verification of `A5`–`A8`; **Plan 05-04 (Gemini)** extends `FakeRathenaServer` and adds `RathenaProtocolTests` + `HybridNpcTests` loopback suite and full CI closure.

## Project Constraints (from `AGENTS.md` & `docs/hybrid/DIVISAO-IA.md`)

- **AI Work Split (`docs/hybrid/DIVISAO-IA.md:9-18`)**:
  - **Gemini**: research, planning, shared protocol codec (`HybridNpcProtocol.cs`), RO1 item display name catalog (`HybridItemMap`), `HybridBridges` DI refactor, loopback `FakeRathenaServer` fixtures, unit/integration tests, documentation.
  - **Claude (mandatory specialist)**: confirming `PACKETVER 20200401` rAthena NPC/shop/storage C→S opcodes and handlers in `C:\Ragnarok\2_Server\src\map\`, implementing `RathenaPlayer.Npc.cs` + `HybridNpc` GameLoop state sync, and ALL `src/Ro3Emu.ClientHooks` work (Unity Mono UI overlay, xLua hooks, `ServerImAdapter`, live client verification).
- **Code quality & `CodeShapeTests` (`tests/Ro3Emu.Tests/CodeShapeTests.cs:14-40`)**:
  - `MaxMethodLines = 80` (`MethodsOver80Lines = 65`), `ManyDependencies = 15` (`ClassesWith15OrMoreDependencies = 25`), `MaxClassDependencies = 20` (`ClassesOver20Dependencies = 0`), `MaxGameClassLines = 2500`, `MaxLineLength = 200`, `NumericSendGameCalls = 0`, `NumericRouteMaps = 0`.
  - Zero warnings in `Release` (`dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release`), no `#pragma warning disable` / `NoWarn` / `!` suppressions, `[LoggerMessage]` source-generated logging (`CA1848`), primary constructors when only storing parameters.
  - `Ro3Emu.ClientHooks` builds against Unity Mono `netstandard2.1` (`Ro3Emu.ClientHooks.csproj:8,16,30-59`) with NO `System.Text.Json`; shared linked files (`#nullable enable`, like `VoiceClip.cs:1`) must compile cleanly under both `Ro3Emu.Server` (`net10.0`, `<Nullable>enable</Nullable>`) and `Ro3Emu.ClientHooks` (`netstandard2.1`, `<Nullable>disable</Nullable>`).
  - `HookOrderTests` (`tests/Ro3Emu.Tests/HookOrderTests.cs:48-58`) only scans `Ro3Emu.Server.Game*` hook lists; registering `HybridNpc` as `INpcInteractionHandler` (`Order = -90`, gated on `link.Enabled`) and `IMessageModule` (`77021`, gated on `link.Enabled`) does not perturb `Snapshots/hook-order.txt`.
  - Tests must use synthetic data only and never introduce `Task.Delay`, `ServerHost.Create`, or `ClearAllPools`.
- **Git & process safety (`AGENTS.md:76-77`, `DIVISAO-IA.md:57-61`)**:
  - One AI edits at a time; short imperative English commits with **no tool attribution trailers**.
  - Never stop user-launched `Ro3Emu.Server`, Unity client, or rAthena processes; use isolated `-o` / `-p:OutDir` if the server exe is locked.

## Architectural Responsibility Map

| Capability | Primary Tier | Secondary Tier | Rationale |
|------------|-------------|----------------|-----------|
| Hybrid NPC click routing (`32700` → `0x0090`) | `Rathena/` (`HybridNpc` as `INpcInteractionHandler`, `Order = -90`) | `Ro3Emu.ClientHooks` (suppress native `Action 53`/`39` for `HybridUid`) | Server validates NPC exists in `HybridWorldMirror` on the session's scene and sends `0x0090`; client hook prevents RO3's static dialogue/Kafra panel from opening on `Result = 0`. |
| rAthena NPC script, shop & storage state machine | `Rathena/` (`RathenaPlayer.Npc.cs` + `HybridNpc` + `HybridSync`) | `Rathena/` (`HybridInventory.GetBagSlotsSnapshot`) | rAthena is authoritative for dialogue pages, menu indices, shop prices/stock, and storage slots (`invType = 2`); `HybridNpc` maintains loop-owned per-account state and joins `0x00C7` sell indices & storage deposit lists against `HybridInventory`. |
| Custom server↔client UI transport (`77020` / `77021`) | Shared linked `Ro3Emu.ClientHooks/HybridNpcProtocol.cs` | `ServerImAdapter.cs` (`OnMessage` / `Obf_jBd`) & `HybridNpc` (`IMessageModule`) | Reuses RO3Emu's proven `770xx` raw game-message channel (`VoiceClip.cs` linked-file pattern) with compact binary encoding, avoiding `System.Text.Json` in Unity Mono and keeping encoder/decoder 100% unit-testable. |
| Dynamic RO1 Dialog, Shop & Kafra Storage UI rendering | `Ro3Emu.ClientHooks` (`Ro1NpcUi`) | `UiTweaks.Tick()` / `ServerImAdapter.Obf_lkD()` | RO3 has no native dynamic dialogue, sell shop, or Kafra warehouse UI; rendering a single RO1-styled overlay in `ClientHooks` supports arbitrary rAthena text, `^RRGGBB` colors, menus, numeric/string inputs, buy/sell carts, and storage deposit/withdraw. |
| RO1 item display names for Shop & Storage | `Rathena/` (`HybridItemMap.ResolveName`) | `<DataDir>/rathena/item_names.json` | rAthena `0x00C6`/`0x0B09`/`0x0B0A` send numeric `uint32 itemId` without names; a dedicated RO1 name catalog ensures Red Potion displays as `"Red Potion"` (not `"Beginner Potion"`) and covers Prontera shop wares. |
| Lifecycle cleanup (warp / death / disconnect / logout) | `Rathena/` (`HybridSync` → `HybridNpc.CloseSession`) | `Ro3Emu.ClientHooks` (`ServerImAdapter.Obf_LkD` / `Obf_mkD`) | Kafra teleports (`0x0091`), deaths, and disconnects can occur mid-script; clearing server state and pushing a `Close` frame (`77020`) prevents stale windows or stuck UI on the next map. |

## Phase Requirements

| ID | Description | Research Support |
|----|-------------|------------------|
| **NPC-01** | Forward RO3 clicks on hybrid rAthena NPCs to rAthena (`CZ_CONTACTNPC` `0x0090`) without failing native `worldData.Npc` checks. | Verified `NPCConfig 100001..100182` + `NPCInteractConfig 10000101..10018201` (`_iCheckOnlyClient = 0`, `_iInteractionMode = [1]`, `_iEXECAction = [["53", ...]]`); `SceneService.cs:407-426` fails on `worldData.Npc(req.NpcUid) == null`; `HybridNpc` registers `INpcInteractionHandler` (`Order = -90`) ahead of `SceneService` (`Order = 1000`); `pp_out.txt:26905-26910` (`PACKET_CZ_CONTACTNPC` `0x0090`, 7B); `ClientHooks` suppresses native `Action 53` (`NPCInteractDialogue`) / `Action 39` (`CapraTeleport`) for `HybridUid`. |
| **NPC-02** | Bridge dynamic server-authored rAthena NPC dialogues and menus (`0x00B4` say, `0x00B5` next, `0x00B6` close, `0x00B7` menu, `0x00B8` choose, `0x00B9` next ack) into the RO3 client UI (via client hook or dialog bridge). | Verified RO3 `MG_Common.proto:1054-1066` is static `dialogID`-only; verified `pp_out.txt:26979-27025,27698-27702,28127-28151,29209-29228` (`0x00B4`, `0x00B5`, `0x00B6`, `0x00B7`, `0x0142`, `0x0143`, `0x0146`, `0x01D4`, `0x01D5`, `0x08D6`, `0x01B3`); verified `ServerImAdapter.cs:65,160-190`, `VoiceTicketService.cs:13-40`, `VoiceClip.cs:1-368`, and `GameSession.cs:428-433` (`SendGameRawAsync`) enabling custom `77020`/`77021` binary channel + `Ro1NpcUi`. |
| **NPC-03** | Support core RO1 utility NPCs: Kafra (teleport & storage), Healer, and basic NPC buy/sell shops. | Healer & Kafra teleport work via `NPC-01`+`NPC-02` + existing `0x00B0`/`0x00B1`/`0x0091` + auto-close on `PlayerWarpedEvent`; Kafra storage verified via `0x00F2` (`pp_out.txt:28416-28421`), `0x0B08`–`0x0B0B` (`invType == 2`), `0x0A0A` (57B, `pp_out.txt:23879-23895`), `0x00F6` (8B, `pp_out.txt:28409-28414`), `0x00F8` (2B, `pp_out.txt:28404-28407`); NPC shops verified via `0x00C4`–`0x00CB` (`pp_out.txt:24558-24589,27413-27417,27673-27683,28108-28125,28891-28896`); verified RO3 has no native sell shop (`MG_Shop.proto`) or item warehouse (`MG_Pack.proto`), so `Ro1NpcUi` renders both over `77020`/`77021`. |

## Standard Stack

No new external NuGet packages are required; Phase 5 uses the existing .NET 10 server stack (`Ro3Emu.Server`) and Unity Mono `netstandard2.1` client-hook stack (`Ro3Emu.ClientHooks`, referencing `UnityEngine.CoreModule`, `UnityEngine.UI`, `UnityEngine.IMGUIModule`, `Unity.TextMeshPro`, `Unity.InputSystem`).

### Key Existing Components Reused
| Component | Location | Role in Phase 5 |
|-----------|----------|-----------------|
| `RoPacketTable` / `Pkt` | `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs` | Add Phase 5 manual packet lengths so `RoPacketTable.Empty` and live connections frame every NPC, shop, and storage packet accurately. |
| `RathenaPlayer.Items.cs` (`0x0B08`–`0x0B0B`) | `src/Ro3Emu.Server/Rathena/RathenaPlayer.Items.cs:192-226` | Already parses `0x0B08`–`0x0B0B` for ALL `invType` values! Phase 5 simply routes `InvType == 2` (`InvTypeStorage`) to `HybridNpc` while `HybridInventory` continues filtering `InvType == 0`. |
| `HybridWorldMirror` | `src/Ro3Emu.Server/Rathena/HybridWorldMirror.cs:261-274` | Add `TryGetNpc(string account, uint aid, out MirroredUnitSnapshot npc, out string name)` alongside `TryGetAliveMonster` so `HybridNpc` validates `32700` targets and gets clean NPC titles. |
| `HybridInventory` | `src/Ro3Emu.Server/Rathena/HybridInventory.cs` | Expose read-only `GetBagSlotsSnapshot(string account)` (index, itemId, itemType, count, equip, worn) for NPC Sell (`0x00C7` index lookup) and Kafra Storage Deposit list. |
| `HybridItemMap` | `src/Ro3Emu.Server/Rathena/HybridItemMap.cs` | Extend with RO1 display names (`ResolveName(uint ro1ItemId, byte itemType, GameData? data)`) + optional `<DataDir>/rathena/item_names.json` overrides. |
| `INpcInteractionHandler` | `src/Ro3Emu.Server/Game/Messaging/INpcInteractionHandler.cs:9-13` | Register `HybridNpc` at `Order = -90` (after `HybridInventory` `-100`, ahead of `SceneService` `1000`, gated on `link.Enabled`). |
| `IMessageModule` & `SendGameRawAsync` | `src/Ro3Emu.Server/Voice/VoiceTicketService.cs:13-40`, `GameSession.cs:428-433` | Exact server pattern for custom raw messages (`routes.AdmitRole` + `routes.Map(UpMsgId, ...)` + `session.SendGameRawAsync(DownMsgId, bytes)`). |
| Linked `ClientHooks` protocol file | `src/Ro3Emu.Server/Ro3Emu.Server.csproj:33-34` (`VoiceClip.cs`) | Link `..\Ro3Emu.ClientHooks\HybridNpcProtocol.cs` as `Rathena\HybridNpcProtocol.cs` for single-source binary framing across Server, ClientHooks, and Tests. |
| `ServerImAdapter` & `UiTweaks` | `src/Ro3Emu.ClientHooks/ServerImAdapter.cs:65,89-91,160-190` | Dispatch inbound `77020` frames onto a `ConcurrentQueue`, drain on Unity main thread in `Obf_lkD`, send outbound `77021` via `NW_CBBNetworkManager.Instance.Obf_jBd`, reset UI in `Obf_LkD` / `Obf_mkD`. |

## Exact `PACKETVER 20200401` rAthena Packet Layouts

All byte offsets below are little-endian. Structs tagged `[VERIFIED: pp_out.txt:...]` were read verbatim from `c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt` (generated from `PACKETVER 20200401` rAthena headers); unverified `clif_shuffle.hpp` / `clif_packetdb.hpp` / `clif.cpp` C→S layouts and handler semantics are explicitly tagged `[ASSUMED]` and logged in `A1`–`A4` for Claude.

### 1. NPC Contact & Dynamic Dialogues (`NPC-01`, `NPC-02`)

#### `0x0090` `PACKET_CZ_CONTACTNPC` (C→S) — **7 bytes** `[VERIFIED: pp_out.txt:26905-26910 & packet_lengths_20200401.txt]`
```c
struct PACKET_CZ_CONTACTNPC {
	int16 PacketType;   // offset 0 (2B) = 0x0090
	uint32 AID;         // offset 2 (4B) = NPC unit AID
	uint8 type;         // offset 6 (1B) = 0 (talk/click)
}; // total = 7 bytes
```

#### `0x00B4` `PACKET_ZC_SAY_DIALOG` (S→C) — **variable (`-1`)** `[VERIFIED: pp_out.txt:26979-26985 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_SAY_DIALOG {
	int16 PacketType;   // offset 0 (2B) = 0x00B4
	int16 PacketLength; // offset 2 (2B)
	uint32 NpcID;       // offset 4 (4B)
	char message[];     // offset 8.. (NUL-terminated text line; multiple 0x00B4 accumulate on one page)
};
```

#### `0x00B5` `PACKET_ZC_WAIT_DIALOG` (S→C) — **6 bytes** `[VERIFIED: pp_out.txt:27006-27010 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_WAIT_DIALOG {
	int16 PacketType;   // offset 0 (2B) = 0x00B5
	uint32 NpcID;       // offset 2 (4B)
}; // total = 6 bytes — show "Next" button
```

#### `0x00B6` `PACKET_ZC_CLOSE_DIALOG` (S→C) — **6 bytes** `[VERIFIED: pp_out.txt:28127-28131 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_CLOSE_DIALOG {
	int16 packetType;   // offset 0 (2B) = 0x00B6
	uint32 npcId;       // offset 2 (4B)
}; // total = 6 bytes — show "Close" button
```

#### `0x00B7` `PACKET_ZC_MENU_LIST` (S→C) — **variable (`-1`)** `[VERIFIED: pp_out.txt:28133-28139 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_MENU_LIST {
	int16 packetType;   // offset 0 (2B) = 0x00B7
	int16 packetLength; // offset 2 (2B)
	uint32 npcId;       // offset 4 (4B)
	char menu[];        // offset 8.. (colon-separated options, e.g. "Save:Use Storage::Cancel:")
};
```
**Important rAthena menu rule:** Splitting on `:` drops the trailing empty segment after the final `:`. Empty segments *in the middle* (from `select("A::B")` conditional menus) MUST be hidden in UI while preserving the original **1-based index** (`A = 1`, `B = 3`, NOT `B = 2`)!

#### `0x00B8` `CZ_CHOOSE_MENU` (C→S) — **7 bytes** `[VERIFIED: packet_lengths_20200401.txt]` (offsets `[ASSUMED]` → **A2**)
- `0..1`: `ushort 0x00B8`
- `2..5`: `uint32 npcId`
- `6`: `byte choice` (`1..N` = 1-based menu index; `0xFF` / `255` = Cancel)

#### `0x00B9` `CZ_REQ_NEXT_SCRIPT` (C→S) — **6 bytes** `[VERIFIED: packet_lengths_20200401.txt]` (offsets `[ASSUMED]` → **A2**)
- `0..1`: `ushort 0x00B9`
- `2..5`: `uint32 npcId`

#### `0x0146` `PACKET_CZ_CLOSE_DIALOG` (C→S) — **6 bytes** `[VERIFIED: pp_out.txt:29224-29228 & packet_lengths_20200401.txt]`
```c
struct PACKET_CZ_CLOSE_DIALOG {
	int16 packetType;   // offset 0 (2B) = 0x0146
	uint32 GID;         // offset 2 (4B) = npcId
}; // total = 6 bytes
```

#### `0x0142` `PACKET_ZC_OPEN_EDITDLG` (S→C) — **6 bytes** & `0x0143` `PACKET_CZ_INPUT_EDITDLG` (C→S) — **10 bytes** `[VERIFIED: pp_out.txt:28141-28145,29209-29214]`
```c
struct PACKET_ZC_OPEN_EDITDLG { int16 packetType; uint32 npcId; };             // 0x0142, 6B
struct PACKET_CZ_INPUT_EDITDLG { int16 packetType; uint32 GID; int32 value; }; // 0x0143, 10B
```

#### `0x01D4` `PACKET_ZC_OPEN_EDITDLGSTR` (S→C) — **6 bytes** & `0x01D5` `PACKET_CZ_INPUT_EDITDLGSTR` (C→S) — **variable (`-1`)** `[VERIFIED: pp_out.txt:28147-28151,29216-29222]`
```c
struct PACKET_ZC_OPEN_EDITDLGSTR { int16 packetType; uint32 npcId; };                               // 0x01D4, 6B
struct PACKET_CZ_INPUT_EDITDLGSTR { int16 packetType; uint16 packetSize; int32 GID; char value[]; }; // 0x01D5, variable (NUL-terminated value at offset 8)
```

#### `0x08D6` `PACKET_ZC_CLEAR_DIALOG` (S→C) — **6 bytes** `[VERIFIED: pp_out.txt:27698-27702]`
```c
struct PACKET_ZC_CLEAR_DIALOG { int16 packetType; uint32 GID; }; // 0x08D6, 6B — clears current dialog text buffer (script `clear;`)
```

#### `0x01B3` `PACKET_ZC_SHOW_IMAGE` (S→C) — **67 bytes** `[VERIFIED: pp_out.txt:26833-26838]`
```c
struct PACKET_ZC_SHOW_IMAGE { int16 packetType; char image[64]; uint8 type; }; // 0x01B3, 67B — cutin portrait (Kafra uses this; parse & ignore cleanly)
```

### 2. Classic RO1 NPC Buy/Sell Shops (`NPC-03`)

#### `0x00C4` `PACKET_ZC_SELECT_DEALTYPE` (S→C) — **6 bytes** & `0x00C5` `PACKET_CZ_ACK_SELECT_DEALTYPE` (C→S) — **7 bytes** `[VERIFIED: pp_out.txt:28108-28112,28891-28896]`
```c
struct PACKET_ZC_SELECT_DEALTYPE { int16 packetType; uint32 npcId; };               // 0x00C4, 6B — prompt Buy / Sell / Cancel
struct PACKET_CZ_ACK_SELECT_DEALTYPE { int16 packetType; uint32 GID; uint8 type; }; // 0x00C5, 7B — type: 0 = Buy, 1 = Sell (verify cancel in A4)
```

#### `0x00C6` `PACKET_ZC_PC_PURCHASE_ITEMLIST` (S→C) — **variable (`-1`), 4B header + N × 13B entries** `[VERIFIED: pp_out.txt:24558-24573]`
```c
struct PACKET_ZC_PC_PURCHASE_ITEMLIST_sub {
	uint32 price;         // +0 (4B) = base Zeny price
	uint32 discountPrice; // +4 (4B) = Merchant Discount price (equals price if no Discount)
	uint8 itemType;       // +8 (1B) = RO1 IT_* item type
	uint32 itemId;        // +9 (4B) = RO1 item ID (uint32 at PACKETVER 20200401!)
}; // total = 13 bytes per item (NOT legacy 11 bytes!)
struct PACKET_ZC_PC_PURCHASE_ITEMLIST {
	int16 packetType;     // offset 0 (2B) = 0x00C6
	int16 packetLength;   // offset 2 (2B)
	struct PACKET_ZC_PC_PURCHASE_ITEMLIST_sub items[]; // offset 4..
};
```

#### `0x00C8` `PACKET_CZ_PC_PURCHASE_ITEMLIST` (C→S) — **variable (`-1`), 4B header + K × 6B entries** `[VERIFIED: pp_out.txt:24576-24589 & packet_lengths_20200401.txt]`
```c
struct PACKET_CZ_PC_PURCHASE_ITEMLIST_sub {
	uint16 amount;        // +0 (2B)
	uint32 itemId;        // +2 (4B) = RO1 item ID (uint32 at PACKETVER 20200401!)
}; // total = 6 bytes per item (NOT legacy 4 bytes!)
struct PACKET_CZ_PC_PURCHASE_ITEMLIST {
	int16 packetType;     // offset 0 (2B) = 0x00C8
	int16 packetLength;   // offset 2 (2B)
	struct PACKET_CZ_PC_PURCHASE_ITEMLIST_sub items[]; // offset 4..
};
```

#### `0x00C7` `PACKET_ZC_PC_SELL_ITEMLIST` (S→C) — **variable (`-1`), 4B header + M × 10B entries** `[VERIFIED: pp_out.txt:28114-28125]`
```c
struct PACKET_ZC_PC_SELL_ITEMLIST_sub {
	uint16 index;         // +0 (2B) = inventory wire index (matches HybridInventory Slot.Index)
	uint32 price;         // +2 (4B) = base sell price
	uint32 overcharge;    // +6 (4B) = Merchant Overcharge sell price
}; // total = 10 bytes per item
struct PACKET_ZC_PC_SELL_ITEMLIST {
	int16 packetType;     // offset 0 (2B) = 0x00C7
	int16 packetLength;   // offset 2 (2B)
	PACKET_ZC_PC_SELL_ITEMLIST_sub items[]; // offset 4..
};
```

#### `0x00C9` `PACKET_CZ_PC_SELL_ITEMLIST` (C→S) — **variable (`-1`), 4B header + K × 4B entries** `[VERIFIED: pp_out.txt:27673-27683]`
```c
struct PACKET_CZ_PC_SELL_ITEMLIST_sub {
	uint16 index;         // +0 (2B) = inventory wire index
	uint16 amount;        // +2 (2B) = quantity to sell
}; // total = 4 bytes per item
struct PACKET_CZ_PC_SELL_ITEMLIST {
	int16 packetType;     // offset 0 (2B) = 0x00C9
	int16 packetLength;   // offset 2 (2B)
	PACKET_CZ_PC_SELL_ITEMLIST_sub sellList[]; // offset 4..
};
```

#### `0x00CA` `PACKET_ZC_PC_PURCHASE_RESULT` (S→C) — **3 bytes** `[VERIFIED: pp_out.txt:27413-27417]` & `0x00CB` `ZC_PC_SELL_RESULT` (S→C) — **3 bytes** `[VERIFIED: packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_PC_PURCHASE_RESULT { int16 packetType; uint8 result; }; // 0x00CA, 3B (0 = ok, 1 = zeny, 2 = weight, 3 = full)
// 0x00CB ZC_PC_SELL_RESULT: 3B — int16 packetType (0), uint8 result (2) (0 = ok; verify codes in A4)
```

### 3. Kafra Storage (`NPC-03`)

#### Storage Open List — Reuses `0x0B08` / `0x0B09` / `0x0B0A` / `0x0B0B` with **`invType == 2`** (`INVTYPE_STORAGE`) `[VERIFIED: RathenaEvents.cs:94-96 & RathenaPlayer.Items.cs:192-226]`
- Already framed and parsed by Phase 4! Add `public const byte InvTypeStorage = 2;` to `RathenaEvents` (verify exact value in `A3` / already verified in Phase 4 comments `RathenaEvents.cs:94`).

#### `0x00F2` `PACKET_ZC_NOTIFY_STOREITEM_COUNTINFO` (S→C) — **6 bytes** `[VERIFIED: pp_out.txt:28416-28421]`
```c
struct PACKET_ZC_NOTIFY_STOREITEM_COUNTINFO {
	int16 packetType;     // offset 0 (2B) = 0x00F2
	uint16 amount;        // offset 2 (2B) = current used storage slots
	uint16 max_amount;    // offset 4 (2B) = storage capacity (e.g. 600)
}; // total = 6 bytes
```

#### `0x0A0A` `PACKET_ZC_ADD_ITEM_TO_STORE` (S→C) — **57 bytes** `[VERIFIED: pp_out.txt:23879-23895 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_ADD_ITEM_TO_STORE {
	int16 packetType;                // offset  0 (2B) = 0x0A0A
	int16 index;                     // offset  2 (2B) = storage slot wire index
	int32 amount;                    // offset  4 (4B) = delta added (verify delta vs total in A3)
	uint32 itemId;                   // offset  8 (4B) = RO1 item ID
	uint8 itemType;                  // offset 12 (1B) = IT_*
	uint8 identified;                // offset 13 (1B)
	uint8 damaged;                   // offset 14 (1B)
	uint8 refine;                    // offset 15 (1B)
	struct EQUIPSLOTINFO slot;       // offset 16 (16B) = uint32 card[4]
	struct ItemOptions option_data[5]; // offset 32 (25B)
}; // total = 57 bytes
```

#### `0x00F6` `PACKET_ZC_DELETE_ITEM_FROM_STORE` (S→C) — **8 bytes** `[VERIFIED: pp_out.txt:28409-28414 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_DELETE_ITEM_FROM_STORE {
	int16 packetType;     // offset 0 (2B) = 0x00F6
	uint16 index;         // offset 2 (2B) = storage slot wire index
	uint32 amount;        // offset 4 (4B) = delta removed (verify delta vs remaining in A3)
}; // total = 8 bytes
```

#### `0x00F8` `PACKET_ZC_CLOSE_STORE` (S→C) — **2 bytes** `[VERIFIED: pp_out.txt:28404-28407 & packet_lengths_20200401.txt]`
```c
struct PACKET_ZC_CLOSE_STORE { int16 packetType; }; // 0x00F8, 2B — storage closed by server
```

#### C→S Storage Move & Close Opcodes (`[ASSUMED]` — **MUST verify in `clif_shuffle.hpp` / `clif_packetdb.hpp` in A3!**)
- **Deposit (Inventory → Storage)**: `CZ_MOVE_ITEM_FROM_BODY_TO_STORE2` — **8 bytes**: `int16 opcode`, `uint16 invIndex` (2), `int32 amount` (4). Candidate opcode at `PACKETVER 20200401` (`> 20180307` shuffle table): `0x0364` (note `packet_lengths_20200401.txt` lists unshuffled `0x0364 6`, just like `0x0437 5` and `0x035F 6`!).
- **Withdraw (Storage → Inventory)**: `CZ_MOVE_ITEM_FROM_STORE_TO_BODY2` — **8 bytes**: `int16 opcode`, `uint16 storeIndex` (2), `int32 amount` (4). Candidate opcode: `0x0365` (`packet_lengths_20200401.txt` lists unshuffled `0x0365 41`!).
- **Close Storage**: `CZ_CLOSE_STORE` — **2 bytes**: `int16 opcode`. Candidate opcode: `0x0193` (`packet_lengths_20200401.txt` has `0x0193 2` vs `0x00F7 17`!). **Claude MUST confirm all three opcodes & field offsets in `A3`!**

### Required `RoPacketTable.Manual` Additions (`RathenaProtocol.cs`)
Add all Phase 5 S→C packets to `RoPacketTable.Manual` so `RoPacketTable.Empty` (used by unit & loopback tests) frames them identically to live rAthena:
- Dialogues: `0x00B4 => -1`, `0x00B5 => 6`, `0x00B6 => 6`, `0x00B7 => -1`, `0x0142 => 6`, `0x01D4 => 6`, `0x08D6 => 6`, `0x01B3 => 67`.
- Shops: `0x00C4 => 6`, `0x00C6 => -1`, `0x00C7 => -1`, `0x00CA => 3`, `0x00CB => 3`.
- Storage: `0x00F2 => 6`, `0x0A0A => 57`, `0x00F6 => 8`, `0x00F8 => 2`.
- Utility NPC side-effects (already in `packet_lengths_20200401.txt`, good to verify no stale lengths in `A1`): `0x01F3` (10B `ZC_NOTIFY_EFFECT2`), `0x09CB` (17B `ZC_USE_SKILL2` from Healer buffs), `0x0196` (9B) / `0x043F` (25B) / `0x0983` (29B `ZC_MSG_STATE_CHANGE*`), `0x0144` (23B `ZC_COMPASS` from town Guides).

## Architecture Patterns

### System Architecture Diagram

```
RO3 Client (Unity Mono + Ro3Emu.ClientHooks)
  │  1. Click/F on hybrid NPC (EntityType=2, HybridUid.IsUnit)
  │     ├── Sends 32700 NpcInteractionReq ──────────────────────────────────────────┐
  │     └── Lua hook suppresses Action 53 (NPCInteractDialogue) & 39 (CapraTeleport)│
  │                                                                                 ▼
  │  4. ServerImAdapter.OnMessage (77020 HybridUiDown)               HybridNpc (INpcInteractionHandler, Order=-90)
  │     └── ConcurrentQueue -> Unity main thread (Obf_lkD)             ├── Validates NPC in HybridWorldMirror
  │         └── Ro1NpcUi renders:                                      ├── Replies 32700 NpcInteractionRsp { Result=0 }
  │             • Dialog (text + ^RRGGBB + Next/Close/Menu/Input)      └── Calls player.ContactNpc(aid) [0x0090]
  │             • Shop (Buy/Sell prompt, Buy cart, Sell cart)                        │
  │             • Kafra Storage (Bag Deposit <-> Storage Withdraw)                   ▼
  │  5. User clicks button ──► NW_CBBNetworkManager.Obf_jBd (77021)   RathenaPlayer (TCP reader/writer)
  │                              │                                      ▲  Sends: 0x0090, 0x00B8, 0x00B9, 0x0146,
  │                              ▼                                      │         0x0143, 0x01D5, 0x00C5, 0x00C8,
  │                   HybridNpc (IMessageModule, 77021)                 │         0x00C9, Storage move/close
  │                     └── Validates session/state ────────────────────┘
  │                                                                     │  Receives: 0x00B4..0x00B7, 0x0142, 0x01D4,
  │                                                                     │  0x08D6, 0x00C4, 0x00C6, 0x00C7, 0x00CA/CB,
  │                                                                     │  0x00F2, 0x0B08..0x0B0B(invType=2), 0x0A0A,
  │                                                                     │  0x00F6, 0x00F8, 0x0091(warp), 0x00B0/0x00B1
  │                                                                     ▼
  │                                                          HybridSync.Drain (GameLoop)
  │                                                            ├── Bridges.Npc.Apply*(...) ──► 77020 HybridUiDown
  │                                                            ├── Bridges.Inventory (0x0A37/0x07FA/Zeny -> 5009)
  │                                                            ├── Bridges.Combat (Healer 0x00B0 HP/SP -> 31008/31048)
  │                                                            └── Warp/Death/Disconnect ──► Bridges.Npc.CloseSession()
  ◄──────────────────────────────────────────────────────────────────────────────────┘
```

### Pattern 1: NPC Click Routing (`NPC-01`) & Native Dialogue Suppression
- **Server side (`HybridNpc : INpcInteractionHandler`, `Order = -90`)**:
  - Runs immediately after `HybridInventory` (`Order = -100`, floor drops) and well before `SceneService` (`Order = 1000`).
  - If `!link.Enabled` or `!HybridUid.IsUnit(request.NpcUid)`, returns `false` (native NPCs unaffected).
  - Looks up `mirror.TryGetNpc(account, HybridUid.ToAid(request.NpcUid), out var npc, out var name)`. If missing, dead, or wrong scene, replies `NpcInteractionRsp { Result = ErrorCodes.NpcMissing, Req = request }` and returns `true`.
  - Clears combat holds (`player.ClearAttackHold()`), flushes player position / walks closer if `Cells(me, npc) > NpcTalkRangeCells` (verified in **A1**), sends `player.ContactNpc(npc.Aid)`, records active NPC title in `HybridNpc`, and replies `NpcInteractionRsp { Result = 0, Req = request }`.
- **Client side (`Ro3Emu.ClientHooks`)**:
  - All `HybridModelMap.DefaultNpcs` templates (`100001`..`100182`) carry `_iEXECAction = [["53", "..."]]` (`ActionConfig 53` = `NPCInteractDialogue`), and `100001` also carries `9` (`ActionConfig 39` = `CapraTeleport`).
  - When `32700` returns `Result = 0`, RO3's Lua runs `NPCInteractDialogue` unless intercepted. In `LuaPatches.Install`, wrap the Lua `NPCInteractDialogue` / `CapraTeleport` entry point (or the `32700` action dispatcher — Claude verifies exact Lua function symbol in **A6**) to return immediately when `HybridUid.IsHybrid(npcUid)` (`npcUid >= 0x0006_0000_0000_0000L`, i.e., `1688849860263936L`).

### Pattern 2: Linked Binary Wire Protocol (`HybridNpcProtocol.cs`, `77020` / `77021`)
Follows `VoiceClip.cs` (`Ro3Emu.Server.csproj:33-34`): single file `src/Ro3Emu.ClientHooks/HybridNpcProtocol.cs` starting with `#nullable enable`, linked into `Ro3Emu.Server.csproj` as `Rathena\HybridNpcProtocol.cs`. Zero Unity or `System.Text.Json` dependencies (`System.IO.BinaryWriter` / `BinaryReader` + `Encoding.UTF8`).

**Reserved custom message IDs** (free right after `VoiceClip` `77017`–`77019`):
- `public const uint DownMsgId = 77020;` (Server → Client UI state update)
- `public const uint UpMsgId = 77021;` (Client → Server user action)

**Compact frame layout (`byte kind` + payload):**
- **Down (`77020`):**
  - `0 = CloseAll`: closes any open RO1 Dialog, Shop, or Storage window.
  - `1 = DialogState`: `uint32 npcId`, `string title`, `string bodyRichText`, `byte mode` (`0=None, 1=Next, 2=Close, 3=Menu, 4=InputInt, 5=InputStr`), `ushort optionCount`, repeated `(byte oneBasedIndex, string label)`. Sending the **complete current dialog snapshot** on each state transition (`0x00B5`, `0x00B6`, `0x00B7`, `0x0142`, `0x01D4`, or batched `0x00B4`) keeps client rendering 100% stateless and resilient!
  - `2 = ShopPrompt`: `uint32 npcId`, `string title` (shows Buy / Sell / Cancel buttons).
  - `3 = ShopBuyList`: `uint32 npcId`, `string title`, `int32 zeny`, `ushort count`, repeated `(uint32 itemId, byte itemType, uint32 price, uint32 discountPrice, string name)`.
  - `4 = ShopSellList`: `uint32 npcId`, `string title`, `int32 zeny`, `ushort count`, repeated `(ushort invIndex, uint32 itemId, ushort maxCount, uint32 price, uint32 overcharge, string name)`.
  - `5 = ShopResult`: `byte isSell`, `byte resultCode`, `string message` (status toast/banner inside or above window; closes shop on success or returns to prompt).
  - `6 = StorageState`: `ushort usedSlots`, `ushort maxSlots`, `ushort storageCount`, repeated `(ushort storeIndex, uint32 itemId, byte itemType, int32 count, byte refine, string name)`, `ushort bagCount`, repeated `(ushort invIndex, uint32 itemId, byte itemType, int32 count, byte refine, bool equipped, string name)`. (Pushed on `0x0B0B` `invType=2` and refreshed on `0x0A0A`/`0x00F6`/`0x00F2` + bag changes while storage is open!)
- **Up (`77021`):**
  - `1 = DialogNext` (`uint32 npcId`) → `0x00B9`
  - `2 = DialogClose` (`uint32 npcId`) → `0x0146`
  - `3 = DialogMenu` (`uint32 npcId`, `byte choice`: `1..N` or `255` cancel) → `0x00B8`
  - `4 = DialogInputInt` (`uint32 npcId`, `int32 value`) → `0x0143`
  - `5 = DialogInputStr` (`uint32 npcId`, `string value`) → `0x01D5`
  - `6 = ShopSelectMode` (`uint32 npcId`, `byte mode`: `0=Buy, 1=Sell, 255=Cancel`) → `0x00C5` (or local close on cancel)
  - `7 = ShopBuy` (`ushort count`, repeated `(uint32 itemId, ushort amount)`) → `0x00C8`
  - `8 = ShopSell` (`ushort count`, repeated `(ushort invIndex, ushort amount)`) → `0x00C9`
  - `9 = StorageDeposit` (`ushort invIndex`, `int32 amount`) → `CZ_MOVE_ITEM_FROM_BODY_TO_STORE2`
  - `10 = StorageWithdraw` (`ushort storeIndex`, `int32 amount`) → `CZ_MOVE_ITEM_FROM_STORE_TO_BODY2`
  - `11 = StorageClose` → `CZ_CLOSE_STORE`

**Helper functions included in `HybridNpcProtocol.cs` (pure & unit-tested):**
- `ConvertRo1ColorTags(string raw)`: converts rAthena `^RRGGBB` hex color codes into Unity rich-text `<color=#RRGGBB>...</color>` (treating `^000000` as color reset to default text color, escaping stray `<`/`>` safely, and closing open color tags at end of string).
- `ParseMenuOptions(string rawMenu)`: splits `0x00B7` menu string on `:`, drops trailing empty entry after final `:`, skips empty middle entries while preserving exact **1-based** indices (`byte Index, string Label`).

### Pattern 3: Unified RO1 UI Overlay in `Ro3Emu.ClientHooks` (`Ro1NpcUi`)
- Driven by `ServerImAdapter.OnMessage` (`msgId == HybridNpcProtocol.DownMsgId`) → `ConcurrentQueue<byte[]>` → drained on Unity main thread in `ServerImAdapter.Obf_lkD()` (and reset in `Obf_LkD` / `Obf_mkD`).
- **Rendering recommendation (for Claude to confirm in A8):**
  - `GraphicsEnhancer.cs:1175-1367` proves Unity `IMGUI` (`MonoBehaviour.OnGUI`) works out-of-the-box in RO3 with zero asset/font/prefab dependencies, full rich-text support (`GUIStyle.richText = true`), scrollable lists (`GUI.BeginScrollView`), text fields (`GUI.TextField`), and crisp buttons.
  - **Click-through guard (`A8`)**: Unity `IMGUI` alone does NOT set `EventSystem.current.IsPointerOverGameObject()`, so clicking a dialog button could pass a ground-walk click through to RO3's 3D world! Pair the `IMGUI` window with a lightweight full-window (or modal) transparent UGUI `Image` (`raycastTarget = true`, matching the window's screen rect) parented to the HUD's `Canvas` (same technique as `Ro1Layout.cs:208-228`) — OR build the overlay directly in UGUI with a cloned `TMP_FontAsset`. Either way, clicks on the RO1 window never walk the character behind it!
  - **Keyboard shortcuts**: `Enter`/`Space` triggers Next or Close (when not typing in `InputStr`/`InputInt`); `Escape` triggers Close or Cancel (`255` on Menu, `StorageClose` on Storage, local close on Shop) so the player can never get trapped in an NPC script!

### Pattern 4: `HybridBridges` DI Refactor (`HybridSync` 14 → 11 Dependencies)
`HybridSync` currently takes 14 constructor parameters (`HybridSync.cs:12-16`), right at `CodeShapeTests.ManyDependencies = 15`. Introducing a thin, statically-typed aggregator in `src/Ro3Emu.Server/Rathena/HybridBridges.cs`:

```csharp
namespace Ro3Emu.Server.Rathena;

/// <summary>Groups the domain bridges that <see cref="HybridSync"/> orchestrates on the game loop.</summary>
public sealed class HybridBridges(
    HybridWorldMirror mirror,
    HybridCombat combat,
    HybridProgression progression,
    HybridInventory inventory,
    HybridNpc npc)
{
    public HybridWorldMirror Mirror => mirror;
    public HybridCombat Combat => combat;
    public HybridProgression Progression => progression;
    public HybridInventory Inventory => inventory;
    public HybridNpc Npc => npc;
}
```
- `HybridBridges`: **5 dependencies** (6 in Phase 6 with `HybridSkills`).
- `HybridSync`: drops from **14 → 11 dependencies** (`link`, `bridges`, `loop`, `sessions`, `scene`, `worldData`, `functions`, `combatService`, `characterService`, `chat`, `log`), keeping 3 full slots of headroom below `ManyDependencies = 15`.
- Zero tests instantiate `HybridSync` directly (verified by codebase grep), so `CoreComposition.cs` simply registers `HybridNpc` (`Singleton`, `INpcInteractionHandler`, `IMessageModule`) and `HybridBridges` (`Singleton`).

### Pattern 5: RO1 Item Display Names (`HybridItemMap.ResolveName`)
- `0x00C6` (Buy list), `0x00C7` (Sell list), and `0x0B09`/`0x0B0A` (`invType == 2` Storage) carry numeric RO1 `uint32 itemId` only.
- Extend `HybridItemMap` with `DefaultNames` (`FrozenDictionary<int, string>`) covering:
  - All currently mapped potions, foods, wings, `prt_fild08` drops, cards, ammo, and beginner gear (`501` `"Red Potion"`, `502` `"Orange Potion"`, `569` `"Novice Potion"`, `601` `"Fly Wing"`, `602` `"Butterfly Wing"`, `909` `"Jellopy"`, etc.)
  - Classic **Prontera Tool Dealer**, **Weapon Dealer**, **Armor Dealer**, **Butcher/Fruit/Milk/Pet** wares (`507`–`511` Herbs, `522` Mastela Fruit, `537` Pet Food, `603` Old Blue Box, `610` Yggdrasil Leaf, `611` Magnifier, `645`/`656`/`657` ASPD potions, `1101`–`1129` Swords, `1201`–`1222` Daggers, `1301`–`1354` Axes, `1401`–`1410` Spears, `1501`–`1520` Maces, `1601`–`1613` Rods/Staffs, `1701`–`1718` Bows, `1750`–`1753` Arrows, `2101`–`2105` Shields, `2201`–`2228` Headgears, `2301`–`2335` Armors, `2401`–`2411` Footwear, `2501`–`2505` Garments, `2601`–`2613` Accessories).
  - Optional operator override `<DataDir>/rathena/item_names.json` (JSON object `{ "501": "Red Potion", ... }`, or rAthena-exported map).
  - Safe fallback: if `itemId` is not in `DefaultNames`, use `data?.ItemName(Resolve(itemId, itemType, data))` (only if explicitly mapped in `DefaultItems`), else `$"Item #{itemId}"` so unmapped items are always identifiable instead of falsely labeled `"Jellopy"`!

### Pattern 6: Lifecycle Safety & State Coalescing
- **Dialog text buffering**: rAthena frequently sends `0x00B4` + `0x00B4` + `0x00B4` + `0x00B5` (or `0x00B7`) in a single TCP read burst (same GameLoop tick!). `HybridNpc` appends each `0x00B4` line to the session's current page buffer and emits **one** `77020` `DialogState` frame per tick (on `PublishAsync`) rather than 4 redundant frames. Clicking `Next` (`0x00B9`) or `Menu` (`0x00B8`) clears the page buffer so the next page starts fresh (or `0x08D6` `ZC_CLEAR_DIALOG` clears it immediately).
- **Auto-close on warp / death / disconnect / scene leave**:
  - Kafra Teleport sends `0x0091` (`PlayerWarpedEvent`) which triggers `HybridNpc.OnSessionInterrupted(account, change)` → clears active dialog/shop/storage state and pushes `CloseAll` (`77020`).
  - Same on `PlayerDisconnectedEvent`, `HybridLifeChange.Died`, `OnSceneLeavingAsync`, and `CleanupAccount`.
- **Storage live refresh**: While a player's storage is open (`st.StorageOpen == true`), any inventory mutation (`0x0A37`, `0x07FA`, `0x00AF`, `0x0B0B` `invType=0`) also sets `npcChange.StorageDirty = true` so the Deposit pane updates in real time alongside the Withdraw pane (`0x0A0A`, `0x00F6`, `0x00F2`)!

### Anti-Patterns to Avoid
- **Never fake RO3 `DialogueConfig` / `ShopCommodityConfig` rows in Lua for arbitrary rAthena scripts/shops**: rAthena scripts produce arbitrary runtime text, dynamic menus, dynamic merchant discount/overcharge prices, and sell lists that RO3's static config tables cannot represent.
- **Never reply `32700 Result = 0` for a hybrid NPC without suppressing RO3's native `NPCInteractDialogue` (`Action 53`) / `CapraTeleport` (`Action 39`)**: Otherwise RO3's static native UI pops open and hijacks camera/HUD.
- **Never mix `invType == 2` (storage) into `HybridInventory`'s bag (`5009`)**: `HybridInventory` strictly filters `invType == 0`; `HybridNpc` strictly filters `invType == 2`.
- **Never compress empty middle menu items (`"A::B:"`)**: Doing so shifts `B` from choice `3` to choice `2` and triggers the wrong branch in rAthena scripts (especially Kafra & quest scripts that conditionally hide options with `""`).
- **Never reference `System.Text.Json` or .NET 10-only APIs inside `HybridNpcProtocol.cs`**: It compiles into Unity Mono `netstandard2.1` (`Ro3Emu.ClientHooks.csproj`).

## Don't Hand-Roll

| Problem | Don't Build | Use Instead | Why |
|---------|-------------|-------------|-----|
| Storage item list parsing | Custom `0x0B08`–`0x0B0B` parsers | Existing `RathenaPlayer.TryParseInventory*Packet` (`RathenaPlayer.Items.cs:192-226`) | Phase 4 already decodes `NORMALITEM_INFO` (34B) and `EQUIPITEM_INFO` (67B) with `InvType` preserved. |
| Custom server↔client network socket | Separate TCP/HTTP side-channel for NPC UI | Existing `GameSession.SendGameRawAsync` (`77020`) + `IMessageModule` (`77021`) + `ServerImAdapter` | Rides the authenticated, encrypted game gate connection automatically, works across reconnects, zero extra ports. |
| Duplicate wire codecs in Server & ClientHooks | Two copies of encode/decode | Linked source file `HybridNpcProtocol.cs` (exact pattern of `VoiceClip.cs` in `Ro3Emu.Server.csproj:34`) | Guarantees wire compatibility between Server, ClientHooks, and xUnit tests at compile time. |
| Custom Healer / Kafra Warp logic | Special-case Healer/Kafra scripts in RO3Emu | Standard rAthena NPC dialog + existing `0x00B0`/`0x00B1`/`0x0091` bridge | Any rAthena Healer, Kafra, Warper, Job Changer, or Quest NPC works automatically without hardcoding scripts. |

## Common Pitfalls

### Pitfall 1: Legacy 16-bit `itemId` Size in `0x00C6` and `0x00C8`
**What goes wrong:** Using legacy 11-byte entries for `0x00C6` (`ZC_PC_PURCHASE_ITEMLIST`) or 4-byte entries for `0x00C8` (`CZ_PC_PURCHASE_ITEMLIST`) corrupts every shop item after the first one because `PACKETVER 20200401` (`>= 20181121`) uses `uint32 itemId`.
**How to avoid:** Strictly use **13-byte** entries (`price:u32, discountPrice:u32, itemType:u8, itemId:u32`) for `0x00C6` (`pp_out.txt:24558-24567`) and **6-byte** entries (`amount:u16, itemId:u32`) for `0x00C8` (`pp_out.txt:24576-24583`).

### Pitfall 2: Shuffled C→S Storage Opcodes (`clif_shuffle.hpp`)
**What goes wrong:** `packet_lengths_20200401.txt` reflects legacy/unshuffled C→S packetdb sizes (`0x0364 6`, `0x0365 41`, `0x00F7 17`, `0x0193 2`) — sending the wrong opcode or length for deposit/withdraw/close storage causes rAthena to drop the packet or disconnect the player with a framing error!
**How to avoid:** Claude MUST verify the exact `PACKETVER 20200401` opcodes and lengths for `clif_parse_MoveToKafra`, `clif_parse_MoveFromKafra`, and `clif_parse_CloseKafra` in `C:\Ragnarok\2_Server\src\map\clif_shuffle.hpp` and `clif_packetdb.hpp` (**A3**) before writing `RathenaPlayer.Npc.cs`.

### Pitfall 3: Native RO3 Dialogue Opening on Top of RO1 Dialogue
**What goes wrong:** Replying `32700 Result = 0` to a click on Kafra (`100001`) or any NPC (`100019`–`100182`) causes RO3's Lua to execute `_iEXECAction = [["53", ...]]` (`NPCInteractDialogue`), hiding the HUD, zooming the camera, and displaying RO3's static dialogue box on top of `Ro1NpcUi`.
**How to avoid:** In `Ro3Emu.ClientHooks`, hook the Lua action runner / `NPCInteractDialogue` / `CapraTeleport` and short-circuit when `HybridUid.IsHybrid(npcUid)` (**A6**).

### Pitfall 4: Player Trapped in `sd->npc_id != 0` Script State
**What goes wrong:** If the player closes the RO1 dialog window via `Esc` or an `X` button without sending the packet rAthena expects (`0x00B8 choice=255` for menu, `0x0146` for close, `0x0143`/`0x01D5` for input, `CZ_CLOSE_STORE` for storage), rAthena keeps `sd->npc_id != 0` or `sd->state.storage_flag != 0` and permanently blocks movement, combat, and all other NPC clicks until relog!
**How to avoid:** Map every close/Escape path in `Ro1NpcUi` to the exact rAthena cancel/close packet (`A2`, `A3`, `A4`), and never show an `X` close button that silently hides the window without notifying the server.

### Pitfall 5: `HybridSync` Exceeding 14 Constructor Parameters
**What goes wrong:** Adding `HybridNpc` directly to `HybridSync`'s constructor raises it from 14 to 15 dependencies, immediately failing `CodeShapeTests.ClassesWith15OrMoreDependenciesOnlyGoDown`.
**How to avoid:** Extract `HybridBridges` in Plan `05-01`, reducing `HybridSync` to 11 dependencies before adding `HybridNpc`.

### Pitfall 6: `0x00C7` Sell List Without Bag Metadata
**What goes wrong:** `0x00C7` (`PACKET_ZC_PC_SELL_ITEMLIST`) only sends `(uint16 index, uint32 price, uint32 overcharge)` — no item ID, no item name, no stack count!
**How to avoid:** Join each `0x00C7` entry's `index` against `HybridInventory.GetBagSlotsSnapshot(account)` inside `HybridNpc` before building the `ShopSellList` (`77020`) frame, skipping any index no longer present in the bag.

## Assumptions Log (for Claude to Confirm in `C:\Ragnarok\2_Server\src\map\` & Live Client)

| # | Claim | Section | Risk if Wrong |
|---|-------|---------|---------------|
| **A1** | `[ASSUMED]` In `C:\Ragnarok\2_Server\src\map\clif.cpp` & `npc.cpp` (`PACKETVER 20200401`): `clif_parse_NpcClicked` (`0x0090`, 7B: `AID` at 2, `type` at 6) calls `npc_click` which checks `check_distance_bl(&sd->bl, &nd->bl, AREA_SIZE)` (14 cells), and Healer/Guide side-effect packets (`0x01F3`, `0x09CB`, `0x0196`, `0x043F`, `0x0983`, `0x0144`) match their `packet_lengths_20200401.txt` sizes with no stale `packetdb` overrides (unlike `0x01C8`/`0x01D7`). | Exact Packets / Pattern 1 | If `npc_click` requires tighter range (e.g. 3–5 cells), `ContactNpc` needs walk-before-talk like `PickUpItem`; a stale packet length on Healer buffs would desync `RoConnection`. |
| **A2** | `[ASSUMED]` In `clif_packetdb.hpp` / `clif.cpp` (`PACKETVER 20200401`): `0x00B8` is `parseable_packet(0x00b8,7,clif_parse_NpcSelectMenu,2,6)` (`uint32 npcId` at 2, `byte choice` at 6; `255` cancels); `0x00B9` is `parseable_packet(0x00b9,6,clif_parse_NpcNextClicked,2)` (`uint32 npcId` at 2); `0x0146` (`clif_parse_NpcCloseClicked`) closes `close;` scripts (and verify whether `0x0146` also cancels `next;` or `input;` scripts, and how `0x0143` / `0x01D5` handle cancel/NUL terminator). | Exact Packets / Pitfall 4 | Wrong offset breaks menu/next/input; wrong cancel packet leaves `sd->npc_id` stuck on rAthena. |
| **A3** | `[ASSUMED]` In `clif_shuffle.hpp` / `clif_packetdb.hpp` / `clif.cpp` (`PACKETVER 20200401`): verify exact C→S opcodes & layouts for `clif_parse_MoveToKafra` (candidate `0x0364`, 8B: `uint16 index` at 2, `int32 amount` at 4), `clif_parse_MoveFromKafra` (candidate `0x0365`, 8B: `uint16 index` at 2, `int32 amount` at 4), and `clif_parse_CloseKafra` (candidate `0x0193` vs `0x00F7`, 2B); also confirm whether `0x0A0A` `amount` and `0x00F6` `amount` are **deltas** (added/removed) and whether storage indices in `0x0B09`/`0x0B0A` (`invType=2`), `0x0A0A`, `0x00F6`, and `MoveFromKafra` share the same 1-based / `+1` wire index convention! | Exact Packets (`Kafra Storage`) / Pitfall 2 | Wrong shuffled opcode drops/disconnects storage operations; wrong index base or delta-vs-total breaks storage withdraw & stack math. |
| **A4** | `[ASSUMED]` In `clif.cpp` / `clif_packetdb.hpp` (`PACKETVER 20200401`): verify `clif_parse_NpcBuySellSelected` (`0x00C5`: `type=0` buy, `type=1` sell, and whether closing/cancelling `0x00C4`/`0x00C6`/`0x00C7` needs any C→S packet to clear `sd->npc_shopid`), `clif_parse_NpcBuyListSend` (`0x00C8`, 6B/entry), `clif_parse_NpcSellListSend` (`0x00C9`, 4B/entry), and `0x00CA` / `0x00CB` result codes. | Exact Packets (`NPC Shops`) | Leaving `sd->npc_shopid` or `sd->state.trading` uncleared on cancel could block subsequent NPC talks; wrong `0x00C8` entry stride rejects purchases. |
| **A5** | `[ASSUMED]` In live RO3 client: clicking or pressing `F` on mirrored Prontera NPCs (`100001` Kafra, `100034` Healer, `100019` Merchant, `100026` fallback) sends `32700 NpcInteractionReq` with `NpcUid = HybridUid.FromAid(aid)` (and verify whether direct mouse click from >2m auto-walks and sends `32700`, or sends `31029 LockTarget` instead). | Pattern 1 (`NPC-01`) | If direct mouse click only sends `31029` without `32700`, `HybridCombat.OnLock` may also need an `NpcLocked` delegate or a walk-and-talk trigger. |
| **A6** | `[ASSUMED]` In RO3 client Lua (`LC_InteractManager` / `ActionConfig 53` `NPCInteractDialogue` / `ActionConfig 39` `CapraTeleport`): a `LuaPatches` C# delegate wrapper can detect `HybridUid.IsHybrid(npcUid)` (via `npcUid >= 1688849860263936`) and suppress native dialogue/Kafra teleport cleanly when `32700` returns `Result = 0`. | Pattern 1 / Pitfall 3 | Without Lua suppression, RO3's static native NPC dialogue/camera zoom opens on top of `Ro1NpcUi`. |
| **A7** | `[ASSUMED]` In live rAthena (`C:\Ragnarok\2_Server`): verify which Prontera NPCs exist on the user's server (`prontera` Kafra, Healer, Tool/Weapon/Armor dealers) and whether any custom Healer/Warper NPC uses `cutin` (`0x01B3`), `input` (`0x0142`/`0x01D4`), `clear` (`0x08D6`), or `callshop` (`0x00C4`/`0x00C6`/`0x00C7` directly without `0x00C4`). | Pattern 2 / Pattern 6 | A script using `callshop` (`0x00C6` directly without `0x00C4`) must open the Buy window directly even when `ShopPrompt` was skipped — `HybridNpc` should accept `0x00C6`/`0x00C7` directly as well as after `0x00C4`! |
| **A8** | `[ASSUMED]` In live RO3 Unity client: `Ro1NpcUi` (`IMGUI` + transparent UGUI `Image` click-blocker on HUD `Canvas`, OR pure UGUI with cloned `TMP_FontAsset`) renders legible `^RRGGBB` rich text, accepts keyboard input in `InputInt`/`InputStr` without triggering RO3 hotkeys (`1`–`9`, `Q`, `E`, `Alt+A`, `F`), and blocks mouse clicks from walking the 3D character behind the window. | Pattern 3 (`NPC-02`) | Click-through causes accidental walking behind NPC windows; unblocked keyboard input triggers potions/panels while typing into `0x01D5`. |

## Environment Availability

| Dependency | Required By | Available | Version | Fallback |
|------------|------------|-----------|---------|----------|
| .NET SDK (`dotnet`) | Server build, `HybridNpcProtocolTests`, `HybridNpcTests`, `CodeShapeTests` | ✓ | 11.0.101 (targets `net10.0`) | — |
| RO3 Client Managed DLLs (`C:\Games\Ragnarok3\ro3_Data\Managed`) | Building `Ro3Emu.ClientHooks.csproj` (`ClientTools play`) | ✗ (sandbox-restricted for Gemini; available to Claude Code on host) | — | Claude Code executes Plan `05-03` (`Ro3Emu.ClientHooks`) per `DIVISAO-IA.md` |
| rAthena Source & Live Server (`C:\Ragnarok\2_Server`) | Confirming `A1`–`A4` and live playtest (`A5`–`A8`) | ✗ (outside Gemini workspace; available to Claude Code on host) | `PACKETVER 20200401` | Claude Code executes Plans `05-02` & `05-03`; Gemini tests against loopback `FakeRathenaServer` in Plan `05-04` |

## Security Domain

`security_enforcement` is enabled by default in `.planning/config.json`.

### Applicable ASVS Categories

| ASVS Category | Applies | Standard Control |
|---------------|---------|------------------|
| V2 Authentication | No | Reuses existing authenticated `GameSession` + `RathenaLink` account binding. |
| V3 Session Management | Yes | `HybridNpc` maps state strictly by `session.Account` on `GameLoop`, clears all state on disconnect/logout/warp, and uses `routes.AdmitRole(id => id == HybridNpcProtocol.UpMsgId)` so a client can only act on its own role. |
| V4 Access Control | Yes | Every `32700` NPC click verifies the NPC exists on `session.SceneEntry` in `HybridWorldMirror` and the player is alive & not scene-loading; every `77021` action validates `link.Enabled`, active `RathenaPlayer`, and matching active `npcId` / open dialog/shop/storage mode before forwarding to rAthena. |
| V5 Input Validation | Yes | `HybridNpcProtocol` binary decoders validate exact buffer bounds, cap string lengths (`<= 255` for `0x01D5` input), cap shop buy/sell batch counts (`<= 100` entries), reject `amount <= 0` on buy/sell/deposit/withdraw, and sanitize `<`/`>` in server text before rich-text color conversion; rAthena remains authoritative for Zeny, weight, and item ownership. |
| V6 Cryptography | No | Custom `77020`/`77021` frames travel inside the existing RSA/stream-encrypted `GameGateServer` channel. |

### Known Threat Patterns for Hybrid Server/ClientHooks Stack

| Pattern | STRIDE | Standard Mitigation |
|---------|--------|---------------------|
| Forged/malformed `77021` raw payload crashing `GameLoop` | Denial of Service | Pure `TryDecode*` bounds-checked decoders in `HybridNpcProtocol.cs` returning `false` on truncated/oversized payloads without throwing. |
| Replaying stale `npcId` / menu choice / shop purchase after warp | Tampering / Elevation | `HybridNpc` verifies active state & `npcId` match, clears all NPC/shop/storage state on `PlayerWarpedEvent` / `Scene.Leaving` / death, and forwards to rAthena which enforces authoritative script/zeny/slot checks. |
| Rich-text tag injection from NPC/item names into Unity UI | Tampering | Escape literal `<` / `>` in raw RO1 text before expanding `^RRGGBB` → `<color=#RRGGBB>`. |

## Recommended Plan Breakdown (Gemini ↔ Claude Split per `DIVISAO-IA.md`)

| Plan | Wave | Executor | Scope |
|------|------|----------|-------|
| **`05-01-PLAN.md`** | 1 | **gemini** | Create shared linked `src/Ro3Emu.ClientHooks/HybridNpcProtocol.cs` (`77020`/`77021` binary codecs, `ConvertRo1ColorTags`, `ParseMenuOptions`) and link in `Ro3Emu.Server.csproj`; extend `HybridItemMap` with RO1 item display names (`ResolveName`, Prontera shop & early-game catalog, `<DataDir>/rathena/item_names.json` overrides); extract `HybridBridges` DI aggregator to drop `HybridSync` from 14 → 11 deps (ready for `HybridNpc` and Phase 6); add `HybridNpcProtocolTests` and extend `HybridItemMapTests`. |
| **`05-02-PLAN.md`** | 2 | **claude** | Confirm `A1`–`A4` in `C:\Ragnarok\2_Server\src\map\`; add Phase 5 manual packet lengths (`0x00B4`–`0x00B7`, `0x0142`, `0x01D4`, `0x08D6`, `0x01B3`, `0x00C4`, `0x00C6`, `0x00C7`, `0x00CA`, `0x00CB`, `0x00F2`, `0x0A0A`, `0x00F6`, `0x00F8`) to `RathenaProtocol.cs`; add `InvTypeStorage = 2` and immutable NPC/Shop/Storage events to `RathenaEvents.cs`; add `RathenaPlayer.Npc.cs` with C→S senders (`ContactNpc`, `NextScript`, `CloseDialog`, `ChooseMenu`, `InputNumber`, `InputString`, `SelectDealType`, `BuyItems`, `SellItems`, `DepositToStorage`, `WithdrawFromStorage`, `CloseStorage`) and pure `TryParse*` parsers. |
| **`05-03-PLAN.md`** | 3 | **claude** | Add `HybridWorldMirror.TryGetNpc` and `HybridInventory.GetBagSlotsSnapshot`; implement `HybridNpc` (`INpcInteractionHandler` `Order = -90`, `IMessageModule` `77021`, dialog/menu/input/shop/storage state machine, `77020` publishing, auto-close on warp/death/disconnect/scene-leave) wired into `HybridBridges` + `HybridSync` + `CoreComposition`; implement `Ro3Emu.ClientHooks` (`ServerImAdapter` `77020` dispatch + logout reset, `LuaPatches` suppression of `Action 53`/`39` on hybrid NPCs, `Ro1NpcUi` Dialog + Shop + Storage overlay); verify `A5`–`A8` live in Prontera (Kafra save/teleport/storage, Healer, Tool/Weapon/Armor shops). |
| **`05-04-PLAN.md`** | 4 | **gemini** | Extend `FakeRathenaServer` with Phase 5 C→S captures (`0x0090`, `0x00B8`, `0x00B9`, `0x0146`, `0x0143`, `0x01D5`, `0x00C5`, `0x00C8`, `0x00C9`, storage deposit/withdraw/close) and S→C builders; add `RathenaProtocolTests` Phase 5 parser tests + `HybridNpcTests` loopback integration suite (NPC click, multi-line dialog + Next/Close, menu with empty middle slots, int/str input, Kafra teleport auto-close, Kafra storage open/deposit/withdraw/close, Healer heal, NPC buy & sell with `0x00C6` 13B / `0x00C7` 10B / `0x00C8` 6B / `0x00C9` 4B, non-hybrid isolation); run `CodeShapeTests`, `HookOrderTests`, `Category!=Slow`, `dotnet format whitespace`, and close Phase 5. |

## Sources

### Primary (HIGH confidence)
- `c:\Ragnarok3\ro3-rathena-bridge\PacketTable\pp_out.txt` — preprocessed `PACKETVER 20200401` rAthena structs (`PACKET_CZ_CONTACTNPC` `:26905-26910`, `PACKET_ZC_SAY_DIALOG` `:26979-26985`, `PACKET_ZC_WAIT_DIALOG` `:27006-27010`, `PACKET_ZC_CLOSE_DIALOG` `:28127-28131`, `PACKET_ZC_MENU_LIST` `:28133-28139`, `PACKET_ZC_OPEN_EDITDLG` `:28141-28145`, `PACKET_ZC_OPEN_EDITDLGSTR` `:28147-28151`, `PACKET_ZC_CLEAR_DIALOG` `:27698-27702`, `PACKET_ZC_SHOW_IMAGE` `:26833-26838`, `PACKET_CZ_INPUT_EDITDLG` `:29209-29214`, `PACKET_CZ_INPUT_EDITDLGSTR` `:29216-29222`, `PACKET_CZ_CLOSE_DIALOG` `:29224-29228`, `PACKET_ZC_SELECT_DEALTYPE` `:28108-28112`, `PACKET_CZ_ACK_SELECT_DEALTYPE` `:28891-28896`, `PACKET_ZC_PC_PURCHASE_ITEMLIST` `:24558-24573`, `PACKET_CZ_PC_PURCHASE_ITEMLIST` `:24576-24589`, `PACKET_ZC_PC_SELL_ITEMLIST` `:28114-28125`, `PACKET_CZ_PC_SELL_ITEMLIST` `:27673-27683`, `PACKET_ZC_PC_PURCHASE_RESULT` `:27413-27417`, `PACKET_ZC_NOTIFY_STOREITEM_COUNTINFO` `:28416-28421`, `PACKET_ZC_ADD_ITEM_TO_STORE` `:23879-23895`, `PACKET_ZC_DELETE_ITEM_FROM_STORE` `:28409-28414`, `PACKET_ZC_CLOSE_STORE` `:28404-28407`).
- `c:\Ragnarok3\ro3emu-hibrido-data\rathena\packet_lengths_20200401.txt` — generated `PACKETVER 20200401` opcode sizes (confirmed `0x00CB 3`, `0x00B8 7`, `0x00B9 6`, `0x0193 2`, and flagged unshuffled `0x0364`/`0x0365` C→S lengths for Claude verification in **A3**).
- `c:\Ragnarok3\ro3emu-hibrido\src\Ro3Emu.Server\Rathena\` (`HybridSync.cs`, `HybridWorldMirror.cs`, `HybridModelMap.cs`, `HybridInventory.cs`, `HybridInventory.Sync.cs`, `HybridCombat.cs`, `HybridUid.cs`, `HybridItemMap.cs`, `RathenaProtocol.cs`, `RathenaEvents.cs`, `RathenaPlayer.cs`, `RathenaPlayer.Items.cs`).
- `c:\Ragnarok3\ro3emu-hibrido\src\Ro3Emu.ClientHooks\` (`Ro3Emu.ClientHooks.csproj`, `ServerImAdapter.cs`, `LuaPatches.cs`, `UiTweaks.cs`, `Ro1Layout.cs`, `GraphicsEnhancer.cs`, `Diagnostics.cs`, `FeedbackButton.cs`, `PassChallenges.cs`, `NpcActComponents.cs`, `VoiceClip.cs`).
- `c:\Ragnarok3\ro3emu-hibrido\src\Ro3Emu.Server\` (`Ro3Emu.Server.csproj`, `Composition/CoreComposition.cs`, `Voice/VoiceTicketService.cs`, `Game/Core/SceneService.cs`, `Game/Core/GameSession.cs`, `Game/Core/WorldInteractionService.cs`, `Game/Messaging/INpcInteractionHandler.cs`, `Game/Messaging/MessageRoutes.cs`, `Game/Market/ShopService.cs`, `Game/Character/CharacterInventoryService.Bag.cs`, `Protos/romsg/MG_Common.proto`, `MG_Shop.proto`, `MG_Pack.proto`, `MG_StorageHole.proto`, `MG_Interact.proto`).
- `c:\Ragnarok3\ro3emu-hibrido-data\config\` (`NPCConfig.json`, `NPCInteractConfig.json`, `ActionConfig.json`, `BackpackConfig.json`).
- `c:\Ragnarok3\ro3emu-hibrido\tests\Ro3Emu.Tests\` (`CodeShapeTests.cs`, `HookOrderTests.cs`).

## Metadata

**Confidence breakdown:**
- Standard stack & `ClientHooks` transport (`77020`/`77021` + linked `HybridNpcProtocol.cs`): **HIGH** — verified verbatim against `ServerImAdapter.cs`, `VoiceTicketService.cs`, `VoiceClip.cs`, and `Ro3Emu.Server.csproj`.
- S→C `PACKETVER 20200401` packet layouts (`0x00B4`–`0x00B7`, `0x00C4`–`0x00CB`, `0x00F2`/`0x0A0A`/`0x00F6`/`0x00F8`): **HIGH** — verified verbatim from `pp_out.txt` (caught 13B `0x00C6`, 6B `0x00C8`, and 57B `0x0A0A`).
- C→S shuffled storage opcodes & live Unity/xLua interaction details: **MEDIUM** — explicitly isolated in Assumptions Log `A1`–`A8` for Claude to confirm in `C:\Ragnarok\2_Server\src\map\` and live client before coding Plans `05-02`/`05-03`.
- Architecture & `CodeShapeTests` compliance: **HIGH** — verified `HybridBridges` drops `HybridSync` from 14 → 11 deps with zero impact on `HookOrderTests`.

**Research date:** 2026-12-15
**Valid until:** 2027-01-15 (stable rAthena `PACKETVER 20200401` and pinned RO3 client build)
