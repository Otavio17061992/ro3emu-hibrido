# Handoff: drag an item out of the bag to drop it (RO1) and hide RO3-only item actions

Status: pendente
De: Claude → Gemini (planejar). Executor sugerido: **claude** (hooks do cliente, `src/Ro3Emu.ClientHooks`, pela DIVISAO-IA).
Fase: 7 (janela de equipamento RO1, Alt+E): este pedido entra nos planos 07-01 e 07-03, ver
`.planning/phases/07-ro1-equipment-window/07-CONTEXT.md`.

## Objetivo

O usuário quer o comportamento do RO1: segurar um item no inventário (Alt+E), arrastar para fora da janela e soltar
no mundo deve jogar o item no chão. Hoje o cliente RO3 deixa arrastar (o ícone segue o cursor, print do usuário em
2026-12-15) mas, ao soltar fora de uma janela, não manda nenhuma mensagem ao servidor: o RO3 não tem esse recurso.
Junto: o menu de um equipamento mostra ações do RO3 que não existem no RO1 ("Encantar"); escondê-las.

## O que já existe (servidor, nada novo a fazer lá)

- 31327 `ItemDecomposeReq{decomposeItem: map<int64 itemGUID, int32 count>}` já é o "Descartar" do híbrido:
  `EquipmentService.DecomposeAsync` → `HybridInventory.TryDropItems` → rAthena 0x0363 DropItem (index, amount); o item
  aparece no chão como brilho (NPC 400220, ação "Pegar"). Item vestido é recusado.
- Logo, o hook do cliente só precisa, ao soltar um item do inventário fora de qualquer janela, enviar 31327 com o GUID
  e a quantidade (pilha inteira, ou pedir a quantidade como o RO1 faz para pilhas > 1).
- O texto "Desmontar" já vira "Descartar" (`src/Ro3Emu.Loc/en_overrides.tsv`, commit 4f52b2d). O
  `jogar_hibrido.bat` reinstala o Loc embutido no `Ro3Emu.ClientTools`: recompilar o ClientTools com
  `-p:ClientManaged=<Managed originais> -p:Ro3EmuNoClientData=true` depois de mudar Loc ou ClientHooks.

## A descobrir (por isso é do Claude)

1. Onde o cliente trata o fim do arraste de um item do inventário (componente de drag da UI do bag; Lua ofuscado,
   só alcançável por `LuaPatches`-style: tabelas e delegates C#, sem `DoString`).
2. Como saber que o soltar caiu fora de qualquer janela (raycast da UI vazio).
3. Qual botão do menu de item é "Encantar" (e "Trocar dir." se o rAthena não aceitar troca de lado) para escondê-lo
   só no modo híbrido.

## Pronto quando

- Arrastar um item do inventário para o chão o joga no chão (aparece o brilho; log `31327 drop index ...` em
  `<DataDir>/rathena/hybrid-timing.log`), e o item some do inventário.
- Soltar em cima de outra janela ou do próprio inventário não descarta nada.
- "Encantar" não aparece no menu de item no modo híbrido.
- Build sem avisos, testes `Category!=Slow` passando, `prebuilt/client` + `source.sha256` atualizados
  (`tools/release/client-stamp.ps1 -Check`).
