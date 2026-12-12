# Como trocar de IA sem reexplicar o projeto

## O truque que os devs usam
O contexto não mora na IA — mora **no repositório**. Cada ferramenta lê um arquivo de instruções na raiz:

| Ferramenta | Arquivo lido automaticamente |
|---|---|
| Claude Code | `CLAUDE.md` (aceita `@arquivo` para importar outros) |
| OpenAI Codex CLI / app | `AGENTS.md` |
| Cursor | `.cursor/rules/*.mdc` ou `AGENTS.md` |
| GitHub Copilot | `.github/copilot-instructions.md` |
| Gemini CLI / Antigravity | `GEMINI.md` / regras do workspace |
| ChatGPT / Claude.ai (site) | não leem pasta: anexe `docs/PROJECT_CONTEXT.md` ou use "Projetos" (Project Knowledge) e suba os docs lá |

Este repo já tem `AGENTS.md`, `CLAUDE.md` e `docs/PROJECT_CONTEXT.md`. Abriu qualquer IA **na pasta do projeto** → ela já sabe o que é.

## Rotina de 3 minutos ao trocar de IA
1. `git status` limpo e commit do que existe (a IA nova enxerga o diff real).
2. Peça: "Leia AGENTS.md e docs/PROJECT_CONTEXT.md, depois rode o build e me resuma o estado antes de mexer".
3. Dê UMA tarefa por vez, com critério de pronto ("compila sem warnings + screenshot da tela X").
4. No fim: "Atualize docs/PROJECT_CONTEXT.md com o que mudou e o que falta".

## Obsidian / "second brain"
Funciona, e é o que muita gente faz, mas **não precisa de plugin de IA**:
- Aponte o cofre do Obsidian para uma pasta com `.md` (pode ser a própria `docs/` do repo).
- Claude Code e Codex leem arquivos `.md` locais normalmente. Basta dizer o caminho.
- Há servidores **MCP** de Obsidian (ex.: "obsidian-mcp") que deixam Claude/ChatGPT desktop buscar notas do cofre; é opcional e mais complexo.
- Regra de ouro: poucas notas, sempre atualizadas > cofre gigante. Uma nota "Decisões" (por quê), uma "Estado atual" (o quê), uma "Backlog" (próximo).

## O que escrever para a próxima IA entender de verdade
- **Por quê** das decisões (ex.: "VODKA em quarentena porque…"), não só o quê.
- Comandos exatos de build/teste e armadilhas (SDK, push, PowerShell).
- Convenções (i18n, estilo de UI, o que nunca fazer).
- Backlog priorizado e critérios de "pronto".
- Log de decisões (ADR) curto: data, decisão, motivo.

## Para o GPT/Codex que fez o Rust "vazio"
Dê a ele: `AGENTS.md`, `docs/PROJECT_CONTEXT.md` (seções 2, 5 e 8) e capturas de tela da UI atual + referência visual (Kelvaroq). Peça por fases: (1) crate de núcleo (hash SHA-256, manifesto, scanner de brechas, sanitizar) com testes; (2) UI mínima; (3) telas uma a uma comparando com screenshot. Sem fase 1 pronta e testada, não comece a UI.
