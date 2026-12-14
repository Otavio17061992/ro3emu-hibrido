# Handoff: Phase 1 Live Smoke-Test Fixes — Prontera South Portal & F1 Hide-HUD

Status: feito

## Fase e contexto

- **Fase:** Phase 1 — Monsters & NPCs in 3D (+ Bridge Hardening) — pós-teste ao vivo
- **Último commit:** `34d5dd7` (`Add loopback rAthena fixture and hybrid bridge tests`, Fase 1 5/5 planos completos, 1.839/1.839 testes verdes)
- **Motivo do handoff (`docs/hybrid/DIVISAO-IA.md`):** depuração ao vivo no jogo + ajuste em `src/Ro3Emu.ClientHooks` (Unity / InputSystem / xLua ofuscado).

## Objetivo

Corrigir dois problemas encontrados pelo usuário no primeiro teste ao vivo em Prontera (onde os NPCs do rAthena já apareceram corretamente no 3D):
1. **Portal sul de Prontera não teleporta para `prt_fild08`:** antes da Fase 1 o portal sul levava ao `prt_fild08` nos dois lados (`BRIEF.md:40`). Diagnosticar por que parou de teleportar (suspeitas principais: (a) algum pacote do rAthena ausente em `RoPacketTable`/`packet_lengths_20200401.txt` disparou `InvalidDataException` em `RoConnection.ReadPacketAsync` derrubando `RathenaPlayer` logo após mostrar os NPCs de Prontera, (b) `HybridSync.ApplyWarpAsync` / `SceneService` / `Ro3Walked` não disparou ou bloqueou o warp `0x0091`).
2. **Tecla `F1` ainda esconde a barra de habilidades/HUD:** em `src/Ro3Emu.ClientHooks/Ro1Layout.cs`, `Keys()` traduz `Key.F1` para `Key.Digit1`, mas não bloqueia o atalho nativo `F1` (Hide HUD) do cliente PC do RO3. Impedir que `F1` esconda o HUD/barra de habilidades quando `Ro1Layout` está ativo.

## O que já foi feito

- Fase 1 completa (`08b2f9f`, `d8da8c6`, `a3261b9`, `0bc199a`, `34d5dd7`) — todos os 1.839 testes `Category!=Slow` passando sem avisos.
- Teste ao vivo do usuário em Prontera confirmou:
  - NPCs do rAthena (`Curandeira`, `Estilista`, `Mestra das Classes`, `MVP Warper`, `Arena PvP`, `Kriemhild`, `Swanhild`, `Gondul`, etc.) apareceram no 3D com nomes e posições corretas e sem poluição dos NPCs nativos do RO3.
  - Clicar nos NPCs ainda não faz nada (esperado — diálogos de NPC são da Fase 5; ataque a monstros é da Fase 2).

## Sintomas observados

1. Ao andar até o portal sul de Prontera, o personagem não teleporta para `prt_fild08`.
   - Conferir o log do servidor (`Ro3Emu.Server.exe` ou `RecentLogBuffer` / `GET /ro3emu/...` se o servidor estiver rodando — lembrar de nunca matar processos abertos pelo usuário!) procurando `Hybrid: rAthena connection of ... ended:` ou `Unknown rAthena packet 0xXXXX`, ou testar conectando no rAthena local (`C:\Ragnarok\2_Server`, conta `admin` ou `ponte`) para ver qual pacote/evento ocorre em Prontera e ao andar até o portal sul (`prontera` 155, 29 → `prt_fild08`).
   - Se um pacote do rAthena estiver ausente ou com tamanho errado em `RoPacketTable.Manual` / `packet_lengths_20200401.txt`, adicionar o tamanho verificado (citando o pacote RO1 `PACKETVER 20200401` e `packets_struct.hpp`) e cobrir com teste unitário em `RathenaProtocolTests.cs` se aplicável.
2. Ao apertar `F1` no cliente RO3, o atalho nativo do jogo esconde o HUD / barra de habilidades (`Ro1Layout.cs:62-69,173`).
   - Investigar como o cliente PC do RO3 trata `F1` (InputSystem / xLua / `ClientHooks`) e suprimir/rebindar o Hide-HUD nativo de `F1` mantendo o slot `F1` funcionando (e verificar build de `src/Ro3Emu.ClientTools/Ro3Emu.ClientTools.csproj -c Release -p:ClientManaged=C:/Games/Ragnarok3/ro3_Data/Managed`).

## Arquivos envolvidos

- `src/Ro3Emu.Server/Rathena/RathenaProtocol.cs`
- `src/Ro3Emu.Server/Rathena/RathenaPlayer.cs`
- `src/Ro3Emu.Server/Rathena/RathenaLink.cs`
- `src/Ro3Emu.Server/Rathena/HybridSync.cs`
- `src/Ro3Emu.Server/Game/Core/SceneService.cs`
- `src/Ro3Emu.ClientHooks/Ro1Layout.cs` (e/ou `LuaPatches.cs` / `UiTweaks.cs`)
- `tests/Ro3Emu.Tests/RathenaProtocolTests.cs` / `HybridBridgeTests.cs` (se houver regressão/novo pacote a cobrir)

## Critério de pronto

1. Portal sul de Prontera volta a levar o personagem para `prt_fild08` nos dois servidores (e Poring/Lunatic/Fabre/Pupa aparecem no 3D sem monstros nativos do RO3).
2. Apertar `F1` aciona o slot 1 sem esconder a barra de habilidades / HUD.
3. `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release` (usar `-o` se o exe do usuário estiver aberto; nunca encerrar processos do usuário) com **0 avisos**; `dotnet build src/Ro3Emu.ClientTools/Ro3Emu.ClientTools.csproj -c Release -p:ClientManaged=C:/Games/Ragnarok3/ro3_Data/Managed` com **0 erros**; testes relevantes (`RathenaProtocolTests`, `HybridBridgeTests`, `CodeShapeTests`, `HookOrderTests`) passando.
4. Commit curto em inglês sem `Co-Authored-By`, atualizar este handoff para `Status: feito` com hash do commit e resumo do que causou o bug do portal e como `F1` foi corrigido, e avisar: **"Pode voltar ao Gemini."**

## Resultado (Claude)

Commit `5bc40d4` (`Walk onto the RO1 warp on RO3 portal touch and map F1 to slot 1`).

**Portal sul — causa:** não era pacote desconhecido nem o warp `0x0091`.
- A tabela `packet_lengths_20200401.txt` cobre todos os pacotes que o `clif.cpp` manda nessa versão; os cabeçalhos de `packets.hpp` que faltam são variantes de versões antigas.
- O `Player.log` do cliente mostra que o teleporte para `sc_prt_fild08_001` funcionou às 20:36:39, então o caminho `0x0091` → `HybridSync` funciona.
- O problema é geometria:
  - O gatilho do portal do RO3 fica em 156, 26.15, com raio 2 (`sc_prontera_001_sceneeditor.json`, TravelPoint 36).
  - O chão andável do RO3 ao sul só vai até y 24, nas células x 154..157 (nav grid).
  - O warp do RO1 é `prontera,156,22` com span 3,2, ou seja, y 20..24 (`npc/warps/cities/prontera.txt:24`).
  - Só a última fileira encosta no warp. O cliente para no gatilho dele e o servidor ignorava o toque, então o teleporte dependia de sorte.

**Correção do portal:**
- Quando o cliente toca um portal do RO3 no modo híbrido (`SceneService` NpcInteraction `InteractPortal`), `HybridSync` → `RathenaLink.Ro3TouchedPortal` → `RathenaPlayer.WalkOntoNearestWarp`.
- O personagem do rAthena anda (`0x035F`) até o NPC de warp mais próximo, a no máximo 8 células. Warps são `JT_WARPNPC` 45 ou `JT_HIDDEN_WARP_NPC` 139 em `npc.hpp`, e o rAthena os manda como unidade NPC.
- O próprio rAthena dispara o warp. Durante 2 s, as posições do RO3 perto do portal são ignoradas para não cancelar essa caminhada.
- Teste: `HybridBridgeTests.TouchingAnRo3PortalWalksTheRathenaCharacterOntoTheNearestRo1Warp`.

**F1 — causa e correção:**
- `Ro1Layout.Keys()` nunca era chamado, então o F1 nunca acionou o slot.
- A Lua do cliente lê `Keyboard.current.f1Key` pelo wrapper xLua `Obf_R.Obf_GF.Obf_wdc` do `Assembly-CSharp`.
- Agora `Ro1Layout` assina `InputSystem.onEvent`: com a barra montada, um evento de estado do teclado com F1 apertado sai com a tecla do slot 1 (`Digit1`) no lugar.
- A Lua nunca vê o F1, então o HUD não some, e o slot 1 dispara pela lógica do próprio jogo. O `Keys()`/`Queue` morto foi removido.

**Verificado:**
- Build do servidor (`-o obj/verify-portal`, porque o servidor estava aberto): 0 avisos.
- `Ro3Emu.ClientTools` com `ClientManaged`: 0 erros.
- `Category!=Slow`: 1840 aprovados, 0 falhas. Inclui `RathenaProtocolTests`, `HybridBridgeTests`, `CodeShapeTests` e `HookOrderTests`.
- Whitespace limpo nos arquivos alterados.

**Falta:** teste ao vivo. Fechar o servidor e o jogo, abrir `iniciar_servidor_hibrido.bat` e `jogar_hibrido.bat` (que reaplica os hooks), andar até o portal sul e apertar F1.

**Correção após o teste ao vivo (`186c173`):**
- **Problema:** o portal ficava em vai-e-volta Prontera ↔ prt_fild08 a cada 1–2 s (`Player.log` 21:14–21:16).
  - O RO1 põe quem chega ao lado do warp de destino: prontera 156,26 e prt_fild08 170,375.
  - O RO3 tem o gatilho do portal exatamente nesse lugar.
- **Correção:** depois de logar ou chegar por um warp, tocar no portal do RO3 só leva ao warp do RO1 quando o jogador já se afastou pelo menos 4 células do ponto de chegada.
