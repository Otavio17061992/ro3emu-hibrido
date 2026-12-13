# Testing Patterns

**Analysis Date:** 2026-12-13

## Test Framework

**Runner:**
- xUnit `2.9.3` (`xunit`, `xunit.runner.visualstudio` `4.0.1`, `Microsoft.NET.Test.Sdk` `18.12.0` — versions pinned in `Directory.Packages.props`).
- Config: `tests/Ro3Emu.Tests/xunit.runner.json` (`parallelizeTestCollections: true`, `maxParallelThreads: 0`, `diagnosticMessages: false`).
- Target runtime: `.NET 10` (`net10.0`), built with the `.NET 11` SDK (`11.0.100` pinned in `global.json`).

**Assertion Library:**
- Built-in xUnit `Assert.*` (`<Using Include="Xunit" />` globally enabled in every test `.csproj`). No FluentAssertions or external assertion library is used.

**Run Commands:**
```powershell
# Standard fast server suite (pre-push check from AGENTS.md)
dotnet test tests/Ro3Emu.Tests -c Release --filter "Category!=Slow"

# Exact CI simulation (forces ClientData.Available = false even if local data/ exists)
$env:RO3EMU_NO_CLIENT_DATA = "1"
dotnet test tests/Ro3Emu.Tests -c Release --filter "Category!=Slow&Category!=Flaky" --logger "trx;LogFileName=server.trx" --results-directory TestResults/server
dotnet test tests/Ro3Emu.Patcher.Tests -c Release --logger "trx;LogFileName=patcher.trx" --results-directory TestResults/patcher
dotnet test tests/Ro3Emu.Setup.Tests -c Release --filter "Category!=Slow" --logger "trx;LogFileName=setup.trx" --results-directory TestResults/setup
pwsh tools/test-summary.ps1 -Results TestResults -Floor tests/test-floor.txt

# Run a single test class or method
dotnet test tests/Ro3Emu.Tests -c Release --filter "FullyQualifiedName~CodeShapeTests"

# Run with XPlat Code Coverage (Cobertura via coverlet.collector)
dotnet test tests/Ro3Emu.Tests -c Release --filter "Category!=Slow&Category!=Flaky" --collect "XPlat Code Coverage" --results-directory TestResults/server

# Analyzer baseline check (builds all non-client projects against .editorconfig counts)
dotnet run --project tools/AnalyzerBaseline -c Release
```

## Test File Organization

**Location:**
- Separate test projects under `tests/` (not co-located with `src/`):
  - `tests/Ro3Emu.Tests/` — 567 `.cs` files covering `Ro3Emu.Server`, `Ro3Emu.Bot`, `Ro3Emu.LoadTest`, `tools/EconomyProbe`, plus linked non-Unity client files (`VoiceLinkState.cs`, `VoiceOffHint.cs`, `ClientScenes.cs`, `Vfs.cs`).
  - `tests/Ro3Emu.Patcher.Tests/` — 3 test files covering `Ro3Emu.Patcher`, linked `GitHubReleases.cs`, and `SigningKeyLoader.cs`.
  - `tests/Ro3Emu.Setup.Tests/` — 15 test files covering `Ro3Emu.Setup.Core`, `Ro3Emu.ClientPatching`, `Ro3Emu.DataExport`, and linked `LauncherConfig.cs`.

**Naming:**
- Test files: `<Feature>Tests.cs` (e.g., `MailTests.cs`, `CodeShapeTests.cs`, `ReceiptFieldNamesTests.cs`).
- Multi-file test suites use `partial` or domain-suffixed files: `AuctionTests.cs`, `AuctionTests.Dungeon.cs`, `AuctionTests.Guild.cs`, `AuctionTests.Restart.cs`, `CardRulesTests.Effects.cs`.
- Test methods: descriptive `PascalCase` sentences without underscores (avoids `CA1707`, e.g., `ANewRoleEntersTheFixturesTownWithItsStarterKit`, `MethodsOver80LinesOnlyGoDown`, `NamesWrittenIntoReceiptsAreUnchanged`).

**Structure:**
```text
tests/
├── test-floor.txt                  # Monotonic minimum executed test counts (server 1237, patcher 31, setup 155)
├── Ro3Emu.Patcher.Tests/           # Patcher, release feed, and signing key tests
├── Ro3Emu.Setup.Tests/             # Installer, data export, and client patcher tests
└── Ro3Emu.Tests/
    ├── ClientData.cs               # ClientData.RepoRoot, ClientData.Available, [ClientDataFact], [ClientDataTheory]
    ├── CodeShapeTests.cs           # Roslyn downward-only shape ratchets & layer boundary tests
    ├── Operator.cs                 # Shared test operator HTTP token helper
    ├── ReceiptFieldNamesTests.cs   # Snapshot guard on DbPlan / receipt serialized field names
    ├── SyntheticData.cs            # SyntheticData.Dir, SyntheticData.Town (10111), SyntheticHost
    ├── TestHostDefaults.cs         # [ModuleInitializer] setting global test env defaults & VerifyStatsCache
    ├── TestPorts.cs                # Cross-process partitioned free loopback port allocator
    ├── TestServer.cs               # Preferred in-process server harness (ports, FakeTimeProvider, bots, restart)
    ├── WorldSettle.cs              # Explicit stall maintenance settlement before receipt/AOI cuts
    ├── xunit.runner.json           # Parallel collection execution settings
    ├── Fixtures/GameData/          # Hand-written synthetic JSON tables & sceneeditor files (100% invented)
    └── Snapshots/                  # Checked-in golden snapshots (6 files)
```

## Synthetic vs Client-Data Tests

Server behavior depends on client tables (`data/config`, `data/sceneeditor`, `data/skills`, `data/nav`, `msgtable.tsv`) that are not committed to git (`docs/guide/testing.md`):

| Data Set | Attribute | Runs in CI | Use When |
|---|---|---|---|
| Synthetic fixture (`tests/Ro3Emu.Tests/Fixtures/GameData`) | `[Fact]` / `[Theory]` | Yes | Testing rules independent of real game numbers (economy atomicity, restart recovery, ownership, receipts, reconnects, protocols, hybrid logic) |
| Client export (`data/`) | `[ClientDataFact]` / `[ClientDataTheory]` | No (skipped) | Asserting on real exported content (real boss skills, quest chains, actual item/shop prices) |

- **Prefer synthetic `[Fact]` tests.** Always set `GameDataDir = SyntheticData.Dir` (or use `TestServer.StartSyntheticAsync` / `SyntheticHost.StartAsync`). A bare `AccountStore` without `GameDataDir` walks parent folders and silently loads local `data/config`, passing locally and failing in CI.
- **Dual-dataset tests:** When a feature needs both rule tests and real-content tests, place the shared host and helpers in an `abstract` base class with `protected abstract string GameDataDir { get; }` and derive one class per dataset (e.g., `MailTestsHost` → `MailTests` in `tests/Ro3Emu.Tests/MailTests.cs`, `GuildHuntingHost`, `AuctionTestsHost`).
- **Additional custom skip attributes:** `[WindowsFact]` (`PatcherTests.cs`), `[ClientFact]` / `[ClientWithDataFact]` / `[ClientDllFact]` / `[RealManifestFact]` / `[GenesisClientFact]` (`Ro3Emu.Setup.Tests`), `[ClientLuaFact]` (`ClientMapModuleTests.cs`), `[InstalledClientFact]` (`ClientSceneTests.cs`), `[StoryWalkFact]` (`StoryWalkTests.cs`).

## Test Structure

**Preferred In-Process Integration Pattern (`TestServer` / `SyntheticHost`):**
`TestServer` (`tests/Ro3Emu.Tests/TestServer.cs`) allocates isolated temp `DataDir`, distinct loopback ports (`TestPorts.FreePorts()`), optional `FakeTimeProvider`, bot helpers, and clean `RestartAsync()`/`DisposeAsync()` without `SqliteConnection.ClearAllPools()`. Note that `CodeShapeTests.ServerHostCreateOutsideTestServerOnlyGoesDown` (ceiling `193`) prevents adding new direct `ServerHost.Create` calls outside `TestServer.cs`.

```csharp
// tests/Ro3Emu.Tests/SyntheticFixtureTests.cs
[Fact]
public async Task ANewRoleEntersTheFixturesTownWithItsStarterKit()
{
    await using var host = await SyntheticHost.StartAsync(o => o.PreloadGameData = true);
    Assert.Equal(SyntheticData.Dir, host.Service<IOptions<ServerOptions>>().Value.GameDataDir);
    await using var bot = await host.InWorldAsync("Fixture");

    var session = await host.Service<GameLoop>().InvokeAsync(() =>
        Task.FromResult(host.Service<SessionRegistry>().All().Single(s => s.Role != null)));
    Assert.Equal(SyntheticData.Town, session.SceneEntry);
}
```

**Class-Level `IAsyncLifetime` with `FakeTimeProvider` (`tests/Ro3Emu.Tests/AdventureGroupTests.cs`):**
```csharp
public sealed class AdventureGroupTests : IAsyncLifetime
{
    private readonly FakeTimeProvider _clock = TestServer.CreateFakeClock(
        new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero));
    private TestServer _server = null!;

    public async Task InitializeAsync() =>
        _server = await TestServer.StartSyntheticAsync(o => o.SeasonStart = "2026-10-05", _clock);

    public Task DisposeAsync() => _server.DisposeAsync().AsTask();
}
```

**Global Test Defaults (`tests/Ro3Emu.Tests/TestHostDefaults.cs`):**
A `[ModuleInitializer]` applies environment variables before any test runs:
- Disables Web Panel (`Ro3Emu__Panel__Enabled=false`) and GitHub update checks (`Ro3Emu__Updates__Check=false`).
- Sets walk/travel anti-cheat to `"log"`, guild founding to `"instant"`, `GameDataDir` to `SyntheticData.Dir`, `OperatorToken` to `Operator.Token`, and `ShutdownDrainSeconds` to `5`.
- **Enables `Ro3Emu__Testing__VerifyStatsCache=true`:** Every combat reuse of a memoized stat sheet (`CharacterStatsService.Memo.cs`) is recomputed from scratch and compared; any mismatch aborts the test process immediately. Never disable this check — fix the missing cache invalidation instead.

## Mocking & Test Doubles

**Framework:** None — no Moq, NSubstitute, or FakeItEasy is installed (`Directory.Packages.props`).

**Patterns:**
- **Time mocking:** Use `Microsoft.Extensions.Time.Testing.FakeTimeProvider` via `TestServer.CreateFakeClock(...)` and advance timers deterministically on the game loop with `await _server.AdvanceAsync(TimeSpan.FromMinutes(5))` (which calls `Loop.AdvanceAsync(duration, fake.Advance)`).
- **Logging:** Pass `NullLogger<T>.Instance` in pure unit tests (`tests/Ro3Emu.Tests/PureRulesSyntheticTests.cs`).
- **Config / Data:** Construct a real `GameData` backed by temporary invented JSON files (e.g., `BuildData(...)` in `PureRulesSyntheticTests.cs` or `DataDir` helper in `ConfigViewTests.cs`).
- **HTTP / External servers:** Spin up real in-process loopback Kestrel endpoints (see `Ro3Emu.Setup.Tests/Ro3Emu.Setup.Tests.csproj` referencing `Microsoft.AspNetCore.App` for fake publisher origins).
- **Clients:** Use `Ro3Emu.Bot.BotClient` (`_server.NewBot()` / `_server.InWorldAsync("Alice")`) speaking real TCP/HTTP/protobuf/MessagePack over loopback.

**What to Mock / Fake:**
- Wall-clock time (`FakeTimeProvider`), external publisher HTTP feeds, and synthetic game tables.

**What NOT to Mock:**
- `GameLoop`, SQLite (`AccountStore`/`DbWriter`), protobuf serialization, `SessionRegistry`, or real service wiring — test against a real in-process `TestServer` or pure domain functions.

## Fixtures, Snapshots & Factories

**Synthetic Game Data Fixture (`tests/Ro3Emu.Tests/Fixtures/GameData/`):**
- Copied to output directory by `Ro3Emu.Tests.csproj` (`CopyToOutputDirectory="PreserveNewest"`).
- **Every value must be invented.** Never copy rows from the publisher's client tables; only IDs hardcoded by server code (town `10111`, guild home `4000101`, starter kit items, currencies `1`/`2`/`102`, virtual EXP items `100`/`101`, mail templates) match.
- Add only the rows and fields the code under test reads. Missing tables load as empty; server logs list missing tables (`No ...\config\X.json`).
- `SyntheticFixtureTests` runs with `PreloadGameData = true` so malformed fixture JSON fails immediately.

**Checked-In Snapshot Tests (`tests/Ro3Emu.Tests/Snapshots/`):**
Six golden snapshots guard critical invariants:
1. `receipt-field-names.txt` (`ReceiptFieldNamesTests.cs`) — runs in CI; pins every `DbPlan` field/property written into stored receipts.
2. `hook-order.txt` (`HookOrderTests.cs`) — runs in CI; pins exact subscriber execution order on all `Game/` hooks.
3. `role-lifecycle-order.txt` (`RoleLifecycleOrderTests.cs`) — runs in CI; pins `IRoleLifecycle` DI registration and execution order.
4. `schema-manifest.txt` & `schema-v1.sql` (`DatabaseMigrationsTests.cs`) — runs in CI; guards SQLite schema and migration history.
5. `dispatcher-admission.txt` (`DispatcherAdmissionTests.cs`) — `[ClientDataFact]`; pins message admission rules across the client message table.

Regenerate a snapshot **only** for an intentional change by setting `RO3EMU_UPDATE_SNAPSHOTS=1` before running the specific test, and explain why the change is safe.

## Coverage, Floor & CI Gates

**Test Execution Floor (`tests/test-floor.txt` + `tools/test-summary.ps1`):**
- CI enforces monotonic minimums of **executed** (non-skipped) tests per project without client data:
  - `server`: `1237`
  - `patcher`: `31`
  - `setup`: `155`
- CI fails if any project runs fewer tests than its floor OR if `tests/test-floor.txt` lowered any number relative to `HEAD^1`. When adding non-skipped tests, raise the floor to match `tools/test-summary.ps1`.
- Hang protection: `--blame-hang-timeout 5m` (15m on `main` Linux coverage runs) with `--blame-hang-dump-type mini`.

**Coverage (`coverlet.collector`):**
- Measured automatically on `push` to `main` on `ubuntu-latest` (`.github/workflows/tests.yml`) via `--collect "XPlat Code Coverage"`.
- `tools/test-summary.ps1` parses `coverage.cobertura.xml` and prints line and branch percentages to the GitHub job summary; artifacts are retained 30 days. No hard percentage threshold is enforced.

**Quarantine Policy (`docs/guide/testing.md`, `.github/workflows/tests.yml`):**
- Fix flaky tests by waiting on hooks/events/state — never by adding longer sleeps or weaker assertions.
- Only when unfixable immediately, mark `[Trait("Category", "Flaky")]` and add a row with date + reason to the table in `docs/guide/testing.md` (max 2 weeks). Required CI skips `Category=Flaky`; the non-blocking `quarantine` job retries them up to 3 attempts. Because `tests/test-floor.txt` never drops, quarantining requires spare executed tests or adding a replacement test.

**Nightly Full Suite (`tools/nightly-tests.ps1`):**
- Runs daily on a machine with exported client data (`pwsh tools/nightly-tests.ps1 -Client <ROO_PC>`), executing all `[ClientDataFact]` tests and building `Ro3Emu.ClientHooks`, `Ro3Emu.Loc`, and `Ro3Emu.ClientTools` in an isolated worktree.
- Refuses to start if another `testhost` or game client is running, or with < 16 GB RAM / 15 GB free disk.

## Test Types & Headless Bot Testing

**Unit Tests:**
- Pure domain logic with synthetic JSON tables or in-memory models (e.g., `tests/Ro3Emu.Tests/PureRulesSyntheticTests.cs`, `ConfigViewTests.cs`, `VoiceProtocolUnitTests.cs`).
- Roslyn static architecture tests (`CodeShapeTests.cs`) and reflection invariant tests (`ReceiptFieldNamesTests.cs`).

**Integration Tests:**
- Full in-process `TestServer` + `BotClient` over real loopback TCP/HTTP/protobuf/MessagePack (`MailTests.cs`, `AdventureGroupTests.cs`, `AuctionTests*.cs`).
- Use `WorldSettle.StallsAsync(server.App.Services)` before taking opening receipt/AOI snapshots when background stall maintenance would otherwise race.
- Tag long-running tests with `[Trait("Category", "Slow")]` (excluded in PR CI via `--filter "Category!=Slow&Category!=Flaky"`).

**Headless Bot CLI Testing (`src/Ro3Emu.BotCli/`):**
Use `Ro3Emu.BotCli` to test live server and hybrid rAthena flows without launching the Unity 3D client (`docs/hybrid/BRIEF.md`, `src/Ro3Emu.BotCli/Program.cs`):

1. **Start an isolated test server** on alternate ports (e.g., HTTP `5390`, MicroGate `20010`, GameGate `33110`, Panel `5391`) so you do not collide with or stop the user's live hybrid server (`5380`/`20000`/`33100`/`5381`). If the live server is open, build into a separate directory with `-o`:
   ```powershell
   dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release -o .tmp-server-build
   ```
2. **Run `Ro3Emu.BotCli` with rAthena credentials** via `BOT_ACCOUNT` / `BOT_PASS` environment variables (falls back to lowercase role name and `"bot"`):
   ```powershell
   $env:BOT_ACCOUNT = "ponte"
   $env:BOT_PASS = "<password>"
   # Interactive or piped stdin:
   "walk 155 120`nwait 2`nquit" | dotnet run --project src/Ro3Emu.BotCli -c Release -- PonteRO3 http://127.0.0.1:5390 C:\Ragnarok3\ro3emu-hibrido-data
   ```
3. **Supported stdin commands** (`src/Ro3Emu.BotCli/Program.cs`):
   - Movement & world: `walk <x> <z>`, `circle <r> <secs>`, `face <deg>`, `wait <secs>`, `enter <sceneEntry>`, `revive`, `quit` (automatically responds to `Heartbeat`, `SwitchSceneLine` → `SceneLoaded`, and server `MovementChangeNtf` 31081).
   - Arbitrary protobuf & GM: `send <msgId> <RomsgType> <json>`, `gmop <op> <a,b,c>`.
   - Social/chat/party/guild/tavern: `say <channel> <text>`, `whisper <roleId> <text>`, `party`, `invite`, `approve`, `teamaccept`, `leader`, `teamleave`, `friend`, `guildhome`, `guildapply`, `guildhelp`, `guildagree`, `guildleave`, `tavernnew`, `tavern`, `tavernleave`, `tavernmic`, `tavernaccept`, `taverngift`.
   - Voice echo subcommand: `dotnet run --project src/Ro3Emu.BotCli -- voice-echo <http> <account> <password> [roleName] [--delay-ms 1000] [--data-dir <dir>] [--guild <id>] [--tavern <guid>|new]`.

## Common Patterns

**Async Waiting (No `Task.Delay`):**
`CodeShapeTests.TaskDelayCallsInTestsOnlyGoDown` (ceiling `529`) blocks new `Task.Delay` calls in tests. Wait on inbox envelopes, loop state, or fake clock instead:
```csharp
// Wait for a specific protobuf push/response (tests/Ro3Emu.Tests/TestServer.cs)
var resp = await TestServer.NextAsync(bot, MailService.ClaimMail, ClaimMailRsp.Parser,
    match: r => r.Result == 0);

// Poll game-loop state with timeout (tests/Ro3Emu.Tests/TestServer.cs)
await _server.UntilAsync(() => _server.Session(bot).Progress!.Level >= 40, "level 40");

// Deterministic time progression (tests/Ro3Emu.Tests/TestServer.cs)
await _server.AdvanceAsync(TimeSpan.FromHours(24));
```

**Error & Refusal Testing:**
Assert exact `ErrorCodes` values or structured error lists rather than generic non-zero checks:
```csharp
// tests/Ro3Emu.Tests/ConfigViewTests.cs
int cdError = await loop.InvokeAsync(() =>
{
    session.Combat.SkillPlanSwitchUtc = DateTime.UtcNow;
    return Task.FromResult(skills.PlanSwitchCooldownError(session));
});
Assert.Equal(ErrorCodes.Cooldown, cdError);
```

---

*Testing analysis: 2026-12-13*
