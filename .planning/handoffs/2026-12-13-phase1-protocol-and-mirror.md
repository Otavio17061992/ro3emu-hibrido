# Handoff: Phase 1 — Protocol Hardening, PACKETVER 20200401 Unit Parsing & GameLoop AOI Mirror

Status: feito

## Fase e planos

- **Fase:** Phase 1 — Monsters & NPCs in 3D (+ Bridge Hardening)
- **Planos (`**Executor:** claude`):**
  1. `.planning/phases/01-monsters-and-npcs/01-01-PLAN.md` (`BRDG-01`, `UNIT-01`)
  2. `.planning/phases/01-monsters-and-npcs/01-03-PLAN.md` (`BRDG-02`, `BRDG-03`, `UNIT-02`)
- **Pesquisa de apoio:** `.planning/phases/01-monsters-and-npcs/01-RESEARCH.md`

## Objetivo

Endurecer o framing/EOF TCP do rAthena (`RoConnection`, `RoPacketTable` por instância) e corrigir o parsing de pacotes de unidade `PACKETVER 20200401` (`0x09FE`, `0x09FF`, `0x09FD`, `0x0080`, `0x0086`, `0x0088`, `0x0095`/`0x0195`/`0x0A30`/`0x0ADF`) emitindo `RathenaEvent` imutáveis em fila lock-free (`01-01`). Em seguida, drenar esses eventos no `GameLoop` via `HybridSync : IGameTicker`, remover o `static` `SessionRegistry.AccountGone` e espelhar monstros e NPCs do rAthena por sessão no RO3 (`31037`, `31081`, `31014`, `Scene.Loaded`/`Resync`) usando o namespace disjunto `HybridUid` `(1L << 50) | (1L << 49)` (`01-03`).

## O que já foi feito

- Onboarding completo e mapa do código (`.planning/codebase/*`, `add6878`).
- Pesquisa e planejamento verificado (PASS) dos 5 planos da Fase 1 (`d1c9e70`).
- **Plano `01-02` (`UNIT-04`, Gemini) concluído e commitado** — hash do último commit: **`08b2f9f`** (`Add RO1 to RO3 monster and NPC model mapping table`).
  - `src/Ro3Emu.Server/Rathena/HybridModelMap.cs` já está pronto com 201 monstros e 54 NPCs verificados, `IsHiddenNpc`, `ResolveMonster`, `ResolveNpc`, `CleanNpcName` e `Load(string dataDir, ILogger? log = null)`.
  - `dotnet build -c Release` (0 warnings) e `HybridModelMapTests` + `HookOrderTests` (35 passed) verdes.

## Notas importantes verificadas antes do handoff

- Confirmar os 3 pontos `[ASSUMED]` em `C:\Ragnarok\2_Server\src\map\` (`clif.cpp` `clif_move` para `0x0086`, `enum e_objecttype` e `path.hpp` direção `0..7`) durante o `01-01`.
- Dividir `RathenaPlayer.ConnectAsync` (111 linhas) abaixo de 80 linhas no `01-01` (um dos dois métodos que quebraram `CodeShapeTests.MethodsOver80LinesOnlyGoDown`; o segundo, `SdkEndpoints.Map`, será corrigido pelo Gemini no `01-04`).
- `CoreComposition.AddCoreInfrastructure` recebe `ServerOptions options` (usar `options.DataDir`, não `options.Value.DataDir`).
- `HybridSync.Initialize()` deve retornar imediatamente se `!link.Enabled` (preservando `HookOrderTests`), e `HybridSync.OnAccountGone` deve lidar com shutdown quiesced do `GameLoop` sem lançar `InvalidOperationException`.
- Em `01-03`, armazenar `MirroredUnit` sob `at.Scene` mesmo quando `at.Scene != session.SceneEntry` (para não perder unidades pós-warp `0x0091` que chegam antes do `ApplyWarpAsync`), e só enviar `31037`/`31081` ao vivo quando `at.Scene == session.SceneEntry && !session.SceneLoading && session.ReceivesMessages`.
- Nunca parar programas do usuário; se o servidor híbrido estiver aberto travando `bin/Release`, compilar com `-o obj/verify-01-01` / `-o obj/verify-01-03`.

## Arquivos envolvidos

- **Plano `01-01`:**
  - `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaEvents.cs` *(novo)*
  - `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaLink.cs`
- **Plano `01-03`:**
  - `src/Ro3Emu.Server/Rathena/HybridUid.cs` *(novo)*
  - `src/Ro3Emu.Server/Rathena/HybridWorldMirror.cs` *(novo)*
  - `src/Ro3Emu.Server/Rathena/HybridSync.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaLink.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`
  - `src/Ro3Emu.Server/Game/Core/SessionRegistry.cs`
  - `src/Ro3Emu.Server/Composition/CoreComposition.cs`
- **Resumos GSD:**
  - `.planning/phases/01-monsters-and-npcs/01-01-SUMMARY.md`
  - `.planning/phases/01-monsters-and-npcs/01-03-SUMMARY.md`

## Critério de pronto

1. Planos `01-01` e `01-03` executados na íntegra com commits separados em inglês curto e **sem `Co-Authored-By`**.
2. `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release` (ou `-o` se o exe estiver aberto) com **0 avisos e 0 erros**.
3. `dotnet test tests/Ro3Emu.Tests/Ro3Emu.Tests.csproj -c Release --filter "FullyQualifiedName~HookOrderTests|FullyQualifiedName~HybridModelMapTests"` passando e `RathenaPlayer.ConnectAsync` fora de `CodeShapeTests.MethodsOver80LinesOnlyGoDown`.
4. `dotnet format whitespace --folder` sem pendências.
5. `01-01-SUMMARY.md` e `01-03-SUMMARY.md` criados, `.planning/ROADMAP.md` e `.planning/STATE.md` atualizados (`3/5`), e este arquivo atualizado para `Status: feito` com hash dos commits + resumo curto do que mudou e do que foi verificado no `clif.cpp`/`path.hpp`.
6. Avisar o usuário: **"Pode voltar ao Gemini."** (o Gemini assumirá os Planos `01-04` e `01-05`).

## Resultado (Claude, 2026-12-13)

- **Commits:** `d8da8c6` (Plano `01-01`: Harden rAthena framing and parse PACKETVER 20200401 unit packets) e `a3261b9` (Plano `01-03`: Mirror rAthena monsters and NPCs on the game loop), ambos sem `Co-Authored-By`.
- **O que mudou:**
  - `RoPacketTable` agora é por instância.
  - `RoConnection` lança exceção em EOF, em ID desconhecido e em tamanho `< 4`, e usa um buffer reaproveitável.
  - `0x09FE`/`0x09FF`/`0x09FD` são lidos com os cabeçalhos reais (83/84/90 bytes); nomes curtos antes eram descartados.
  - `RathenaEvent` em `ConcurrentQueue`, e os envios saem em ordem por um `Channel<byte[]>`.
  - `ConnectAsync` foi dividido.
  - `HybridSync` virou `IGameTicker` e drena os eventos no `GameLoop`.
  - `HybridWorldMirror` espelha os monstros/NPCs por sessão, guarda durante o `SceneLoading` e reenvia no `Loaded`/`Resync`.
  - IDs: `HybridUid` `(1L<<50)|(1L<<49)`.
  - `AccountGone` é de instância e chamado fora do lock.
  - `Ro3Walked` calibra pelo mapa do personagem.
  - Warp no mesmo mapa durante o carregamento fica pendente; o Y vem do chão do destino.
- **Verificado no rAthena:**
  - `path.hpp`: direção 0=norte, sentido anti-horário (1 NO, 2 O ... 7 NE), então face RO3 = `((8-dir)&7)*45`.
  - `clif_bl_type`: PC 0x0, mob 0x5 (0xD/0xE), NPC 0x6, NPC com sprite de mob 0xC.
  - **`0x0086` está comentado em `packets.hpp`:** a caminhada chega como `0x09FD`, e o espelho trata `0x09FD` de unidade conhecida como caminhada.
  - `maxHP`/`HP` vêm `-1` quando o mob não está ferido; usamos 100/100 de fallback.
- **Verificação:**
  - Build Release: 0 avisos, 0 erros.
  - `HookOrderTests` + `HybridModelMapTests`: 35 ok.
  - Suíte `Category!=Slow`: 1816 ok, 1 falha esperada, `MethodsOver80LinesOnlyGoDown` em 66/65. Agora é só por causa de `SdkEndpoints.Map` (90 linhas), que é do Plano `01-04`; `RathenaPlayer.ConnectAsync` saiu da lista.
  - `dotnet format whitespace --folder`: nenhuma mudança de conteúdo. Neste checkout ele reescreve só as quebras de linha de ~20 arquivos não relacionados (`git diff` vazio), o que já acontecia antes; foram restaurados.
- **Não testado ao vivo** com o cliente RO3 + rAthena. Primeiro teste manual sugerido: entrar em `prt_fild08` e ver Poring/Lunatic/Fabre/Pupa aparecerem, andarem e sumirem.
