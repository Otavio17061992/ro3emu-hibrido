# Technology Stack

**Analysis Date:** 2026-12-13

## Languages

**Primary:**
- C# (`LangVersion: latest`, nullable enabled globally via `Directory.Build.props`) - Core server, game simulation, rAthena hybrid bridge, web panel backend, desktop launcher, setup CLI, patcher, data exporter, bots, load tester, Roslyn source generator, and test suites (`src/`, `tests/`, `tools/`). Exceptions: `src/Ro3Emu.ClientHooks/Ro3Emu.ClientHooks.csproj` and `src/Ro3Emu.Loc/Ro3Emu.Loc.csproj` set `<Nullable>disable</Nullable>` for Unity Mono compatibility.

**Secondary:**
- Protocol Buffers (`.proto`) - Wire schemas compiled to C# at build time: 3 Phonest gate schemas (`src/Ro3Emu.Server/Protos/phonest/*.proto`) and 144 RO3 game message schemas (`src/Ro3Emu.Server/Protos/romsg/*.proto`).
- Vanilla JavaScript, HTML, CSS (no bundler or frontend framework) - Embedded web control panel frontend (`src/Ro3Emu.Panel/www/`, 41 files) and desktop launcher WebView2 UI (`src/Ro3Emu.Launcher/ui/`, 13 files); syntax-checked with `node --check` in CI.
- Node.js (`.js`, `.mjs`, built-in modules only) - Developer extraction, localization, and website checks (`tools/msgtable.js`, `tools/WorldData/*.js`, `tools/Loc/*.js`, `tools/check-site.mjs`, `tools/render-progress.mjs`).
- PowerShell (`.ps1`), Windows Batch (`.cmd`), POSIX Shell (`.sh`) - Release packaging, server wrappers, client patching, and nightly test scripts (`scripts/start.ps1`, `scripts/start.cmd`, `scripts/join.cmd`, `scripts/server.sh`, `tools/release/pack.ps1`, `tools/release/client-stamp.ps1`, `tools/patch-client.ps1`, `tools/run-server.ps1`).
- Lua 5.4 - RO3 client config modules (`Recovery/LuaPayload/**/*.lua.bytes`) decoded and executed inside an embedded Lua 5.4 VM during game data export (`src/Ro3Emu.DataExport/LuaConfigExporter.cs`).
- Java - Optional batch decompiler helper (`tools/unluac-batch/BatchUnluac.java`) wrapping a user-supplied `unluac.jar` for reverse-engineering client Lua bytecode.

## Runtime

**Environment:**
- .NET SDK `11.0.100` (`global.json`, `"rollForward": "latestPatch"`) building projects that target `.NET 10.0` (`net10.0` across server/libraries/CLI/tests; `net10.0-windows` for WPF `Ro3Emu.Launcher`). CI installs both SDK `11.0.100` (from `global.json`) and `.NET 10.0.x` runtime to execute tests and tools.
- Workstation Concurrent GC configured explicitly for `src/Ro3Emu.Server/Ro3Emu.Server.csproj` (`<ServerGarbageCollection>false</ServerGarbageCollection>`, `<ConcurrentGarbageCollection>true</ConcurrentGarbageCollection>`) to minimize GC pauses on the single-threaded `GameLoop` (measured 10 ms p99 pause and 1.6 GB working set vs. 118 ms / 2.9 GB under Server GC).
- Unity Mono (`netstandard2.1`, `<NoStdLib>true</NoStdLib>`, `<DisableImplicitFrameworkReferences>true</DisableImplicitFrameworkReferences>`) for in-client injected assemblies (`src/Ro3Emu.ClientHooks/Ro3Emu.ClientHooks.csproj`, `src/Ro3Emu.Loc/Ro3Emu.Loc.csproj`), compiled directly against the RO3 client's own `mscorlib.dll`, `System.dll`, `System.Core.dll`, and Unity/HappyEngine managed DLLs.
- Roslyn Compiler Host (`netstandard2.0`, `<IsRoslynComponent>true</IsRoslynComponent>`) for the compile-time source generator (`src/Ro3Emu.Server.Generators/Ro3Emu.Server.Generators.csproj`).

**Package Manager:**
- NuGet with Central Package Management (`<ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>` in `Directory.Packages.props`).
- Lockfile: Missing (`packages.lock.json` is not used; exact versions are pinned centrally in `Directory.Packages.props`, and `<NuGetAuditMode>all</NuGetAuditMode>` combined with `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` in `Directory.Build.props` fails builds on known direct or transitive vulnerabilities). No `package.json` or npm lockfile exists because Node.js scripts use only built-in modules.

## Frameworks

**Core:**
- ASP.NET Core 10 (`Microsoft.NET.Sdk.Web` / Kestrel) - Serves RO3 SDK/serverlist/gift-code HTTP endpoints (`src/Ro3Emu.Server/Http/`), loopback operator/metrics endpoints (`src/Ro3Emu.Server/Diagnostics/MetricsEndpoints.cs`, `Http/OpsEndpoints.cs`), and the embedded Web Control Panel on its own port (`src/Ro3Emu.Panel/`).
- Raw TCP Sockets + `System.Threading.Channels` - Custom binary network listeners and clients:
  - `MicroGateServer` (`src/Ro3Emu.Server/Micro/MicroGateServer.cs`, default port `20000`) and `GameGateServer` (`src/Ro3Emu.Server/Game/Core/GameGateServer.cs`, default port `33100`) built over `GateListener` and `PhonestChannel` (`src/Ro3Emu.Server/Net/`).
  - `VoiceGateServer` (`src/Ro3Emu.Server/Voice/VoiceGateServer.cs`, opt-in TCP port `Ro3Emu:Voice:Port`).
  - `RoConnection` / `RathenaPlayer` (`src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`, `RathenaPlayer.cs`) — hybrid TCP client speaking RO1 `PACKETVER 20200401` to rAthena login/char/map servers.
- WPF (`<UseWPF>true</UseWPF>`, `net10.0-windows`) + WebView2 - Self-contained Windows desktop launcher (`src/Ro3Emu.Launcher/Ro3Emu.Launcher.csproj`) hosting embedded HTML/CSS/JS UI over `Microsoft.Web.WebView2` `1.0.4370.26`.
- Unity Engine / TextMeshPro / URP / InputSystem (external client assemblies) - Referenced directly by `src/Ro3Emu.ClientHooks/Ro3Emu.ClientHooks.csproj` (42 C# hook modules, including hybrid `Ro1Layout.cs` remapping the 12 HUD shortcut slots into a draggable top RO1 F1–F12 bar via `Unity.InputSystem`).

**Testing:**
- `xUnit` `2.9.3` (`xunit.runner.visualstudio` `4.0.1`, `Microsoft.NET.Test.Sdk` `18.12.0`) - Unit, persistence, protocol, patcher, and end-to-end integration tests across `tests/Ro3Emu.Tests`, `tests/Ro3Emu.Patcher.Tests`, and `tests/Ro3Emu.Setup.Tests`.
- `coverlet.collector` `10.1.1` - XPlat Cobertura code coverage collected on `main` Linux CI runs.
- `Microsoft.Extensions.TimeProvider.Testing` `10.11.1` - Deterministic fake clock injection for timers, cooldowns, and session expiration tests.
- In-repo headless protocol bots (`src/Ro3Emu.Bot`, `src/Ro3Emu.BotCli`) and load-test runner (`src/Ro3Emu.LoadTest`) - Automated gameplay/hybrid testing (`BOT_ACCOUNT`/`BOT_PASS`) and multi-hundred-CCU stress testing without launching the Unity client.

**Build/Dev:**
- MSBuild `.slnx` solution (`Ro3Emu.slnx`, 18 projects) and client-independent filter (`Ro3Emu.NoClient.slnf`, 14 projects excluding `Ro3Emu.ClientHooks`, `Ro3Emu.Loc`, `Ro3Emu.ClientTools`, and `Ro3Emu.Launcher`).
- `Ro3Emu.Server.Generators` (`Microsoft.CodeAnalysis.CSharp` `5.12.0`, `Microsoft.CodeAnalysis.Analyzers` `5.12.0`) - Roslyn incremental source generator producing compile-time typed config table views from `src/Ro3Emu.Server/Data/Config/`.
- `Grpc.Tools` `2.85.0` (`PrivateAssets="all"`) - Compiles 147 `.proto` files (`Protos/phonest/*.proto`, `Protos/romsg/*.proto`) into C# message types (`GrpcServices="None"`).
- .NET Code Analysis & Style Gate (`<AnalysisLevel>10.0-recommended</AnalysisLevel>`, `<EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`) backed by `.editorconfig`, `tools/AnalyzerBaseline`, and `dotnet format whitespace`.

## Key Dependencies

**Critical:**
- `Google.Protobuf` `3.36.2` - Wire serialization for Phonest RPC envelopes and 144 RO3 `romsg` game messages (`src/Ro3Emu.Server/Ro3Emu.Server.csproj`, `tools/ProtoDump/ProtoDump.csproj`).
- `MessagePack` `3.1.12` - RPC argument/response serialization on MicroGate and GameGate (`src/Ro3Emu.Server/Micro/MicroGateServer.cs`, `src/Ro3Emu.Server/Game/Core/GameGateServer.cs`).
- `Microsoft.Data.Sqlite` `11.0.0` - Embedded SQLite database engine (`<DataDir>/ro3emu.db`) driving accounts, roles, items, guilds, auctions, economy ledger/receipts, and panel records (`src/Ro3Emu.Server/Accounts/`).
- `Mono.Cecil` `0.11.6` - IL rewriting and string-literal patching of 9 managed Unity client DLLs (`src/Ro3Emu.ClientPatching/ClientPatcher.cs`).
- `KeraLua` `1.4.11` - Native Lua 5.4 VM binding used by `src/Ro3Emu.DataExport` to execute decoded client Lua config tables into server JSON without external Java/Node tools.
- `ZstdSharp.Port` `0.8.8` - Pure-.NET Zstandard compression for FastCDC content-addressed client update repositories (`src/Ro3Emu.Patcher/Ro3Emu.Patcher.csproj`).

**Infrastructure:**
- `AssetsTools.NET` `3.0.5` + `AssetRipper.TextureDecoder` `2.7.0` - Reads RO3 Unity VFS asset bundles and decodes compressed textures into PNG icons for the web panel (`src/Ro3Emu.DataExport/UnityImages.cs`, `IconExport.cs`).
- `Microsoft.Web.WebView2` `1.0.4370.26` - Embedded Edge/Chromium browser control for `Ro3EmuLauncher.exe` (`src/Ro3Emu.Launcher/MainWindow.xaml.cs`).
- `Net.Codecrete.QrCodeGenerator` `3.2.1` - Dependency-free QR code generation for web panel RFC 6238 TOTP 2FA enrollment (`src/Ro3Emu.Panel/`).
- `Microsoft.CodeAnalysis.CSharp` `5.12.0` + `Microsoft.CodeAnalysis.Analyzers` `5.12.0` - Roslyn compiler APIs for `src/Ro3Emu.Server.Generators` and generator unit tests in `tests/Ro3Emu.Tests`.
- `Grpc.Tools` `2.85.0` - Build-time `protoc` invocation for Protobuf code generation (`src/Ro3Emu.Server/Ro3Emu.Server.csproj`).

## Configuration

**Environment:**
- Configured via ASP.NET Core `IConfiguration` (`src/Ro3Emu.Server/appsettings.json`, `src/Ro3Emu.Server/appsettings.Development.json`, command-line arguments, and double-underscore environment variables such as `Ro3Emu__DataDir` or `Rathena__Host`).
- Core server section `Ro3Emu` (`src/Ro3Emu.Server/ServerOptions.cs`): `PublicHost` (`127.0.0.1`), `BindAddress`, `HttpPort` (`5380`), `MicroGatePort` (`20000`), `GameGatePort` (`33100`), `DataDir` (`data`), `GameDataDir`, `Panel:Port` (`5381`), `Voice:Port` (`0`/disabled), `WriterCacheMegabytes` (`256`), `Backup`, `ReceiptRetention`, `Updates`, `Feedback`, `AntiCheat`, `GmAccounts`, `OperatorToken`.
- Hybrid rAthena section `Rathena` (`src/Ro3Emu.Server/Rathena/RathenaLink.cs`): `Enabled` (defaults to `true` when `<DataDir>/rathena/packet_lengths_20200401.txt` and `<DataDir>/rathena/map_calibration.json` both exist and `Rathena:Enabled` is not `"false"`), `Host` (`127.0.0.1`), `LoginPort` (`6900`), `Pin` (`1234`).
- Launcher config: embedded `src/Ro3Emu.Launcher/launcher.json` (`"mode": "ro3emu"` or `"operator"`), overridable by placing a `launcher.json` file beside `Ro3EmuLauncher.exe`.
- Official client download override: optional `RO3Emu.download.json` beside `RO3Emu.exe` (`src/Ro3Emu.Setup.Core/Install/PublisherConfig.cs`).

**Build:**
- `global.json` - Pins .NET SDK `11.0.100` (`latestPatch`).
- `Directory.Build.props` - Enforces `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, `<NuGetAuditMode>all</NuGetAuditMode>`, `<AnalysisLevel>10.0-recommended</AnalysisLevel>`, `<EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>`, and deterministic CI builds.
- `Directory.Packages.props` - Single-source NuGet version manifest for the entire repository.
- `.editorconfig` - Formatting rules and per-rule analyzer baseline counts enforced by `tools/AnalyzerBaseline`.
- `Ro3Emu.slnx` / `Ro3Emu.NoClient.slnf` - Full solution vs. CI/clientless solution filter.
- `prebuilt/client/` - Committed `Ro3Emu.ClientHooks.dll`, `Ro3Emu.Loc.dll`, and `source.sha256` stamp verified by `tools/release/client-stamp.ps1 -Check` so CI can pack releases without a local RO3 client.
- `tests/Ro3Emu.Tests/xunit.runner.json` - xUnit runner configuration; `tests/Ro3Emu.Tests/Fixtures/GameData/` supplies synthetic JSON configs/scenes so client-independent tests run in CI.

## Platform Requirements

**Development:**
- .NET SDK `11.0.100` and `.NET 10.0` runtime (Windows x64 or Linux x64 for server/tests; Windows x64 required to build WPF `src/Ro3Emu.Launcher`).
- Local RO3 PC Unity client (`C:\Games\Ragnarok3` or `RO3_CLIENT_DIR`, passing `-p:ClientManaged=<client>/ro3_Data/Managed`) required to compile `src/Ro3Emu.ClientHooks`, `src/Ro3Emu.Loc`, and `src/Ro3Emu.ClientTools` (`ClientTools` embeds both compiled `netstandard2.1` DLLs as resources).
- Local rAthena pre-renewal server (`C:\Ragnarok\2_Server`, `PACKETVER 20200401`, packet obfuscation disabled, login port `6900`) and `<DataDir>/rathena/{packet_lengths_20200401.txt,map_calibration.json}` required for hybrid mode testing.
- Optional dev tools: Node.js (JS syntax checks and `tools/WorldData`/`tools/Loc`), PowerShell 7 (`pwsh` for release/test scripts), JDK + `unluac.jar` (only for `tools/unluac-batch`).

**Production:**
- **Player / Hybrid Workstation (Windows x64):** Self-contained single-file binaries (`RO3Emu.exe`, `Ro3EmuLauncher.exe`, `Ro3Emu.ClientTools.exe`, `Ro3Emu.Server.exe`) packaged in `RO3Emu-win-x64.zip` via `tools/release/pack.ps1`. Hybrid local runs compile `Ro3Emu.Server` in Release with `DataDir` containing `rathena/` files on ports `5380/20000/33100/5381`, paired with local rAthena (`6900` + char/map ports) and patched `ro3.exe`.
- **Dedicated Server Host (Linux x64 / Windows x64):** `RO3Emu-server-linux-x64.tar.gz` (self-contained `net10.0` server + `RO3Emu` export CLI + `scripts/server.sh`), supporting `systemd`, Windows service wrappers, Docker, or manual execution (`src/Ro3Emu.Server/Updates/UpdateHosting.cs`). `Ro3Emu.Launcher` requires the Microsoft Edge WebView2 Runtime on Windows.

---

*Stack analysis: 2026-12-13*
