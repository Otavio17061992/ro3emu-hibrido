# Handoff: Phase 3 — RO1 Progression (Packets, HybridProgression & Stat Allocation)

Status: feito

## Fase e planos

- **Fase:** Phase 3 — RO1 Progression (`PROG-01`, `PROG-02`)
- **Planos (`**Executor:** claude`):**
  1. `.planning/phases/03-ro1-progression/03-01-PLAN.md` (Wave 1: verificação de A1–A4 em `C:\Ragnarok\2_Server\src\`, protocolo rAthena `PACKETVER 20200401`, `RathenaEvents`, `RathenaChar.JobLevel`, `RathenaPlayer` parsers + `RaiseStat` `0x00BB`)
  2. `.planning/phases/03-ro1-progression/03-02-PLAN.md` (Wave 2: `Ro1StatRules`, `IHybridProgression`, `HybridProgression`, `HybridSync` coalescido e isolamento fino em `CharacterService*` / `CharacterStatsService`)
- **Pesquisa de apoio:** `.planning/phases/03-ro1-progression/03-RESEARCH.md`

## Objetivo

Espelhar a progressão autoritativa do rAthena (nível Base/Job, EXP Base/Job, pontos de atributo, STR..LUK base+bônus, custos de aumento e atributos derivados ATK/MATK/DEF/MDEF/HIT/FLEE/CRIT/ASPD) no cliente RO3 (`5066`, `5067`, `31008`, `31048`, `31322`) sem que o `StatCalculator`/`StatsMemo` ou o SQLite `RoleProgress` do RO3 sobrescrevam os números do rAthena (`PROG-01`), e interceptar a distribuição de atributos no `Alt+A` (`31500` `AllocateAttrPoints`, além de recusar `31501` Reset e `31504` SwitchPlan com `FeatureUnavailable`) validando teto 99, sem redução e custo pré-renewal do RO1 antes de encaminhar `0x00BB` (`CZ_STATUS_CHANGE`) ao rAthena (`PROG-02`).

## O que já foi feito

- Fases 1 (`5/5`) e 2 (`3/3`) completas — 1.867/1.867 testes `Category!=Slow` verdes (commit `fa2461f`).
- Pesquisa e planejamento da Fase 3 (`03-RESEARCH.md`, `03-01-PLAN.md`, `03-02-PLAN.md`, `03-03-PLAN.md`) concluídos e commitados — hash do último commit: **`60b8845`** (`feat: add Phase 3 roadmap and execution plans for RO1 progression sync`).

## Pontos críticos já verificados nos planos (não regredir)

1. **Verificar suposições A1–A4 em `C:\Ragnarok\2_Server\src\` antes de codar `03-01`:**
   - **A1:** `enum _sp` em `src/map/map.hpp` (`SP_STATUSPOINT = 9`, `SP_BASELEVEL = 11`, `SP_USTR..SP_ULUK = 32..37`, `SP_ATTACK2 = 42`, `SP_MDEF1 = 47`, `SP_JOBLEVEL = 55`).
   - **A2:** offset de `joblevel` em `CHARACTER_INFO` (155 B em `0x099D`/`0x0B72`) em `src/common/packets.hpp` / `char_clif.cpp` (esperado `o + 24`). No login do mapa o rAthena **não** envia `SP_BASELEVEL`/`SP_JOBLEVEL` via `0x00B0`, então o nível inicial de Job precisa vir do `CHARACTER_INFO`.
   - **A3:** comportamento de `clif_parse_StatusUp` (`0x00BB`) e `pc_statusup` quanto ao byte `amount` (`1` por pacote em loop vs `amount = delta`).
   - **A4:** `effectId` do `0x019B` (`ZC_NOTIFY_EFFECT`: `0` Base Level Up, `1` Job Level Up).
2. **`0x0141` (`ZC_COUPLESTATUS`, 14 B):** `statusType` no offset 2 é `uint32` (4 bytes), seguido de `defaultStatus` (`int32` no offset 6) e `plusStatus` (`int32` no offset 10) — **não** `uint16`.
3. **Preservar `PlayerVitalsChangedEvent` e `HybridCombat.GetVitals`:** os testes da Fase 2 (`RathenaProtocolTests`, `HybridCombatTests`) dependem de `PlayerVitalsChangedEvent` / `TryParseParChangePacket` para `SpHp..SpMaxSp` e da transição de morte/revive no `HybridCombat`. Manter `SpHp..SpMaxSp` no caminho do `HybridCombat` e usar `StatParamChangedEvent` para os parâmetros de progressão.
4. **EXP bar vs toast de EXP (`5066` + `31322`):** `RoleBaseInfo` (`5066`) não tem `nextExp`; escalar `Exp`/`JobExp` proporcionalmente ao denominador do `BaseLvConfig`/`JobLvConfig` (`Ro1StatRules.ScaleExp`) para a barra exibir a porcentagem real do RO1, e enviar `31322 GetRewardNotify` (`ItemId.BaseExp = 100`, `ItemId.JobExp = 101`, `RewardType = { 1 }`) com o ganho **real não escalado** somente após o baseline inicial de login (`HasBaseExp`/`HasJobExp`, ignorando perda de EXP na morte).
5. **Isolamento do `CharacterStatsService` e SQLite:** nunca gravar progressão híbrida no SQLite `RoleProgress`. No topo de `CharacterStatsService.Sheet`, retornar `character.Hybrid?.BuildStats(session)` antes do `StatsMemo` e rodar `ApplyHpSp(session, hybrid)` em seguida. Manter `AttributeId.Speed (113)` em `RoleSessionService.DefaultSpeed` (`700`) e **manter `RoleBaseInfo.Career`** (mapeamento de classe fica para a Fase 6).
6. **Ratchets do `CodeShapeTests` e `HookOrderTests`:**
   - `CharacterService` está em ~2.365 / 2.500 linhas: manter as alterações em delegação mínima (`public IHybridProgression? Hybrid { get; set; }`, ~6–10 linhas líquidas) e zero novas dependências de construtor em `Game/`.
   - `HybridSync` passa de 11 → 12 dependências (`< 15` de `ManyDependencies`).
   - `characterService.Hybrid = progression` deve ser atribuído dentro de `HybridSync.Initialize()` **depois** de `if (!link.Enabled) return;`.
   - `CA1707` (sem underscores em identificadores), `CA1848` (`[LoggerMessage]`), `NumericStatIndexers = 0`, `NumericSendGameCalls = 0`, `MaxMethodLines = 80`.
7. **Segurança no Windows:** nunca matar processos abertos pelo usuário; se `Ro3Emu.Server.exe` estiver em uso, compilar com `-o obj/verify-03-01` / `-o obj/verify-03-02`.

## Arquivos envolvidos

- **Plano `03-01`:**
  - `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaEvents.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaLink.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`
- **Plano `03-02`:**
  - `src/Ro3Emu.Server/Rathena/Ro1StatRules.cs` *(novo)*
  - `src/Ro3Emu.Server/Game/Character/IHybridProgression.cs` *(novo)*
  - `src/Ro3Emu.Server/Rathena/HybridProgression.cs` *(novo)*
  - `src/Ro3Emu.Server/Rathena/HybridSync.cs`
  - `src/Ro3Emu.Server/Composition/CoreComposition.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterService.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterService.Sync.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterService.Progression.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterService.RoleOperations.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterInventoryService.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterStatsService.cs`
- **Resumos GSD:**
  - `.planning/phases/03-ro1-progression/03-01-SUMMARY.md`
  - `.planning/phases/03-ro1-progression/03-02-SUMMARY.md`

## Critério de pronto

1. Planos `03-01` e `03-02` executados na íntegra com commits separados em inglês curto e **sem `Co-Authored-By`**.
2. `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release` (ou `-o` se o exe do usuário estiver aberto) com **0 avisos e 0 erros**.
3. `dotnet test tests/Ro3Emu.Tests/Ro3Emu.Tests.csproj -c Release --filter "FullyQualifiedName~CodeShapeTests|FullyQualifiedName~HookOrderTests|FullyQualifiedName~RathenaProtocolTests|FullyQualifiedName~HybridBridgeTests|FullyQualifiedName~HybridCombatTests|FullyQualifiedName~CharacterTests|FullyQualifiedName~StatsMemoTests"` passando 100%.
4. `dotnet format whitespace` limpo nos arquivos alterados.
5. `03-01-SUMMARY.md` e `03-02-SUMMARY.md` criados (incluindo seção "Notes for 03-03" com assinaturas/contratos exatos para o Gemini escrever `03-03`), `.planning/ROADMAP.md` e `.planning/STATE.md` atualizados (`2/3`), e este arquivo atualizado para `Status: feito` com hash dos commits + o que foi confirmado em `C:\Ragnarok\2_Server\src\`.
6. Avisar o usuário: **"Pode voltar ao Gemini."** (o Gemini assumirá o Plano `03-03` com os testes automatizados de progressão e validação final da Fase 3).
# Handoff: Phase 3 — RO1 Progression (EXP, Levels, Stats & Alt+A Allocation)

Status: feito

## Fase e planos

- **Fase:** Phase 3 — RO1 Progression (`PROG-01`, `PROG-02`)
- **Planos (`**Executor:** claude`):**
  1. `.planning/phases/03-ro1-progression/03-01-PLAN.md` (Wave 1: pacotes rAthena `PACKETVER 20200401`, `JobLevel` do `0x099D`, `RathenaEvents`, `RaiseStat` `0x00BB` e 7 parsers puros)
  2. `.planning/phases/03-ro1-progression/03-02-PLAN.md` (Wave 2: `Ro1StatRules`, `IHybridProgression`, `HybridProgression`, `HybridSync` e hooks finos em `CharacterService` / `CharacterStatsService`)
- **Pesquisa de apoio:** `.planning/phases/03-ro1-progression/03-RESEARCH.md`

## Objetivo

Sincronizar a progressão autoritativa do rAthena (nível base/classe, EXP base/classe, atributos primários STR..LUK + bônus, pontos livres e atributos derivados ATK/MATK/DEF/MDEF/HIT/FLEE/CRIT/ASPD) com a interface do RO3 (`5066`, `5067`, `31008`, `31048`, `31322`) sem que o `StatCalculator`/`StatsMemo` ou o `RoleProgress` do SQLite sobrescrevam o rAthena, preservando 100% os vitais da Fase 2 (`HybridCombat.GetVitals`). E interceptar `31500` (`Alt+A`) validando teto 99, proibição de redução e custo pré-renewal do RO1 (`floor((v-1)/10)+2`) antes de encaminhar `0x00BB` ao rAthena (além de recusar `31501` e `31504` com `FeatureUnavailable`).

## O que já foi feito

- Fase 1 (5/5) e Fase 2 (3/3, `fa2461f`) concluídas e verificadas (1.867/1.867 testes verificados, 78/78 nas suítes híbridas e ratchets).
- Pesquisa e planejamento da Fase 3 verificados (**0 blockers** no `gsd-plan-checker`, warnings aplicados) — hash do último commit: **`b156ecc`** (`Plan phase 3 RO1 progression`).

## Pontos críticos já verificados nos planos (não regredir)

1. **Verificações no rAthena (`C:\Ragnarok\2_Server\src\`):** confirmar suposições A1–A4 no início do `03-01` (`enum _sp` em `map.hpp`, offset real de `joblevel` no `CHARACTER_INFO` `0x099D`, tratamento de `amount` em `clif_parse_StatusUp` no `clif.cpp`, e IDs de efeito de level-up no `0x019B`).
2. **Coexistência com a Fase 2:** manter `PlayerVitalsChangedEvent` (`SpHp`/`SpMaxHp`/`SpSp`/`SpMaxSp`), `TryParseParChangePacket`, `CharacterService.HybridVitals` e `CharacterStatsService.ApplyHpSp` 100% intactos; `RathenaChar(..., int JobLevel = 1)` com valor padrão para não quebrar testes existentes.
3. **`0x0141` (`ZC_COUPLESTATUS`):** `statusType` é `uint32` no offset 2 (14 B total), não `uint16`. `0x00BD` NÃO limpa `BonusStats[0..5]` já recebidos via `0x0141`.
4. **Barra de EXP (`5066`) vs floats (`31322`):** `5066` escala EXP proporcionalmente ao `BaseExpNeed`/`JobExpNeed` do RO3 para a barra ficar correta; `31322` envia o ganho real não-escalado (`ItemId.BaseExp=100`, `ItemId.JobExp=101`, `RewardType={1}`) — e nunca dispara `31322` no snapshot inicial de login! Avaliar wraparound de level-up (`curLv > st.LastBaseExpLevel`) **antes** de `ev.Value > st.BaseExp`.
5. **Reenvio forçado do `5067` (`BaseAttrSync`):** `AutoSync.Changes` retorna `null` quando o snapshot não mudou — chamar `s.Synced.Remove(CharacterService.BaseAttrSync)` antes de `character.SendStatPlanAsync(s)` em recusas de `31500` e em `0x00BC ok=0` (`ForceStatPlanResync`).
6. **Ratchets & `HookOrderTests`:** `CharacterService` está em ~2.365/2.500 linhas (+~8 linhas); zero novas dependências em `Game/`; `HybridSync` fica em 12/14 deps (< 15) e só liga `characterService.Hybrid = progression;` dentro de `if (!link.Enabled) return;`; constantes sem underscores (`CA1707`) e logs via `[LoggerMessage]` (`CA1848`); `AttributeId.Speed` sempre `RoleSessionService.DefaultSpeed` (nunca `SP_SPEED` 150).
7. **Segurança no Windows:** nunca encerrar processos do usuário (`Ro3Emu.Server` pode estar aberto); compilar com `-o obj/verify-03-01` / `-o obj/verify-03-02` se o exe estiver travado.

## Arquivos envolvidos

- **Plano `03-01`:**
  - `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaEvents.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaLink.cs`
- **Plano `03-02`:**
  - `src/Ro3Emu.Server/Rathena/Ro1StatRules.cs` *(novo)*
  - `src/Ro3Emu.Server/Game/Character/IHybridProgression.cs` *(novo)*
  - `src/Ro3Emu.Server/Rathena/HybridProgression.cs` *(novo)*
  - `src/Ro3Emu.Server/Rathena/HybridSync.cs`
  - `src/Ro3Emu.Server/Composition/CoreComposition.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterService.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterService.Sync.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterService.Progression.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterService.RoleOperations.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterInventoryService.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterStatsService.cs`
- **Resumos GSD:**
  - `.planning/phases/03-ro1-progression/03-01-SUMMARY.md`
  - `.planning/phases/03-ro1-progression/03-02-SUMMARY.md`

## Critério de pronto

1. Planos `03-01` e `03-02` executados na íntegra com commits separados em inglês curto e **sem `Co-Authored-By`**.
2. `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release` (ou `-o` se o exe do usuário estiver aberto) com **0 avisos e 0 erros**.
3. `dotnet test tests/Ro3Emu.Tests/Ro3Emu.Tests.csproj -c Release --filter "FullyQualifiedName~CodeShapeTests|FullyQualifiedName~HookOrderTests|FullyQualifiedName~RathenaProtocolTests|FullyQualifiedName~HybridBridgeTests|FullyQualifiedName~HybridCombatTests"` passando 100%.
4. `dotnet format whitespace` limpo nos arquivos alterados.
5. `03-01-SUMMARY.md` e `03-02-SUMMARY.md` criados (com seção "Notes for 03-03" listando qualquer ajuste de contrato), `.planning/ROADMAP.md` e `.planning/STATE.md` atualizados (`2/3`), e este arquivo atualizado para `Status: feito` com hash dos commits + resumo do que foi confirmado no rAthena.
6. Avisar o usuário: **"Pode voltar ao Gemini."** (o Gemini executará o Plano `03-03` para fechar a Fase 3).

## Resultado (Claude, 2026-12-14)

- **03-01** `f032e5d` — Read rAthena progression packets into hybrid events.
- **03-02** `7f9d8f0` — Mirror rAthena progression into RO3 stats and stat allocation.
- Build Release 0 avisos; filtro do handoff + `Character`: 99/99 (34 ignorados por dados do cliente); `Category!=Slow` 1867/1867; `dotnet format whitespace` limpo.
- **Confirmado no rAthena (`C:\Ragnarok\2_Server\src`):**
  - A1 `map.hpp enum _sp`: todos os valores batem (o rAthena chama 41/42 de `SP_ATK1`/`SP_ATK2`).
  - A2 `common/packets.hpp CHARACTER_INFO`: `int32 joblevel` em **o+24** (exp e jobexp são int64).
  - A3 `pc_statusup` **aceita amount > 1** (limitado ao que cabe; custo tudo-ou-nada). Sucesso: 0x00BE, 0x00B0 SP_STATUSPOINT, 0x00BC ok=1; falha: 0x00BC ok=0.
  - A4 `e_notify_effect`: 0 = base level up, 1 = job level up (0x019B).
  - EXP vem por **0x0ACB** (int64); ordem do level-up: SP_BASELEVEL → SP_BASEEXP → SP_NEXTBASEEXP. Custo pré-renewal `1 + (v+9)/10` = `floor((v-1)/10)+2`, teto 99 (`player.conf`).
- Desvio: o 31500 manda um 0x00BB por atributo com a quantidade toda (não um por ponto), para não estourar o canal de saída (128). Detalhes em `03-02-SUMMARY.md`.

## Adendo (correções ao vivo depois do 03-02)

- `a86d81b` — rastreio de diagnóstico em `<DataDir>/rathena/hybrid-progression.log` (5066/5067/0x00BD/publish); 31500 só limita a 99 o atributo que sobe (um personagem com atributo > 99 não trava mais a distribuição dos outros).
- `6ca6239` — mapas com calibração fraca (`ok: false` mas com `sceneEntry`, hoje só `izlude`) são seguidos (warp, portais, caminhada); só os calibrados suprimem spawns/NPCs do RO3.
- `17bfe7f` — chat do RO3: linha começando com `@` vai ao rAthena como CZ_REQUEST_CHAT 0x00F3 (`"<nome exato do rAthena> : <linha>"`); respostas 0x008E / 0x02C1 voltam como aviso (`GmCommands.ReplyAsync`). `ChatService.HybridCommand`, `HybridSync` com 13 deps. Teste: `RathenaProtocolTests.ChatReplyPacketsCarryRathenaAnswersAndRefuseOthers`.
- `5bb885f` — 5067: `UsedAttrPoints` precificado pela tabela do RO3 (`CharacterService.StatCost`) e `AllAttrPoints = StatusPoints + isso`, porque o painel mostra "restantes" = all − custo RO3; assim mostra os pontos livres reais do rAthena. "Pts. exigidos" e o "+" continuam com custos do RO3 (cliente); o servidor valida pelo RO1 e recusa com resync.
- **Para o 03-03:** cobrir os quatro pontos acima (em especial o 5067 com `AllAttrPoints`/`UsedAttrPoints` e o encaminhamento de `@`).
- `b4e2535` — `RathenaCredentialStore`: o login rAthena de cada conta fica em `<DataDir>/rathena/credentials.bin` (AES-GCM, chave em `credentials.key`), porque depois de reiniciar o servidor o cliente entra com o token SDK salvo e sem senha.
- `fc83862` — 31029 (lock) de um mob vivo fora de alcance já faz o personagem rAthena andar até ele (`RathenaPlayer.Approach`, sem atacar; segura os relatórios do RO3 perto do alvo por 2 s). Testes em `HybridLinkTests`.
- Calibração: `izlude` recalibrado para offset (0,31), match 0.69, `ok: true` (busca ampliada para ±60) em `ro3emu-hibrido-data/rathena/map_calibration.json` e na cópia do bridge.
