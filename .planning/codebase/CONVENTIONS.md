# Coding Conventions

**Analysis Date:** 2026-12-13

## Naming Patterns

**Files:**
- Use `PascalCase.cs` matching the primary type name (e.g., `src/Ro3Emu.Server/Rathena/RathenaLink.cs`, `src/Ro3Emu.Server/Game/Core/ErrorCodes.cs`).
- Split large partial classes with dot-separated feature suffixes: `AccountStore.Bans.cs`, `AccountStore.Bots.cs`, `CharacterStatsService.Memo.cs`, `AuctionTests.Dungeon.cs`.
- Place every file under `src/Ro3Emu.Server/Game/` inside a domain subfolder (`Core/`, `Character/`, `Combat/`, etc.). Loose `.cs` files directly under `src/Ro3Emu.Server/Game/` fail `CodeShapeTests.NoLooseSourceFilesInGameRoot` in `tests/Ro3Emu.Tests/CodeShapeTests.cs`.

**Functions & Methods:**
- Use `PascalCase` for all methods and local functions.
- Suffix asynchronous methods with `Async` (e.g., `CheckLoginAsync`, `EnterAsync`, `ApplyWarpAsync`, `SendGameAsync`).
- Use `PascalCase` for `LoggerMessage` source-generated log methods prefixed with `Log` (e.g., `LogStandingEconomyIssue`, `LogStartupCheckSkipped`).

**Variables & Fields (compiler-enforced via `.editorconfig`):**
- Use `_camelCase` for all `private` instance fields (`dotnet_naming_rule.private_fields_are_underscore_camel_case = warning`).
- Use `PascalCase` for all `const` and `static readonly` fields regardless of accessibility (`constant_fields_are_pascal_case`, `static_readonly_fields_are_pascal_case = warning`).
- Use `camelCase` for local variables and parameters.
- Do not qualify fields, properties, methods, or events with `this.` (`dotnet_style_qualification_for_* = false`).
- **Receipt field stability (CRITICAL):** Never rename or move instance fields or public properties on `DbPlan` subclasses or value types reachable from them (`src/Ro3Emu.Server/Accounts/Persistence/`). `EventPlanFingerprint` and `EconomyChildIntent` persist those exact names into SQLite receipts; renaming breaks replay/recovery and fails `ReceiptFieldNamesTests` (`tests/Ro3Emu.Tests/ReceiptFieldNamesTests.cs` against `tests/Ro3Emu.Tests/Snapshots/receipt-field-names.txt`).

**Types & Constants:**
- Use `PascalCase` for classes, records, structs, interfaces (`I`-prefixed, e.g., `IStartupInitializer`, `IRoleLifecycle`), and enums.
- Mark concrete classes and records `sealed` by default (e.g., `public sealed class HybridSync`, `public sealed record RathenaChar`).
- Never scatter raw numeric literals for protocol IDs, error codes, stat IDs, or feature IDs:
  - Shared message IDs go in `MsgId` (`src/Ro3Emu.Server/Game/Core/MsgId.cs`); single-service message IDs are `public const uint` on the owning service (e.g., `GatheringService.Interaction`, `TavernService.ExitMsg`).
  - Result/refusal codes go in `ErrorCodes` (`src/Ro3Emu.Server/Game/Core/ErrorCodes.cs`) with the client's text in a comment.
  - Function, activity, and condition IDs are named `const` values on their owning service (e.g., `AdventureGroupService.Function`).

## Code Style

**Formatting:**
- Enforced by `.editorconfig` and checked in CI via `dotnet format whitespace --folder --verify-no-changes` (`.github/workflows/ci.yml`).
- Pin SDK band `11.0.100` (`global.json`, `rollForward: latestPatch`) — other SDK bands format some statements and count analyzer rules differently.
- Key `.editorconfig` layout rules:
  - UTF-8, 4-space indentation for `*.cs`, 2-space indentation for `*.{json,csproj,props,targets,slnx,xml,yml,yaml,js,mjs,cjs,html,css}`, final newline, trim trailing whitespace (except `*.md`).
  - Soft max line length: `120` chars in `.editorconfig`; hard ratchet ceiling: `200` chars (`LinesOver200Chars = 0` in `tests/Ro3Emu.Tests/CodeShapeTests.cs`).
  - Allman braces (`csharp_new_line_before_open_brace = all`), while preserving single-line blocks and statements (`csharp_preserve_single_line_blocks = true`, `csharp_preserve_single_line_statements = true`) and keeping compact object initializers (`csharp_new_line_before_members_in_object_initializers = false`).
  - File-scoped namespaces (`namespace Ro3Emu.Server.Rathena;`) are required everywhere except `src/Ro3Emu.ClientHooks` and `src/Ro3Emu.Loc`, which keep block-scoped namespaces.
  - Prefer collection expressions `[]` (`IDE0028`, `IDE0300`–`IDE0305` = warning).
  - Prefer primary constructors when a constructor only stores its parameters (`IDE0290` = warning).
- JavaScript files under `src/Ro3Emu.Panel/www` and `src/Ro3Emu.Launcher/ui` are syntax-checked in CI with `node --check`.

**Compiler, Analyzer & Dependency Gates (`Directory.Build.props`, `Directory.Packages.props`):**
- Shared across every project via `Directory.Build.props`:
  - `<Nullable>enable</Nullable>` (overridden to `disable` only in Unity-targeted `src/Ro3Emu.ClientHooks/Ro3Emu.ClientHooks.csproj` and `src/Ro3Emu.Loc/Ro3Emu.Loc.csproj`).
  - `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` — **every compiler and analyzer warning fails the build**. Fix the root cause; never add `#pragma warning disable`, `NoWarn`, or `!` just to silence the compiler.
  - `<AnalysisLevel>10.0-recommended</AnalysisLevel>` and `<EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>`.
  - `<NuGetAuditMode>all</NuGetAuditMode>` — vulnerable direct or transitive NuGet packages (`NU1901`–`NU1904`) fail the build.
- Central Package Management (`Directory.Packages.props`): `<ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>`. Put all `<PackageVersion>` entries in `Directory.Packages.props`; `<PackageReference>` items in `.csproj` files must **never** include a `Version` attribute.
- Local-client-only project exceptions:
  - `src/Ro3Emu.ClientHooks/Ro3Emu.ClientHooks.csproj` keeps `CA1806;CA1825;CA2211;CA2263` in `WarningsNotAsErrors`, disables `CA1708`/`CA1725` in `.editorconfig` (obfuscated Unity inheritance), and downgrades `IDE0028`/`IDE0290`/`IDE0300`–`IDE0305`/`IDE1006` to `suggestion`.
  - `src/Ro3Emu.Loc/Ro3Emu.Loc.csproj` keeps `CA1846;CA2249` in `WarningsNotAsErrors`.
  - Changes to `Ro3Emu.ClientHooks` or `Ro3Emu.Loc` must also refresh `prebuilt/client` via `pwsh tools/release/pack.ps1 -UpdatePrebuiltClientDlls` on a machine with the client (`ci.yml` enforces `./tools/release/client-stamp.ps1 -Check`).

**Analyzer Baseline Ratchet (`.editorconfig` + `tools/AnalyzerBaseline/Program.cs`):**
- Legacy violations of 13 rules (`CA1001`: 22, `CA1051`: 29, `CA1305`: 390, `CA1707`: 64, `CA1711`: 5, `CA1716`: 3, `CA1720`: 4, `CA1822`: 163, `CA1848`: 370, `CA1859`: 55, `CA1861`: 98, `CA1873`: 142, `IDE1006`: 28) are pinned in `.editorconfig` as `suggestion` with `# <count>: <description>` comments.
- CI runs `dotnet run --project tools/AnalyzerBaseline -c Release`, which temporarily upgrades those rules to warnings, rebuilds every client-independent project, and **fails if any count increases OR decreases without updating `.editorconfig`**, or if `.editorconfig` became looser than `HEAD^1`.
- Never introduce new violations of these rules. When your change fixes existing violations, lower the count in `.editorconfig` (and delete both lines once a rule reaches zero, except `IDE1006` which stays for receipt-pinned `DbPlan` field names).

**Code Shape Ratchets (`tests/Ro3Emu.Tests/CodeShapeTests.cs` & `tests/Ro3Emu.Tests/ConfigViewTests.cs`):**
Roslyn-based downward-only ratchets run on every `dotnet test`. Raising any ceiling fails the build; lowering a count requires lowering the constant to match:

| Ratchet | Ceiling | Scope / Rule |
|---|---|---|
| `MethodsOver80Lines` | `65` | Methods/ctors > 80 lines in `src/Ro3Emu.Server` (target < ~40 lines) |
| `MethodsOver10ParamsInGame` | `7` | Non-`[LoggerMessage]` methods > 10 params in `Game/` |
| `ClassesWith15OrMoreDependencies` | `25` | Classes with ≥ 15 ctor params in `src/Ro3Emu.Server` |
| `ClassesOver20Dependencies` | `0` | Hard cap: no class > 20 ctor params |
| `ClassesOver2500LinesInGame` | `0` | Hard cap: no `Game/` class > 2500 lines (summed across partials) |
| `RoleNullForgiving` | `954` | `Role!` null-forgiving accesses in `src/Ro3Emu.Server` |
| `LinesOver200Chars` | `0` | Hard cap: no line > 200 chars (excluding `Data/Config/Tables/`) |
| `ExposedHookLists` | `0` | No `public`/`internal` `List<Func/Action>` in `Game/` (use `IHookOrderSource`) |
| `NumericIsOpenCalls` | `0` | No numeric literals in `IsOpen(session, <num>)` in `Game/` |
| `NumericStatIndexers` | `0` | No numeric literals in `stats[<num>]` / `CombatStats[<num>]` in `Game/` |
| `NumericRouteMaps` | `0` | No numeric literals in `routes.Map(<num>, ...)` |
| `NumericSendGameCalls` | `0` | No numeric literals in `SendGameAsync(<num>, ...)` |
| `PragmaCs1998InServer` | `0` | No `#pragma warning disable CS1998` in `src/Ro3Emu.Server` |
| `LinearRoleScansInServer` | `0` | No `.All().FirstOrDefault(s => s.Role?.Id == ...)` linear scans |
| `SystemClockCallsInGame` | `0` | No `DateTime.UtcNow`/`Now`/`Today`, `DateTimeOffset.UtcNow`/`Now`, or `Environment.TickCount`/`TickCount64` in `Game/` (inject `TimeProvider`) |
| `AdHocResetOffsetsInGame` | `0` | No `.AddHours(-5)` outside `Game/Core/GameCalendar.cs` |
| `FieldNamesOutsideViews` (`ConfigViewTests`) | `2211` | Raw client field strings (`"_iFoo"`, `"_kBar"`) outside `Data/Config/` |
| `KeyValueTableReadsOutsideViews` (`ConfigViewTests`) | `0` | Direct `.Table("PublicParamConfig")` etc. outside `Data/Config/` |
| `PrivateRepoRootHelpersInTests` | `0` | Use `ClientData.RepoRoot` instead of private `RepoRoot()` |
| `ServerHostCreateOutsideTestServer` | `193` | Prefer `TestServer` / `SyntheticHost` over raw `ServerHost.Create` |
| `ClearAllPoolsInTests` | `61` | Avoid `SqliteConnection.ClearAllPools()` in tests |
| `TaskDelayCallsInTests` | `529` | Wait on hooks/state/clock (`UntilAsync`, `AdvanceAsync`), not `Task.Delay` |

Additional structural invariants enforced by `CodeShapeTests`:
- `src/Ro3Emu.Server/ServerHost.cs` ≤ 150 lines (register new services in `Composition/`).
- `GameSession` ≤ 60 public instance properties (put feature state in `SessionSlot<T>` or domain state bags).
- `GmCommands` must not inject `IServiceProvider`.
- `DungeonService.Attempt` must not hold feature-specific mode run fields.
- Layer dependency ceilings into `Ro3Emu.Server.Game`: `Data` = `0`, `Net` = `0`, `Maps` ≤ `6`, `Accounts` ≤ `6`, `Economy` ≤ `4`.
- `RoleSystems` ≤ 5 constructor dependencies (`RoleLifecycleOrderTests`).

## Import Organization

**Order:**
1. `System.*` namespaces (most common system namespaces are also enabled via `<ImplicitUsings>enable</ImplicitUsings>`).
2. Third-party and Microsoft packages (`Google.Protobuf`, `MessagePack`, `Microsoft.AspNetCore.*`, `Microsoft.Data.Sqlite`, `Microsoft.Extensions.*`).
3. Project namespaces (`Romsg`, `Ro3Emu.Bot`, `Ro3Emu.Server.*`).

**Path Aliases:**
- Not applicable (C# namespaces). Generated protobuf types live under `Romsg`.

## State, Concurrency & Configuration Rules

- **GameLoop ownership:** All game state mutations happen strictly on `GameLoop`. Persist first (`DbWriter` / `DbPlan`), then mutate in-memory state from the commit callback (`AGENTS.md`).
- **Background thread marshaling:** External reader threads (such as `RathenaPlayer` packet loops) never mutate `GameSession` directly; marshal onto the loop via `loop.PostOwned(session, () => ..., "label")` (see `src/Ro3Emu.Server/Rathena/HybridSync.cs`).
- **No mutable `static` state:** Mutable state belongs to host-scoped services (`AccountStore`, `RathenaLink`, `SessionRegistry`), never `static` fields, because tests run multiple hosts in one process. Only process-wide diagnostics are exempt (`MessageCoverage`, `SqliteMetrics` native callbacks, GC listener).
- **Typed Config Views:** Read client tables exclusively through source-generated views under `src/Ro3Emu.Server/Data/Config/Tables/` (`docs/guide/config-tables.md`):
  ```csharp
  [ConfigTable("SkillConfig")]
  public readonly partial record struct SkillConfig(JsonElement Row)
  {
      [ConfigField("_iCD")] public partial long Cd { get; }
      [ConfigField("_kBuff1", Optional = true)] public partial long[][] Buff1 { get; }
  }
  // Usage:
  if (SkillConfig.Get(_data, id) is { } skill && skill.Cd > 0) ...
  ```
  Read key/value tables via `[ConfigConstants]` views (`PublicParams.Of(_data)`, `GuildSettings.Of(_data)`) and maps via `WorldData`. Never copy config values into code.

## Hybrid vs 1:1 Source-of-Truth Rules

This repository is a hybrid fork (**RO1 pre-renewal gameplay via rAthena + RO3 3D visuals via Unity client**; `docs/hybrid/BRIEF.md`):

- **Original RO3Emu code (outside hybrid bridge):** Follow the **1:1 rule** (`AGENTS.md`, `CONTRIBUTING.md`). Every behavior must come from the RO3 client (Lua scripts, protobuf messages, or config tables) and cite the client file and symbol, message ID, or config field. Behavior the client cannot establish must be explicitly marked `(inferred)`. Never present a guess as original behavior.
- **Hybrid code (`src/Ro3Emu.Server/Rathena/` and the hooks it calls in `Http/SdkEndpoints.cs`, `Game/Core/RoleSessionService.cs`, `Game/Core/SceneService.cs`, `Game/Core/SessionRegistry.cs`, `Game/Character/FunctionService.cs`):** **rAthena is the source of truth.** Cite the RO1 packet ID and fields (PACKETVER `20200401`, e.g., `0x0AC4`, `0x0065`, `0x035F`, `0x0360`, `0x0091`, `0x09FE`/`0x09FF`/`0x09FD`, `0x0437`) instead of RO3 client files.
- **Hybrid gameplay constraints (`docs/hybrid/BRIEF.md`):**
  - Attributes cap at 99 (RO1 rule).
  - Do not modify the original RO3Emu installation (`C:\Ragnarok3\RO3Emu-win-x64`) or the game install beyond what `ClientTools play` does.
  - Never stop user-owned processes (hybrid server, game client, rAthena); only stop processes you launched.

## Error Handling

**Patterns:**
- Validate every client request against configuration and return a named `ErrorCodes` constant (`src/Ro3Emu.Server/Game/Core/ErrorCodes.cs`), never a raw integer.
- Catch specific expected exceptions using exception filters rather than bare `catch (Exception)` in production paths:
  ```csharp
  // src/Ro3Emu.Server/Rathena/RathenaLink.cs
  catch (Exception e) when (e is System.Net.Sockets.SocketException or IOException)
  {
      _log.LogWarning("rAthena login server {Host}:{Port} unreachable: {Error}", Host, LoginPort, e.Message);
      return null;
  }
  ```
- Pass `CultureInfo.InvariantCulture` to numeric parsing/formatting (`int.Parse(..., CultureInfo.InvariantCulture)`, `string.Create(CultureInfo.InvariantCulture, ...)`), avoiding new `CA1305` baseline violations.

## Logging

**Framework:** `Microsoft.Extensions.Logging.ILogger<T>` injected via constructor.

**Patterns:**
- **Preferred for new code:** Use source-generated `[LoggerMessage]` partial methods to avoid `CA1848` (370 baseline) and `CA1873` (142 baseline) violations:
  ```csharp
  // src/Ro3Emu.Server/Accounts/AccountStore.cs
  [LoggerMessage(Level = LogLevel.Error, Message = "Economy decoder cannot read the stored row {Key} ({Kind}): {Detail}.")]
  private static partial void LogStandingEconomyIssue(ILogger logger, string key, EconomyIssueKind kind, string detail);
  ```
- Structured message templates with named `{PascalCase}` placeholders; never string-interpolate log messages.
- In `src/Ro3Emu.Server/Rathena/`, existing code currently uses `_log.LogInformation`/`LogWarning` with structured templates, but new code must respect the `CA1848`/`CA1873` baseline ratchet (use `[LoggerMessage]`).

## Comments

**When to Comment:**
- Document **why** a rule exists and its **source of truth**: RO3 client file/symbol/config field (or `(inferred)`) in core code, or rAthena packet ID/fields in hybrid code.
- Match the surrounding file's comment style.

**XML Doc Comments:**
- Use `/// <summary>...</summary>` on classes, records, public/internal APIs, and test classes explaining the contract and evidence/invariants (see `src/Ro3Emu.Server/Rathena/HybridSync.cs`, `tests/Ro3Emu.Tests/CodeShapeTests.cs`).
- Use `// ---- section ----` dividers sparingly in long procedural flows (e.g., `RathenaPlayer.ConnectAsync`, `PureRulesSyntheticTests`).

## Function & Module Design

**Size & Parameters:**
- Keep methods under ~40 lines; split along logical steps. Methods over 80 lines fail `CodeShapeTests.MethodsOver80LinesOnlyGoDown`.
- Keep `Game/` method parameters ≤ 10 (`MethodsOver10ParamsInGame`) and class dependencies < 15 (hard cap 20).

**Module Design:**
- Register services in feature composition modules under `src/Ro3Emu.Server/Composition/`, keeping `ServerHost.cs` ≤ 150 lines.
- Use `IStartupInitializer` for cross-service startup wiring (e.g., `HybridSync : IStartupInitializer`) and `IRoleLifecycle` for role load/login/move/leave hooks (pinned by `RoleLifecycleOrderTests`).
- No barrel files (C# namespaces span folders).

## AI Work Split (Gemini vs Claude) & Git Workflow

**Gemini (Antigravity) vs Claude (Claude Code) (`AGENTS.md`, `GEMINI.md`, `docs/hybrid/DIVISAO-IA.md`):**
- **One AI at a time** — never let Gemini and Claude edit concurrently.
- **Gemini (default engine):** `/gsd-map-codebase`, `/gsd-onboard`, research, `/gsd-discuss-phase`, `/gsd-plan-phase`, plan verification, simple code following established patterns, data tables (e.g., RO1 monster → RO3 model), configs, Python scripts, tests, docs, `/gsd-verify-work`, code review.
- **Claude (specialist):**
  - Discovering new rAthena packet formats/IDs/fields or RO3 protobuf messages not yet documented in the repo.
  - Unity client hooks (`src/Ro3Emu.ClientHooks/`: obfuscated Lua, Unity UI).
  - Synchronization code in `src/Ro3Emu.Server/Rathena/` touching threads, `GameLoop`, or session state.
  - Debugging in-game visual/runtime issues.
  - Any task where Gemini failed **2 attempts** to build or pass tests.
- **Rule of thumb:** Discovering undocumented behavior → `claude`; applying a known pattern → `gemini`.
- **Plan tagging:** Every `PLAN.md` must include `**Executor:** gemini` or `**Executor:** claude` (plus a one-sentence reason) right below the title.
- **Handoff protocol (`.planning/handoffs/AAAA-MM-DD-<assunto>.md`):**
  - When Gemini hits a `claude` plan (or fails twice), it commits completed work, creates a handoff file with `Status: pendente`, phase/plan path, 2–3 sentence goal, completed work + last commit hash, failure logs/commands if any, involved files, and done criteria, then tells the user to invoke Claude Code on that handoff.
  - Claude picks up `Status: pendente` handoffs, commits its work, updates the file to `Status: feito` with commit hash and summary/learnings, updates GSD status, and hands back to Gemini.

**Git & Commit Rules (`AGENTS.md`, `CONTRIBUTING.md`, `docs/hybrid/DIVISAO-IA.md`):**
- **Commit messages:** Short imperative subject in English (e.g., `Add Gemini/Claude work split for GSD`, `Add hybrid project brief`), optional body explaining **why**. **NEVER add `Co-Authored-By` or any AI/tool attribution trailers.**
- **Commit cadence:** Commit at the end of each completed plan.
- **What goes into git:** Code, tests, system docs (`docs/systems/<system>.md`), client evidence (`docs/research/<area>-evidence.md`).
- **Never commit:** Working notes, per-issue/PR write-ups, investigation logs, PC client binaries, proprietary DLLs, exported `data/` or `re/`, credentials, or logs with personal data.
- **Pre-push / pre-commit checks (`AGENTS.md`):**
  ```powershell
  dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release
  dotnet test tests/Ro3Emu.Tests -c Release --filter "Category!=Slow"
  dotnet format whitespace --folder
  ```
  - If the live hybrid server (`C:\Ragnarok3\iniciar_servidor_hibrido.bat`) is running, exe copy locks the default output folder: build with `-o <other-folder>` or ask the user to close the server (never kill it yourself).

---

*Convention analysis: 2026-12-13*
