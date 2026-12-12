# AGENTS.md — instruções para agentes de IA (Codex, Claude Code, Gemini, Cursor…)

Projeto: **Hive Queen Launcher** (WPF/.NET 8; migração futura para Rust).
**Antes de qualquer ação, leia `docs/PROJECT_CONTEXT.md` e `docs/PROMPT_HISTORY.md`.**

## Regras rápidas
- Idioma com o dono: PT-BR, respostas curtas, entregar por etapas e avisar quando cada uma termina.
- Build: `C:\Users\ryanr\AppData\Local\Microsoft\dotnet\dotnet.exe build src\HiveQueen\HiveQueen.csproj -c Release` (0 erros, 0 warnings).
- NUNCA baixar/executar binários, DLLs ou zips de terceiros na máquina do dono. Análise só estática/isolada.
- NUNCA `git push` sem pedido explícito. Commits locais são OK.
- VODKA permanece em quarentena. Nada de telemetria/rede em segundo plano. Zero auto-update.
- Toda string de UI passa por `Localizer.T(...)` com par EN↔PT em `Services/Localizer.HiveQueen.cs`.
- Texto de UI: humano, curto; detalhes técnicos em tooltip.
- Ao terminar uma tarefa, atualize `docs/PROJECT_CONTEXT.md` (seção afetada) e acrescente uma linha em `docs/PROMPT_HISTORY.md`.
