# Handoff: Perseguição contínua de monstros em movimento no cliente 3D (RO3)

Status: feito (Claude, commit 5799963; falta conferir ao vivo)

## Contexto e problema observado ao vivo
Quando o jogador clica em um monstro no modo híbrido e o monstro muda de posição logo depois (ex.: `orcsdun01` `14:35:45`–`14:35:47` em `hybrid-timing.log`), o personagem 3D no cliente RO3 para de andar e **não persegue** o monstro até a nova posição.

## O que o Gemini já corrigiu (commits no `main`)
1. **`828b221`** (`Fix rAthena position desync with stepped walks, hitlock tracking, and speed sync`):
   - Saltos `0x035F` limitados a `<= 12` células (abaixo de `OFFICIAL_WALKPATH = 14` e `client.conf max_walk_path = 17`), espiral em células rejeitadas, interpolação real no `0x0087`, congelamento de posição em hitlock (`0x08C8` sem `0x0088`), `HybridSync.Tick` proativo e `SP_SPEED` sincronizado.
2. **`115168b`** (`Cap hybrid RO3 walk speed below 875 run-animation threshold`):
   - `Ro1StatRules.WalkSpeedToRo3` limitado a `<= 850` (abaixo do limiar `875` de corrida do RO3 que travava a animação em pose de ataque).
3. **`cc33e24`** (`Chase moving monsters toward destination and redirect mid-stride`):
   - `RathenaPlayer.TargetCell(unit)` usa `(ToX, ToY)` quando o mob está andando (`0x09FD`/`0x0086`) em vez da célula antiga `(X, Y)`.
   - `OnAttackTargetMoved` redireciona imediatamente `ChaseTarget` quando `_attackTarget` se move (`0x09FD`/`0x0086`/`0x0088`), sem esperar `0x0139`.
   - `IsAttackHolding` impede `TickFollow` de puxar o boneco do rAthena de volta enquanto uma perseguição/ataque em alvo vivo está ativa.

## O que falta (escopo especialista do Claude — cliente Unity/xLua + protocolo `31102`/`0x0139`)
Fazer o **personagem 3D na tela do cliente RO3** continuar andando/perseguindo o monstro travado (`31029`) quando o monstro sai do alcance antes ou entre golpes — exatamente como no RO1 clássico:

1. **Inspecionar no Lua do cliente (`C:\Games\Ragnarok3`)** como o cliente trata:
   - Clique em monstro / ataque normal em modo clássico (`ClickNormalAttack` / `EFixSkillChaseTypePC` / `EChaseDistanceTypePC` / `LC_Skill_Function` / `LC_AutoAttack` / `LC_Scene_Sync`).
   - Resposta `CastSkillRsp { Result = ErrorCodes.SkillDistance }` em `31102` vs `SkillEndNotify` (`31103`, `SkillEndType.Interrupted` / `LockerInvalid`) vs `0x0139`: descobrir se devolver `ErrorCodes.SkillDistance` (quando o alvo espelhado está além do alcance corpo-a-corpo no `31102`) faz o cliente perseguir automaticamente **sem** spam de toast de erro, OU se um hook leve em `Ro3Emu.ClientHooks` deve manter a caminhada do jogador local atrás do `LockTarget` híbrido enquanto ele estiver vivo e fora de alcance (parando assim que o jogador clicar no chão, trocar de alvo, ou o mob morrer).
2. **Garantir simetria entre cliente 3D e servidor:**
   - Se o cliente RO3 perseguir o mob no 3D, os `WalkReq` dele seguem o mob junto com o rAthena — mantendo os dois servidores na mesma célula e o boneco 3D colado no mob durante toda a luta!
   - Não quebrar servidores não-híbridos (`!HybridActive` mantém comportamento original 100% intacto) nem os testes existentes (`HybridCombatTests`).

## Arquivos prováveis
- `src/Ro3Emu.Server/Rathena/HybridCombat.cs` (e/ou `HybridSync.cs` se `0x0139` enviar feedback ao cliente)
- `src/Ro3Emu.ClientHooks/` (se precisar de hook Lua para chase contínuo no cliente + rebuild de `prebuilt/client/Ro3Emu.ClientHooks.dll` e `source.sha256`)

## Critério de pronto
1. Ao clicar em um monstro andando em `prt_fild08` ou `orcsdun01`, se o monstro mudar de posição durante a aproximação ou entre ataques, o personagem 3D continua perseguindo até encostar e bater nele (sem parar no lugar antigo).
2. Clicar no chão para andar para longe cancela a perseguição imediatamente.
3. Build Release sem avisos (`Ro3Emu.Server` + `Ro3Emu.ClientHooks`), `HybridCombatTests` + `CodeShapeTests` + `HookOrderTests` + `dotnet format whitespace` verdes.
4. Atualizar este handoff para `Status: feito` com o hash do commit.

## Resultado (Claude, 5799963)
- **Cliente (`HybridChase.cs`, chamado em `UiTweaks.Tick`):** o RO3 só aperta o ataque normal uma vez por clique
  (`LC_Actor_ControlMove.HandleColliderBase` -> `Battle.RJ_onClickSkill {iSkillId = CurrentNormalAttackSkillId, bOnlyClick = true}`).
  A perseguição dele (componente `LockTarget`, em `CheckSkillPreSendToServerByTarget`) só existe dentro desse aperto.
  O hook aperta de novo enquanto:
  - o alvo selecionado é um mob híbrido vivo;
  - ele está além do alcance (`GetSkillCastingRang` + `m_fModelDamageRadius`);
  - o jogador está parado.

  O RO3 então anda até o mob e manda o 31102.
  - Andar por conta própria (movendo sem `LockTarget` e sem skill) ou trocar de alvo cancela.
  - Um novo ataque no mob rearma.
  - Desiste após 3 apertos sem efeito (mob fora do alcance de perseguição).
- **Servidor (`RathenaPlayer.FollowRo3`):** um passo do RO3 que *aproxima* do alvo não conta mais como "andar para longe".
  Antes, o raio estreitado fazia a perseguição de um mob que fugiu encerrar o 0x0437.
  - Teste: `HybridCombatTests.ChasingAMobThatRanOffKeepsTheAttack`. Ele falha sem a correção.
- Não usei `ErrorCodes.SkillDistance` no 31102: o cliente já mede o alcance e persegue sozinho antes de enviar.
