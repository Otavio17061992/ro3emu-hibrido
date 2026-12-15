---
phase: 05-ro1-npcs-dialogues
plan: 04
executor: claude
status: code complete, live Prontera test pending (user)
---

# 05-04 Summary: RO1 NPC windows in the RO3 client

## What was built

| File | What |
|---|---|
| `src/Ro3Emu.ClientHooks/ServerImAdapter.cs` | 77020 → `Ro1NpcUi.OnServerMessage` (network thread, queued); `Ro1NpcUi.Pump()` in `Obf_lkD` (main thread); `Ro1NpcUi.ResetSession()` in `Obf_LkD` and `Obf_mkD`; `SendHybridNpc(byte[])` sends 77021 with `NW_CBBNetworkManager.Obf_jBd`. |
| `src/Ro3Emu.ClientHooks/Ro1NpcUi.cs` | State and answers: one dialog, one shop (prompt/buy/sell by `Kind`), one storage; buy/sell quantities; toast. Escape = exact cancel of the topmost window; Enter/Space = default dialog button. |
| `src/Ro3Emu.ClientHooks/Ro1NpcUi.Draw.cs` | IMGUI dialog (rich-text body, scrolls to the end on each page, menu buttons with the 1-based `Index`, menu Cancel = 255, input row, Next/Close/OK/Cancel), toast, styles (white page, blue title bar). Scale: `max(1, Screen.height / 900)`. |
| `src/Ro3Emu.ClientHooks/Ro1NpcUi.Trade.cs` | Shop prompt (Buy 0 / Sell 1 / Cancel 255), buy and sell lists with `[-] n [+]` (Shift = ±10, buy cap 30000 = rAthena `MAX_AMOUNT`, sell cap `MaxCount`), zeny and total, Buy disabled when the total exceeds zeny; storage window `Storage (used / max)` with Storage and Inventory panes, buttons "1" and "All", equipped items `(E)` and disabled, Close → 0x0193. |
| `src/Ro3Emu.ClientHooks/Ro1NpcUi.Host.cs` | `DontDestroyOnLoad` host with a `ScreenSpaceOverlay` canvas (sortingOrder 32500, `GraphicRaycaster`): one transparent raycast `Image` per drawn window rect (A8 click-through); a hidden `TMP_InputField` takes InputInt/InputStr typing (A8 hotkeys), falling back to an IMGUI `TextField` if it cannot be built. The host is disabled when no window or toast is open. |
| `src/Ro3Emu.ClientHooks/HybridNpcGuard.cs` + `LuaPatches.cs` | A6 backstop: wraps `LC_InteractActions.NPCInteractDialogue`, `CapraTeleport` and `NPCDialogue` (global `LC_InteractActions` or module `lc_interactactions`); returns without acting when any argument (number, or a table field `npcUid`/`uid`/`m_lUid`/…) is a hybrid **unit** uid (`(uid & ~((1<<40)-1)) == HybridUid.Base` and kind bits 0, so floor items keep their pick-up). The first 5 calls are logged with argument types. |
| `src/Ro3Emu.Server/Rathena/HybridNpc.cs` + `Game/Core/ErrorCodes.cs` | A6 primary: a hybrid 32700 that started a talk now answers `Result = ErrorCodes.Silent` (167, ErrorCodeConfig row with `_iMessage [0]`, `_iShow 0`) instead of 0, so the client does not run the template's own actions. Failure stays 801 `NpcMissing`. |
| `src/Ro3Emu.Server/Rathena/HybridNpc.Transport.cs` | Fix: after a `DownCloseAll`, every window still open on the server is sent again (a Kafra dialog waiting for `close` after the storage shut would otherwise vanish on the client while `sd->npc_id` stays set, and further NPC clicks would be ignored). |
| `prebuilt/client/Ro3Emu.ClientHooks.dll`, `source.sha256` | Rebuilt against `obj/loc-managed`; `client-stamp.ps1 -Check` passes. ClientTools rebuilt so `jogar_hibrido.bat` installs it. |

## Assumptions A5–A8

| Id | Status | Value |
|---|---|---|
| A5 | **Verified (live log, before this plan)** | Click and F on a mirrored NPC send **32700** (`NpcInteractionReq`, interaction 10002701). No 31029 path; `HybridCombat.NpcLocked` not needed, `HybridCombat.cs`/`HybridSync.cs` unchanged. |
| A6 | **Implemented, live check pending** | No Lua source on this machine. Mirrored templates use NPCInteractConfig `_iEXECAction` `[["53",…]]`; ActionConfig 53 `_iFunctionName` `NPCInteractDialogue`, 39 `CapraTeleport`, 9 `NPCDialogue`. Primary: Result 167 (silent, **inferred** that the client skips the actions on non-zero Result). Backstop: `HybridNpcGuard` (argument layout **inferred**, logged as `[Ro3Emu.HybridNpc]` in Player.log). If RO3's own dialogue still opens, read those log lines. |
| A7 | **Pending (user live test)** | Kafra save/teleport/storage, Healer, Tool Dealer in Prontera. Server side handles `cutin` (ignored, no RO1 art), `clear` (page cleared), `callshop` (npcId 0 lists), `openstorage` + `close`. |
| A8 | **Implemented, inferred** | Click-through: raycast Images on a top overlay canvas (assumes the world click checks the EventSystem). Hotkeys: hidden focused `TMP_InputField` (assumes the game skips hotkeys while a TMP input field is focused, like its chat box). Enter while not typing advances the dialog; Escape always sends the cancel. |

## Exact values for the 05-05 tests (Gemini)

- 32700 on a hybrid unit that talks → `NpcInteractionRsp.Result == 167` (`ErrorCodes.Silent`); unknown NPC → 801.
- 32700 on a hybrid floor item is unchanged (HybridInventory, Result 0).
- When a server answer sets `CloseAll`, the down stream is `DownCloseAll` followed by the state of each window still open (dialog, shop stage, storage).
- Client answers (unchanged from 05-03): menu cancel 255, shop cancel mode 255, storage close `UpStorageClose`.

## Checks

- `Ro3Emu.ClientHooks` Release against `obj/loc-managed`: 0 errors, no warning in the new files (older files keep their CA warnings).
- `Ro3Emu.Server` Release: 0 warnings. `dotnet format whitespace --folder --verify-no-changes`: clean.
- Tests `Category!=Slow`: 1992 passed, 1 failed, 1733 skipped. The failure was `PositionPersistenceTests.SustainedWalkingIsWrittenWithinTheWindowFromTheFirstChange` (timing, 1927 ms against a 400 ms window under load); it passes when run alone (6/6).
- `tools/release/client-stamp.ps1 -Check`: matches.
