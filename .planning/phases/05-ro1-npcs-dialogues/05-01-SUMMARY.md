---
phase: 05-ro1-npcs-dialogues
plan: 01
subsystem: rathena
tags: [rathena, hybrid, npc-protocol, client-hooks, item-names, di-refactor]
requires:
  - phase: 04-ro1-items-drops
    provides: HybridItemMap, HybridInventory, HybridSync
provides:
  - Shared dual-target HybridNpcProtocol.cs (77020 down / 77021 up binary codec, top-level sealed class DTOs with long Zeny, Unity-safe ^RRGGBB color converter, 1-based colon-menu parser) linked into both Ro3Emu.ClientHooks and Ro3Emu.Server
  - HybridItemMap.ResolveName(int, GameData?) authentic RO1 display-name catalog + <DataDir>/rathena/item_names.json override loader
  - HybridBridges DI aggregator dropping HybridSync constructor dependencies from 14 to 11 (< 15 CodeShapeTests cap)
affects: [05-02, 05-03, 05-04, 05-05]
tech-stack:
  added: []
  patterns:
    - Dual-target linked codec (Ro3Emu.ClientHooks/HybridNpcProtocol.cs linked as Rathena\HybridNpcProtocol.cs) using explicit null/length guards instead of string.IsNullOrEmpty so Unity Mono NoStdLib mscorlib compiles with 0 CS8602 errors
    - HybridBridges DI facade isolating HybridSync from per-domain bridge parameter growth
key-files:
  created:
    - src/Ro3Emu.ClientHooks/HybridNpcProtocol.cs
    - src/Ro3Emu.Server/Rathena/HybridBridges.cs
    - tests/Ro3Emu.Tests/HybridNpcProtocolTests.cs
  modified:
    - src/Ro3Emu.Server/Ro3Emu.Server.csproj
    - src/Ro3Emu.Server/Rathena/HybridItemMap.cs
    - src/Ro3Emu.Server/Rathena/HybridSync.cs
    - src/Ro3Emu.Server/Composition/CoreComposition.cs
    - tests/Ro3Emu.Tests/HybridItemMapTests.cs
key-decisions:
  - "Used explicit `x == null || x.Length == 0` checks in HybridNpcProtocol.cs because Unity Mono's NoStdLib mscorlib lacks [NotNullWhen(false)] on string.IsNullOrEmpty."
  - "Pinned literal angle-bracket neutralization to \\u2039 ('‹') and \\u203A ('›') so Unity IMGUI/TMP never parses injected rich-text tags or displays raw HTML entities."
  - "Refactored HybridSync to consume HybridBridges (14 -> 11 constructor deps), leaving clean headroom for HybridNpc (05-03) and Phase 6 HybridSkills."
patterns-established:
  - "Shared client-server binary protocols live in Ro3Emu.ClientHooks with top-level public sealed class DTOs in block-scoped namespace Ro3Emu.ClientHooks and zero external/NoStdLib-unsafe features."
requirements-completed: []
completed: 2026-12-15
---

# Phase 5 Plan 01: Shared `77020`/`77021` NPC Protocol, RO1 Item Names & `HybridBridges` DI Refactor Summary

**Built and verified the dual-target `HybridNpcProtocol.cs` binary codec (`77020`/`77021`), RO1 display-name catalog (`HybridItemMap.ResolveName` + `item_names.json`), and `HybridBridges` DI refactor (`HybridSync` 14 → 11 deps) across both `Ro3Emu.ClientHooks` (`netstandard2.1` + `ClientManaged`) and `Ro3Emu.Server` (`.NET 10`).**

## Accomplishments

1. **Shared `77020`/`77021` NPC Wire Codec (`src/Ro3Emu.ClientHooks/HybridNpcProtocol.cs`):**
   - Linked into `src/Ro3Emu.Server/Ro3Emu.Server.csproj` as `Rathena\HybridNpcProtocol.cs` mirroring `VoiceClip.cs`.
   - Defined all top-level `public sealed class` DTOs (`NpcMenuOption`, `NpcShopBuyEntry`, `NpcShopSellEntry`, `NpcStorageEntry`, `NpcBagDepositEntry`, `NpcShopBuyOrder`, `NpcShopSellOrder`, `NpcDownMessage` with 64-bit `long Zeny`, `NpcUpMessage`), all 7 Down encoders, all 11 Up encoders, and bounds-checked non-throwing `TryDecodeDown`/`TryDecodeUp` decoders requiring exact buffer consumption.
   - Implemented `ConvertRo1ColorTags` (neutralizing `<`/`>` to `\u2039`/`\u203A`, expanding valid 6-hex `^RRGGBB` to `<color=#RRGGBB>`, resetting on `^000000`, and closing unclosed tags) and `ParseMenuOptions` (preserving exact 1-based RO1 choice indices across empty middle segments).
   - Caught and resolved Unity `NoStdLib` `mscorlib` `CS8602` on `string.IsNullOrEmpty` by using explicit `== null || .Length == 0` checks.
2. **RO1 Display-Name Catalog (`src/Ro3Emu.Server/Rathena/HybridItemMap.cs`):**
   - Added `DefaultNames` covering every mapped RO1 item plus classic Prontera Tool/Weapon/Armor/Accessory shop wares (deduplicated keys) and `item_names.json` override loading independent of `item_map.json`.
   - Added `ResolveName(int ro1ItemId, GameData? data = null)` returning authentic RO1 display names and falling back safely to `"Item #<id>"` for unmapped items.
3. **`HybridBridges` DI Refactor (`src/Ro3Emu.Server/Rathena/HybridBridges.cs`, `HybridSync.cs`, `CoreComposition.cs`):**
   - Grouped `HybridWorldMirror`, `HybridCombat`, `HybridProgression`, and `HybridInventory` into `HybridBridges`, reducing `HybridSync`'s constructor parameter count from **14 → 11** (`CodeShapeTests.ManyDependencies = 15`) with zero behavioral or hook-order changes.
4. **Unit Tests (`tests/Ro3Emu.Tests/HybridNpcProtocolTests.cs`, `HybridItemMapTests.cs`):**
   - Verified all 7 Down and 11 Up frames (including 64-bit `Zeny > int.MaxValue`), truncation/trailing/oversized rejection, color conversion, colon-menu parsing, `ResolveName`, and `item_names.json` override/malformed fallbacks.

## Verification Results

- **`Ro3Emu.ClientHooks` (`Release`, `-p:ClientManaged=C:\Games\Ragnarok3\ro3_Data\Managed`):** 0 errors, 0 warnings in `HybridNpcProtocol.cs`.
- **`Ro3Emu.Server` + `Ro3Emu.Tests` (`Release`, isolated `-p:OutputPath=bin\Verify0501\` while user `Ro3Emu.Server.exe` remained running):** 0 warnings, 0 errors.
- **Targeted tests (`HybridNpcProtocolTests`, `HybridItemMapTests`, `HybridBridgeTests`, `HybridCombatTests`, `HybridProgressionTests`, `HybridInventoryTests`, `CodeShapeTests`, `HookOrderTests`):** 98 passed, 0 failed (1 `ClientDataFact` skipped); final re-run after `CA1861` cleanup: 81 passed, 0 failed.
- **`dotnet format whitespace --verify-no-changes` (all 7 modified C# files):** exit 0.
- **AnalyzerBaseline rules (`CA1001`..`IDE1006`):** audited all 7 files and eliminated inline constant array arguments (`CA1861`) in `HybridNpcProtocolTests.cs`; full `tools/AnalyzerBaseline` run deferred until `Ro3Emu.Server.exe` is not holding `bin/Release`.
