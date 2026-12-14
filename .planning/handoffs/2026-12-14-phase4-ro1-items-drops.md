# Handoff: Phase 4 — RO1 Items & Drops (Packets, Floor Drops, Bag Sync & Consumables)

Status: feito

## Fase e planos

- **Fase:** Phase 4 — RO1 Items & Drops (`ITEM-01`, `ITEM-02`, `ITEM-03`)
- **Planos (`**Executor:** claude`):**
  1. `.planning/phases/04-ro1-items-drops/04-02-PLAN.md` (Wave 2: confirmar premissas A1–A4 em `C:\Ragnarok\2_Server\src\`, protocolo rAthena `PACKETVER 20200401` de drops/inventário/uso + override `0x01C8 => 15`, `RathenaChar.Money`, `PickUpItem`/`UseItem` e parsers puros `TryParse*`)
  2. `.planning/phases/04-ro1-items-drops/04-03-PLAN.md` (Wave 3: confirmar A5–A6 no cliente RO3, `HybridUid` floor-item/item-GUIDs, `IHybridInventory`, `HybridInventory` + `HybridInventory.Sync`, drops em `31037`/`32700`, bag/equip/zeny/peso em `5009`/`5007`/`31322`, consumo/atalhos `31323`/`31336`/`31337`/`31314`/`31301`/`31400`, e ligação no `HybridSync`)
- **Pesquisa de apoio:** `.planning/phases/04-ro1-items-drops/04-RESEARCH.md`

## Objetivo

Completar o loop clássico de caça em `prt_fild08`: espelhar drops do rAthena (`0x0ADD`/`0x00A1`) como entidades clicáveis/coletáveis em 3D no RO3 (`31037` + `32700` → `0x0362`, `ITEM-01`), sincronizar inventário, equipamento vestido, zeny e peso autoritativos do rAthena (`0x0B08`–`0x0B0B`, `0x0A37`, `0x07FA`, `0x00AF`, `0x00B1` `SP_ZENY`, `0x00B0` `SP_WEIGHT`/`SP_MAXWEIGHT`) para a mochila do RO3 (`5009`/`5007`/`31322`) sem mutar o SQLite (`ITEM-02`), e encaminhar o uso de poções/consumíveis pela mochila (`31323`) e pela barra F1–F12 (`31336`/`31337`) para `CZ_USE_ITEM2` (`0x0439`, reconcile via `0x01C8`), deixando o rAthena curar HP/SP e decrementar a pilha (`ITEM-03`).

## O que já foi feito

- Fases 1 (`5/5`), 2 (`3/3`) e 3 (`3/3`) completas e encerradas.
- Pesquisa e planejamento da Fase 4 (`04-RESEARCH.md`, `04-01`..`04-04`) concluídos (`05399cb`).
- **Plan `04-01` (`HybridItemMap` + `CoreComposition` + `HybridItemMapTests`)** concluído pelo Gemini — hash do último commit: **`edba2ad`** (`Add extensible RO1 to RO3 HybridItemMap and tests`; build Release 0 warnings, 93/93 testes, `dotnet format whitespace` limpo).

## Pontos críticos já verificados nos planos (não regredir)

1. **Verificações obrigatórias em `C:\Ragnarok\2_Server\src\` antes de codar `04-02` (A1–A4):**
   - **A1:** `clif_packetdb.hpp` / `clif_shuffle.hpp` / `pc.cpp`: confirmar `0x0362` (`clif_parse_TakeItem`, `uint32 itemAid` no offset 2), `0x0439` (`clif_parse_UseItem`, `uint16 index` no offset 2, `uint32 aid` no offset 4) e se `pc_takeitem` caminha automaticamente até o item no chão ou exige `0x035F` antes quando >1 célula de distância.
   - **A2:** `packets.hpp` `enum inventory_type`: confirmar `INVTYPE_INVENTORY == 0` (filtrar `invType == 0` em `0x0B08`–`0x0B0B`, pois carrinho e armazém da Kafra reutilizam exatamente `0x0B09`/`0x0B0A`!).
   - **A3:** `clif.cpp` `clif_additem` (`0x0A37`, 69 B): confirmar que `count` (offset 4) é delta adicionado e `result == 0` é sucesso.
   - **A4:** `clif.cpp` `clif_useitemack` (`0x01C8`): **`packet_lengths_20200401.txt:314` está desatualizado com `13`**, mas `pp_out.txt:24070-24082` mostra `uint32 itemId` → **15 bytes** (mesmo bug do `0x01D7`!). Confirmar 15 bytes, `amount` (offset 12) = quantidade restante e `result` (offset 14) = `1` sucesso / `0` falha; colocar `0x01C8 => 15` em `RoPacketTable.Manual`.
2. **Verificações no cliente RO3 para `04-03` (A5–A6):**
   - **A5:** confirmar se `ItemUseResp` com `ItemCd = 0, ShareCd = 0` permite spammar poções sem trava local de 30 s (`ItemConfig._iCD`), e como `Butterfly Wing` (`1002000`) vs `Fly Wing` (`1002001`) se comportam no cliente RO3.
   - **A6:** confirmar UX de coleta do `NPCConfig 400024` (`model_npc_uibox0013d.prefab`, `interact=40002401`, `mode=[3]`, zero condições) respondendo `32700 Result=0` sem enviar `32702` (sem barra de coleta). Se clique direto 3D enviar `31029` (`LockTarget`), tratar `HybridUid.IsFloorItem` em `HybridCombat.TryLockTarget` para coletar ao clicar (e garantir que `HybridCombat` nunca envie `0x0437` ataque contra um drop!).
3. **GUIDs determinísticos e `5009`/`5007`:**
   - `HybridUid.FromFloorItem(uint itemAid) = Base | (1L << 32) | itemAid` (`< 2^53`).
   - `HybridUid.MakeItemGuid(ushort slotIndex, uint ro1ItemId) = (1L << 44) | ((long)slotIndex << 24) | (ro1ItemId & 0xFF_FFFFL)` (`< 2^53`, estável enquanto a pilha muda de quantidade, e muda se o slot receber outro item).
   - Sempre manter Pack `1` presente no `5009` (mesmo vazio, com `PackCapacity(1)`), publicar via `character.SyncItemsAsync(s)` (que já dispara `ResendItemsWholeIfNeeded` quando surge um pack novo como Pack 2 equip ou Pack 3 carta), e montar cada `ItemBaseInfo` via `character.ItemInfoOf(...)` (`ItemBindInfo`, `ItemInfos[10001]=0`, `ItemInfos[3]=1` para equip, `ItemInfos[501/502/530]=0` para cartas).
   - `31336` (`ShortcutBarSaveAsync`) e `31314` (`QuickUseSaveAsync`) precisam validar contra o inventário híbrido em cache (não contra `session.Items`), para arrastar poções na barra F1–F12 funcionar sem erro `ItemMissing`.
   - Nunca mutar SQLite (`items`/`roles`) em modo híbrido (`31301` Sort apenas resynca `5009`; `31400`, `31335` e `ClearBag` recusam com `FeatureUnavailable`).
4. **Ratchets do `CodeShapeTests` e `HookOrderTests`:**
   - `HybridSync` tem 13 deps hoje; adicionar `HybridInventory` leva para **14 deps** (mantém `< 15` de `ManyDependencies`!).
   - Ligar `characterService.HybridItems = inventory;` dentro de `HybridSync.Initialize()` **depois** de `if (!link.Enabled) return;`.
   - `HybridInventory` (`INpcInteractionHandler`, `Order = -100`) retorna `false` imediatamente se `!link.Enabled || !HybridUid.IsFloorItem(request.NpcUid)`.
   - `MaxMethodLines = 80`, `CA1707` (sem underscores), `CA1848` (`[LoggerMessage]`), `NumericSendGameCalls = 0`.
5. **Segurança no Windows:** nunca encerrar processos do usuário (`Ro3Emu.Server` pode estar aberto); compilar com `-o obj/verify-04-02` / `-o obj/verify-04-03` se o exe estiver travado.

## Arquivos envolvidos

- **Plano `04-02`:**
  - `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaEvents.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaLink.cs`
  - `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`
- **Plano `04-03`:**
  - `src/Ro3Emu.Server/Rathena/HybridUid.cs`
  - `src/Ro3Emu.Server/Game/Character/IHybridInventory.cs` *(novo)*
  - `src/Ro3Emu.Server/Rathena/HybridInventory.cs` *(novo)*
  - `src/Ro3Emu.Server/Rathena/HybridInventory.Sync.cs` *(novo)*
  - `src/Ro3Emu.Server/Rathena/HybridSync.cs`
  - `src/Ro3Emu.Server/Rathena/HybridCombat.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterService.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterService.Sync.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterService.RoleOperations.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterInventoryService.Bag.cs`
  - `src/Ro3Emu.Server/Game/Character/CharacterInventoryService.Equipment.cs`
  - `src/Ro3Emu.Server/Composition/CoreComposition.cs`
- **Resumos GSD:**
  - `.planning/phases/04-ro1-items-drops/04-02-SUMMARY.md`
  - `.planning/phases/04-ro1-items-drops/04-03-SUMMARY.md`

## Critério de pronto

1. Planos `04-02` e `04-03` executados na íntegra com commits separados em inglês curto e **sem `Co-Authored-By`**.
2. `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release` (ou `-o` se o exe do usuário estiver aberto) com **0 avisos e 0 erros**.
3. `dotnet test tests/Ro3Emu.Tests/Ro3Emu.Tests.csproj -c Release --filter "FullyQualifiedName~CodeShapeTests|FullyQualifiedName~HookOrderTests|FullyQualifiedName~RathenaProtocolTests|FullyQualifiedName~HybridItemMapTests|FullyQualifiedName~HybridBridgeTests|FullyQualifiedName~HybridCombatTests|FullyQualifiedName~HybridProgressionTests|FullyQualifiedName~HybridLinkTests"` passando 100%.
4. `dotnet format whitespace` limpo nos arquivos alterados.
5. `04-02-SUMMARY.md` e `04-03-SUMMARY.md` criados (com seção "Notes for 04-04" documentando assinaturas, desvios e resultados de A1–A6 para o Gemini escrever `04-04`), `.planning/ROADMAP.md` e `.planning/STATE.md` atualizados (`3/4`), e este arquivo atualizado para `Status: feito` com hash dos commits.
6. Avisar o usuário: **"Pode voltar ao Gemini."** (o Gemini assumirá o Plano `04-04` com a suíte loopback `HybridInventoryTests` e encerramento da Fase 4).

## Resultado (Claude, 2026-12-14)

- `04-02`: **`51b6cd8`** (Read rAthena drop, inventory and item use packets). A1–A4 foram confirmadas, com duas surpresas:
  - `pc_takeitem` **não anda** até o item: recusa a mais de 2 células. Por isso `PickUpItem(itemAid, x, y)` anda primeiro e tenta de novo.
  - O sucesso de 0x01C8 vai para a área toda, então ele é filtrado pelo AID do próprio jogador.
- `04-03`: **`acf33e6`** (Mirror rAthena drops, bag, zeny and item use into RO3). Para manter a interface enxuta, `IHybridInventory` tem 4 membros e fornece itens sintéticos aos construtores nativos de 5009/5007. Os desvios estão no `04-03-SUMMARY.md`.
- Testes: build sem warnings; testes híbridos 192/192; format limpo.
- A5/A6 (clique na caixa do drop, cooldown 0 da poção, asas) **ficam para teste ao vivo** no cliente.
- Próximo: `04-04` (Gemini). As instruções estão nas seções "Notes for 04-04" dos dois SUMMARYs.
