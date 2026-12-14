# Handoff: Phase 2 — RO1 Combat (Packets, HybridCombat & Death/Respawn)

Status: pendente

## Fase e planos

- **Fase:** Phase 2 — RO1 Combat (`COMB-01`, `COMB-02`, `COMB-03`)
- **Planos (`**Executor:** claude`):**
  1. `.planning/phases/02-ro1-combat/02-01-PLAN.md` (Wave 1: protocolo rAthena `PACKETVER 20200401`, `RathenaEvents`, `RathenaPlayer` ataque/respawn/`AttackHoldMs`)
  2. `.planning/phases/02-ro1-combat/02-02-PLAN.md` (Wave 2: `IHybridCombat`, `HybridCombat`, `HybridWorldMirror` HP/morte/cadáver, `HybridSync` e hooks finos em `Game/`)
- **Pesquisa de apoio:** `.planning/phases/02-ro1-combat/02-RESEARCH.md`

## Objetivo

Fazer o ataque normal do jogador nos monstros espelhados do rAthena (ex.: Poring/Lunatic/Fabre/Pupa no `prt_fild08`) funcionar com as regras do RO1: interceptar `31029`/`31102`/`31124` sem cair no *"Alvo inválido"* (`3022`) e mandar `0x0437` ao rAthena (`02-01`), traduzir `0x08C8` (incluindo `damage2` de dual-wield, miss, crit e ignorando sit/stand/pickup `1/2/3`), `0x0977` (barra de HP com `101`+`2000`) e `0x0080` tipo `1` (morte + cadáver atrasado) em `31100`/`31101`/`31048`/`31049`/`31037`, e sincronizar dano sofrido, morte e renascer (`31013` → `0x00B2` → `0x0091` + `0x00B0`/`0x0148`) sem o combate/regen nativo do RO3 interferir (`02-02`).

## O que já foi feito

- Fase 1 completa (`5/5`) + correções ao vivo do portal sul (`5bc40d4`, `186c173`) e tecla F1 (`5bc40d4`) — 1.840/1.840 testes `Category!=Slow` verdes.
- Pesquisa e planejamento da Fase 2 (`02-RESEARCH.md`, `02-01-PLAN.md`, `02-02-PLAN.md`, `02-03-PLAN.md`) verificados (**PASS** no `gsd-plan-checker`) — hash do último commit: **`034f74c`** (`Plan phase 2 RO1 combat`).

## Pontos críticos já verificados nos planos (não regredir)

1. **`CombatService*.cs` está em 2.490 / 2.500 linhas** (só 10 linhas de margem no `CodeShapeTests.NoGameClassExceeds2500Lines`!). Por isso o `02-02` usa `Game/Combat/IHybridCombat.cs` + **uma única propriedade** `public IHybridCombat? Hybrid { get; set; }` em `CombatService.cs` (+4 a +8 linhas líquidas, ficando `<= 2.498 <= 2.500`) e zero novas dependências de construtor em `Game/`.
2. **`CA1707` (zero underscores):** `public static class RathenaEvents` define `SpHp = 5`, `SpMaxHp = 6`, `SpSp = 7`, `SpMaxSp = 8` (citando `// SP_HP` etc. nos comentários) e `IsCombatAction(byte)`.
3. **Corrida do `WalkReq { BStop = true }` (~13 ms após `31102`):** `AttackHoldMs` (600 ms) em `RathenaPlayer.FollowRo3` usando `TimeProvider` passado pelo `RathenaLink` (determinístico sob `FakeTimeProvider` nos testes `02-03`!), mais `ShouldSuppressWalkForAttackHold`.
4. **`31124` (`SkillInterruptReq`):** `HybridCombat.TryInterruptAsync` precisa responder `SkillInterruptResp { IsInterruptSucc = hadActive }` e encaminhar `req.NxtSkill` para `TryCastAsync` (troca de alvo no meio do ataque).
5. **Respawn no mesmo tick (`0x00B0 SpHp > 0` + `0x0091`):** `HybridSync.Drain` calcula `warpPending` nos eventos do tick antes de aplicar vitals/revive, seta `session.Dead = false` e `PendingReviveClear = warpPending || session.SceneLoading`, garantindo `30112 { BDead = false }` após `30005 SceneLoaded` no mapa destino.
6. **`CharacterStatsService.ApplyHpSp`:** atualizar também `sheet.Base[MaxHp]` e `sheet.Base[MaxSp]` quando `HybridVitals` sobrescrever; e chamar `combat.Clear(account)` em `PlayerDisconnectedEvent`.
7. **Verificações no rAthena (`C:\Ragnarok\2_Server\src\map\`):** confirmar suposições A1–A4 (`clif_shuffle.hpp` para `0x0437` 7B, `e_damage_type` no `0x08C8`, `SP_*` no `0x00B0`, sequência de `pc_dead`/`pc_respawn` no `0x00B2`/`0x00B3`/`0x0148`).
8. **Segurança no Windows:** nunca matar processos abertos pelo usuário; se `Ro3Emu.Server.exe` estiver rodando, compilar com `-o obj/verify-02-01` / `-o obj/verify-02-02`.

## Arquivos envolvidos

- **Plano `02-01`:**
  - `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaEvents.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaLink.cs`
- **Plano `02-02`:**
  - `src/Ro3Emu.Server/Game/Combat/IHybridCombat.cs` *(novo)*
  - `src/Ro3Emu.Server/Rathena/HybridCombat.cs` *(novo)*
  - `src/Ro3Emu.Server/Rathena/HybridWorldMirror.cs`
  - `src/Ro3Emu.Server/Rathena/HybridSync.cs`
  - `src/Ro3Emu.Server/Game/Combat/CombatService.cs`
  - `src/Ro3Emu.Server/Game/Core/WorldCoreService.Revive.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterService.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterStatsService.cs`
  - `src/Ro3Emu.Server/Composition/CoreComposition.cs`
- **Resumos GSD:**
  - `.planning/phases/02-ro1-combat/02-01-SUMMARY.md`
  - `.planning/phases/02-ro1-combat/02-02-SUMMARY.md`

## Critério de pronto

1. Planos `02-01` e `02-02` executados na íntegra com commits separados em inglês curto e **sem `Co-Authored-By`**.
2. `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release` (ou `-o` se o exe do usuário estiver aberto) com **0 avisos e 0 erros**.
3. `dotnet test tests/Ro3Emu.Tests/Ro3Emu.Tests.csproj -c Release --filter "FullyQualifiedName~CodeShapeTests|FullyQualifiedName~HookOrderTests|FullyQualifiedName~RathenaProtocolTests|FullyQualifiedName~HybridBridgeTests"` passando (incluindo `NoGameClassExceeds2500Lines` com `CombatService <= 2500`!).
4. `dotnet format whitespace` limpo nos arquivos alterados.
5. `02-01-SUMMARY.md` e `02-02-SUMMARY.md` criados, `.planning/ROADMAP.md` e `.planning/STATE.md` atualizados (`2/3`), e este arquivo atualizado para `Status: feito` com hash dos commits + resumo curto do que foi confirmado no `clif.cpp`/`clif_shuffle.hpp` e qualquer detalhe de contrato relevante para o Gemini escrever `02-03`.
6. Avisar o usuário: **"Pode voltar ao Gemini."** (o Gemini assumirá o Plano `02-03` com os testes automatizados de combate e validação final da Fase 2).
