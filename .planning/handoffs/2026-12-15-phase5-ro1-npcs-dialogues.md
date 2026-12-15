# Handoff: Phase 5 — RO1 NPCs, Dialogues, Shops & Kafra Storage (`05-02`, `05-03`, `05-04`)

Status: feito (código) — teste ao vivo em Prontera pendente com o usuário

## Fase e planos
- **Fase:** `05-ro1-npcs-dialogues` (`NPC-01`, `NPC-02`, `NPC-03`)
- **Pesquisa:** `.planning/phases/05-ro1-npcs-dialogues/05-RESEARCH.md`
- **Planos deste handoff (executar em ordem):**
  1. `.planning/phases/05-ro1-npcs-dialogues/05-02-PLAN.md` (Wave 2 — rAthena `PACKETVER 20200401` NPC/Shop/Storage protocol + `RathenaPlayer.Npc.cs`)
  2. `.planning/phases/05-ro1-npcs-dialogues/05-03-PLAN.md` (Wave 3 — Server `HybridNpc` + `HybridWorldMirror.TryGetNpc` + `HybridInventory.GetBagSlotsSnapshot` + `HybridSync` wiring)
  3. `.planning/phases/05-ro1-npcs-dialogues/05-04-PLAN.md` (Wave 4 — `Ro3Emu.ClientHooks` `ServerImAdapter` `77020`/`77021`, `LuaPatches` `Action 53`/`39` hybrid guard, `Ro1NpcUi` Dialog/Shop/Storage overlay + live Prontera smoke test)

## Objetivo
Implementar a ponte completa de NPCs do rAthena (`0x0090` clique, diálogos/menus/inputs `0x00B4`–`0x00B9`/`0x0146`/`0x0142`–`0x0143`/`0x01D4`–`0x01D5`/`0x08D6`, lojas compra/venda `0x00C4`–`0x00CB` e Armazém Kafra `invType == 2` + `0x00F2`/`0x0A0A`/`0x00F6`/`0x00F8`) no servidor (`HybridNpc`) e no cliente (`Ro3Emu.ClientHooks` via `77020`/`77021` + `Ro1NpcUi`), suprimindo as ações nativas `53`/`39` apenas para `HybridUid` e validando Kafra (save/teleporte/armazém), Curandeira e lojas em Prontera.

## O que já foi feito (Gemini)
- **Commit base:** `dd0cb58` (`Add Phase 5 shared NPC protocol, RO1 item names, and HybridBridges`)
- **Wave 1 (`05-01-PLAN.md`) concluída e verificada:**
  - `src/Ro3Emu.ClientHooks/HybridNpcProtocol.cs` criado e linkado em `src/Ro3Emu.Server/Ro3Emu.Server.csproj` (`Rathena\HybridNpcProtocol.cs`): `DownMsgId = 77020`, `UpMsgId = 77021`, DTOs `public sealed class` top-level com `long Zeny` (`int64 LE`), `ConvertRo1ColorTags` (`<`/`>` → `‹`/`›` + `^RRGGBB` → `<color=#RRGGBB>`), `ParseMenuOptions` (1-based preservando slots vazios). Compilado em Release contra `C:\Games\Ragnarok3\ro3_Data\Managed` (0 erros, 0 avisos no arquivo) e `.NET 10` (0 avisos).
  - `src/Ro3Emu.Server/Rathena/HybridItemMap.cs`: `DefaultNames`, `item_names.json` e `ResolveName(int ro1ItemId, GameData? data = null)`.
  - `src/Ro3Emu.Server/Rathena/HybridBridges.cs`, `HybridSync.cs` e `CoreComposition.cs`: `HybridSync` reduzido de **14 → 11** dependências no construtor (`CodeShapeTests.ManyDependencies = 15`), já pronto para receber `HybridNpc` dentro de `HybridBridges` (5 deps) mantendo `HybridSync` em 11 deps.
  - `tests/Ro3Emu.Tests/HybridNpcProtocolTests.cs` e `HybridItemMapTests.cs`: todos aprovados (`CodeShapeTests` e `HookOrderTests` verdes).

## Pontos obrigatórios para o Claude verificar antes/durante a implementação
- **`A1`–`A4` em `C:\Ragnarok\2_Server\src\map\` (`05-02`):**
  - **A1:** `clif_parse_NpcClicked` (`0x0090`) / alcance (`AREA_SIZE`) e comprimentos de pacotes colaterais de Curandeira/Guia (`0x01F3`, `0x09CB`, `0x0196`, `0x043F`, `0x0983`, `0x0144`) para não quebrar framing.
  - **A2:** offsets e semântica exata de cancelamento em `0x00B8`/`0x00B9`/`0x0146`/`0x0143`/`0x01D5` para nunca deixar `sd->npc_id` preso.
  - **A3 (ALTO RISCO):** opcodes C→S reais em `clif_shuffle.hpp` / `clif_packetdb.hpp` para `clif_parse_MoveToKafra`, `clif_parse_MoveFromKafra` e `clif_parse_CloseKafra`, base do índice de storage e delta-vs-total em `0x0A0A`/`0x00F6`.
  - **A4:** offsets de `0x00C5`/`0x00C8`/`0x00C9`, cancelamento de loja (`0x00C4`/`0x00C6`/`0x00C7`) e códigos de resultado `0x00CA`/`0x00CB`.
- **`A5`–`A8` no cliente Unity/xLua (`05-04`):**
  - **A5:** clique/tecla `F` nos NPCs de Prontera (`32700` vs `31029` à distância — conectar `HybridCombat.NpcLocked` apenas se necessário).
  - **A6:** símbolo exato no xLua para suprimir `Action 53` (`NPCInteractDialogue`) e `Action 39` (`CapraTeleport`) quando `npcUid >= 1688849860263936` (`HybridUid.Base`), preservando 100% os NPCs nativos.
  - **A7:** scripts reais de Prontera (Kafra, Curandeira, lojas `callshop`, `cutin` `0x01B3`, `clear` `0x08D6`).
  - **A8:** bloqueio de click-through e supressão de hotkeys enquanto o jogador digita em `InputInt`/`InputStr`/quantidade no `Ro1NpcUi`.
- **Atenção no `HybridSync.cs`:** em `DispatchItem`, rotear explicitamente `invType == RathenaEvents.InvTypeStorage` (`0x0B08`–`0x0B0B`) para `bridges.Npc` (hoje `DispatchItem` retorna `true` para qualquer `InvType`), e chamar `await bridges.Npc.CloseAndPublishAsync(s)` em `OnSceneLeavingAsync` (além de limpar flags sujas em `CloseSession` no `Drain`).

## Arquivos envolvidos
- **05-02:** `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`, `RathenaEvents.cs`, `RathenaPlayer.cs`, `RathenaPlayer.Npc.cs`
- **05-03:** `src/Ro3Emu.Server/Rathena/HybridWorldMirror.cs`, `HybridInventory.cs`, `HybridNpc.cs`, `HybridNpc.Transport.cs`, `HybridBridges.cs`, `HybridSync.cs`, `src/Ro3Emu.Server/Composition/CoreComposition.cs`
- **05-04:** `src/Ro3Emu.ClientHooks/ServerImAdapter.cs`, `LuaPatches.cs`, `Ro1NpcUi.cs` (e opcionalmente `HybridCombat.cs`/`HybridSync.cs` se `A5` exigir)
- **Resumos:** `.planning/phases/05-ro1-npcs-dialogues/05-02-SUMMARY.md`, `05-03-SUMMARY.md`, `05-04-SUMMARY.md`

## Critério de pronto
1. `05-02`, `05-03` e `05-04` implementados e commitados (mensagens curtas em inglês, **sem `Co-Authored-By`**), com `05-02-SUMMARY.md`, `05-03-SUMMARY.md` e `05-04-SUMMARY.md` registrando os valores exatos verificados em `A1`–`A8` para o Gemini escrever a suíte `05-05`.
2. `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release` (0 warnings), `dotnet build src/Ro3Emu.ClientHooks/Ro3Emu.ClientHooks.csproj -c Release -p:ClientManaged=C:\Games\Ragnarok3\ro3_Data\Managed` (0 erros/novos avisos), `CodeShapeTests`, `HookOrderTests`, testes híbridos existentes e `dotnet format whitespace --verify-no-changes` limpos.
3. Smoke test ao vivo em Prontera: Kafra (save, teleporte com auto-close, armazém depositar/retirar/fechar), Curandeira (recuperação de HP/SP) e Loja (compra e venda) funcionando sem abrir diálogo nativo do RO3.
4. Atualizar este handoff para `Status: feito` com hashes dos commits e resumo do que foi verificado, e avisar o usuário para voltar ao Gemini (`05-05-PLAN.md` — testes loopback e fechamento da Fase 5).

## Resultado (Claude, 2026-12-15)
- **05-02** `5917332`: pacotes rAthena de NPC/loja/armazém (A1–A4 verificados no código rAthena; detalhes em `05-02-SUMMARY.md`).
- **05-03** `6ad11d1`: `HybridNpc` no servidor (diálogo, loja, armazém) ligado ao `HybridSync`.
- **05-04** `85dfef6`: `Ro1NpcUi` no cliente, 77020/77021 no `ServerImAdapter`, resposta 32700 silenciosa (código 167) + `HybridNpcGuard` em Lua, correção do `CloseAll` reenviando janelas ainda abertas, `prebuilt/client` + stamp atualizados.
- **A5** verificado (32700). **A6/A8** implementados mas inferidos; **A7** depende do teste ao vivo. Ver `05-04-SUMMARY.md` (inclui os valores exatos para a suíte `05-05`).
- Testes `Category!=Slow`: 1992 ok; 1 falha de tempo (`PositionPersistenceTests`) que passa sozinha.
- Próximo: Gemini executa `05-05-PLAN.md`.
