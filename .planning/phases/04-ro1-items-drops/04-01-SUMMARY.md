---
phase: 04-ro1-items-drops
plan: 01
executor: gemini
status: complete
requirements: [ITEM-01, ITEM-02, ITEM-03]
---

# 04-01 Summary — Extensible RO1→RO3 item mapping table (`HybridItemMap`)

## What was built
- `src/Ro3Emu.Server/Rathena/HybridItemMap.cs`:
  - Frozen built-in mapping of 90+ classic RO1 pre-renewal item IDs (potions, healing foods, wings, ASPD potions, `prt_fild08` & early-game drops/ores, ammo, early cards, and beginner weapons/armor) to verified RO3 `ItemConfig._iID` entries.
  - Every mapped RO1 usable/healing item and `DefaultFallbackConsumableId` (`1000000`) resolves to an RO3 `_iType=2, _iIsUse=1, _iLevelNeed <= 1` consumable (avoiding RO3 Red Potion `1001102` which requires Lv.40).
  - Per-type safe fallbacks (`1000000` consumable, `1251015` etc/Jellopy, `1420300` Poring Card, `2010121` Novice Dagger, `2550120` Cotton Shirt) and configurable `DropNpcTemplateId` (`400024L`, `model_npc_uibox0013d.prefab`).
  - `IsUsableRo1Type(byte)` helper and `Load(dataDir, log)` merging optional `<DataDir>/rathena/item_map.json` overrides with safe fallback on missing/malformed JSON.
- `src/Ro3Emu.Server/Composition/CoreComposition.cs`:
  - Registered `HybridItemMap` singleton alongside `HybridModelMap`.
- `tests/Ro3Emu.Tests/HybridItemMapTests.cs`:
  - Unit tests covering known potions/drops/cards/gear, per-type fallbacks, `IsUsableRo1Type`, JSON override merging, invalid/missing file recovery, `GameData` fallback when a mapped ID is absent, plus `[ClientDataFact]` invariant validation against exported `ItemConfig.json` and `NPCConfig.json`.

## Verification
- Release build (isolated `-p:OutDir`): **0 warnings, 0 errors**.
- Targeted suite (`HybridItemMapTests | HybridModelMapTests | CodeShapeTests | HookOrderTests`): **93 passed, 0 failed, 2 skipped (`[ClientDataFact]`)** in 14 s.
- `dotnet format whitespace --folder --verify-no-changes`: **clean (exit code 0)**.
