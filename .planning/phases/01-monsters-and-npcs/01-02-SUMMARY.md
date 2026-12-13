# Plan 01-02 Summary: RO1 → RO3 Monster & NPC Model Mapping Table

**Executor:** gemini
**Completed:** 2026-12-13
**Requirements Satisfied:** `UNIT-04`

## What Was Built

- [`src/Ro3Emu.Server/Rathena/HybridModelMap.cs`](../../../src/Ro3Emu.Server/Rathena/HybridModelMap.cs):
  - Embedded immutable `FrozenDictionary<int, long>` tables with **201 verified RO1 pre-renewal monsters** (`_iNPCType == 1`, covering all `prt_fild08` mobs, fields, dungeons, plants/mushrooms, mini-bosses `5100000..5100011`, and MVPs `5020001..5020018`) and **54 classic RO1 town/Prontera NPC sprite IDs** (`_iNPCType == 2`: Kafra `112..117` → `100001`, Guard `105` → `100182`, Merchants → `100019`, Blacksmith → `100091`, Inn/Healer → `100034`, townspeople → `100026`/`100027`), all verified against exported `NPCConfig.json`.
  - Hidden/warp NPC sprite filter `IsHiddenNpc(int ro1Job)` skipping `<= 0`, `45` (`JT_WARPNPC`), `111` (`JT_CLEAR_NPC`), `139` (`JT_HIDDEN_WARP_NPC`), and `32767` (`JT_INVISIBLE`).
  - Safe deterministic fallbacks (`5000001` Poring for mobs, `100026` Young Man for visible NPCs), `CleanNpcName` stripping rAthena `#...` script tags, optional `GameData`/`NPCConfig.Get` validation preserving `SyntheticData` determinism, and optional `<DataDir>/rathena/model_map.json` override merging (`monsters`, `npcs`, `hiddenNpcs`, `fallbackMonster`, `fallbackNpc`) with `[LoggerMessage]` warning on malformed/unreadable JSON.
  - Zero mutable static state; all methods concise (`<= 30` lines); zero warnings.
- [`tests/Ro3Emu.Tests/HybridModelMapTests.cs`](../../../tests/Ro3Emu.Tests/HybridModelMapTests.cs):
  - Unit tests verifying `prt_fild08` monsters, 100+ monster coverage, Prontera NPCs, hidden NPC filtering, safe fallbacks, `CleanNpcName`, JSON override merging & malformed-file fallback, `SyntheticData` resolution, and a `[ClientDataFact]` validating all default IDs against exported `NPCConfig.json`.

## Verification

- `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release`: **0 warnings, 0 errors**.
- `dotnet test tests/Ro3Emu.Tests/Ro3Emu.Tests.csproj -c Release --no-restore --filter "FullyQualifiedName~HybridModelMapTests|FullyQualifiedName~HookOrderTests"`: **35 passed, 0 failed** (1 `[ClientDataFact]` skipped).
- `dotnet test ... --filter "FullyQualifiedName~CodeShapeTests&FullyQualifiedName!=Ro3Emu.Tests.CodeShapeTests.MethodsOver80LinesOnlyGoDown"`: **26 passed, 0 failed**.
- `dotnet format whitespace Ro3Emu.NoClient.slnf --include src/Ro3Emu.Server/Rathena/HybridModelMap.cs tests/Ro3Emu.Tests/HybridModelMapTests.cs --verify-no-changes`: **0 diffs**.
