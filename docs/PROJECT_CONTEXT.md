# Hive Queen Launcher — Contexto Completo do Projeto

> Documento para qualquer IA (Claude, GPT/Codex, Gemini) ou dev humano continuar o projeto SEM precisar de explicação oral.
> Leia este arquivo inteiro antes de editar código. Última atualização: 2026-12-12 (v2.4.0, commit `81b7ad7`).

## 1. O que é
Launcher Windows (WPF / .NET 8, C#) para rodar **ports** de GTA VI (builds feitas pela comunidade) de forma **isolada e auditada**. Repositório: `https://github.com/BeCoR3/HiveQueen-Launcher` (branch `main`, licença **GPL-2.0-only**). Dono: BeCoR3 (Ryan). Idioma de trabalho com o dono: **PT-BR**.

Origem: nasceu como fork de um launcher de terceiros ("Americas"). Todo o branding foi removido (commit `c262559` e `21d3b67`), cerca de ~71% do código é novo. O README mantém crédito transparente. **A intenção atual é eliminar qualquer vestígio desse código/nome e, no futuro, reescrever tudo em Rust** (ver seção 9).

## 2. Princípios inegociáveis (NÃO quebrar)
1. **Segurança antes de tudo**: nunca baixar/executar binário suspeito na máquina do usuário. Nunca baixar DLLs/zips de terceiros "para analisar".
2. **Offline-first / zero auto-update**: nada de rede em segundo plano. Verificações (releases, comunidade) só em clique manual.
3. **Isolamento**: cada port em sua pasta (`%LOCALAPPDATA%\HiveQueen\Ports\<slug>`, código em `...\Sources\<slug>`, cargo em `...\CargoTarget\<slug>`). Saves centralizados em `%LOCALAPPDATA%\HiveQueen\SharedSaves` (Shared Save Vault, com backup antes de sobrescrever).
4. **VODKA (`skuza-oss/vodka`) está em QUARENTENA** (`IsQuarantined=true`): não sincroniza, não compila, não executa, não recebe nota/preset. Motivo: LPE via PowerShell/UAC, updater sem assinatura, DLL proxy fechada. Só o botão *Sanitizar* funciona nele.
5. **Hardware/telemetria**: detecção de CPU/GPU/RAM só quando o usuário clica; nada é enviado sem ele ver. Nunca ler serial/MAC/usuário.
6. **Não fazer `git push` sem o dono pedir.**
7. Builds listadas pelo time (HiveQueen-Larp, Darner etc.) não podem ter Git/pasta-fonte alterados pelo usuário; builds customizadas do usuário podem.

## 3. Como compilar / rodar
- SDK: o `dotnet` do PATH **não tem SDK**. Usar `C:\Users\ryanr\AppData\Local\Microsoft\dotnet\dotnet.exe` (8.0.428).
- Build: `dotnet.exe build src\HiveQueen\HiveQueen.csproj -c Release` → meta: **0 erros, 0 warnings**.
- Deploy local do dono: copiar saída para `C:\GTA 6 ORIGIN\HiveQueen` (checar se `HiveQueen.exe` não está aberto).
- `git push` com Kaspersky/Schannel falha com "revocation status unknown": usar `git -c http.sslBackend=openssl push meu-fork main`.
- PowerShell 5.1: sem `&&`; `[` em `-like` é wildcard; para `gh release create` use `--notes-file`.

## 4. Mapa do código (`src/HiveQueen`)
| Área | Arquivos |
|---|---|
| Janela principal (partials) | `MainWindow.xaml`, `MainWindow.xaml.cs`, `.PortWatch.cs`, `.CNF.cs` (HiveQueen-Larp), `.CNF.Settings.cs` (F10/settings.ini), `.LocalBuild.cs`, `.SaveMods.cs`, `.AutoSave.cs`, `.Inspector.cs`, `.Community.cs`, `.LivingHive.cs` |
| Telas | Home, Community, CnfView (HiveQueen-Larp), PortWatchDetailView (todos os outros ports), SaveView, ModsView, InspectorView, SettingsView, CommunitySubmitModal |
| Segurança | `Services/SecurityService.cs` (manifesto SHA-256, Authenticode via WinVerifyTrust, scanner de brechas `ScanRepoForBreaches`, `NeutralizeUnsafeScripts`, `SanitizeBuild`, diálogos) |
| Ports | `Services/PortWatchService.cs`, `Models/PortWatchEntry.cs` (ranking PortWatch VI, tiers Platina/Ouro/Prata/Bronze/Ferro), `Services/GitSourceService.cs`, `RunnerService.cs`, `LaunchService.cs` |
| Comunidade | `Models/CommunityModels.cs`, `Services/CommunityHubService.cs`, `HardwareProbeService.cs`, `PortSettingsService.cs`, `Data/community-hub.seed.json`, `data/community-hub.json`, `.github/ISSUE_TEMPLATE/community-submission.yml`, `.github/workflows/community-ingest.yml` |
| i18n | `Services/Localizer.cs` (bidirecional EN↔PT), `Localizer.Pt.cs` (legado), `Localizer.HiveQueen.cs` (novo) |
| UI extra | `Controls/CyberBeeOverlay.xaml(.cs)` (abelha 60 FPS), `Controls/AnsiLogBox.cs`, `KeybindsWindow.xaml` |
| Outros | `OriginSetupService` (base `C:\GTA 6 ORIGIN` + atalho), `ToolchainProvisioningService` (Rust/Git/C++ via winget), `LauncherUpdateService` (checagem manual), `SharedSaveService`, `NvProfileService` (shader heap NVIDIA, opt-in), `OfficialComponentsService` (DLSS/Streamline com Authenticode) |

## 5. Funcionalidades (estado v2.4.0)
- Home com cards de destaque (HiveQueen-Larp, Darner #1), Top 4 PortWatch, status de segurança.
- **HiveQueen-Larp**: fork endurecido do CNF/Larp, instalado isolado; botões Jogar Series X/S, Auditar & Compilar, Git Sync, Sanitizar Build, Pré-compilar Pipelines, editor F10 (97 opções do `settings.ini`), HDR10, perfil NVIDIA opt-in, MFG com SHA-256 pinado.
- **PortWatch VI**: ranking vindo de snapshot offline; cada port com pasta isolada, auditoria pré-build, manifesto SHA-256.
- **Auditoria pré-compilação** (`ScanRepoForBreaches`): detecta UAC/runas, exclusão do Defender, PowerShell Bypass em .bat, mascaramento PEB, auto-loader de DLL/ASI, escrita no driver NVIDIA (NvAPI DRS), DLL hijacking, auto-update/telemetria, Unicode bidi / prompt injection.
- **Sanitizar Build**: apaga toda a cadeia (instalação, fonte, CargoTarget, entrada no manifesto), preservando SharedSaves e a pasta do jogo.
- **Comunidade**: nota 5★ com 4 critérios (FPS 0,30 · Estabilidade 0,30 · Visual 0,25 · Input 0,15) + suavização Bayesiana `(v·média + 3·3,8)/(v+3)`; presets de hardware (aplicar com backup `.hq.bak`, "staged" antes da 1ª execução); envio via GitHub Issue + Action que atualiza `data/community-hub.json` (backend $0).
- i18n 100% PT-BR/EN; atalhos Ctrl+1..6, Ctrl+F, F5, F1.

## 6. Linha do tempo (commits)
v1.0.0 sync CNF-Larp endurecido → v2.0.0 identidade Cyber-Hive, ports/builds customizadas → v2.1.0 PortWatch VI + Shared Saves + i18n → v2.1.1/2 multiusuário e sandbox → v2.2.0 base `C:\GTA 6 ORIGIN`, toolchain winget, updater manual → v2.2.1 pipelines turbo → v2.3.0 Darner #1, quarentena VODKA, Sanitizar, remoção de "Americas" → **v2.4.0 Comunidade, presets, abelha, i18n bidirecional** (`298cb2e`, `81b7ad7`).

## 7. Auditorias de segurança já feitas (contexto)
- **VODKA v0.6.0**: brechas confirmadas (updater sem assinatura, PowerShell elevado oculto, DLL proxy). Relatório enviado ao Microsoft WDSI, Kaspersky OpenTIP e `apt.securelist@kaspersky.com`. Arquivos: `GTA6_Ports_Security_Advisory_2026-12-11.pdf/.txt` (em Downloads).
- **6 DLLs fechadas** (`MFGUnlocker`, `sm86_backend`, `dlssg_sm86`, `fg_kernels`, `rr_kernels`, `sr_kernels`): decompilação Ghidra em lote; nenhuma chamada de rede/cripto, sem syscalls diretas; MFGUnlocker usa checagens PEB benignas. Limitação: sem código-fonte não se prova 100% o comportamento.
- **LarpCity/larp**: comparado; remoções de updater/telemetria aplicadas no nosso fork.
- **Darner v2026.12.11.02** (`c47cafb`): scanner nosso aponta **31 achados**, todos explicados (não malware):
  - `host_name.rs` (PEB `rename_main_module`) — recurso opt-in `DARNER_HOST_NAME`, restaura nome ao final;
  - `mods.rs` (LoadLibrary de `.asi`/winmm) — loader de mods/MFG, desligável com `DARNER_NO_MODS=1`;
  - `nvprofile.rs` (NvAPI DRS) — perfil de shader heap, só por comando `darner nv-profile`;
  - `settings/extra.rs` (`ShellExecuteW runas`) — pede admin só ao clicar em definir shader heap (UAC do Windows pergunta);
  - `update_check.rs` (curl.exe) — checa tag de release na API do Gitea, `DARNER_UPDATE_CHECK=0` desliga (nosso launcher já força);
  - `reflex.rs` (nvapi64) — Reflex, falso positivo de hijack;
  - `docs/launchers/*.bat` (7 arquivos, `-ExecutionPolicy Bypass`) — scripts de conveniência; nosso launcher os remove (`NeutralizeUnsafeScripts`) e roda o `darner.exe` direto.
  - Diferença vs release anterior: 47 arquivos, +1169/−289, sem novas categorias de risco (hotkeys de controle, pager, shader postfx). A versão limpa anterior já tinha esses mesmos padrões; o que mudou é que o scanner passou a pegar `.bat` de `docs/launchers`. Os `.bat` de exclusão do Defender foram deletados localmente (`2b-Optional-Defender-Exclusion...`).

## 8. Direção de produto pedida pelo dono (backlog priorizado)
Feedback do dono em 12/12 (referência: launcher "Kelvaroq" visto no X — só inspiração de organização, não copiar):
1. **Menos poluição**: textos curtos, linguagem humana; detalhes técnicos em ícone ⓘ (tooltip). Remover faixas "Offline Blindado / Zero Telemetria" do topo → mover para página "Sobre / Por que confiar".
2. **Layout hub/pré-rede-social**: barra lateral enxuta (Biblioteca/Builds, Comunidade, Mods, Configurações). Mover para Configurações (com abas): Inspetor de Segurança, Saves, Armazenamento, Pastas, GTA, Verificação de arquivos, Idioma, Sobre.
3. **Perfil** (beta) com foto redonda + nick no canto, clique abre configurações de perfil.
4. **Botões menores/ícones**: Git, Sync, Sanitizar viram ícones moderados perto da engrenagem da build; ações detalhadas (abrir pasta, editar Git) ficam em Configurações da build. Builds oficiais do time: Git e pasta-fonte **travados**; caminho do GTA sempre editável.
5. **Ranking**: ícones de elo (estilo jogos), nomes longos em letreiro rolante, mais espaço; logos NVIDIA/AMD no lugar de "NV/AMD"; **scroll nativo do Windows → scroll customizado fino**.
6. **Painel de auditoria**: tags/balões coloridos por gravidade, críticas no topo, resumo humano ("o que é / por que é perigoso") e termo técnico só em destaque secundário. "Auditar & Compilar" → texto humano.
7. **Compilar shaders sem abrir o jogo** (ícone ⚡): estudar compilador próprio compatível com todas as builds.
8. **Primeira execução**: assistente para escolher pasta do GTA (sem assumir `C:`), **verificar hash dos arquivos originais** (não oferecer links de download do jogo/port; hashes do torrent/Scarlett precisam ser fornecidos pelo dono), pasta padrão "Hive Hub" no disco principal, opção de mover; **detecção de pasta legada** (`GTA 6 ORIGIN`) com opção principal "apenas renomear" para nada quebrar.
9. Aba Mods: marcar "em teste / em desenvolvimento". Remover "Avaliar" da Comunidade (avaliar na página da build), remover importar/exportar `.hqpreset` e botão "Sincronizar GitHub" (dá 404 e confunde) até haver backend.
10. **Reescrever em Rust** (UI moderna, leve, sem herança do projeto original): usar Windows APIs via crate `windows` quando necessário; atenção a falso-positivo de antivírus; eliminar qualquer vestígio "Americas".
11. Evitar avisos de segurança repetitivos e gritantes (passa sensação de armadilha).

## 9. Decisões e lições (para a próxima IA)
- O dono perdeu muito tempo/tokens com saídas ruins de IAs menores. **Entregue por etapas, avise quando cada etapa ficar pronta, priorize o principal.** Estética importa: referência moderna (Steam/Discord/Riot), não "cara de tutorial".
- Enxame de subagentes de modelo fraco produziu UI poluída (v2.4.0). Prefira um único agente forte com especificação clara; revise screenshots.
- Rust vs WPF: Rust reduz RAM e permite UI livre (candidatos: `iced`, `slint`, `egui`, ou Tauri com web UI); migração é grande — faça em fases (core de segurança/hash/scan primeiro como crate, depois UI).
- Não confundir: "Darner" = port do TrustNo1 (`git.gtahub.st/TrustNo1/Darner`), fonte limpa de DLLs fechadas, é o #1 que o dono quer promover.
- Marca: nome do app "Hive Queen Launcher" (futuro: "Hive Hub"). Paleta: obsidiana `#0D121D`, ouro `#F59E0B/#FDE047`, ciano `#38BDF8`.
