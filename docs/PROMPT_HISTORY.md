# Histórico de pedidos do dono (resumo cronológico)

Fonte: conversa Antigravity `49ac2e15-d6c5-48ca-b27c-276d61f3379c` (transcrição bruta em
`C:\Users\ryanr\.gemini\antigravity\brain\49ac2e15-d6c5-48ca-b27c-276d61f3379c\.system_generated\logs\transcript.jsonl`).

| # | Pedido | Resultado |
|---|---|---|
| 1 | Auditar `skuza-oss/vodka` (brechas, vírus) | Brechas confirmadas → quarentena |
| 2 | Comparar com `larpcity/larp` | Comparativo; remoção de updater/telemetria no fork nosso |
| 3 | Analisar DLLs fechadas do Vodka sem executá-las | Análise estática (PE/FLOSS/Ghidra); nada malicioso encontrado, ressalva de código fechado |
| 4–8 | Regra: nunca baixar arquivos suspeitos no PC dele; checar stealers/keylogger/clipper | Verificação do host: limpo. Regra permanente criada |
| 9–12 | Auditar Darner novo, comparar com Larp, hipóteses de backdoor/time-bomb | Darner sem DLLs fechadas, base nova |
| 13–29 | Reversing em ambiente isolado (Codespaces Linux + Ghidra headless) das 6 DLLs | Relatórios por DLL; nenhuma rede/cripto/syscall |
| 15 | Launcher: quarentena visual do Vodka, Darner no topo, camadas de segurança | v2.3.0 |
| 37–40 | Release com .zip na página principal, botão Sanitizar Build, remover "Americas" | v2.3.0 publicado |
| 41–55 | Relatório de segurança p/ Microsoft/Kaspersky/ESET etc. (PDF) | Enviado WDSI + OpenTIP + email APT |
| 56 | Visual, i18n, Comunidade com ranking, hardware presets, abelha nova, "usar swarm" | v2.4.0 (resultado visual considerado fraco pelo dono) |
| 57 | **Redesign limpo estilo hub, Rust, perfil, hash do GTA, Hive Hub, shaders ⚡, auditoria visual, auditar Darner 12.11.02** | Em andamento — ver `PROJECT_CONTEXT.md` §7 e §8 |
| 58 | Documentar tudo para outras IAs continuarem (este arquivo) | Feito |

## Prompts-chave (texto original resumido, para reuso)
- "Não é pra copiar, é pra tirar inspiração organizacional do launcher… linguagem humana popular, sem poluição, informações só no ícone ⓘ."
- "Aba Comunidade: avaliar direto na página da build; nada de importar/exportar .hqpreset; sync GitHub dá 404."
- "Não podemos oferecer link do jogo; criar verificação de hash para dizer se o arquivo é o original vazado ou editado por terceiros."
- "Pasta padrão 'Hive Hub'; detectar pasta legada 'GTA 6 ORIGIN' e oferecer apenas renomear."
- "Reescrever em Rust, sem nenhum vestígio do projeto Americas; chamar APIs do Windows só quando preciso."
- "Compilar shaders pelo launcher (ícone ⚡) mais rápido que o da própria build."
- "Painel de auditoria com tags coloridas, críticas no topo, explicação humana; termo técnico só secundário."
