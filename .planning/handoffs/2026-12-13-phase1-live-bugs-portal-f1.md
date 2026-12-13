# Handoff: Phase 1 Live Smoke-Test Fixes — Prontera South Portal & F1 Hide-HUD

Status: pendente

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
