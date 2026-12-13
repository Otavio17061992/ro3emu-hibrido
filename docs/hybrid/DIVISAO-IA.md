# Divisão de trabalho entre Gemini (Antigravity) e Claude (Claude Code)

O projeto usa GSD com duas IAs na mesma pasta `.planning/`. O **Gemini é o motor principal** (mais barato): planeja,
pesquisa, revisa e executa o que é simples. O **Claude é o especialista**: entra só nas tarefas difíceis listadas
abaixo, recebendo um handoff escrito. As duas seguem este arquivo sem o usuário precisar pedir.

## Quem faz o quê

| Gemini (padrão) | Claude (especialista) |
|---|---|
| `/gsd-map-codebase`, `/gsd-onboard`, pesquisa | Pacotes novos do rAthena ou mensagens do RO3 (descobrir formato, ids, campos) |
| `/gsd-discuss-phase`, `/gsd-plan-phase`, checagem de plano | Hooks do cliente (`src/Ro3Emu.ClientHooks`: Unity, Lua ofuscado, UI) |
| Código simples que segue um padrão que já existe | Código de sincronização em `src/Ro3Emu.Server/Rathena/` que mexe com threads, `GameLoop` ou estado de sessão |
| Tabelas de dados (ex.: monstro RO1 → modelo RO3), configs, scripts Python | Depurar algo que não aparece ou quebra no jogo |
| Testes, documentação, `/gsd-verify-work`, revisão de código | Tarefa que o Gemini tentou **2 vezes** sem passar na compilação ou no teste |

Na dúvida: se a tarefa exige descobrir algo que ainda não está escrito em código ou documento do projeto, é do Claude.
Se é aplicar algo já conhecido, é do Gemini.

## Como marcar

Ao planejar (`/gsd-plan-phase`), o Gemini coloca em cada PLAN.md, logo abaixo do título, a linha:

```
**Executor:** gemini
```

ou `**Executor:** claude`, com uma frase do porquê. Uma fase pode misturar planos dos dois.

## Handoff Gemini → Claude

Quando o Gemini chega num plano `claude` (ou falha 2 vezes):

1. Para de executar e faz commit do que já estiver pronto.
2. Cria `.planning/handoffs/AAAA-MM-DD-<assunto>.md` com:
   - `Status: pendente`
   - fase e plano (caminho do PLAN.md);
   - o objetivo em 2 ou 3 frases;
   - o que já foi feito e o hash do último commit;
   - o que falhou (erro, log, comando) se for o caso;
   - arquivos envolvidos e o critério de pronto.
3. Avisa o usuário: **"Abra o Claude Code e diga: executa o handoff `<arquivo>`."**

## Ao iniciar o Claude

O Claude olha `.planning/handoffs/` e pega os arquivos com `Status: pendente`. Ao terminar:

1. Faz commit do trabalho.
2. Muda o handoff para `Status: feito`, com o hash do commit e um resumo curto do que mudou e do que aprendeu
   (formato de pacote, armadilha encontrada).
3. Marca o plano como concluído no GSD se for o caso e avisa: **"Pode voltar ao Gemini."**

O Claude não reabre fases ou planos que não estão no handoff, para economizar tokens.

## Regras comuns

- **Uma IA por vez** no projeto: não deixar as duas editando ao mesmo tempo.
- Commit ao fim de cada plano; mensagem curta em inglês, **sem linha de atribuição** (`Co-Authored-By` etc.).
- Antes de commit: `dotnet build src/Ro3Emu.Server/Ro3Emu.Server.csproj -c Release` sem avisos. Se o servidor
  híbrido estiver aberto, a cópia do exe falha: compile com `-o` para outra pasta ou peça ao usuário para fechar.
- Nunca parar programas do usuário (servidor, jogo, rAthena); só os que a própria IA abriu.
- Contexto do projeto: [BRIEF.md](BRIEF.md). Regras de código: [AGENTS.md](../../AGENTS.md).
