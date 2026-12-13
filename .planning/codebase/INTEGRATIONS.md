# External Integrations

**Analysis Date:** 2026-12-13

## APIs & External Services

**rAthena Pre-Renewal Game Server (Hybrid Gameplay Authority):**
- Purpose: Authoritative RO1 pre-renewal game server (`C:\Ragnarok\2_Server`, `PACKETVER 20200401`, packet obfuscation disabled) that owns accounts, characters, maps, movement, warps, and world units in hybrid mode; `Ro3Emu.Server` acts as a per-player RO1 client translating rAthena state for the 3D RO3 client (`docs/hybrid/BRIEF.md`).
- SDK/Client: Custom raw-TCP binary client in `src/Ro3Emu.Server/Rathena/` (`RathenaProtocol.cs`, `RathenaLink.cs`, `RathenaPlayer.cs`, `HybridSync.cs`).
- Wire Protocol & Handshake:
  1. **Login Server** (`Rathena:Host:LoginPort`, default `127.0.0.1:6900`): Sends `CA_LOGIN` (`0x0064`, 55 bytes, client version `55`) and expects `AC_ACCEPT_LOGIN` (`0x0AC4`, variable length) returning `loginId1`, `accountId`, `loginId2`, `sex`, and char server port. Invoked both during RO3 HTTP `/sdk/login` validation (`src/Ro3Emu.Server/Http/SdkEndpoints.cs`) and when opening a live player connection.
  2. **Char Server** (port returned by `0x0AC4` on `Rathena:Host`): Sends `CH_ENTER` (`0x0065`, 17 bytes), reads 4 raw account-ID bytes, requests/parses character pages (`0x09A0` → `0x09A1`, `0x099D`/`0x0B72`, 155-byte `CHARACTER_INFO` records for `PACKETVER 20200401`), responds to PIN prompts (`0x08B9` → `0x08B8`/`0x08BA` using `char_pincode_decrypt` digit permutation in `Pkt.EncryptPin`), creates a character if the account has none (`0x0A39` → `0x006D`/`0x0B6F`), selects the slot (`0x0066`), and reads `HC_NOTIFY_ZONESVR` (`0x0AC5`, 156 bytes) for `cid`, `.gat` map name, and map server port.
  3. **Map Server** (port returned by `0x0AC5` on `Rathena:Host`): Sends `CZ_ENTER2` (`0x0436`, 19 bytes), awaits `ZC_ACCEPT_ENTER2`/`3` (`0x02EB`/`0x0A18`), acknowledges map load (`0x007D`), and maintains a background reader loop plus 10-second keep-alive (`CZ_REQUEST_TIME2` `0x0360`). Sends player walks (`CZ_REQUEST_MOVE2` `0x035F`, 3-byte packed `x`/`y`/`dir`, throttled to 150 ms) and handles `0x0087` (player walk), `0x0088` (stop move), `0x0091` (map warp → `HybridSync` teleports the RO3 session on `GameLoop`), `0x09FD`/`0x09FE`/`0x09FF` (unit spawn/move entries), and `0x0080` (unit vanish).
- Calibration & Packet Metadata: Loaded at startup by `RathenaLink` from `<DataDir>/rathena/packet_lengths_20200401.txt` (generated from rAthena packet structs) and `<DataDir>/rathena/map_calibration.json` (81 calibrated RO1 map → RO3 `sceneEntry` + `offsetX`/`offsetZ` mappings at 1 RO1 cell = 1 RO3 metre; generated externally by `C:\Ragnarok3\ro3-rathena-bridge\Calibration`).
- Core Server Hooks: `src/Ro3Emu.Server/Composition/CoreComposition.cs` (DI registration), `Http/SdkEndpoints.cs` (login gate & credential caching), `Game/Core/RoleSessionService.cs` (spawn placement & walk forwarding), `Game/Core/SceneService.cs` (`HybridPoint` nav snapping & disabling native RO3 portals/Kafra travel), `Game/Core/SessionRegistry.cs` (logout cleanup), `Game/Character/FunctionService.cs` (level-1 unlock of RO1 stats/skills/chat).
- Auth: Live rAthena account username/password + configured `Rathena:Pin` (default `"1234"`).

**RO3 PC Unity Client (Official Game Client):**
- Purpose: Renders the 3D world and UI (`ro3.exe`, Unity Mono runtime) against `Ro3Emu.Server`.
- Patching & Injection (`src/Ro3Emu.ClientPatching/ClientPatcher.cs`, `src/Ro3Emu.ClientTools/Program.cs`):
  - Rewrites 9 client managed DLLs via `Mono.Cecil` (`Happyengine.Network.dll`, `Assembly-CSharp.dll`, `Phonest.Common.dll`, `Happyengine.Base.Runtime.dll`, `Unity.TextMeshPro.dll`, `HUD.dll`, `HappyEngine.Resource.dll`, `UnityEngine.UI.dll`, `UnityEngine.CoreModule.dll`) to redirect SDK login, serverlist, and GMT URLs, swap the embedded Phonest RSA-2048 public key, and wire hooks/localization (`Ro3Emu.ClientHooks.dll`, `Ro3Emu.Loc.dll`).
  - Originals are backed up once to `<client>/ro3emu-backup/` with `patched.sha256` and `patching.journal` for atomic rollback (`ClientTools restore`).
  - Launches `ro3.exe` with an inherited Windows anonymous pipe (`RO3_LAUNCH_PIPE_HANDLE`) delivering a 5-line `RO3_LAUNCH_PROOF_V1` proof within 1 second (`src/Ro3Emu.ClientPatching/Launcher.cs`).
- Client-to-Server Protocols & Ports:
  - **HTTP SDK / Ops Port** (`Ro3Emu:HttpPort`, default `5380`): `POST /sdk/login`, `GET /serverlist/v2/168/serverlist.json` (`RO3_RECOVERY_JSON:` prefix), `POST /gift-card/use/v2`, `GET /ro3emu/gate-key.pem`, `POST /ro3emu/account/delete-role`.
  - **MicroGate TCP Port** (`Ro3Emu:MicroGatePort`, default `20000`, `src/Ro3Emu.Server/Micro/MicroGateServer.cs`): Phonest RPC frames (`int32 LE len | uint16 LE rpc index | protobuf`) upgraded via RSA-2048 OAEP-SHA1 (`GateCrypto`) to persistent sync-flushed zlib + RC4 (`StreamConvertor`), carrying MessagePack RPC payloads (`LoginService`, `UserDataService`, `FriendService`, `RankService`).
  - **GameGate TCP Port** (`Ro3Emu:GameGatePort`, default `33100`, `src/Ro3Emu.Server/Game/Core/GameGateServer.cs`): Same Phonest RPC + RSA-OAEP/zlib/RC4 framing carrying 144 `romsg` Protobuf message types.
  - **VoiceGate TCP Port** (`Ro3Emu:Voice:Port`, default `0`/disabled, `src/Ro3Emu.Server/Voice/VoiceGateServer.cs`): Custom `VoiceFrame` TCP relay authenticated via game-gate ticket (`77015`/`77016`) + HMAC-SHA256 `AuthProof`, then AES-128-CTR + HMAC-SHA256 encrypt-then-MAC (`src/Ro3Emu.ClientHooks/VoiceCipher.cs`).

**Genesis Official Publisher Update Service (Client Acquisition):**
- Purpose: Downloads the official RO3 PC client (or minimal server-export subset: `LuaPayload` + `VFS` nav/icon bundles) directly from the publisher so RO3Emu never redistributes proprietary game assets (`src/Ro3Emu.Setup.Core/Install/PublisherConfig.cs`, `InstallFlow.cs`, `ClientInstaller.cs`).
- SDK/Client: `System.Net.Http.HttpClient` with automatic decompression.
- Endpoints: Primary origins `https://update.genesis3.is/` and `https://br-gru-1.linodeobjects.com/update.genesis3.is/` (allowed immutable origins also include `update.playgenesis3.com`, `update.playragnarok3.com`, `d26b54t50zhv93.cloudfront.net`); overridable via `RO3Emu.download.json` next to `RO3Emu.exe`.
- Auth/Integrity: Public download; RSA SPKI public key (`KeyId: ro3-recovery-production-2026-01`, pinned by SHA-256 fingerprint) verifies `full/manifest.json` and `delta/manifest.json` against `.sig` files.

**GitHub Releases API (Updates & Launcher News):**
- Purpose: Checks and downloads server/bundle updates from the web panel (`src/Ro3Emu.Server/Updates/ReleaseFeed.cs`, `UpdateManager.cs`, `UpdatePackage.cs`) and fetches release notes/changelogs in `Ro3EmuLauncher` (`src/Ro3Emu.Launcher/GitHubReleases.cs`).
- SDK/Client: `System.Net.Http.HttpClient` querying `https://api.github.com/repos/{Repository}/releases` (default `aethai/ro3emu-server`; configurable via `Ro3Emu:Updates:ApiUrl`/`Repository`/`Check` and launcher `RO3EMU_RELEASES_URL`).
- Auth: None (public API, 60 req/hr per IP; polled every `CheckHours`, default 6 hours, and cached locally).

**Self-Hosted Patcher Repository (Operator Launcher Distribution):**
- Purpose: Static HTTP/HTTPS content-addressed repository (FastCDC chunking + Zstd compression) published by `Ro3Emu.ClientTools release` / `release-launcher` and consumed by `Ro3Emu.Launcher` in `"operator"` mode (`src/Ro3Emu.Patcher/RepositoryClient.cs`, `Updater.cs`, `FastCdc.cs`).
- Auth/Integrity: Public HTTP(S) download; mutable `channels/<name>.json` pointers optionally signed with RSA-3072 SHA-256 PKCS#1 v1.5 (`channels/<name>.json.sig`, `src/Ro3Emu.Patcher/ChannelSignature.cs`).

**Discord Webhooks (In-Game Bug Reports):**
- Purpose: Optional outbound forwarding of player `/bug` and Feedback-menu reports to a Discord channel (`src/Ro3Emu.Server/Game/Social/FeedbackService.cs`).
- SDK/Client: Static `HttpClient` (10 s timeout) posting JSON payloads.
- Auth: Webhook URL configured in `Ro3Emu:Feedback:DiscordWebhookUrl` (unset by default).

## Data Storage

**Databases:**
- SQLite (`Microsoft.Data.Sqlite` `11.0.0`)
  - Connection: Local file `<DataDir>/ro3emu.db` (`Pooling=false`; writer connection + read-only reader pools in `src/Ro3Emu.Server/Accounts/AccountStore.cs`).
  - Client & Architecture: Raw ADO.NET (`SqliteConnection`/`SqliteCommand`, no ORM) orchestrated by a dedicated single write thread (`src/Ro3Emu.Server/Accounts/Persistence/DbWriter.cs`, thread `ro3-db-writer`) with group commits and bounded queues (`MaxDurableJobs = 1024`, `MaxDurableBytes = 4 MiB`), paired with bounded read-only pools (`DbReadPool`: 4 game workers `ro3-db-read-*` + 2 panel workers `ro3-db-panel-*`).
  - SQLite Pragmas: `PRAGMA journal_mode=WAL`, `PRAGMA auto_vacuum=INCREMENTAL` (new DBs), `PRAGMA synchronous=FULL` (overridable to `NORMAL` via `RO3EMU_DB_SYNCHRONOUS`), `PRAGMA cache_size=-<WriterCacheMegabytes*1024>` (default 256 MB), `PRAGMA temp_store=MEMORY`.
  - Schema & Maintenance: Versioned SQL migrations (`src/Ro3Emu.Server/Accounts/Persistence/DatabaseMigrations.cs`), startup `PRAGMA quick_check(5)` / `integrity_check(5)` (skipped after verified `CleanShutdown`), scheduled gzip-compressed snapshots to `<DataDir>/backups/` (`DatabaseBackup.cs`), economic receipt/ledger retention compaction (`ReceiptRetention.cs`), and offline CLI maintenance (`--restore-backup`, `--vacuum`).
  - Note: rAthena uses its own separate database inside `C:\Ragnarok\2_Server`; `Ro3Emu.Server` never queries rAthena's database directly and interacts solely over rAthena's TCP packet protocol.

**File Storage:**
- Local filesystem only:
  - Runtime state (`<DataDir>/`): `ro3emu.db` (`-wal`/`-shm`), `gate_rsa_private.pem`, `gate_rsa_public.pem`, `operator.token`, `backups/`, `logs/`, and hybrid `rathena/{packet_lengths_20200401.txt,map_calibration.json}`.
  - Exported RO3 game data (`<GameDataDir>/`, defaults to `<DataDir>`): `config/*.json`, `sceneeditor/*.json`, `nav/`, `icons/` (produced by `src/Ro3Emu.DataExport` or `tools/ConfigExport` + `tools/WorldData`).
  - Embedded assembly resources: `src/Ro3Emu.Server/Reconstructed/*.json`, `src/Ro3Emu.Panel/www/**`, `src/Ro3Emu.Launcher/ui/**`, localization TSVs (`src/Ro3Emu.Loc/`, `src/Ro3Emu.Setup.Core/translations-zhtw/`), and `prebuilt/client/{Ro3Emu.ClientHooks.dll,Ro3Emu.Loc.dll}`.

**Caching:**
- In-memory process caches only (no Redis/Memcached):
  - `GameData` (`src/Ro3Emu.Server/Data/GameData.cs`) — `FrozenDictionary` snapshot of parsed JSON config tables and `ConcurrentDictionary` for skill templates/derived lookups.
  - `RoleSnapshots` (`src/Ro3Emu.Server/Accounts/Persistence/RoleSnapshot.cs`) — per-role read cache invalidated on `DbWriter` commit revisions.
  - `PanelSessions` (`src/Ro3Emu.Panel/PanelSessions.cs`) — in-memory cookie session and 2FA challenge store (cleared on restart).
  - `ChatVoice` (`ServerOptions.ChatVoice`) — in-memory audio clip buffer (default 64 MB cap, 60-minute TTL, 20 clips/account).

## Authentication & Identity

**Auth Provider:**
- Custom (`src/Ro3Emu.Server/Accounts/AccountStore.cs`, `Persistence/AccountPlans.cs`) — PBKDF2-HMAC-SHA256 (`100,000` rounds, 32-byte derived key, random salt) stored in SQLite; issues 24-byte SDK tokens and 16-byte engine tokens persisted in SQLite (24-hour TTL). IP rate-limited via `CredentialLimiter` (default 20 attempts/min; loopback exempt).
- Hybrid Mode Delegation (`src/Ro3Emu.Server/Http/SdkEndpoints.cs`, `Rathena/RathenaLink.cs`) — When `RathenaLink.Enabled` is `true`, `/sdk/login` verifies credentials live against rAthena's login server (`0x0064` → `0x0AC4`); accepted accounts auto-register/reuse a matching RO3 account and cache credentials in memory only (`RathenaLink._credentials`) to open rAthena char/map sockets on role selection.
- Web Control Panel (`src/Ro3Emu.Panel/PanelSessions.cs`, `Totp.cs`, `PanelSite.Security.cs`) — Separate HTTP port (`5381`), HttpOnly session cookies (default 12 h idle expiry), HMAC-derived CSRF tokens, RBAC staff roles (`Moderator`, `GM`, `Admin`), and RFC 6238 TOTP 2FA (HMAC-SHA1, 6 digits, 30 s step, ±1 step window, QR codes via `Net.Codecrete.QrCodeGenerator`; required automatically for GM/Admin accounts when panel is public-facing).
- Operator Loopback Guard (`src/Ro3Emu.Server/Http/OpsEndpoints.cs`, `OperatorToken.cs`) — Requires loopback peer IP, loopback `Host` header, absence of `X-Forwarded-*` headers, and `X-Ro3Emu-Operator` header matching `<DataDir>/operator.token` (or `Ro3Emu:OperatorToken`, minimum 32 chars); unauthorized calls return `404`.

## Monitoring & Observability

**Error Tracking:**
- None (no SaaS error tracking or external APM; designed for self-hosted/local realms).

**Logs:**
- ASP.NET Core `ILogger` with high-performance `[LoggerMessage]` source-generated log methods; written to stdout and optionally captured to `data/logs/` by `tools/run-server.ps1` or `src/Ro3Emu.Setup.Core/RollingLog.cs`.
- Specialized telemetry:
  - `LoopProfileLog` (`src/Ro3Emu.Server/Diagnostics/LoopProfileLog.cs`) — periodic game-loop timing breakdown (default every 10 min).
  - `TrafficLog` (`Ro3Emu:TrafficLog`) — opt-in asynchronous JSONL capture of game messages (`data/logs/traffic-*.jsonl`).
  - `RecentLogBuffer` (`src/Ro3Emu.Server/Diagnostics/RecentLogBuffer.cs`) — rolling per-player log ring buffer (default 40 lines / 15 min) attached to `/bug` reports.
  - Operator JSON metrics endpoints (`src/Ro3Emu.Server/Diagnostics/MetricsEndpoints.cs`, `Http/OpsEndpoints.cs`, all gated by `X-Ro3Emu-Operator` on port `5380`): `GET /ro3emu/metrics`, `POST /ro3emu/metrics/reset`, `GET /ro3emu/metrics/routes`, `GET /ro3emu/metrics/persistence`, `GET /ro3emu/metrics/public-key`, `GET /ro3emu/online`, `GET /ro3emu/reports`, `POST /ro3emu/gm`, `POST /ro3emu/shutdown`.
  - Unity client runtime diagnostics: `%LOCALAPPDATA%Low\gravity\ro3\Player.log` plus live `!client` GM commands.

## CI/CD & Deployment

**Hosting:**
- Self-hosted binary distribution: Windows x64 (`RO3Emu-win-x64.zip` with `RO3Emu.exe`, `Ro3EmuLauncher.exe`, server, and prebuilt client DLLs) and Linux x64 (`RO3Emu-server-linux-x64.tar.gz` with `scripts/server.sh`, systemd/Docker/manual hosting detected by `src/Ro3Emu.Server/Updates/UpdateHosting.cs`).
- Project documentation website (`docs/site/`) deployed to GitHub Pages.

**CI Pipeline:**
- GitHub Actions (`.github/workflows/`):
  - `ci.yml` — Runs on pushes to `main` and PRs: C# whitespace verification (`dotnet format whitespace --folder --verify-no-changes`), JS syntax check (`node --check`), Roslyn analyzer baseline enforcement (`tools/AnalyzerBaseline`), prebuilt client DLL hash check (`tools/release/client-stamp.ps1 -Check`), and Windows Release builds of `LuaDecode`, `ConfigExport`, `ProtoDump`, `Ro3Emu.BotCli`, and `Ro3Emu.Launcher`.
  - `tests.yml` — Runs `Ro3Emu.Tests`, `Ro3Emu.Patcher.Tests`, and `Ro3Emu.Setup.Tests` on `ubuntu-latest` (PRs) and `ubuntu-latest` + `windows-latest` (`main`), collecting hang dumps (`--blame-hang-timeout`), XPlat Cobertura coverage (`main` Linux), enforcing minimum executed test counts (`tests/test-floor.txt` via `tools/test-summary.ps1`), and running a non-blocking `Category=Flaky` quarantine job.
  - `release.yml` — Triggered by `v*` tags or `workflow_dispatch`: runs full test suite, builds release archives via `tools/release/pack.ps1 -UsePrebuiltClientDlls`, writes `SHA256SUMS`, generates SLSA build provenance (`actions/attest-build-provenance`), and creates/publishes a GitHub Release.
  - `pages.yml` — Validates static site assets/links (`node tools/check-site.mjs`) and deploys `docs/site/` to GitHub Pages.
  - `.github/dependabot.yml` — Weekly dependency PRs for `github-actions`, `nuget` (with grouped `tests` and `protobuf` updates), and `dotnet-sdk` (`global.json`).

## Environment Configuration

**Required env vars:**
- None are strictly required for default local server startup (defaults live in `src/Ro3Emu.Server/appsettings.json` and `ServerOptions.cs`).
- Operational & build environment variables read by the codebase:
  - `RO3_CLIENT_DIR` — Path to RO3 PC client folder (`ROO_PC` / `Ragnarok3`) for building `ClientHooks`/`Loc` and client auto-discovery (`src/Ro3Emu.ClientHooks/Ro3Emu.ClientHooks.csproj`, `src/Ro3Emu.Setup.Core/ClientLocator.cs`).
  - `RO3EMU_HOME` — Overrides `RO3Emu.exe` home/data directory (`src/Ro3Emu.Setup.Core/SetupHome.cs`).
  - `Ro3Emu__*` / `Rathena__*` / `ASPNETCORE_ENVIRONMENT` / `DOTNET_ENVIRONMENT` — ASP.NET Core configuration overrides (e.g., `Ro3Emu__GmAccounts__0`, `Ro3Emu__Feedback__DiscordWebhookUrl`, `Rathena__Host`, `Rathena__LoginPort`, `Rathena__Pin`, `Rathena__Enabled`).
  - `RO3EMU_CHANNEL_SIGNING_KEY_FILE` or `RO3EMU_CHANNEL_SIGNING_KEY` — RSA-3072 private key PEM for signing `Ro3Emu.Patcher` channels (`src/Ro3Emu.ClientTools/SigningKeyLoader.cs`).
  - `BOT_ACCOUNT` / `BOT_PASS` — Credentials used by `src/Ro3Emu.BotCli/Program.cs` (e.g., testing against rAthena accounts without the Unity client).
  - `RO3_LAUNCH_PIPE_HANDLE` — Internal Windows anonymous pipe handle passed to `ro3.exe` by `src/Ro3Emu.ClientPatching/Launcher.cs`.
  - Diagnostic / tuning env vars: `RO3EMU_DB_SYNCHRONOUS` (`NORMAL` vs default `FULL` in `DbWriter.cs`), `RO3EMU_SNAPSHOT_VERIFY`, `RO3EMU_LOOPWAIT_DUMP`, `RO3EMU_MSG_COVERAGE`, `RO3EMU_SQL_CALLSITES`, `RO3EMU_OWNER_AUDIT`, `RO3EMU_DUMPTEX`, `RO3EMU_GRAPHICS_PRESET`, `RO3EMU_GRAPHICS_FPS_HUD`, `RO3EMU_AUTO_BENCHMARK`, `RO3EMU_RELEASES_URL`, `RO3EMU_LAUNCHER_UI`, `RO3EMU_LAUNCHER_PICK`.

**Secrets location:**
- No `.env` files exist in the repository.
- Runtime secrets are generated into `<DataDir>/` with owner-only filesystem permissions via `src/Ro3Emu.Server/Accounts/PrivateFiles.cs`: `gate_rsa_private.pem` (RSA-2048 gate key), `operator.token` (loopback operator bearer secret), and `ro3emu.db` (PBKDF2 password hashes, session tokens, TOTP secrets).
- Optional external secrets (`Ro3Emu:Feedback:DiscordWebhookUrl`, `Ro3Emu:OperatorToken`, `Rathena:Pin`) belong in untracked host config or environment variables.
- Patcher signing private keys (`RO3EMU_CHANNEL_SIGNING_KEY_FILE` / `--signing-key`) are explicitly rejected by `src/Ro3Emu.ClientTools/SigningKeyLoader.cs` if located inside a git repository or publish directory.

## Webhooks & Callbacks

**Incoming:**
- None from third-party services. Inbound HTTP endpoints serve the RO3 game client (`/sdk/login`, `/serverlist/v2/168/serverlist.json`, `/gift-card/use/v2`, `/ro3emu/gate-key.pem`, `/ro3emu/account/delete-role`), local operator tools (`/ro3emu/gm`, `/ro3emu/online`, `/ro3emu/reports`, `/ro3emu/metrics*`, `/ro3emu/shutdown`), and the web control panel on port `5381`.

**Outgoing:**
- Optional Discord channel webhook (`Ro3Emu:Feedback:DiscordWebhookUrl` → `https://discord.com/api/webhooks/...`), invoked asynchronously whenever a player submits an in-game bug report (`src/Ro3Emu.Server/Game/Social/FeedbackService.cs`).

---

*Integration audit: 2026-12-13*
