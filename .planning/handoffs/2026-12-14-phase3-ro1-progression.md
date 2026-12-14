# Handoff: Phase 3 — RO1 Progression (Packets, HybridProgression & Stat Allocation)

Status: pendente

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
