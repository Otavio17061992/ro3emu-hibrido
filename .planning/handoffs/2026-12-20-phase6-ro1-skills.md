# Handoff: Phase 6 — RO1 Skills, Hotbar, Casting & Ground Effects (`06-02`, `06-03`, `06-04`)

Status: pendente

## Fase e planos
- **Fase:** `06-ro1-skills` (`SKIL-01`, `SKIL-02`)
- **Pesquisa:** `.planning/phases/06-ro1-skills/06-RESEARCH.md`
- **Resumo Wave 1:** `.planning/phases/06-ro1-skills/06-01-SUMMARY.md`
- **Planos deste handoff (executar em ordem):**
  1. `.planning/phases/06-ro1-skills/06-02-PLAN.md` (Wave 2 — Verificar `A1`–`A4` no rAthena + `RoPacketTable.ManualSkills` + 18 opcodes S→C / 16 eventos + `RathenaPlayer.Skills.cs` + seams inertes em `SkillService.Hybrid`, `HybridTickBatch` e `SkillCastingService`)
  2. `.planning/phases/06-ro1-skills/06-03-PLAN.md` (Wave 3 — `HybridCombat` seams + `HybridLooks` `A4` self-buffs & `TryClaimGlow` simétrico + `HybridSkills*` (`5025` bijective `WhellSkills[1..6]`, `skill_bars.json`, `77024`/`77023`, `31102`/`31124`, visuais `0x0B1A`..`0x011C` e ground units `0x09CA`/`0x0120`) + `HybridBridges` (7 deps), `HybridSync` (11 deps) e `CoreComposition`)
  3. `.planning/phases/06-ro1-skills/06-04-PLAN.md` (Wave 4 — Verificar `A5`–`A8` ao vivo + `Ro3Emu.ClientHooks` (`ServerImAdapter` `77023`/`77024`, `HybridSkillGuard` + `LuaPatches`, `Ro1SkillUi` reutilizando o raycast blocker de `Ro1NpcUi.Host` + `0x011C` Warp Picker, rebuild de `prebuilt/client/Ro3Emu.ClientHooks.dll` + stamp) + teste ao vivo em Prontera/`prt_fild08`)

## Objetivo
Implementar a ponte completa de skills ativas do RO1 pre-renewal: sincronizar a lista autoritativa do rAthena (`0x010F` + `SP_SKILLPOINT`) na janela `Alt+S` (`Ro1SkillUi` via `77023`/`77024`) e na barra superior do `Ro1Layout` (`5025` `WhellSkills[1..6]` bijectivos sem gravar `RoleProgress.Skills` em SQLite), rotear casts `31102` (alvo, solo, self, suporte) e interrupções `31124` para `0x0438`/`0x0366`, e renderizar tempo de cast (`0x0B1A` → `31100`), cancelamento (`0x01B9` → `31103`), projéteis/hits/knockback (`0x01DE`/`0x0115` → `31120`/`31101`), curas/buffs (`0x09CB`/`0x0A27` com dedup de brilho via `HybridLooks.TryClaimGlow`), AoE e células de solo persistentes (`0x0117`, `0x09CA`/`0x0120` → `31037` `EntityType = 4`), cooldowns (`0x043D`/`0x043E`/`0x0985` → `31113`), falhas (`0x0110`) e seletor de mapa de Teleport/Warp Portal (`0x011C` → `0x011B`).

## O que já foi feito (Gemini)
- **Commit latência TCP:** `87e3f24` (`Enable TCP NoDelay on rAthena connections` — `new TcpClient { NoDelay = true }` em `RoConnection.ConnectAsync`)
- **Commit base Wave 1 (`06-01`):** `7b3690a` (`Add Phase 6 shared skill protocol, RO1 skill map, and skill-unit UIDs`)
- **Artefatos da Wave 1 já prontos e verificados:**
  - `src/Ro3Emu.ClientHooks/HybridSkillProtocol.cs` linkado em `src/Ro3Emu.Server/Ro3Emu.Server.csproj` (`Rathena\HybridSkillProtocol.cs`): `DownMsgId = 77023`, `UpMsgId = 77024`, DTOs `public sealed class` top-level (`SkillEntryDto`, `SkillSlotDto`, `SkillDownMessage`, `SkillUpMessage`), 4 encoders/decoders Down e 6 Up, validados com 0 avisos tanto em `Ro3Emu.ClientHooks` (`ClientManaged`) quanto em `Ro3Emu.Server` (`.NET 10`).
  - `src/Ro3Emu.Server/Rathena/HybridSkillMap.cs`: 147 skills RO1 pre-renewal (todos os `Ro3Group > 0` conferidos ativos `_iRelease != 0` e `Ro3MaxLevel <= _iMaxLevel` no `SkillConfig.json`), 4 pools de fallback disjuntos de 6 slots (`ResolveDistinctRo3Group` garante 6 grupos únicos em `WhellSkills[1..6]`), 6 templates `0x09CA` (`1200001..1200020`, conferidos em `NPCConfig.json`) e loader opcional `<DataDir>/rathena/skill_map.json`.
  - `src/Ro3Emu.Server/Rathena/HybridUid.cs`: `SkillUnitBit = 2L << 32`, `FromSkillUnit`, `IsSkillUnit`, `ToSkillUnitAid` (disjunto de kind 0 e kind 1, `< 2^53`).
  - `src/Ro3Emu.Server/Game/Character/IHybridSkills.cs`: `OwnsSkills(GameSession s)` e `BuildSkillData(GameSession s)`.
  - Testes: `HybridSkillProtocolTests`, `HybridSkillMapTests` e `RathenaProtocolTests` (`HybridUid` kind 2) — 212/212 aprovados (`CodeShapeTests`, `HookOrderTests`, `dotnet format whitespace` verdes).

## Pontos obrigatórios para o Claude verificar antes/durante a implementação
- **`A1`–`A4` em `C:\Ragnarok\2_Server\src\map\` (`06-02`):**
  - **A1 (ALTO RISCO — SHUFFLED OPCODES):** confirmar opcodes reais, tamanhos e ordem de campos (`lv` vs `skillId`) em `clif_shuffle.hpp` / `clif_packetdb.hpp` para `PACKETVER 20200401`: `clif_parse_UseSkillToId` (`0x0438`?), `clif_parse_UseSkillToPos` (`0x0366`?), `clif_parse_SkillUp` (`0x0112`), `clif_parse_UseSkillMap` (`0x011B`).
  - **A2:** confirmar structs e semântica em `clif_packetdb.hpp` / `packets.hpp` / `clif.cpp`: `0x01DE`/`0x0115` (convenção de `damage` quando `count < 0` vs `count > 0`), `0x09CB` (campo `level` = HP curado para `AL_HEAL`/`NV_FIRSTAID`?), `0x0A27` (interação com `0x09CB` para não duplicar número verde de cura), `0x043E` vs `0x0985` (cooldown list real em `20200401`), `0x011C` (Warp Portal/Teleport map list), e pacotes auxiliares (`0x01AC`, `0x0215`, `0x01FF`, `0x08D2`, `0x011E`).
  - **A3:** confirmar os valores numéricos exatos de `enum e_skill_unit_id` (`UNT_SAFETYWALL`, `UNT_FIREWALL`, `UNT_PNEUMA`, `UNT_STORMGUST`, `UNT_VERMILION`, `UNT_METEOR`, `UNT_QUAGMIRE`, `UNT_SANCTUARY`, `UNT_MAGNUS`, `UNT_VENOMDUST`, traps) em `src/map/skill.hpp` e atualizar `HybridSkillMap.DefaultGroundUnits` se algum ID diferir dos placeholders.
  - **A4:** confirmar os EFSTs de self-buffs da Fase 6 (`EFST_PROVOKE`, `EFST_ENDURE`, `EFST_TWOHANDQUICKEN`, `EFST_CONCENTRATION`, `EFST_HIDING`, `EFST_CLOAKING`, `EFST_ENCHANTPOISON`, `EFST_SIGHT`, `EFST_RUWACH`, `EFST_ENERGYCOAT`, `EFST_LOUD`, `EFST_OVERTHRUST`, `EFST_MAXIMIZE`, `EFST_EDP`, `EFST_AUTOGUARD`, `EFST_REFLECTSHIELD`, `EFST_DEFENDER`, `EFST_TRICKDEAD`) contra `BuffConfig.json` antes de adicionar em `HybridLooks.Icons`.
- **Guardas obrigatórias no servidor (`06-02` e `06-03`):**
  - Em `SkillService.cs`: guardar **todas** as mutações (`31151`, `31152`, `31153`, `31156`, **`31157` `RenamePlanAsync`**, `31159`, `31160`) quando `Hybrid?.OwnsSkills(s) == true`, nunca gravando SQLite `RoleProgress.Skills`.
  - Em `HybridLooks.cs` + `HybridSkills.Visuals.cs`: usar `HybridLooks.TryClaimGlow(account, ro3Group, nowMs)` **simetricamente** em ambos (`0x09CB` e `0x0983`) para que Blessing/IncAGI self-cast brilhem exatamente uma vez independentemente da ordem de chegada dos pacotes, mantendo o brilho da Curandeira (`sc_start`-only).
  - Em `HybridSync.cs`: manter **11 dependências no construtor** (adicionando `HybridSkills` em `HybridBridges` = 7 deps e chamando `bridges.Skills.Attach()` em `Initialize()`).
- **`A5`–`A8` no cliente Unity/xLua (`06-04`):**
  - **A5:** validar ícones cross-career em `5025` `WhellSkills[1..6]` no `Ro1Layout` e `31102` casts.
  - **A6:** interceptar abertura nativa de `Alt+S` / botão Skill apenas quando `HybridSkillGuard.HybridActive == true` via callback `OnToggleSkillUi` (sem forward reference em Task 1).
  - **A7:** relaxar pré-checagens Lua (`_iSkillCondition`, `_kCost`, alcance, relação de alvo) apenas quando `HybridSkillGuard.HybridActive == true`, mantendo 100% intacto em servidores não-híbridos.
  - **A8:** reutilizar o `Canvas` + raycast blocker de `Ro1NpcUi.Host.cs` (`internal static void EnsureHost()`, manter `_host` ativo enquanto `Ro1SkillUi.AnyOpen` e chamar `Ro1SkillUi.DrawGui()` no `OnGUI` do runner) para que cliques na janela `Alt+S` nunca andem o personagem 3D.

## Arquivos envolvidos
- **06-02:** `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`, `RathenaEvents.cs`, `RathenaPlayer.cs`, `RathenaPlayer.Skills.cs`, `HybridSkillMap.cs` (se `A3` ajustar `UNT_*`), `src/Ro3Emu.Server/Game/Character/SkillService.cs`, `src/Ro3Emu.Server/Rathena/HybridWorldMirror.cs`, `src/Ro3Emu.Server/Game/Combat/CombatService.cs`, `SkillCastingService.cs`
- **06-03:** `src/Ro3Emu.Server/Rathena/HybridSkills.cs`, `HybridSkills.Transport.cs`, `HybridSkills.Visuals.cs`, `HybridLooks.cs`, `HybridCombat.cs`, `HybridBridges.cs`, `HybridSync.cs`, `src/Ro3Emu.Server/Composition/CoreComposition.cs`
- **06-04:** `src/Ro3Emu.ClientHooks/ServerImAdapter.cs`, `HybridSkillGuard.cs`, `LuaPatches.cs`, `Ro1NpcUi.Host.cs`, `Ro1SkillUi.cs`, `prebuilt/client/Ro3Emu.ClientHooks.dll`, `prebuilt/client/source.sha256`
- **Resumos:** `.planning/phases/06-ro1-skills/06-02-SUMMARY.md`, `06-03-SUMMARY.md`, `06-04-SUMMARY.md`

## Critério de pronto
1. `06-02`, `06-03` e `06-04` implementados e commitados (mensagens curtas em inglês, **sem `Co-Authored-By`**), com `06-02-SUMMARY.md`, `06-03-SUMMARY.md` e `06-04-SUMMARY.md` registrando os valores exatos verificados em `A1`–`A8` (opcodes, offsets, `UNT_*`, EFSTs) para o Gemini escrever a suíte `06-05`.
2. `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release` (0 warnings), `dotnet build src/Ro3Emu.ClientHooks/Ro3Emu.ClientHooks.csproj -c Release -p:ClientManaged=C:\Games\Ragnarok3\ro3_Data\Managed` (0 erros/novos avisos), `prebuilt/client/Ro3Emu.ClientHooks.dll` + stamp atualizados, `CodeShapeTests`, `HookOrderTests`, suíte híbrida e `dotnet format whitespace --verify-no-changes` limpos.
3. Smoke test ao vivo em Prontera e `prt_fild08`: `Alt+S` lista skills do rAthena, `[+]` sobe nível com `SP_SKILLPOINT`, bind `[1..6]` atualiza o `Ro1Layout`, skills alvo (`Bash`, `Fire Bolt`, `Double Strafe`), solo (`Thunderstorm`, `Fire Wall`, `Storm Gust`, `Safety Wall`), self/suporte (`First Aid`, `Heal`, `Blessing`, `Increase AGI`, `Endure`) e `Teleport`/`Warp Portal` (`0x011C`) funcionam sem bloqueio nativo do RO3 e sem gravar SQLite.
4. Atualizar este handoff para `Status: feito` com hashes dos commits e resumo do que foi verificado, e avisar o usuário para voltar ao Gemini (`06-05-PLAN.md` — fixtures loopback, testes e fechamento da Fase 6).
