# Pendências — Bugs e Polimento (RO3Emu Híbrido)

Arquivo central para registrar bugs, ruídos de log e melhorias visuais/UX que surgiram durante os testes e ficaram adiados para não bloquear o avanço das fases principais (Fases 6 e 7).

Sempre que um novo problema aparecer durante os testes, basta adicioná-lo na tabela e detalhar uma seção `PEND-XX` abaixo.

## Resumo

| ID | Categoria | Prioridade | Status | Resumo |
|---|---|---|---|---|
| `PEND-01` | Visual / ClientHooks | Média | Pendente | Deixar a Aura Lv 99 fiel à aura clássica do RO1 (coroa de chamas azul/branca + raios radiais no chão) |
| `PEND-02` | ClientHooks / Lua | Baixa | Pendente | Spam de erro Lua a cada 3s no `CameraZoom.cs` (`_fZoomInLimit`) |
| `PEND-03` | ClientHooks / HUD Lua | Baixa | Pendente | Erro Lua `Lua_CFG_JobLvConfig:GetExp` (`m_iCurJobLevelNeedExp` nil) com Job Level RO1 |
| `PEND-04` | ClientHooks / UI Lua | Baixa | Pendente | Erro Lua em `GetJobContent` (`attempt to compare number with nil`) ao abrir UI de classe |
| `PEND-05` | Movimento / Combate | Média | Monitorando | Monitorar resquícios de dessincronia/animação pós-ataque e bordas NavMesh vs `.gat` (ex.: `orcsdun01`) |
| `PEND-06` | Mochila RO1 / Fase 7 | Média | Planejado (Fase 7) | Arrastar item para fora da mochila para descartar no chão (`31327`) |

---

## Detalhamento

### `PEND-01` — Visual da Aura Lv 99 fiel ao RO1 clássico
- **Status:** Pendente (versão funcional `4f41261` restaurada em `eea9a79`, aguardando rework visual ao vivo)
- **Objetivo visual:** Reproduzir a aura clássica de nível 99 do RO1:
  1. Anel branco super intenso na base dos pés.
  2. Coroa/cone de chamas azul-ciano e branca abrindo para cima ao redor das pernas.
  3. Raios azuis reais (`royal blue`) estrelados/radiais espalhados rente ao chão.
  4. Pequenos cristais/partículas azul-brancas subindo lentamente.
- **Causa técnica conhecida (para não repetir):**
  - Construir `MeshRenderer` procedural clonando material `HappyEngine/UberFx/Particle` com `shaderKeywords` limpas resulta em `coreVisible=False` na câmera URP do RO3 (ver `.planning/handoffs/2026-12-20-aura-revert-note.md`).
  - A nova versão deve ser montada em cima de **`ParticleSystem` + `ParticleSystemRenderer`** (clonando emissores reais do prefab `fx_buff_clarify_s1` com `ParticleSystemRenderMode.HorizontalBillboard` / `StretchedBillboard` / `Mesh` mantendo o material e keywords originais do prefab) e validada ao vivo no cliente.
- **Arquivos relacionados:** `src/Ro3Emu.ClientHooks/AuraLook.cs`, `src/Ro3Emu.ClientHooks/AuraArt.cs`, `.planning/handoffs/2026-12-20-aura-revert-note.md`

### `PEND-02` — Spam de erro no `Player.log` por `CameraZoom.cs` (`_fZoomInLimit`)
- **Status:** Pendente
- **Sintoma:** O `Player.log` grava a cada ~3 segundos:
  `[Lua_Debug:LogError]Config can't add new key-value pair, key: _fZoomInLimit, value: 25.0`
- **Causa provável:** `CameraZoom.cs` tenta atribuir `_fZoomInLimit` em linhas da tabela de câmera Lua que são somente-leitura quando a chave não existe originalmente na linha.
- **Arquivos relacionados:** `src/Ro3Emu.ClientHooks/CameraZoom.cs`

### `PEND-03` — Erro Lua de EXP de Job (`Lua_CFG_JobLvConfig:GetExp`)
- **Status:** Pendente
- **Sintoma:** No `Player.log` aparecem erros ao atualizar/consultar EXP de Job:
  `[Lua_CFG_JobLvConfig:GetExp] : id is not exist` seguido de `attempt to perform arithmetic on a nil value (field 'm_iCurJobLevelNeedExp')`.
- **Causa provável:** O nível/ID de Job vindo do rAthena (ex.: Job 50/70 pre-renewal ou combinação classe+job) não encontra linha correspondente na tabela `CFG_JobLvConfig` nativa do RO3.
- **Arquivos relacionados:** `src/Ro3Emu.Server/Rathena/HybridSync.cs`, hooks Lua do HUD de EXP em `src/Ro3Emu.ClientHooks/`

### `PEND-04` — Erro Lua `GetJobContent` ao abrir UI de classe
- **Status:** Pendente
- **Sintoma:** `attempt to compare number with nil` em `GetJobContent` registrado no `Player.log` ao interagir com telas de carreira/classe no modo híbrido.
- **Causa provável:** Campos de progressão de carreira do RO3 ausentes ou `nil` quando a classe é sincronizada a partir do job ID do rAthena.
- **Arquivos relacionados:** `src/Ro3Emu.ClientHooks/`, `src/Ro3Emu.Server/Rathena/HybridClassMap.cs`

### `PEND-05` — Monitoramento de posicionamento, chase e animação pós-combate
- **Status:** Monitorando em jogo (correções base aplicadas em `828b221`, `115168b`, `cc33e24`, `5799963`, `658913e`, `4360c0d`, `d790065`)
- **O que observar nos próximos testes:**
  - Se ainda ocorre deslize na pose de ataque após matar ou trocar de alvo.
  - Se a "sombra/bolinha" no minimapa ou pequenos desvios persistem em bordas onde o NavMesh 3D difere da grade `.gat` do rAthena (ex.: `orcsdun01`, ~17% de células divergentes nas bordas).
  - Ajustes finos de `HybridChase.cs` quando o monstro muda de direção várias vezes seguidas.
- **Arquivos relacionados:** `src/Ro3Emu.Server/Rathena/RathenaPlayer.Movement.cs`, `src/Ro3Emu.Server/Rathena/HybridCombat.cs`, `src/Ro3Emu.ClientHooks/HybridChase.cs`

### `PEND-06` — Arrastar item para fora da mochila RO1 para descartar no chão
- **Status:** Planejado para a Fase 7 (`07-03`)
- **Sintoma / Contexto:** Documentado em `.planning/handoffs/2026-12-15-ro1-bag-drag-discard.md` (pacote `31327` / drop no chão `CZ_ITEM_THROW`).
- **Arquivos relacionados:** `.planning/handoffs/2026-12-15-ro1-bag-drag-discard.md`, `src/Ro3Emu.Server/Rathena/HybridInventory.cs`
