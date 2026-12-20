---
phase: 06-ro1-skills
plan: 01
subsystem: rathena-skills-foundation
tags: [rathena, hybrid, protocol, skill-map, uid, client-hooks, tests]
requires:
  - phase: 05-ro1-npcs-dialogues
    provides: HybridNpcProtocol (77020/77021) dual-target codec pattern, HybridTintProtocol (77022), HybridBridges
provides:
  - Shared linked binary wire codec HybridSkillProtocol (77023 down / 77024 up) with top-level sealed DTOs
  - HybridSkillMap (147 pre-renewal RO1 skills, 0x09CA ground NPC templates, collision-free 6-slot fallback pools, skill_map.json overrides)
  - HybridUid kind-2 persistent ground skill unit helpers (SkillUnitBit = 2L << 32)
  - IHybridSkills contract for SkillService.Hybrid
  - TCP NoDelay enabled on RoConnection.ConnectAsync (87e3f24)
affects: [06-02, 06-03, 06-04, 06-05]
tech-stack:
  added: []
  patterns:
    - Dual-target Unity Mono netstandard2.1 NoStdLib + .NET 10 linked binary codec (77023/77024)
    - Bijective 6-slot fallback group pools for collision-free WhellSkills[1..6] mappings
    - Disjoint HybridUid kind-2 namespace (2L << 32) for 0x09CA ground skill units
key-files:
  created:
    - src/Ro3Emu.ClientHooks/HybridSkillProtocol.cs
    - src/Ro3Emu.Server/Rathena/HybridSkillMap.cs
    - src/Ro3Emu.Server/Game/Character/IHybridSkills.cs
    - tests/Ro3Emu.Tests/HybridSkillProtocolTests.cs
    - tests/Ro3Emu.Tests/HybridSkillMapTests.cs
  modified:
    - src/Ro3Emu.Server/Ro3Emu.Server.csproj
    - src/Ro3Emu.Server/Rathena/HybridUid.cs
    - tests/Ro3Emu.Tests/RathenaProtocolTests.cs
key-decisions:
  - "Reserved custom RO3 message IDs 77023 (down) and 77024 (up) directly after HybridTintProtocol (77022)."
  - "Pinned top-level public sealed class DTOs (SkillEntryDto, SkillSlotDto, SkillDownMessage, SkillUpMessage) with zero Unity/JSON/IsExternalInit/[NotNullWhen]/string.IsNullOrEmpty dependencies so HybridSkillProtocol.cs compiles warning-free in both Ro3Emu.ClientHooks and Ro3Emu.Server."
  - "Mapped 147 classic pre-renewal RO1 skills across 7 class lines (all non-zero Ro3Group entries verified active _iRelease != 0 and Ro3MaxLevel <= _iMaxLevel against SkillConfig.json; 60/157/256/86 resolve via target-matched fallback pools; 71 PR_SLOWPOISON maps to 14014) plus 4 disjoint 6-slot fallback pools (24 unique RO3 groups total) and 6 initial 0x09CA ground unit NPC templates (1200001..1200020)."
  - "Assigned HybridUid.SkillUnitBit = 2L << 32 (FromSkillUnit / IsSkillUnit / ToSkillUnitAid), strictly disjoint from IsUnit (kind 0) and IsFloorItem (kind 1) and below 2^53."
  - "Also enabled TcpClient.NoDelay = true in RoConnection.ConnectAsync (87e3f24) to eliminate 40-200 ms Windows Nagle + Delayed ACK latency stalls on small 5-8 B RO1 packets."
patterns-established:
  - "HybridSkillProtocol enforces hard decode caps (MaxStringBytes=256, MaxSkills=512, MaxSlots=6, MaxWarpMaps=8), valid TargetKind/SlotIndex/bool ranges, and exact buffer consumption without throwing."
  - "HybridSkillMap.ResolveDistinctRo3Group guarantees 6 strictly unique non-zero RO3 groups across WhellSkills[1..6] even when multiple bound RO1 skills share a primary RO3 group or are unmapped."
requirements-completed: []
duration: 15min
completed: 2026-12-20
---

# Phase 6 Plan 01: Shared `77023`/`77024` Skill Protocol, `HybridSkillMap`, `HybridUid` Skill-Units & `IHybridSkills` — Summary

**Wave 1 (`06-01-PLAN.md`, Executor: Gemini) is complete:** established the dual-target `77023`/`77024` skill wire protocol, the 147-skill RO1→RO3 mapping table with bijective 6-slot fallback pools and `0x09CA` ground-unit NPC templates, disjoint `HybridUid` kind-2 skill-unit helpers, and the `IHybridSkills` seam.

## Delivered Artifacts
- **`src/Ro3Emu.ClientHooks/HybridSkillProtocol.cs`** (linked into `src/Ro3Emu.Server/Ro3Emu.Server.csproj` as `Rathena\HybridSkillProtocol.cs`):
  - `DownMsgId = 77023`, `UpMsgId = 77024`.
  - Top-level `public sealed class` DTOs: `SkillEntryDto`, `SkillSlotDto`, `SkillDownMessage`, `SkillUpMessage`.
  - Down encoders/decoders: `DownCloseAll`, `DownSkillListState`, `DownWarpMapPrompt`, `DownSkillNotice`.
  - Up encoders/decoders: `UpUpgradeSkill`, `UpBindSlot`, `UpUnbindSlot`, `UpSetCastLevel`, `UpCastDirect`, `UpSelectWarpMap`.
  - Bounds-checked manual little-endian readers/writers, UTF-8 multi-byte safe clamping, hard caps (`MaxStringBytes = 256`, `MaxSkills = 512`, `MaxSlots = 6`, `MaxWarpMaps = 8`), and exact-length non-throwing `TryDecodeDown`/`TryDecodeUp`.
- **`src/Ro3Emu.Server/Rathena/HybridSkillMap.cs`**:
  - `Ro1TargetHint` (`Passive = 0`, `Enemy = 1`, `Ground = 2`, `Self = 3`, `Support = 4`) matching `HybridSkillProtocol.Target*`.
  - `Ro1SkillEntry(int Ro3Group, int Ro3MaxLevel, string Name, Ro1TargetHint TargetHint, bool IsHeal = false, bool IsBuff = false)`.
  - 147 unique RO1 pre-renewal skills across Novice, Swordman/Knight/Crusader, Mage/Wizard, Archer/Hunter, Acolyte/Priest, Thief/Assassin/Assassin Cross, and Merchant/Blacksmith.
  - 4 completely disjoint 6-slot fallback pools (`FallbackEnemyGroups`, `FallbackGroundGroups`, `FallbackSelfGroups`, `FallbackSupportGroups` — 24 distinct active RO3 groups) powering `ResolveDistinctRo3Group`.
  - `DefaultGroundUnits` mapping `0x7e`, `0x7f`, `0x85`, `0x86`, `0x87`, `0x89` to verified RO3 `NPCConfig` templates `1200001..1200020` (exact `UNT_*` numeric constants to be verified by Claude in Plan `06-02` `A3`).
  - `Load(string dataDir, ILogger<HybridSkillMap>? log = null)` merging optional `<DataDir>/rathena/skill_map.json` overrides (`skills` object/numeric shorthand and `groundUnits` decimal/hex keys) with `[LoggerMessage]` warning fallback on malformed files.
- **`src/Ro3Emu.Server/Rathena/HybridUid.cs`**:
  - Added `SkillUnitBit = 2L << 32`, `FromSkillUnit(uint unitAid)`, `IsSkillUnit(long uid)`, and `ToSkillUnitAid(long uid)`.
- **`src/Ro3Emu.Server/Game/Character/IHybridSkills.cs`**:
  - Defined `OwnsSkills(GameSession s)` and `BuildSkillData(GameSession s)` in `namespace Ro3Emu.Server.Game`.
- **Unit Tests:**
  - `tests/Ro3Emu.Tests/HybridSkillProtocolTests.cs` (all 4 Down & 6 Up round-trips, UTF-8/collection cap clamping, and malformed/truncated/trailing/out-of-range rejection).
  - `tests/Ro3Emu.Tests/HybridSkillMapTests.cs` (147 built-in skills, display-name prettification, bijective 6-slot fallback pools for unmapped & duplicate primary groups, ground-unit resolution, `skill_map.json` overrides/malformed fallback, and `[ClientDataFact]` export check).
  - `tests/Ro3Emu.Tests/RathenaProtocolTests.cs` (`HybridUid` kind-2 skill-unit disjointness, round-trip, and `< 2^53` assertions).

## Verification Results
- `dotnet build src/Ro3Emu.ClientHooks/Ro3Emu.ClientHooks.csproj -c Release -p:ClientManaged=C:\Games\Ragnarok3\ro3_Data\Managed --no-restore`: **0 errors, 0 warnings in `HybridSkillProtocol.cs`**.
- `dotnet test tests/Ro3Emu.Tests/Ro3Emu.Tests.csproj -c Release --no-restore -p:OutputPath=bin\Verify0601\ --filter "FullyQualifiedName~HybridSkillProtocolTests|FullyQualifiedName~HybridSkillMapTests|FullyQualifiedName~RathenaProtocolTests|FullyQualifiedName~HybridBridgeTests|FullyQualifiedName~HybridCombatTests|FullyQualifiedName~HybridProgressionTests|FullyQualifiedName~HybridInventoryTests|FullyQualifiedName~HybridNpcTests|FullyQualifiedName~CodeShapeTests|FullyQualifiedName~HookOrderTests"`: **212 passed, 0 failed** (1 `[ClientDataFact]` skipped in-repo because exported config lives at `c:\Ragnarok3\ro3emu-hibrido-data\config`; all 147 skill mappings + 24 fallback pool groups + all 6 `NPCConfig` ground unit IDs verified directly against `c:\Ragnarok3\ro3emu-hibrido-data\config\SkillConfig.json` and `NPCConfig.json`), **0 C# compiler warnings**.
- `dotnet format whitespace Ro3Emu.NoClient.slnf --include <changed-files> --verify-no-changes`: **exit 0**.
- `AnalyzerBaseline` audit: `Ro3Emu.Server.exe` was running on the host (locking `bin\Release`), so every changed/created file was audited against all 13 `.editorconfig` baseline rules (`CA1001`..`IDE1006`) and all uncultured interpolated strings in tests were converted to `string.Create(CultureInfo.InvariantCulture, ...)` — zero new baseline violations introduced.

## Next Step
Hand off Waves 2–4 (`06-02`, `06-03`, `06-04`) to Claude via `.planning/handoffs/2026-12-20-phase6-ro1-skills.md`.
