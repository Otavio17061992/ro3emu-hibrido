# Handoff: Phase 2 — RO1 Combat (Packets, HybridCombat & Death/Respawn)

Status: feito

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

## Resultado (Claude)

- **Commits:**
  - `25001c6`: plano `02-01`, protocolo.
  - `95e5389`: plano `02-02`, HybridCombat e ganchos.
  - Os resumos estão em `.planning/phases/02-ro1-combat/02-01-SUMMARY.md` e `02-02-SUMMARY.md`.
- **Conferido no rAthena** (`defines_pre.hpp`: `PACKETVER 20200401` + `PRERE`):
  - `clif_shuffle.hpp`: depois de 20180307 não há embaralhamento. `0x0437` é `clif_parse_ActionRequest` (7 B: alvo no offset 2, ação no 6) e `0x035F` é andar. A ação aceita é `0` (um golpe) ou `7` (`DMG_REPEAT`, contínuo).
  - `packets.hpp`, `0x08C8`: 34 B, offsets iguais aos do plano, `div` em uint16. Errar o golpe chega como `DMG_NORMAL` com dano 0. `e_damage_type` vai de 0 a 14 (12 `DMG_TOUCH`, 14 `DMG_SPLASH_ENDURE`).
  - `map.hpp`: `SP_HP 5`, `SP_MAXHP 6`, `SP_SP 7`, `SP_MAXSP 8`.
  - **Morte:** `status_damage` chama `clif_clearunit_area(CLR_DEAD)`, que envia `0x0080` tipo 1 para AREA, incluindo o próprio jogador, junto com `0x00B0` HP 0.
  - **Renascer:** `0x00B2` tipo 0 chama `pc_respawn`. Ele cura (`0x00B0` HP > 0) e depois teleporta com `pc_setpos` (`0x0091`).
  - `0x0148` só vem quando o teleporte falha. `0x00B3` é da seleção de personagem, não do renascer.
  - `0x0977` só é enviado com `monster_hp_bars_info` ligado.
- **O que mudou em relação ao plano:**
  - O `CombatService` já estava em 2.499 linhas, não 2.490. A interceptação do `31013` foi para `WorldMessages.ReliveAsync`, e a classe fechou em 2.500 de 2.500 (teste verde).
  - Os vitais são aplicados na hora dentro do `Drain`, que devolve um `HybridLifeChange`. A publicação (`HybridCombat.PublishAsync`) é postada depois do batch e antes do warp.
  - Ao renascer, a publicação é imediata quando o mapa não está carregando, e `PendingReviveClear` reenvia `30112 BDead=false` no `Scene.Loaded`. Assim o renascer no mesmo mapa, que não tem carregamento, também funciona.
- **Verificação:**
  - Build Release: 0 avisos de C#, 0 erros.
  - CodeShape, HookOrder, RathenaProtocol e HybridBridge: 51/51.
  - `Category!=Slow`: 1838 aprovados e 2 instáveis que passam quando rodados sozinhos.
  - `dotnet format`: limpo.
  - Ainda não foi testado ao vivo no jogo.
- **Para o Gemini (`02-03`):** os contratos de teste estão em "Notes for 02-03" no `02-02-SUMMARY.md`.

### Correção após teste ao vivo

O personagem às vezes ia até o monstro e não atacava. A trava de 600 ms deixava passar posições do RO3 que viravam `0x035F`, e em `unit.cpp` o `unit_walktoxy` com flag 4 chama `unit_stop_attack`, cancelando o ataque.

A trava agora é ligada ao alvo, sem tempo:
- Durante o ataque contínuo, "parei" nunca vai ao rAthena, nem andar a até 4 células do monstro.
- Só andar para longe cancela o ataque.

### Segunda correção: o boneco chegava ao monstro e ficava parado

Causa: em `unit.cpp` `unit_attack_timer_sub`, quando o jogador está fora do alcance, o rAthena não anda até o alvo. Ele envia `0x0139` (`clif_movetoattack`) e deixa o cliente andar.

Correção: agora `RathenaPlayer.ChaseTarget` faz o papel do cliente do RO1. Ao receber `0x0139` do alvo atacado, envia `0x035F` até a célula do alvo e repete `0x0437`; o `unit_attack` guarda isso como step action e ataca quando chega ao alcance. As repetições têm um intervalo mínimo de 300 ms (`ChaseIntervalMs`).

Para o `02-03`: o FakeRathenaServer ainda não registra o `0x0437` que recebe. O teste deve verificar que, depois de um `0x0139`, chegam `0x035F` (célula do alvo) e `0x0437`.

### Terceira correção: resposta mais rápida

Três mudanças:
- **Leitura imediata:** `RathenaPlayer.EventsWaiting` → `RathenaLink.EventsWaiting` → `HybridSync.OnEventsWaiting`. O leitor avisa o loop uma vez, e `AckEvents` no início do `Drain` rearma o aviso. O loop drena na hora (`PostRuntime`), sem esperar o tick de até 50 ms; o tick continua como reserva.
- **Andar e atacar juntos:** `Attack()` já envia `0x035F` antes do `0x0437` quando o alvo está além do alcance. O alcance vem do `0x013A` `ZC_ATTACK_RANGE`, padrão 1. Assim não se espera o `attackabletime` e o `0x0139` do rAthena.
- **Bug antigo:** a drenagem imediata revelou um bug que o atraso escondia: o `Scene.Leaving` do login apagava os monstros já recebidos para a cena de destino. `OnSceneLeavingAsync` agora mantém a cena do mapa atual do personagem no rAthena.
