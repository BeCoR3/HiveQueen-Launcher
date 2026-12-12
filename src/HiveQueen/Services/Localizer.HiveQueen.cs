// SPDX-License-Identifier: GPL-2.0-only
namespace HiveQueen.Services;

// Complete HiveQueen v2.4.0 bidirectional EN ||| PT-BR translation dictionary.
// Combined with PtData (Localizer.Pt.cs) by Localizer.cs for both EN->PT and PT->EN lookups.
public static partial class Localizer
{
    private const string HiveQueenPtData = """
# ---- Title Bar & Global Badges
ARMORED OFFLINE ||| OFFLINE BLINDADO
SHA-256 ACTIVE ||| SHA-256 ATIVO
ZERO AUTO-UPDATE ||| ZERO AUTO-UPDATE
ARMORED OFFLINE (remote queries disabled) ||| OFFLINE BLINDADO (consultas remotas desativadas)

# ---- Sidebar & Navigation (v2.4.0)
CYBER-HIVE · PORT LAUNCHER ||| CYBER-HIVE · PORT LAUNCHER
HUB & COMMUNITY ||| HUB & COMUNIDADE
Hive (Home) ||| Colmeia (Início)
Community & Presets ||| Comunidade & Presets
FEATURED OFFICIAL PORT ||| PORT OFICIAL EM DESTAQUE
FEATURED PORTS ||| PORTS EM DESTAQUE
Hardened · Isolated ||| Hardened · Isolado
New Base · Hardened ||| Base Nova · Hardened
Open GitHub: BeCoR3/HiveQueen-Larp ||| Abrir GitHub: BeCoR3/HiveQueen-Larp
Open Git: TrustNo1/Darner (git.gtahub.st) ||| Abrir Git: TrustNo1/Darner (git.gtahub.st)
PORTWATCH VI · RANKING ||| PORTWATCH VI · RANKING
PORTWATCH VI RANKING ||| RANKING PORTWATCH VI
Manually refresh PortWatch VI ranking (offline by default) ||| Atualizar ranking PortWatch VI manualmente (offline por padrão)
VAULT & SECURITY ||| COFRE & SEGURANÇA
Shared Save Vault ||| Shared Save Vault
Mods & DLL Scanner ||| Mods & Scanner DLL
Security Inspector ||| Inspetor de Segurança
Security & Inspection ||| Segurança & Inspeção
Settings ||| Configurações
Shortcuts (?) ||| Atalhos (?)
Community Identity ||| Identidade na Comunidade
100% LOCAL · ZERO TELEMETRY ||| 100% LOCAL · ZERO TELEMETRIA
Notes ||| Notas
Manually check the latest Hive Queen Launcher release notes ||| Consultar manualmente as notas da última release do Hive Queen Launcher
Language / Idioma ||| Language / Idioma

# ---- PortWatch Nav & Quarantine Labels
BLOCKED · UNDER REVIEW ||| BLOQUEADO · SOB REVISÃO
UNDER REVIEW · BLOCKED ||| SOB REVISÃO · BLOQUEADO
BLOCKED — Under security review ||| BLOQUEADO — Sob revisão de segurança
BLOCKED ||| BLOQ.
Open Git: {0} ||| Abrir Git: {0}
No Git repository ||| Sem repositório Git
Snapshot {0} ||| Snapshot {0}

# ---- HomeView
CYBER COMMAND ||| CYBER COMMAND
ISOLATED FOLDERS ||| PASTAS ISOLADAS
SHARED SAVE VAULT ||| SHARED SAVE VAULT
Armored offline orchestrator for your local ports. Each port runs in its own isolated folder with pre-build audit (0 breaches), SHA-256 lock, and shared saves. ||| Orquestrador offline blindado para seus ports locais. Cada port roda em sua própria pasta isolada com auditoria pré-build (0 brechas), trava SHA-256 e saves compartilhados.
FEATURED ||| DESTAQUE
Hardened and audited fork (0 breaches) in isolated folder %LOCALAPPDATA%\HiveQueen-Larp with official DLSS/Streamline, HDR10, and Shared Save Vault. ||| Fork endurecido e auditado (0 brechas) em pasta isolada %LOCALAPPDATA%\HiveQueen-Larp com DLSS/Streamline oficial, HDR10 e Shared Save Vault.
Play Series X ||| Jogar Series X
Play Series S ||| Jogar Series S
Settings & Build ||| Ajustes & Compilar
Open BeCoR3/HiveQueen-Larp ||| Abrir BeCoR3/HiveQueen-Larp
Darner (TrustNo1 · New Base) ||| Darner (TrustNo1 · Base Nova)
AUDITED · NO CLOSED DLLS ||| AUDITADO · SEM DLLs FECHADAS
New TrustNo1 base (v2026.12.10.05) with Hive Queen layers: DARNER_UPDATE_CHECK=0, automatic removal of Defender .bat, SHA-256 pinning, native 1440p, smart preload, and Shared Save Vault. ||| Nova base TrustNo1 (v2026.12.10.05) com camadas Hive Queen: DARNER_UPDATE_CHECK=0, remoção automática do .bat do Defender, SHA-256 pinning, 1440p nativo, preload inteligente e Shared Save Vault.
New TrustNo1 base (v2026.12.11.02) with Hive Queen layers: DARNER_UPDATE_CHECK=0, automatic removal of Defender .bat, SHA-256 pinning, native 1440p, smart preload, and Shared Save Vault. ||| Nova base TrustNo1 (v2026.12.11.02) com camadas Hive Queen: DARNER_UPDATE_CHECK=0, remoção automática do .bat do Defender, SHA-256 pinning, 1440p nativo, preload inteligente e Shared Save Vault.
Open TrustNo1/Darner ||| Abrir TrustNo1/Darner
PORTWATCH VI · TOP RANKING ||| PORTWATCH VI · TOP RANKING
Refresh Ranking (Manual) ||| Atualizar Ranking (Manual)
SECURITY & SHARED SAVE VAULT ||| SEGURANÇA & COFRE DE SAVES COMPARTILHADOS
Shared Saves ||| Shared Saves
Inspector & Changes ||| Inspeção & Mudanças
FPS Presets ||| Presets de FPS
Hardware Presets ||| Presets de Hardware
ARMORED OFFLINE · ZERO AUTO-UPDATE · SHA-256 ACTIVE ||| OFFLINE BLINDADO · ZERO AUTO-UPDATE · SHA-256 ATIVO
Save Vault: {n0} file(s) in {1} ||| Cofre de Saves: {n0} arquivo(s) em {1}
Ready: {0} ||| Pronto: {0}
SHA-256: {0} ||| SHA-256: {0}
larp.exe not compiled yet in {0}. Click 'Settings & Build'. ||| larp.exe não compilado ainda em {0}. Clique em 'Ajustes & Compilar'.
larp.exe not found. Click 'Audit & Build' first. ||| larp.exe não encontrado. Clique em 'Auditar & Compilar' primeiro.
Ready (isolated · Hardened): {0} (SHA-256: {1}) ||| Pronto (isolado · Hardened): {0} (SHA-256: {1})
Not compiled yet in {0}. Click 'Settings & Build' to audit and compile. ||| Não compilado ainda em {0}. Clique em 'Ajustes & Compilar' para auditar e compilar.

# ---- Community Hub & Star Rating (v2.4.0)
Community & Hardware Presets ||| Comunidade & Presets de Hardware
Community & Presets Hub ||| Hub da Comunidade & Presets
Offline-first community database synced manually from GitHub ($0 infrastructure, zero silent telemetry). ||| Banco comunitário offline-first sincronizado manualmente via GitHub (infraestrutura $0, zero telemetria silenciosa).
Detect My Hardware (Optional) ||| Detectar Meu Hardware (Opcional)
Match My PC ||| Filtrar pelo Meu PC
Sync GitHub (F5) ||| Sincronizar GitHub (F5)
+ Rate Build / Submit My Preset ||| + Avaliar Build / Enviar Meu Preset
Apply Preset to Build ||| Aplicar Preset na Build
Inspect INI ||| Inspecionar INI
Export .hqpreset ||| Exportar .hqpreset
Import .hqpreset ||| Importar .hqpreset
Enable In-Game FPS Counter ||| Ativar Contador de FPS no Jogo
Enable Animations & Cyber-Queen Bee (Living Hive) ||| Ativar Animações & Abelha Cyber-Queen (Colmeia Viva)
INTERFACE, ANIMATIONS & COMMUNITY IDENTITY ||| INTERFACE, ANIMAÇÕES & IDENTIDADE NA COMUNIDADE
No ratings yet ||| Sem avaliações ainda
Anonymous ||| Anônimo
Native ||| Nativo
uses ||| usaram
Performance / FPS ||| Desempenho / FPS
Stability & Bugfixes ||| Estabilidade & Correção de Bugs
Visual Quality ||| Qualidade Visual
Gameplay & Input ||| Jogabilidade & Input
FPS ||| FPS
Stability ||| Estabilidade
Visual ||| Visual
Input ||| Input
5★ Rating & In-Game Config / FPS ||| Avaliação 5★ & Config In-Game / FPS
★ Rate Build ||| ★ Avaliar Build
View Hardware Presets ||| Ver Presets de Hardware
Share My Config ||| Compartilhar Minha Config
Edit / Export Config ||| Editar / Exportar Config
F9: FPS/VRAM · F10: Graphics Menu ||| F9: FPS/VRAM · F10: Menu Gráfico
F1: Menu & Keybinds · F2: FPS Advisor · F3: Stats Panel ||| F1: Menu & Teclas · F2: Advisor FPS · F3: Painel Stats
Fill This Machine's Hardware (Non-Invasive) ||| Preencher Hardware Desta Máquina (Não-Invasivo)
Load My Current Build settings.ini ||| Carregar Meu settings.ini Atual da Build
Save Locally & Publish on GitHub ||| Salvar Localmente & Publicar no GitHub
Save Locally Only (Offline) ||| Salvar Apenas Localmente (Offline)
Best Rated ||| Melhores Avaliações
Stars ||| Estrelas
Most Used ||| Mais Usados
Highest FPS ||| Maior FPS
Compatible With My Hardware ||| Compatível com Meu Hardware
All Builds ||| Todas as Builds
All Consoles ||| Todos os Consoles
All Resolutions ||| Todas as Resoluções
All GPUs ||| Todas as GPUs
Sort by ||| Ordenar por
Search CPU, GPU, preset or creator... ||| Buscar CPU, GPU, preset ou criador...
Creator Mode ||| Modo de Criador
Handle ||| Arroba / Usuário
Verified Baseline ||| Baseline Verificada
Hive Lab Baseline ||| Hive Lab Baseline
Preset applied! ||| Preset aplicado!
Preset staged for first launch! ||| Preset preparado para o 1º início!
Config saved to {0} ||| Config salva em {0}
Local rating saved! ||| Avaliação local salva!
Synced {n0} presets from GitHub. ||| {n0} presets sincronizados do GitHub.
Rate Build / Submit Hardware Preset ||| Avaliar Build / Enviar Preset de Hardware
Build / Port ||| Build / Port
Hardware & Telemetry (Optional) ||| Hardware & Telemetria (Opcional)
Creator Identity ||| Identidade do Criador
Comment (max 180 chars) ||| Comentário (máx. 180 caracteres)
Weighted Score ||| Nota Ponderada
Hardware Detected (Local Opt-In) ||| Hardware Detectado (Opt-In Local)
Not detected yet (100% opt-in on click) ||| Ainda não detectado (100% opt-in ao clicar)
{n0} preset(s) found ||| {n0} preset(s) encontrado(s)
{n0} preset(s) ||| {n0} preset(s)
Match: {n0}% ||| Compatibilidade: {n0}%
Xbox Series X ||| Xbox Series X
Xbox Series S ||| Xbox Series S
1st-run config ready ||| Config de 1º início pronta
1st-run config pending (launch once) ||| Config pendente (inicie o jogo 1 vez)
Staged preset ready ||| Preset preparado para aplicar

# ---- CnfView (HiveQueen-Larp)
Shared Save Vault: Active ||| Shared Save Vault: Ativo
Shared Save Vault: Auto-Sync ||| Shared Save Vault: Auto-Sync
Shared Save Vault: Junction ||| Shared Save Vault: Junction
Open repository BeCoR3/HiveQueen-Larp ||| Abrir repositório BeCoR3/HiveQueen-Larp
Manually check latest release at BeCoR3/HiveQueen-Larp ||| Consultar manualmente a última release em BeCoR3/HiveQueen-Larp
More options ||| Mais opções
Select source folder... ||| Selecionar pasta fonte...
Open source code folder ||| Abrir pasta do código-fonte
Open isolated Port folder ||| Abrir pasta isolada do Port
Change GTA VI folder ||| Alterar pasta do GTA VI
Pre-compile Pipelines (without playing) ||| Pré-compilar Pipelines (sem jogar)
Compiles and saves known pipelines and exits automatically (LARP_PRELOAD=1). ||| Compila e salva os pipelines conhecidos e fecha sozinho (LARP_PRELOAD=1).
Pin Current SHA-256 ||| Registrar SHA-256 Atual
Audit & Build ||| Auditar & Compilar
Git Sync ||| Git Sync
Sanitize Build ||| Sanitizar Build
Removes the entire HiveQueen-Larp file chain (install, source code, CargoTarget, and SHA-256 manifest). Preserves SharedSaves and the game folder. ||| Remove toda a cadeia de arquivos do HiveQueen-Larp (instalação, código-fonte, CargoTarget e manifesto SHA-256). Preserva SharedSaves e a pasta do jogo.
Source Origin & Official Components (DLSS · DLSS-G · Streamline) ||| Origem do Código & Componentes Oficiais (DLSS · DLSS-G · Streamline)
HYBRID ORIGIN (LOCAL FOLDER OR GIT LINK) ||| ORIGEM HÍBRIDA (PASTA LOCAL OU LINK GIT)
Folder... ||| Pasta...
Manual install in isolated folder %LOCALAPPDATA%\HiveQueen-Larp with mandatory Authenticode signature check (NVIDIA / Microsoft WHQL). ||| Instalação manual na pasta isolada %LOCALAPPDATA%\HiveQueen-Larp com verificação obrigatória de assinatura Authenticode (NVIDIA / Microsoft WHQL).
Install DLSS + Frame Gen (Official) ||| Instalar DLSS + Frame Gen (Oficial)
Install Streamline SDK (Official) ||| Instalar Streamline SDK (Oficial)
Recheck Status ||| Reverificar Status
Advanced Options (NVIDIA Shader Heap, MFG Opt-In & HDR10) ||| Opções Avançadas (NVIDIA Shader Heap, MFG Opt-In & HDR10)
Disabled by default. NVIDIA DRS profile, RTX 20/30 MFG with SHA-256 lock, and HDR10 tweaks. ||| Desativadas por padrão. Perfil NVIDIA DRS, MFG RTX 20/30 com trava SHA-256 e ajustes de HDR10.
A) NVIDIA Shader Heap Profile (0x001ABC0F) ||| A) Perfil NVIDIA Shader Heap (0x001ABC0F)
Click Refresh Status to read the current profile. ||| Clique em Atualizar Status para ler o perfil atual.
Refresh Status ||| Atualizar Status
Apply 1024 MB ||| Aplicar 1024 MB
Apply 2048 MB ||| Aplicar 2048 MB
Remove Profile ||| Remover Perfil
B) MFG Unlocker (Opt-In with SHA-256 Lock) ||| B) MFG Unlocker (Opt-In com Trava SHA-256)
Enable explicit loading of the MFG DLL below (SHA-256 lock) ||| Ativar carregamento explícito da DLL MFG abaixo (trava SHA-256)
Selected DLL: (none) ||| DLL selecionada: (nenhuma)
Selected DLL: (none — disabled by default) ||| DLL selecionada: (nenhuma — desativado por padrão)
Selected DLL: {0} ||| DLL selecionada: {0}
Pinned SHA-256: (none) ||| SHA-256 fixado: (nenhum)
Pinned SHA-256:  (none) ||| SHA-256 fixado:  (nenhum)
Pinned SHA-256:  {0} ||| SHA-256 fixado:  {0}
Pinned SHA-256: {0} ||| SHA-256 registrado: {0}
Select MFG DLL & Pin SHA-256 ||| Selecionar DLL MFG & Fixar SHA-256
Clear / Disable ||| Limpar / Desativar
C) HDR10 (PQ / BT.2020) & Frame Generation Backend ||| C) HDR10 (PQ / BT.2020) & Backend de Geração de Quadros
Enable HDR10 (LARP_HDR=1) ||| Ativar HDR10 (LARP_HDR=1)
Paper White (nits) ||| Paper White (nits)
Max Nits (auto) ||| Max Nits (auto)
Frame Generation Backend ||| Backend Frame Generation
Automatic (Recommended) ||| Automático (Recomendado)
Native Larp (NGX) ||| Larp Nativo (NGX)
NVIDIA Streamline ||| NVIDIA Streamline
Game Settings (F10 Menu · settings.ini) ||| Configurações do Jogo (Menu F10 · settings.ini)
F9 displays performance; F10 opens upscaler (DLSS/FSR), Frame Generation, and Reflex in-game. ||| F9 exibe desempenho; F10 abre upscaler (DLSS/FSR), Frame Generation e Reflex no jogo.
Other options ||| Outras opções
Building / verifying... ||| Compilando / verificando...
Running... ||| Em execução...
(not selected) ||| (não selecionada)
Syncing Git source... ||| Sincronizando origem Git...
Source ready: {0} ||| Origem pronta: {0}
Failed to sync Git source (check the log below). ||| Falha ao sincronizar origem Git (verifique o log abaixo).
Installing official NVIDIA DLSS + DLSS-G (Authenticode)... ||| Instalando NVIDIA DLSS + DLSS-G oficiais (Authenticode)...
Official DLSS + DLSS-G installed and validated. ||| DLSS + DLSS-G oficiais instalados e validados.
DLSS installation cancelled or blocked. ||| Instalação DLSS cancelada ou bloqueada.
Failed to install DLSS: {0} ||| Erro ao instalar DLSS: {0}
Installing official NVIDIA Streamline SDK x64 (Authenticode)... ||| Instalando NVIDIA Streamline SDK x64 oficial (Authenticode)...
Official Streamline SDK x64 installed and validated. ||| Streamline SDK x64 oficial instalado e validado.
Streamline installation cancelled or blocked. ||| Instalação Streamline cancelada ou bloqueada.
Failed to install Streamline: {0} ||| Erro ao instalar Streamline: {0}
(No script is running, so nothing received this.) ||| (Nenhum script está em execução, então nada recebeu isto.)
(The port is not running.) ||| (O port não está em execução.)
{0} = {1} written to settings.ini. ||| {0} = {1} gravado em settings.ini.
Configured source: {0} ||| Fonte configurada: {0}
Expected output (.exe): {0} (not found — click Build Locally) ||| Saída esperada (.exe): {0} (não encontrado — clique em Compilar Localmente)
Source: {0} ||| Fonte: {0}
Output (.exe): {0} (SHA-256: {1}) ||| Saída (.exe): {0} (SHA-256: {1})
Game (GTA): {0} ||| Jogo (GTA): {0}
DLSS: {0}  ·  DLSS-G (FG): {1}  ·  Streamline: {2} ||| DLSS: {0}  ·  DLSS-G (FG): {1}  ·  Streamline: {2}
Missing ||| Ausente
OK ({n0} DLLs) ||| OK ({n0} DLLs)
Cloning/updating Git repository ({0})... ||| Clonando/atualizando repositório Git ({0})...
Checking local source ({0})... ||| Verificando origem local ({0})...
Repository/Cargo.toml not found at the specified source. ||| Repositório/Cargo.toml não encontrado na origem informada.
Security auditing {0} before building... ||| Auditando segurança de {0} antes de compilar...
Building {0} (cargo build --release -p larp)... ||| Compilando {0} (cargo build --release -p larp)...
Build sanitized ({n0} directory(ies) removed). ||| Build sanitizada ({n0} diretório(s) removido(s)).
Sanitizing HiveQueen-Larp build... ||| Sanitizando build HiveQueen-Larp...
Operation cancelled by user. ||| Operação cancelada pelo usuário.
Build cancelled by user. ||| Compilação cancelada pelo usuário.
Build blocked ({n0} breach(es) detected). ||| Compilação bloqueada ({n0} brecha(s) detectada(s)).

# ---- PortWatchDetailView & PortWatchService
SECURITY QUARANTINE — UNDER REVIEW ||| QUARENTENA DE SEGURANÇA — SOB REVISÃO
SYNC & EXECUTION BLOCKED ||| SINCRONIZAÇÃO & EXECUÇÃO BLOQUEADAS
Isolated Folder ||| Pasta Isolada
Git Sync (Clone/Fetch) ||| Git Sync (Clone/Fetch)
Sync Saves ||| Sincronizar Saves
Deletes the entire file chain of this build across all locations (install, source code, CargoTarget, and SHA-256 manifest). Preserves SharedSaves and the game folder. ||| Exclui toda a cadeia de arquivos desta build em todos os locais (instalação, código-fonte, CargoTarget e manifesto SHA-256). Preserva SharedSaves e a pasta do jogo.
ISOLATED INSTALL FOLDER (ZERO CONFLICT) ||| PASTA ISOLADA DE INSTALAÇÃO (ZERO CONFLITO)
GIT / LOCAL SOURCE OF THIS PORT ||| ORIGEM GIT / LOCAL DESTE PORT
Shared Save Vault: automatic sync on launch. ||| Shared Save Vault: sincronização automática no lançamento.
BLOCKED BY SECURITY QUARANTINE — Sync, build, and execution prevented (Under Review). ||| BLOQUEADO POR QUARENTENA DE SEGURANÇA — Sincronização, compilação e execução impedidas (Sob Revisão).
Shared Save Vault: blocked for this quarantined port. ||| Shared Save Vault: bloqueado para este port em quarentena.
Syncing / building isolated port... ||| Sincronizando / compilando port isolado...
Running: {0} ||| Em execução: {0}
Ready (isolated): {0} (SHA-256: {1}) ||| Pronto (isolado): {0} (SHA-256: {1})
Not compiled yet in {0}. Click 'Git Sync' or 'Audit & Build'. ||| Não compilado ainda em {0}. Clique em 'Git Sync' ou 'Auditar & Compilar'.
Shared Save Vault: Linked (Junction) ({0}) ||| Shared Save Vault: Vinculado (Junction) ({0})
Shared Save Vault: Auto-Sync Active ({0}) ||| Shared Save Vault: Auto-Sync Ativo ({0})
Shared Save Vault: automatic sync active ({0}) ||| Shared Save Vault: sincronização automática ativa ({0})
Port blocked under security review. ||| Port bloqueado sob revisão de segurança.
GTA folder (game_scarlett_master.exe) is not configured. Select it in Settings. ||| Pasta do GTA (game_scarlett_master.exe) não configurada. Selecione em Configurações.
Select local source folder for {0} ||| Selecionar pasta fonte local para {0}
Sanitize Build — {0} ||| Sanitizar Build — {0}
PortWatch HTTP {0} ||| PortWatch HTTP {0}
No active cloneable ports parsed from PortWatch feed. ||| Nenhum port clonável ativo encontrado no feed do PortWatch.
Active PortWatch port ({0}% progress) ||| Port PortWatch ativo ({0}% de progresso)
{n0} testers · Repository: {1} ||| {n0} testadores · Repositório: {1}
Repository: {0} ||| Repositório: {0}
🔒 BLOCKED — UNDER SECURITY REVIEW (sync and execution prevented) ||| 🔒 BLOQUEADO — SOB REVISÃO DE SEGURANÇA (sincronização e execução impedidas)
🔒 BLOCKED — UNDER SECURITY REVIEW ||| 🔒 BLOQUEADO — SOB REVISÃO DE SEGURANÇA
SECURITY QUARANTINE — Sync, build, and execution blocked in Hive Queen. Reason: breaches in Vodka launcher/updater (unsigned auto-updater + git.gtahub.st mirror fallback, hidden elevated PowerShell in pcsetup.rs, and UAC DLL hijacking in reflex.rs). Use Darner or HiveQueen-Larp. ||| SOB REVISÃO DE SEGURANÇA — Sincronização, compilação e execução bloqueadas no Hive Queen. Motivo: brechas no launcher/updater da Vodka (auto-updater sem assinatura criptográfica + fallback mirror git.gtahub.st, PowerShell elevado oculto no pcsetup.rs e DLL hijacking UAC no reflex.rs). Use Darner ou HiveQueen-Larp.
SECURITY QUARANTINE — Sync, build, and execution blocked in Hive Queen. ||| SOB REVISÃO DE SEGURANÇA — Sincronização, compilação e execução bloqueadas no Hive Queen.
Audited new base (v2026.12.11.02) · Hardened Hive Queen (no closed DLLs, auto-removal of .bat, offline-first) ||| Base nova auditada (v2026.12.11.02) · Hardened Hive Queen (sem DLLs fechadas, remoção automática de .bat, offline-first)
Core rebuilt by TrustNo1 (v2026.12.11.02: control hotkeys, automatic VRAM budget for 6 GB+ GPUs, smart preload, native 1440p, F1 with mouse, official signed NVIDIA/AMD SDKs). Hardened with Hive Queen layers: DARNER_UPDATE_CHECK=0, automatic removal of unsafe .bat scripts before build, SHA-256 pinning, and Shared Save Vault. ||| Núcleo reconstruído por TrustNo1 (v2026.12.11.02: hotkeys de controle, orçamento automático de VRAM para placas 6 GB+, preload inteligente, 1440p nativo, F1 com mouse, SDKs oficiais NVIDIA/AMD assinados). Protegido com camadas Hive Queen: DARNER_UPDATE_CHECK=0, remoção automática de scripts .bat inseguros antes da compilação, SHA-256 pinning e Shared Save Vault.
Active leader (RT Off 90.3% @ 28.9 FPS, RT On 87.0% @ 23.9 FPS) ||| Líder ativo (RT Off 90.3% @ 28.9 FPS, RT On 87.0% @ 23.9 FPS)
1,309 testers, 90% works, 0.63 crashes/hr, 10GB VRAM / 12GB RAM, 75% render (86% RT On). NVIDIA: 514 @ 28.5 FPS | AMD: 78 @ 30.3 FPS. Isolated from HiveQueen-Larp. ||| 1.309 testadores, 90% funcional, 0,63 crashes/h, 10GB VRAM / 12GB RAM, 75% render (86% RT On). NVIDIA: 514 @ 28.5 FPS | AMD: 78 @ 30.3 FPS. Isolado do HiveQueen-Larp.
Active high-fidelity port (RT Off 89.6% @ 23.1 FPS, 93% render; RT On 88.1% @ 24.2 FPS) ||| Port ativo de alta fidelidade (RT Off 89.6% @ 23.1 FPS, 93% render; RT On 88.1% @ 24.2 FPS)
99 testers, 83% works, 0.53 crashes/hr, 10.4GB VRAM / 11GB RAM. NVIDIA: 27 @ 23.8 FPS | AMD: 6 @ 24.9 FPS. ||| 99 testadores, 83% funcional, 0,53 crashes/h, 10,4GB VRAM / 11GB RAM. NVIDIA: 27 @ 23.8 FPS | AMD: 6 @ 24.9 FPS.
Active AMD-tuned LarpCity fork (RT Off 88.6% @ 28.0 FPS; RT On 86.3% @ 24.1 FPS) ||| Fork ativo do LarpCity otimizado para AMD (RT Off 88.6% @ 28.0 FPS; RT On 86.3% @ 24.1 FPS)
626 testers, 88% works, 0.81 crashes/hr, 11GB VRAM / 12GB RAM, 75% render (85% RT On). NVIDIA: 96 @ 27.1 FPS | AMD: 174 @ 27.8 FPS. ||| 626 testadores, 88% funcional, 0,81 crashes/h, 11GB VRAM / 12GB RAM, 75% render (85% RT On). NVIDIA: 96 @ 27.1 FPS | AMD: 174 @ 27.8 FPS.
Active AMD-optimized VIctory fork (RT On 85.2% @ 23.6 FPS, 85% render; RT Off 74.6%) ||| Fork ativo do VIctory otimizado para AMD (RT On 85.2% @ 23.6 FPS, 85% render; RT Off 74.6%)
73 testers, 83% works, 0.22 crashes/hr, 14GB VRAM / 12GB RAM. NVIDIA: 5 @ 13.5 FPS | AMD: 30 @ 22.9 FPS. ||| 73 testadores, 83% funcional, 0,22 crashes/h, 14GB VRAM / 12GB RAM. NVIDIA: 5 @ 13.5 FPS | AMD: 30 @ 22.9 FPS.
Active NVIDIA port (RT Off 80.6% @ 23.0 FPS, 75% render; RT On 70.0% @ 16.8 FPS) ||| Port ativo NVIDIA (RT Off 80.6% @ 23.0 FPS, 75% render; RT On 70.0% @ 16.8 FPS)
34 testers, 64% works, 0.51 crashes/hr, 14GB VRAM / 22GB RAM. NVIDIA: 16 @ 23.9 FPS. ||| 34 testadores, 64% funcional, 0,51 crashes/h, 14GB VRAM / 22GB RAM. NVIDIA: 16 @ 23.9 FPS.
Active AMD/Linux-popular VIctory xmem fork (RT Off 79.8% @ 21.2 FPS; RT On 72.9%) ||| Fork ativo VIctory xmem popular em AMD/Linux (RT Off 79.8% @ 21.2 FPS; RT On 72.9%)
210 testers (33 Win / 71 Lin), 89% works, 0.23 crashes/hr, 12.6GB VRAM / 18GB RAM, 72% render. NVIDIA: 5 @ 16.0 FPS | AMD: 98 @ 21.4 FPS. ||| 210 testadores (33 Win / 71 Lin), 89% funcional, 0,23 crashes/h, 12,6GB VRAM / 18GB RAM, 72% render. NVIDIA: 5 @ 16.0 FPS | AMD: 98 @ 21.4 FPS.
Active legacy AMD RX580 fork (RT Off 69.4% @ 27.2 FPS, 50% render) ||| Fork ativo legado para AMD RX580 (RT Off 69.4% @ 27.2 FPS, 50% render)
31 testers, 65% works, 0.15 crashes/hr. AMD: 14 @ 24.3 FPS. ||| 31 testadores, 65% funcional, 0,15 crashes/h. AMD: 14 @ 24.3 FPS.

# ---- SaveView & ModsView & AutoSave
Shared Save Vault (Shared Saves) ||| Shared Save Vault (Saves Compartilhados)
Your saves are centralized in %LOCALAPPDATA%\HiveQueen\SharedSaves and replicated/linked with automatic backup before any overwrite. ||| Seus saves ficam centralizados em %LOCALAPPDATA%\HiveQueen\SharedSaves e são replicados/vinculados com backup automático antes de qualquer sobrescrita.
Open Vault ||| Abrir Cofre
Backups ||| Backups
Auto-sync when playing ||| Sincronizar automaticamente ao jogar
Mode: ||| Modo:
Safe Auto-Sync (Recommended) ||| Auto-Sync Seguro (Recomendado)
NTFS Link (Junction) ||| Link NTFS (Junction)
PER-PORT STATUS (HIVEQUEEN-LARP & PORTWATCH VI) ||| STATUS POR PORT (HIVEQUEEN-LARP & PORTWATCH VI)
Refresh List ||| Atualizar Lista
Sync ||| Sync
Open ||| Abrir
Import Local Save (.zip) & Restore ||| Importar Save Local (.zip) & Restauração
Import local .zip packages with automatic backup to saves.old and quick restore. ||| Importe pacotes .zip locais com backup automático em saves.old e restauração rápida.
Import Local .zip... ||| Importar .zip Local...
Install Selected ||| Instalar Selecionado
Restore Backup (Re-Save) ||| Restaurar Backup (Re-Save)
Empty ||| Vazio
{n0} file(s) · {1} · Last updated: {2} ||| {n0} arquivo(s) · {1} · Última atualização: {2}
Syncing saves from all ports to the Vault... ||| Sincronizando saves de todos os ports com o Cofre...
Sync complete ({n0}/{n1} ports): {n2} -> Vault, {n3} -> Ports, {n4} backup(s). ||| Sincronização concluída ({n0}/{n1} ports): {n2} -> Cofre, {n3} -> Ports, {n4} backup(s).
Offline mode: no local .zip in saves\ folder. Use 'Import Local .zip...'. ||| Modo offline: nenhum .zip local na pasta saves\. Use 'Importar .zip Local...'.
{n0} local save(s) available (100% offline). ||| {n0} save(s) locais disponíveis (100% offline).
   Installed: HiveQueen-Larp |||    Instalado: HiveQueen-Larp
Imported locally: {0} ||| Importado localmente: {0}
Installing {0}... ||| Instalando {0}...
{0} installed into HiveQueen-Larp (backup in saves.old). ||| {0} instalado em HiveQueen-Larp (backup em saves.old).
Error installing save: {0} ||| Erro ao instalar save: {0}
Backup saves.old restored. ||| Backup saves.old restaurado.
Failed to restore: {0} ||| Falha ao restaurar: {0}
Mods & Local Integrity Scanner ||| Mods & Scanner Local de Integridade
Mods Folder — HiveQueen-Larp ||| Pasta de Mods — HiveQueen-Larp
%LOCALAPPDATA%\HiveQueen-Larp\mods. No external third-party downloaders are allowed. ||| %LOCALAPPDATA%\HiveQueen-Larp\mods. Nenhum downloader externo de terceiros é permitido.
Open Mods Folder ||| Abrir Pasta de Mods
LOCAL DLL / ASI SCANNER (AUTHENTICODE & SHA-256) ||| SCANNER LOCAL DE DLL / ASI (AUTHENTICODE & SHA-256)
Refresh Scanner ||| Atualizar Scanner
WARNING: Any .dll or .asi placed manually in mods\ folders will be flagged by Integrity Guard before launch. ||| AVISO: Qualquer .dll ou .asi colocada manualmente nas pastas mods\ será sinalizada pelo Integrity Guard antes do lançamento.
No external DLL/ASI detected in local mods folders. ||| Nenhuma DLL/ASI externa detectada nas pastas de mods locais.

# ---- InspectorView
Security & Inspection (Repo & Security Inspector) ||| Segurança & Inspeção (Repo & Security Inspector)
Audit commits, diffs, SHA-256 hashes, Authenticode, and source code before compiling. ||| Audite commits, diffs, hashes SHA-256, Authenticode e código-fonte antes de compilar.
Security & Integrity Scan ||| Varredura de Segurança & Integridade
Refresh Git ||| Atualizar Git
View git diff HEAD ||| Ver git diff HEAD
GIT STATUS ||| GIT STATUS
GIT LOG (Click for git show) ||| GIT LOG (Clique para git show)
DIFF / SECURITY REPORT ||| DIFF / RELATÓRIO DE SEGURANÇA
Folder not found: {0} ||| Pasta não encontrada: {0}
Loading git status / log / diff from {0}... ||| Carregando git status / log / diff de {0}...
Git not found on this user/system. ||| Git não encontrado neste usuário/sistema.
(Git not installed or not in PATH.) ||| (Git não instalado ou fora do PATH.)
CURRENT DIFF (git diff HEAD) ||| DIFF ATUAL (git diff HEAD)
REPORT — SECURITY & INTEGRITY SCAN ||| RELATÓRIO — VARREDURA DE SEGURANÇA & INTEGRIDADE
Running SHA-256, Authenticode, and source code scan... ||| Executando varredura de SHA-256, Authenticode e código-fonte...
Security scan in progress... ||| Varredura de segurança em andamento...
✔ 0 BREACHES FOUND — CLEAN CODE ({n0} binary(ies) checked, 0 SHA-256 mismatches). ||| ✔ 0 BRECHAS ENCONTRADAS — CÓDIGO LIMPO ({n0} binário(s) checados, 0 divergências SHA-256).
⚠ ALERT: {n0} breach(es) in source code | {n1} SHA-256 mismatch(es). ||| ⚠ ALERTA: {n0} brecha(s) no código-fonte | {n1} divergência(s) SHA-256.

# ---- SettingsView & Update / Toolchain / Origin Setup
GTA VI folder, game executable, isolated storage, and offline policy. ||| Pasta do GTA VI, executável do jogo, armazenamento isolado e política offline.
ZERO AUTO-UPDATE · Release notes check only (manual install) ||| ZERO AUTO-UPDATE · Verificação apenas de notas (instalação manual)
Auto Update: OFF (LOCKED) ||| Auto Update: OFF (LOCKED)
Centralized base for the Launcher, initial saves, and local tools (zero hidden scripts). ||| Base centralizada para o Launcher, saves iniciais e ferramentas locais (zero scripts ocultos).
Checking Git, Rust/Cargo, and MSVC C++ Build Tools... ||| Verificando Git, Rust/Cargo e MSVC C++ Build Tools...
GAME FOLDER (GTA VI) ||| PASTA DO JOGO (GTA VI)
Select Executable ||| Selecionar Executável
GAME EXECUTABLE (game_scarlett_master.exe) ||| EXECUTÁVEL DO JOGO (game_scarlett_master.exe)
Storage & Shader Cache ||| Armazenamento & Cache de Shaders
Size of isolated HiveQueen-Larp cache and local directories. ||| Tamanho do cache isolado do HiveQueen-Larp e diretórios locais.
Refresh Sizes ||| Atualizar Tamanhos
Shader Cache — HiveQueen-Larp ||| Cache de Shaders — HiveQueen-Larp
Clear Cache ||| Limpar Cache
Clear shader cache in {0}? ||| Limpar o cache de shaders em {0}?
Error clearing cache: {0} ||| Erro ao limpar cache: {0}
v{0} · ARMORED OFFLINE ||| v{0} · OFFLINE BLINDADO
v{0} — ZERO AUTO-UPDATE (Armored Offline Mode) ||| v{0} — ZERO AUTO-UPDATE (Modo Offline Blindado)
v{0} — Manual Policy (click 'Check for Updates' when online) ||| v{0} — Política Manual (clique em 'Procurar Atualizações' quando estiver online)
v{0} · UP TO DATE ||| v{0} · ATUALIZADO
{0} -> {1} AVAILABLE ||| {0} -> {1} DISPONÍVEL
New version found: {0} (installed: {1}) — Nothing downloaded. Click to view notes or update manually. ||| Nova versão encontrada: {0} (instalada: {1}) — Nada foi baixado. Clique para ver notas ou atualizar manualmente.
Update to {0} Now (SHA-256) ||| Atualizar para {0} Agora (SHA-256)
You are on the latest official version ({0}) · Auto-Update DISABLED. ||| Você está na última versão oficial ({0}) · Auto-Update DESATIVADO.
Git: {0}  ·  Rust/Cargo: {1}  ·  MSVC C++ & Windows SDK: {2} ||| Git: {0}  ·  Rust/Cargo: {1}  ·  MSVC C++ & Windows SDK: {2}
Present (Hive Queen Launcher.lnk) ||| Presente (Hive Queen Launcher.lnk)
Not created yet ||| Ainda não criado

# ---- SecurityService Dialogs
HIVE QUEEN AUDIT — 0 BREACHES FOUND ||| AUDITORIA HIVE QUEEN — 0 BRECHAS ENCONTRADAS
✔ 0 BREACHES FOUND — CLEAN AND VERIFIED CODE ||| ✔ 0 BRECHAS ENCONTRADAS — CÓDIGO LIMPO E VERIFICADO
Proceed with Safe Build ||| Prosseguir com Compilação Segura
SECURITY ALERT — {n0} BREACH(ES) DETECTED ||| ALERTA DE SEGURANÇA — {n0} BRECHA(S) DETECTADA(S)
Cancel Build (Recommended) ||| Cancelar Compilação (Recomendado)
Ignore Alert and Build Anyway ||| Ignorar Alerta e Compilar Mesmo Assim
Close Alert Report ||| Fechar Relatório de Alerta
TRANSPARENCY CONFIRMATION — OFFICIAL SDK ||| CONFIRMAÇÃO DE TRANSPARÊNCIA — SDK OFICIAL
Confirm and Run ||| Confirmar e Executar
Cancel Launch ||| Cancelar Lançamento
Assume Risk and Proceed ||| Assumir Risco e Prosseguir
Understood (Cancel Launch) ||| Entendido (Cancelar Lançamento)

# ---- KeybindsWindow (v2.4.0 Cyber-Hive Dark)
Shortcuts & Keybinds ||| Atalhos & Teclas
Hive Queen Launcher, HiveQueen-Larp (F9/F10) & Darner controls ||| Hive Queen Launcher, HiveQueen-Larp (F9/F10) & controles Darner
LAUNCHER SHORTCUTS ||| ATALHOS DO LAUNCHER
IN-GAME · HIVEQUEEN-LARP / CNF ||| NO JOGO · HIVEQUEEN-LARP / CNF
IN-GAME · DARNER & CONTROLS ||| NO JOGO · DARNER & CONTROLES
Switch to Community & Presets ||| Ir para Comunidade & Presets
Switch to Hive (Home) ||| Ir para Colmeia (Início)
Switch to HiveQueen-Larp ||| Ir para HiveQueen-Larp
Switch to Shared Save Vault ||| Ir para Shared Save Vault
Switch to Mods & DLL Scanner ||| Ir para Mods & Scanner DLL
Switch to Security Inspector ||| Ir para Inspetor de Segurança
Switch to Settings ||| Ir para Configurações
Sync Community & PortWatch (Manual) ||| Sincronizar Comunidade & PortWatch (Manual)
Search Community Presets ||| Buscar Presets na Comunidade
Open Shortcuts & Keybinds ||| Abrir Atalhos & Teclas
Toggle FPS & VRAM Performance Panel ||| Alternar Painel de Desempenho (FPS & VRAM)
Open In-Game Graphics Menu (DLSS / FSR / Frame Gen / Reflex) ||| Abrir Menu Gráfico no Jogo (DLSS / FSR / Frame Gen / Reflex)
Toggle Borderless / Fullscreen ||| Alternar Tela Cheia / Sem Bordas
Open Darner In-Game Settings & Key Bindings ||| Abrir Configurações & Teclas do Darner no Jogo
Toggle FPS Advisor (What Limits FPS) ||| Alternar Advisor de FPS (O que limita os FPS)
Toggle Darner Stats Panel ||| Alternar Painel de Estatísticas do Darner
Move (Up / Down / Left / Right) ||| Mover (Cima / Baixo / Esquerda / Direita)
Right Trigger (RT) / Left Trigger (LT) ||| Gatilho Direito (RT) / Gatilho Esquerdo (LT)
Gamepad A ||| Controle A
Gamepad B ||| Controle B
Gamepad X ||| Controle X
Gamepad Y ||| Controle Y
Left Bumper (LB) / Right Bumper (RB) ||| Botão LB / Botão RB
Left Stick (LS) / Right Stick (RS) ||| Analógico Esq. (LS) / Analógico Dir. (RS)
Menu / View ||| Menu / View
D-pad (Up / Down / Left / Right) ||| Direcional (Cima / Baixo / Esquerda / Direita)
In-game: HiveQueen-Larp uses F9 (FPS/VRAM) and F10 (Graphics Menu -> settings.ini). Darner uses F1 (Menu & Key Bindings -> bindings.ini), F2 (FPS Advisor) and F3 (Stats Panel). ||| No jogo: HiveQueen-Larp usa F9 (FPS/VRAM) e F10 (Menu Gráfico -> settings.ini). Darner usa F1 (Menu & Teclas -> bindings.ini), F2 (Advisor FPS) e F3 (Painel Stats).
In-game: HiveQueen-Larp uses F9 (FPS/VRAM) and F10 (Graphics Menu -> settings.ini). Darner saves key bindings in bindings.ini in {0}. ||| No jogo: HiveQueen-Larp usa F9 (FPS/VRAM) e F10 (Menu Gráfico -> settings.ini). Darner salva as teclas em bindings.ini em {0}.

# ---- CNF / F10 Settings Values (Models/CnfSettings.cs)
default ||| padrão
off ||| desligado
on ||| ligado
low ||| baixo
medium ||| médio
high ||| alto
ultra ||| ultra
quality ||| qualidade
balanced ||| equilibrado
performance ||| desempenho
ultra performance ||| ultra desempenho
full ||| completo
Full ||| Completo
Ultra ||| Ultra
Performance ||| Desempenho
Boost ||| Boost
boost ||| boost
1 level down ||| 1 nível abaixo
2 levels down ||| 2 níveis abaixo

# ---- v2.4.3 Smart 1-Click Hardware x Engine Presets
⚡ Auto-Preset (Your PC): ||| ⚡ Auto-Preset (Seu PC):
Balanced ||| Balanceado
Quality ||| Qualidade
Automatically optimizes for maximum FPS on your hardware (GPU/VRAM) ||| Otimiza automaticamente para o máximo de FPS no seu hardware (GPU/VRAM)
Recommended balance between FPS and visual sharpness for your hardware ||| Equilíbrio recomendado entre FPS e nitidez para o seu hardware
Prioritizes visual fidelity while keeping your GPU VRAM stable ||| Prioriza fidelidade visual mantendo estabilidade na VRAM da sua GPU
Performance (Max FPS) ||| Desempenho (Máx. FPS)
Balanced (Recommended) ||| Balanceado (Recomendado)
Quality (Visual) ||| Qualidade (Visual)
Engine ||| Engine
Profile ||| Perfil
Texture detail lowered to prevent 6–8 GB VRAM spillover stutters/FPS drops. ||| Detalhe de texturas reduzido para evitar estouro de VRAM (6–8 GB) e quedas de FPS.
Full texture streaming enabled for high-VRAM GPU. ||| Streaming de texturas completo ativado para GPU com VRAM alta.
1-Click Smart Hardware Preset ||| Auto-Preset Inteligente (1-Clique)
Apply these {0} optimized settings to {1} now? (Creates automatic .hq.bak backup) ||| Aplicar estas {0} configurações otimizadas em {1} agora? (Cria backup .hq.bak automático)

# ---- ALL 97 CNF / F10 Graphic Settings (Models/CnfSettings.cs)
Resolution ||| Resolução
Output size the title renders at: its window, its back buffers and the targets sized from the output (the render size is a part of it). Takes effect at the next start (the title makes its window and back buffers at this size once, at start). ||| Tamanho de saída em que o jogo renderiza: a janela, os back buffers e os alvos dimensionados a partir da saída (o tamanho de renderização é uma fração dele). Entra em vigor na próxima inicialização (o jogo cria a janela e os back buffers nesse tamanho uma vez, ao abrir).
Frame-rate cap ||| Limite de FPS
Frames a second the title aims for: the frame interval it asks for and the least step of its game clock. Takes effect at once. ||| Quadros por segundo que o jogo busca: o intervalo de quadro solicitado e o menor passo do relógio do jogo. Entra em vigor imediatamente.
Upscaler ||| Upscaler
What upscales the picture: NVIDIA DLSS, or AMD FSR (FSR 4 on the AMD cards that have it, else FSR 3.1), in place of the title's own, which renders at two thirds of the output size (off). Takes effect at once: the title makes its renderer's resources again. ||| O que faz o upscaling da imagem: NVIDIA DLSS ou AMD FSR (FSR 4 nas placas AMD compatíveis, senão FSR 3.1), no lugar do nativo do jogo, que renderiza a dois terços da saída (desligado). Entra em vigor imediatamente: o jogo recria os recursos do renderizador.
Upscaler mode ||| Modo do upscaler
Render size while DLSS or FSR upscales, each side as a part of the output's: quality 0.667, balanced 0.58, performance 0.5, ultra performance 0.333, to the nearest multiple of 16 pixels. Takes effect at once: the title makes its renderer's resources again. ||| Tamanho de renderização enquanto DLSS ou FSR faz upscaling, cada lado como fração da saída: qualidade 0,667, equilibrado 0,58, desempenho 0,5, ultra desempenho 0,333, arredondado para múltiplos de 16 pixels. Entra em vigor imediatamente.
Upscaler sharpening ||| Nitidez do upscaler
Sharpening of the upscaled picture: FSR's own under FSR, NVIDIA Image Scaling's under DLSS, none with the title's own upscaler. The title's own sharpening never runs with an upscaler. Takes effect at once. ||| Nitidez da imagem com upscaling: própria do FSR no FSR, NVIDIA Image Scaling no DLSS, nenhuma no upscaler nativo do jogo. A nitidez nativa nunca roda junto com um upscaler. Entra em vigor imediatamente.
Frame generation ||| Geração de quadros
Pictures generated between the title's frames: one, two or three to each (2x to 4x; FSR makes one). Needs DLSS or FSR upscaling. Takes effect at once. ||| Quadros gerados entre os quadros do jogo: um, dois ou três por quadro (2x a 4x; FSR gera um). Requer upscaling DLSS ou FSR. Entra em vigor imediatamente.
Frame generator ||| Gerador de quadros
What generates the pictures between the title's frames: NVIDIA DLSS frame generation, or AMD FSR's. Either works with either upscaler. Takes effect at once. ||| O que gera os quadros intermediários: geração de quadros NVIDIA DLSS ou AMD FSR. Qualquer um funciona com qualquer upscaler. Entra em vigor imediatamente.
NVIDIA Reflex ||| NVIDIA Reflex
The driver starts each frame's game tick as late as the card can take the frame, so what the pad does shows sooner. Boost also holds the card at its highest clock. NVIDIA cards. Takes effect at once. ||| O driver inicia o tick do jogo o mais tarde possível para a placa processar o quadro, reduzindo a latência do controle. Boost também mantém a GPU no clock máximo. Placas NVIDIA. Entra em vigor imediatamente.
Texture detail ||| Detalhe das texturas
Streamed textures one or two levels coarser than the title asks for, at every distance: each level down takes about three quarters off the nearest textures' memory on the card. For a card whose memory fills (the VRAM row of the panel, F9). Takes effect at once. ||| Texturas em streaming um ou dois níveis mais simples que o pedido pelo jogo, em todas as distâncias: cada nível abaixo reduz cerca de 3/4 da memória das texturas próximas na GPU. Útil se a VRAM encher (linha VRAM do painel F9). Entra em vigor imediatamente.
Render scale (title's) ||| Escala de renderização (jogo)
The title's own render size as a part of the output size; while DLSS or FSR upscales its size is used instead. Takes effect at once: the title makes its renderer's resources again. ||| Escala de renderização nativa do jogo em relação à saída; quando DLSS ou FSR está ativo, a escala do upscaler é usada no lugar. Entra em vigor imediatamente.
Temporal anti-aliasing ||| Anti-aliasing temporal (TAA)
The title's temporal anti-aliasing: 0 turns it off, above 0 on (1 is the title's default). Takes effect at once: the title makes its renderer's resources again. ||| Anti-aliasing temporal nativo do jogo: 0 desliga, acima de 0 liga (1 é o padrão do jogo). Entra em vigor imediatamente.
Motion blur ||| Desfoque de movimento
The title's motion blur. Takes effect at once: the title makes its renderer's resources again. ||| Desfoque de movimento (motion blur) do jogo. Entra em vigor imediatamente.
Motion blur limit ||| Limite do desfoque de movimento
Longest blur, the limit of the motion blur's length (the title's default is 16). Takes effect at once. ||| Comprimento máximo do desfoque de movimento (o padrão do jogo é 16). Entra em vigor imediatamente.
Motion blur scale ||| Escala do desfoque de movimento
Strength of the motion blur, a factor on its length (the title's default is 1). Takes effect at once. ||| Intensidade do desfoque de movimento, um fator multiplicador sobre seu comprimento (o padrão do jogo é 1). Entra em vigor imediatamente.
Gamma ||| Gama
The picture's gamma, 2.4 at the title's default of 15 (gamma x 0.0533 + 1.6). Takes effect at once. ||| Gama da imagem, 2,4 no padrão 15 do jogo (gama x 0,0533 + 1,6). Entra em vigor imediatamente.
Sync interval ||| Intervalo de sincronização (V-Sync)
Display refreshes a frame; it sets the frame rate only while the frame-rate cap is 0. Takes effect at once: the title makes its renderer's resources again. ||| Atualizações de tela por quadro; define o FPS apenas quando o limite de FPS é 0. Entra em vigor imediatamente.
Desired frame rate ||| Taxa de quadros desejada
A frame rate the title keeps beside the cap; no reader of it was found. Takes effect at once. ||| Taxa de quadros mantida ao lado do limite; nenhum leitor dela foi encontrado. Entra em vigor imediatamente.
Sun shadow quality ||| Qualidade das sombras do sol
Quality of the sun's shadows. Takes effect at once: the title makes its renderer's resources again. ||| Qualidade das sombras do sol. Entra em vigor imediatamente: o jogo recria os recursos do renderizador.
Global illumination quality ||| Qualidade da iluminação global
Quality of the global illumination. Takes effect at once: the title makes its renderer's resources again. ||| Qualidade da iluminação global (GI). Entra em vigor imediatamente: o jogo recria os recursos do renderizador.
Graphics quality preset ||| Predefinição de qualidade gráfica
The title's graphics preset number; no reader of it was found. Takes effect at once. ||| Número da predefinição gráfica do jogo; nenhum leitor dela foi encontrado. Entra em vigor imediatamente.
Lighting quality ||| Qualidade da iluminação
Quality of the lighting. Takes effect at once. ||| Qualidade da iluminação. Entra em vigor imediatamente.
Local shadow quality ||| Qualidade das sombras locais
Quality of the shadows of local lights. Takes effect at once: the title makes its renderer's resources again. ||| Qualidade das sombras de luzes locais. Entra em vigor imediatamente: o jogo recria os recursos do renderizador.
Mirror quality ||| Qualidade dos espelhos
Quality of mirror reflections. Takes effect at once: the title makes its renderer's resources again. ||| Qualidade dos reflexos em espelhos. Entra em vigor imediatamente: o jogo recria os recursos do renderizador.
Particle quality ||| Qualidade das partículas
Quality of particles. Takes effect at once. ||| Qualidade das partículas. Entra em vigor imediatamente.
Reflection quality ||| Qualidade dos reflexos
Quality of reflections. Takes effect at once: the title makes its renderer's resources again. ||| Qualidade dos reflexos. Entra em vigor imediatamente: o jogo recria os recursos do renderizador.
Subsurface scattering ||| Espalhamento subsuperficial (SSS)
Quality of subsurface scattering (skin and the like). Takes effect at once: the title makes its renderer's resources again. ||| Qualidade do espalhamento subsuperficial (pele e semelhantes). Entra em vigor imediatamente: o jogo recria os recursos do renderizador.
Tessellation ||| Tesselação
Tessellation level. Takes effect at once. ||| Nível de tesselação. Entra em vigor imediatamente.
Texture quality ||| Qualidade das texturas
Texture quality; no reader of it was found. Takes effect at once. ||| Qualidade das texturas; nenhum leitor dela foi encontrado. Entra em vigor imediatamente.
Volumetrics quality ||| Qualidade de volumétricos
Quality of volumetric effects (fog, light shafts). Takes effect at once. ||| Qualidade dos efeitos volumétricos (névoa, feixes de luz). Entra em vigor imediatamente.
Water quality ||| Qualidade da água
Quality of water. Takes effect at once. ||| Qualidade da água. Entra em vigor imediatamente.
Asynchronous compute ||| Computação assíncrona
Lets the title run work on its asynchronous compute queue. Takes effect at once. ||| Permite que o jogo execute tarefas na fila de computação assíncrona da GPU. Entra em vigor imediatamente.
Light through thin surfaces ||| Luz em superfícies finas
Quality of light through thin surfaces (leaves, cloth). Takes effect at once. ||| Qualidade da luz atravessando superfícies finas (folhas, tecidos). Entra em vigor imediatamente.
Ray-tracing structure quality ||| Qualidade das estruturas de Ray Tracing
Quality of the ray-tracing structures. Takes effect at once. ||| Qualidade das estruturas BVH de ray tracing. Entra em vigor imediatamente.
Damage models ||| Modelos de dano
Damage models of vehicles and objects. Takes effect at once. ||| Modelos de dano de veículos e objetos. Entra em vigor imediatamente.
Decal quality ||| Qualidade dos decalques
Quality of decals. Takes effect at once. ||| Qualidade dos decalques (marcas, impactos). Entra em vigor imediatamente.
Decoration texture shift ||| Deslocamento de texturas de decoração
Resolution of decoration textures, as a power-of-two shift down. Takes effect at once: the title makes its renderer's resources again. ||| Resolução das texturas de decoração, como redução em potência de dois. Entra em vigor imediatamente.
Deep surface quality ||| Qualidade de superfícies profundas
Quality of deep surfaces (snow, mud, sand that deforms). Takes effect at once: the title makes its renderer's resources again. ||| Qualidade de superfícies deformáveis (neve, lama, areia). Entra em vigor imediatamente.
Sun screen-space shadows ||| Sombras do sol em espaço de tela
Quality of the sun's screen-space shadows. Takes effect at once. ||| Qualidade das sombras do sol em screen-space. Entra em vigor imediatamente.
Fur display quality ||| Qualidade de pelos
Quality of fur. Takes effect at once. ||| Qualidade de exibição de pelos. Entra em vigor imediatamente.
Grass detail distance ||| Distância de detalhe da grama
Distance scale of grass detail. Takes effect at once. ||| Escala de distância do nível de detalhe da grama. Entra em vigor imediatamente.
Hair memory budget ||| Orçamento de memória do cabelo
Memory budget of hair on the card. Takes effect at once. ||| Orçamento de memória para cabelos na GPU. Entra em vigor imediatamente.
Hair simulation quality ||| Qualidade da simulação de cabelo
Quality of the hair simulation. Takes effect at once. ||| Qualidade da simulação física de cabelos. Entra em vigor imediatamente.
Object detail distance ||| Distância de detalhe de objetos
Distance scale of object detail. Takes effect at once. ||| Escala de distância do nível de detalhe (LOD) de objetos. Entra em vigor imediatamente.
Texture distance, all ||| Distância de textura, geral
Texture detail distance scale, all textures. Takes effect at once. ||| Escala de distância de detalhe para todas as texturas. Entra em vigor imediatamente.
Texture distance, high mat ||| Distância de textura, mat. alta
Texture detail distance scale, high-detail materials. Takes effect at once. ||| Escala de distância de detalhe para materiais de alta qualidade. Entra em vigor imediatamente.
Texture distance, medium mat ||| Distância de textura, mat. média
Texture detail distance scale, medium-detail materials. Takes effect at once. ||| Escala de distância de detalhe para materiais de qualidade média. Entra em vigor imediatamente.
Texture distance, low mat ||| Distância de textura, mat. baixa
Texture detail distance scale, low-detail materials. Takes effect at once. ||| Escala de distância de detalhe para materiais de baixa qualidade. Entra em vigor imediatamente.
Texture distance, buildings ||| Distância de textura, edifícios
Texture detail distance scale, buildings. Takes effect at once. ||| Escala de distância de detalhe de texturas para edifícios. Entra em vigor imediatamente.
Texture distance, objects ||| Distância de textura, objetos
Texture detail distance scale, objects. Takes effect at once. ||| Escala de distância de detalhe de texturas para objetos. Entra em vigor imediatamente.
Texture distance, HD models ||| Distância de textura, modelos HD
Texture detail distance scale, high-detail models. Takes effect at once. ||| Escala de distância de detalhe de texturas para modelos HD. Entra em vigor imediatamente.
Texture distance, lone HD ||| Distância de textura, HD isolados
Texture detail distance scale, high-detail models without a parent. Takes effect at once. ||| Escala de distância de detalhe de texturas para modelos HD sem pai. Entra em vigor imediatamente.
Texture distance, distant ||| Distância de textura, distantes
Texture detail distance scale, distant models. Takes effect at once. ||| Escala de distância de detalhe de texturas para modelos distantes. Entra em vigor imediatamente.
Texture distance, far 1 ||| Distância de textura, longe 1
Texture detail distance scale, far models, level 1. Takes effect at once. ||| Escala de distância de detalhe de texturas para modelos afastados, nível 1. Entra em vigor imediatamente.
Texture distance, far 2 ||| Distância de textura, longe 2
Texture detail distance scale, far models, level 2. Takes effect at once. ||| Escala de distância de detalhe de texturas para modelos afastados, nível 2. Entra em vigor imediatamente.
Texture distance, far 3 ||| Distância de textura, longe 3
Texture detail distance scale, far models, level 3. Takes effect at once. ||| Escala de distância de detalhe de texturas para modelos afastados, nível 3. Entra em vigor imediatamente.
Texture distance, far 4 ||| Distância de textura, longe 4
Texture detail distance scale, far models, level 4. Takes effect at once. ||| Escala de distância de detalhe de texturas para modelos afastados, nível 4. Entra em vigor imediatamente.
Small object cull size ||| Corte de objetos pequenos
Size under which small objects are not drawn. Takes effect at once. ||| Tamanho mínimo abaixo do qual objetos pequenos não são desenhados. Entra em vigor imediatamente.
Texture upgrades a frame ||| Melhorias de textura por quadro
Texture detail upgrades the streamer makes a frame at most. Takes effect at once. ||| Máximo de atualizações de detalhe de textura por quadro no streamer. Entra em vigor imediatamente.
Texture streaming quality ||| Qualidade do streaming de texturas
Quality of texture streaming. Takes effect at once. ||| Qualidade do streaming de texturas. Entra em vigor imediatamente.
Lens flare resolution shift ||| Escala de resolução do lens flare
Resolution of lens flares, as a power-of-two division of the screen. Takes effect at once. ||| Resolução dos reflexos de lente (lens flare), como divisão em potência de dois da tela. Entra em vigor imediatamente.
People texture limit ||| Limite de textura de pessoas
Highest texture quality of people. Takes effect at once. ||| Qualidade máxima de textura para personagens/pedestres. Entra em vigor imediatamente.
People props texture limit ||| Limite de textura de acessórios
Highest texture quality of people's props. Takes effect at once. ||| Qualidade máxima de textura para acessórios de personagens. Entra em vigor imediatamente.
Parallax occlusion quality ||| Qualidade de oclusão por paralaxe
Quality of parallax occlusion mapping. Takes effect at once. ||| Qualidade do mapeamento de oclusão por paralaxe (POM). Entra em vigor imediatamente.
Ray-traced sun shadows ||| Sombras do sol com Ray Tracing
Ray-traced shadows of the sun. Takes effect at once. ||| Sombras do sol via ray tracing. Entra em vigor imediatamente.
Ray-traced local shadows ||| Sombras locais com Ray Tracing
Ray-traced shadows of local lights. Takes effect at once. ||| Sombras de luzes locais via ray tracing. Entra em vigor imediatamente.
Ray-traced distant lights ||| Luzes distantes com Ray Tracing
Ray-traced shadows of distant lights. Takes effect at once. ||| Sombras de luzes distantes via ray tracing. Entra em vigor imediatamente.
Ray-traced moving shadows ||| Sombras dinâmicas com Ray Tracing
Ray-traced shadows of moving objects. Takes effect at once. ||| Sombras de objetos em movimento via ray tracing. Entra em vigor imediatamente.
See-through shadow quality ||| Qualidade de sombras translúcidas
Quality of shadows of see-through surfaces. Takes effect at once. ||| Qualidade de sombras de superfícies translúcidas. Entra em vigor imediatamente.
Tinted see-through shadows ||| Sombras translúcidas coloridas
Tinted shadows of see-through surfaces. Takes effect at once. ||| Sombras coloridas de superfícies translúcidas. Entra em vigor imediatamente.
Grass shadows ||| Sombras da grama
Quality of grass shadows. Takes effect at once. ||| Qualidade das sombras da grama. Entra em vigor imediatamente.
Long shadows ||| Sombras longas
Long shadows. Takes effect at once. ||| Sombras longas (nascer/pôr do sol). Entra em vigor imediatamente.
Particle shadows ||| Sombras de partículas
Shadows of particles. Takes effect at once. ||| Sombras projetadas por partículas. Entra em vigor imediatamente.
Soft shadows ||| Sombras suaves
Soft shadows. Takes effect at once: the title makes its renderer's resources again. ||| Sombras suaves. Entra em vigor imediatamente: o jogo recria os recursos do renderizador.
Sharpening strength (adv.) ||| Força da nitidez (avançado)
A second sharpening strength, of the advanced part; no reader of it was found. Takes effect at once. ||| Segunda força de nitidez da seção avançada; nenhum leitor dela foi encontrado. Entra em vigor imediatamente.
Screen-space samples ||| Amostras em espaço de tela
Samples of the screen-space reflection and occlusion. Takes effect at once. ||| Número de amostras de reflexo e oclusão em espaço de tela (SSRO). Entra em vigor imediatamente.
Transfer queues ||| Filas de transferência
Lets the title use its transfer queues. Takes effect at once. ||| Permite que o jogo use suas filas de transferência da GPU. Entra em vigor imediatamente.
Tree quality ||| Qualidade das árvores
Quality of trees. Takes effect at once. ||| Qualidade das árvores e folhagens. Entra em vigor imediatamente.
Tree tessellation ||| Tesselação de árvores
Tessellation of trees. Takes effect at once. ||| Tesselação geométrica de árvores. Entra em vigor imediatamente.
Imposter quality ||| Qualidade de impostores
Quality of imposters (flat stand-ins for distant objects). Takes effect at once. ||| Qualidade de impostores (substitutos planos para objetos distantes). Entra em vigor imediatamente.
Vehicle detail bias ||| Viés de detalhe de veículos
Detail bias of vehicles. Takes effect at once. ||| Viés de nível de detalhe (LOD) de veículos. Entra em vigor imediatamente.
Vehicle texture limit ||| Limite de textura de veículos
Highest texture quality of vehicles. Takes effect at once. ||| Qualidade máxima de textura dos veículos. Entra em vigor imediatamente.
High-detail vehicles ||| Veículos em alto detalhe
Vehicles in high detail at once. Takes effect at once. ||| Quantidade simultânea de veículos em alto detalhe. Entra em vigor imediatamente.
Volumetric lighting quality ||| Qualidade de iluminação volumétrica
Quality of the lighting of volumetric effects. Takes effect at once: the title makes its renderer's resources again. ||| Qualidade da iluminação dos efeitos volumétricos. Entra em vigor imediatamente: o jogo recria os recursos do renderizador.
Volumetric full resolution ||| Volumétricos em resolução total
Ray marching of volumetric effects at an unclamped resolution. Takes effect at once: the title makes its renderer's resources again. ||| Ray marching de efeitos volumétricos em resolução sem limite. Entra em vigor imediatamente: o jogo recria os recursos do renderizador.
Water lighting quality ||| Qualidade da iluminação da água
Quality of the lighting of water. Takes effect at once: the title makes its renderer's resources again. ||| Qualidade da iluminação da água. Entra em vigor imediatamente: o jogo recria os recursos do renderizador.
Water reflection width ||| Largura do reflexo na água
Width of the water reflection. Takes effect at once. ||| Largura do buffer de reflexos na água. Entra em vigor imediatamente.
Water reflection height ||| Altura do reflexo na água
Height of the water reflection. Takes effect at once. ||| Altura do buffer de reflexos na água. Entra em vigor imediatamente.
Water screen-space reflection ||| Reflexo em espaço de tela na água
Screen-space reflections on water. Takes effect at once. ||| Reflexos em espaço de tela (SSR) na superfície da água. Entra em vigor imediatamente.
Water simulation quality ||| Qualidade da simulação da água
Quality of the water simulation. Takes effect at once: the title makes its renderer's resources again. ||| Qualidade da simulação física da água. Entra em vigor imediatamente: o jogo recria os recursos do renderizador.
Water wave simulation ||| Simulação de ondas da água
Quality of the water surface wave simulation. Takes effect at once. ||| Qualidade da simulação de ondas na superfície da água. Entra em vigor imediatamente.
Water tessellation ||| Tesselação da água
Tessellation of water. Takes effect at once. ||| Tesselação da malha de água. Entra em vigor imediatamente.
Weapon texture limit ||| Limite de textura de armas
Highest texture quality of weapons. Takes effect at once. ||| Qualidade máxima de textura das armas. Entra em vigor imediatamente.
Height-map shadow quality ||| Qualidade de sombras de mapa de altura
Quality of the world height-map shadows. Takes effect at once. ||| Qualidade das sombras do mapa de altura do mundo. Entra em vigor imediatamente.
Map multisampling ||| Multisampling do mapa
Multisampling of the map. Takes effect at once. ||| Multisampling (MSAA) no mapa. Entra em vigor imediatamente.
Variable-rate shading ||| Sombreamento de taxa variável (VRS)
Variable-rate shading. Takes effect at once. ||| Sombreamento de taxa variável (VRS). Entra em vigor imediatamente.
Time-of-day quality ||| Qualidade do ciclo de hora do dia
Quality of the time-of-day effects. Takes effect at once. ||| Qualidade dos efeitos atmosféricos do ciclo de hora do dia. Entra em vigor imediatamente.
Texture level bias ||| Viés de nível de textura (MIP)
Texture level bias added by hand (below 0 sharper, above 0 blurrier). Takes effect at once. ||| Viés manual de nível MIP das texturas (abaixo de 0 mais nítido, acima de 0 mais borrado). Entra em vigor imediatamente.

# ---- MainWindow.xaml & MainWindow.Community.cs (v2.4.0 Complete Strings)
Community Identity (click to configure) ||| Identidade na Comunidade (clique para configurar)
View all Launcher shortcuts and game controls (F1) ||| Ver todos os atalhos do Launcher e controles do jogo (F1)
Community, Ratings & Hardware Presets ||| Comunidade, Avaliações & Presets de Hardware
100% OFFLINE-FIRST · $0 GITHUB ||| 100% OFFLINE-FIRST · $0 GITHUB
Real community-validated FPS + INI presets (zero-cost GitHub JSON with zero silent telemetry). Hardware detector only reads CPU/GPU/RAM if you click. ||| Presets reais de FPS + INI validados pela comunidade (GitHub JSON sem custo e sem telemetria automática). O detector de hardware só lê CPU/GPU/RAM se você clicar.
MY PC (EDITABLE) ||| MEU PC (EDITÁVEL)
Used locally only to compute preset % compatibility. ||| Usado apenas localmente para calcular compatibilidade % dos presets.
Clear ||| Limpar
Other ||| Outro
Search GPU (e.g. RTX 5060), CPU (e.g. 7950X3D), @user or notes... ||| Buscar GPU (ex: RTX 5060), CPU (ex: 7950X3D), @usuário ou notas...
All Resolutions ||| Todas Resoluções
Sort: Best Rated (★) ||| Ordenar: Melhor Avaliados (★)
Sort: Most Used ||| Ordenar: Mais Usados
Sort: Highest FPS ||| Ordenar: Maior FPS
Sort: Match My PC ||| Ordenar: Compatível com Meu PC
VERIFIED ||| VERIFICADO
No presets found for these filters. ||| Nenhum preset encontrado para estes filtros.
Clear filters or be the first to submit a config for this hardware! ||| Limpe os filtros ou seja o primeiro a enviar uma configuração para este hardware!
Clear Filters ||| Limpar Filtros
Stability: — ||| Estabilidade: —
Visual: — ||| Visual: —
Default identity when submitting ratings and presets (optional): ||| Identidade padrão ao enviar avaliações e presets (opcional):
@username (1-24 alphanumeric chars) ||| @usuario (1-24 caracteres alfanuméricos)
Save Identity ||| Salvar Identidade
Rate Build & Submit Community Preset ||| Avaliar Build & Enviar Preset da Comunidade
Your rating is saved locally right away and can be submitted to the community GitHub repository ($0). ||| Sua avaliação é salva localmente imediatamente e pode ser enviada para o repositório GitHub da comunidade ($0).
RATED BUILD ||| BUILD AVALIADA
WEIGHTED SCORE ||| NOTA PONDERADA
CATEGORY RATING (1 TO 5 STARS) ||| AVALIAÇÃO POR CATEGORIA (1 A 5 ESTRELAS)
Performance / FPS (30%) ||| Desempenho / FPS (30%)
Stability & Bugfixes (30%) ||| Estabilidade & Correção de Bugs (30%)
Visual Quality (25%) ||| Qualidade Visual (25%)
Gameplay & Input (15%) ||| Jogabilidade & Input (15%)
Short comment (optional, max 180 chars) ||| Comentário curto (opcional, máx. 180 caracteres)
Include Hardware Preset, FPS & INI Config with rating ||| Incluir Preset de Hardware, FPS & Config INI junto com a avaliação
0 INI key(s) loaded ||| 0 chaves INI carregadas
{0} INI key(s) loaded ||| {0} chave(s) INI carregada(s)
Preset Title ||| Título do Preset
GPU Vendor ||| Vendor GPU
Native FPS ||| FPS Nativo
Upscaled/FG FPS ||| FPS Upscaled/FG
Notes (optional) ||| Notas (opcional)
CREATOR IDENTITY ||| IDENTIDADE DO CRIADOR
@username (optional) ||| @usuario (opcional)
No additional notes. ||| Sem notas adicionais.
{0}% Match ||| {0}% Compatível
Sync status: {0} · {1} preset(s) available offline ||| Status sync: {0} · {1} preset(s) disponíveis offline
{0} preset(s) found ||| {0} preset(s) encontrado(s)
Staged preset queued for next launch ||| Preset em fila para a próxima inicialização
{0}: ready ||| {0}: pronto
settings.ini pending 1st launch ||| settings.ini aguarda o 1º início
Config pending 1st launch ||| Config aguarda o 1º início
First-run config file not created yet for {0}. Launch the game once or apply a community preset (it will be staged automatically). ||| Arquivo de configuração inicial ainda não criado para {0}. Inicie o jogo uma vez ou aplique um preset da comunidade (será preparado automaticamente).
Config found: {0} ||| Config encontrada: {0}
• Click [Yes] to export this config as a shareable .hqpreset file. ||| • Clique em [Sim] para exportar esta config como arquivo .hqpreset compartilhável.
• Click [No] to open the config file folder. ||| • Clique em [Não] para abrir a pasta do arquivo.
• Click [Cancel] to close. ||| • Clique em [Cancelar] para fechar.
Syncing community database from GitHub... ||| Sincronizando banco da comunidade via GitHub...
Import Community Preset (.hqpreset) ||| Importar Preset da Comunidade (.hqpreset)
Preset '{0}' imported and saved locally! ||| Preset '{0}' importado e salvo localmente!
Blocked: this port is under security quarantine. ||| Bloqueado: este port está em quarentena de segurança.
(No INI overrides stored in this preset.) ||| (Nenhuma chave INI salva neste preset.)
Export Preset (.hqpreset) ||| Exportar Preset (.hqpreset)
Please fill in CPU and GPU (or click 'Fill Hardware from This PC'), or uncheck 'Include Hardware Preset' to submit rating only. ||| Preencha CPU e GPU (ou clique em 'Preencher Hardware Desta Máquina'), ou desmarque 'Incluir Preset de Hardware' para enviar só a avaliação.
Community identity saved. ||| Identidade na comunidade salva.

# ---- CommunityHubService & PortSettingsService (v2.4.0)
Offline Seed ||| Seed Offline
Refused non-HTTPS Community Hub URL. ||| URL não-HTTPS do Hub da Comunidade recusada.
Community Hub payload exceeded 2 MB safety limit. ||| Payload do Hub da Comunidade excedeu o limite de segurança de 2 MB.
Invalid Community Hub JSON schema. ||| Esquema JSON inválido do Hub da Comunidade.
Community Hub synced from GitHub. ||| Hub da Comunidade sincronizado do GitHub.
Sync cancelled or timed out. ||| Sincronização cancelada ou tempo esgotado.
Rating payload is empty. ||| Dados da avaliação vazios.
Quarantined builds cannot be rated. ||| Builds em quarentena não podem ser avaliadas.
Select a build to rate. ||| Selecione uma build para avaliar.
Rating saved locally. ||| Avaliação salva localmente.
Preset payload is empty. ||| Dados do preset vazios.
Quarantined builds cannot receive community presets. ||| Builds em quarentena não podem receber presets da comunidade.
Select a target build for this preset. ||| Selecione uma build de destino para este preset.
Preset must contain at least one allowlisted graphics/config setting. ||| O preset deve conter pelo menos uma configuração gráfica/config permitida.
Preset saved locally. ||| Preset salvo localmente.
Invalid export path. ||| Caminho de exportação inválido.
Quarantined builds cannot be exported. ||| Builds em quarentena não podem ser exportadas.
Preset exported. ||| Preset exportado.
Preset file not found. ||| Arquivo de preset não encontrado.
Preset file exceeds 512 KB safety limit. ||| Arquivo de preset excede o limite de segurança de 512 KB.
Invalid preset JSON file. ||| Arquivo JSON de preset inválido.
Blocked: this preset targets a quarantined build. ||| Bloqueado: este preset aponta para uma build em quarentena.
Preset has no allowlisted settings. ||| O preset não possui configurações permitidas.
Preset imported. ||| Preset importado.
Handle must be 1-24 characters (letters, numbers, _ or -). ||| O usuário deve ter de 1 a 24 caracteres (letras, números, _ ou -).
Blocked under security review ||| Bloqueado sob revisão de segurança
F1: DLSS/Config Menu · F2: FPS Advisor · F3: Stats Panel ||| F1: Menu DLSS/Config · F2: Advisor FPS · F3: Painel Stats
F9: FPS/VRAM Panel · F10: Graphics Menu ||| F9: Painel FPS/VRAM · F10: Menu Gráfico
Preset is empty. ||| O preset está vazio.
Blocked: cannot apply presets to a quarantined build. ||| Bloqueado: não é possível aplicar presets em uma build em quarentena.
Preset contains no allowlisted INI settings. ||| O preset não contém chaves INI permitidas.
First-run data\<TITLE_ID> folder not found yet. Preset '{0}' was staged and will be applied automatically after the first launch. ||| Pasta inicial data\<TITLE_ID> ainda não encontrada. O preset '{0}' foi preparado e será aplicado automaticamente após a primeira execução.
Preset '{0}' applied to {1} ({2} settings, backup saved as .hq.bak). ||| Preset '{0}' aplicado em {1} ({2} ajustes, backup salvo como .hq.bak).
Blocked: quarantined build. ||| Bloqueado: build em quarentena.
FPS overlay preference saved. Start the build once (or press F9 / F3 in-game) to toggle. ||| Preferência do contador de FPS salva. Inicie a build uma vez (ou pressione F9 / F3 no jogo) para alternar.
FPS overlay preference turned off. ||| Preferência do contador de FPS desativada.
In-game FPS overlay enabled (F9 / F3 in-game). ||| Contador de FPS no jogo ativado (F9 / F3 no jogo).
In-game FPS overlay disabled. ||| Contador de FPS no jogo desativado.

# ---- Exact Verifier #13 Bidirectional Coverage Additions (xaml.cs / CNF.cs / PortWatch.cs / AutoSave.cs)
v{0} · OFFLINE HARDENED ||| v{0} · OFFLINE BLINDADO
v{0} — ZERO AUTO-UPDATE (Offline Hardened Mode) ||| v{0} — ZERO AUTO-UPDATE (Modo Offline Blindado)
initializes on 1st build ||| inicializa no 1º build
OFFLINE HARDENED · ZERO AUTO-UPDATE · SHA-256 ACTIVE ||| OFFLINE BLINDADO · ZERO AUTO-UPDATE · SHA-256 ATIVO
Save Vault: {0} file(s) in {1} ||| Cofre de Saves: {0} arquivo(s) em {1}
{0} — Manual Policy (click 'Check for Updates' when online) ||| {0} — Política Manual (clique em 'Procurar Atualizações' quando estiver online)
{0} · UP TO DATE ||| {0} · ATUALIZADO
Could not query the latest Launcher release (check your connection). ||| Não foi possível consultar a última release do Launcher (verifique a conexão).
Update Launcher ||| Atualizar Launcher
Running from: {0} {1} ||| Executando de: {0} {1}
(Official Base C:\GTA 6 ORIGIN) ||| (Base Oficial C:\GTA 6 ORIGIN)
(Outside Official Base) ||| (Fora da Base Oficial)
Desktop Shortcut: {0} ||| Atalho na Área de Trabalho: {0}
Base installed/synced successfully in: ||| Base instalada/sincronizada com sucesso em:
Desktop shortcut updated! ||| Atalho atualizado na Área de Trabalho!
Base C:\GTA 6 ORIGIN ||| Base C:\GTA 6 ORIGIN
Could not write to {0}: ||| Não foi possível gravar em {0}:
Shortcut created on Desktop: ||| Atalho criado na Área de Trabalho:
Shortcut Created ||| Atalho Criado
Failed to create shortcut: ||| Falha ao criar atalho:
Shortcut ||| Atalho
Build Toolchain — Hive Queen ||| Ferramentas de Compilação — Hive Queen
Select Game Executable ||| Selecionar Executável do Jogo
Clear the shader cache in {0}? ||| Limpar o cache de shaders em {0}?
Compiling / verifying... ||| Compilando / verificando...
Expected output (.exe): {0} (not found — click 'Audit & Build') ||| Saída esperada (.exe): {0} (não encontrado — clique em 'Auditar & Compilar')
Failed to sync Git source (check log below). ||| Falha ao sincronizar origem Git (verifique o log abaixo).
Official DLSS + DLSS-G installed and verified. ||| DLSS + DLSS-G oficiais instalados e validados.
Error installing DLSS: {0} ||| Erro ao instalar DLSS: {0}
Official Streamline SDK x64 installed and verified. ||| Streamline SDK x64 oficial instalado e validado.
Error installing Streamline: {0} ||| Erro ao instalar Streamline: {0}
SHA-256 pinned: {0}... ||| SHA-256 registrado: {0}...
Source folder not found: ||| Pasta fonte não encontrada:
GTA folder (game_scarlett_master.exe) not found. ||| Pasta do GTA (game_scarlett_master.exe) não encontrada.
Select the game folder in Settings or via the gear (⚙) on this tab. ||| Selecione a pasta do jogo em Settings ou na engrenagem (⚙) desta aba.
The MFG Opt-In DLL was not found: ||| A DLL MFG Opt-In não foi encontrada:
BLOCKED BY SECURITY QUARANTINE — Sync, compilation and execution prevented (Under Review). ||| BLOQUEADO POR QUARENTENA DE SEGURANÇA — Sincronização, compilação e execução impedidas (Sob Revisão).
Syncing / compiling isolated port... ||| Sincronizando / compilando port isolado...
Shared Save Vault: {0} ({1}) ||| Shared Save Vault: {0} ({1})
Linked (Junction) ||| Vinculado (Junction)
Auto-Sync Active ||| Auto-Sync Ativo
Shared Save Vault: auto-sync active ({0}) ||| Shared Save Vault: sincronização automática ativa ({0})
[QUARANTINE] Action '{0}' blocked for {1}. ||| [QUARENTENA] Ação '{0}' bloqueada para {1}.
Hive Queen — Quarantine ({0}) ||| Hive Queen — Quarentena ({0})
Are you sure you want to completely SANITIZE the '{0}' build? ||| Tem certeza que deseja SANITIZAR completamente a build '{0}'?
This action will DELETE the entire file chain for this build at: ||| Esta ação vai EXCLUIR toda a cadeia de arquivos desta build nos seguintes locais:
• Install/Cache/Binaries: {1} ||| • Instalação/Cache/Binários: {1}
• Git Source: {2} ||| • Código-Fonte Git: {2}
• Rust Compile Cache: {3} ||| • Cache de Compilação Rust: {3}
• Install/Cache/Binaries: {0} ||| • Instalação/Cache/Binários: {0}
• Git Source: {0} ||| • Código-Fonte Git: {0}
• Rust Compile Cache: {0} ||| • Cache de Compilação Rust: {0}
• SHA-256 security manifest entry and saved revision. ||| • Entrada SHA-256 no manifesto de segurança e revisão salva.
YOUR SAVES in Shared Save Vault and the original GTA VI folder will NOT be touched. ||| SEUS SAVES no Shared Save Vault e a pasta original do GTA VI NÃO serão tocados.
Sanitization finished for {0}! ||| Sanitização concluída para {0}!
Removed directories: {1} ||| Diretórios removidos: {1}
Removed directories: {0} ||| Diretórios removidos: {0}
SHA-256 manifest cleaned: {2} ||| Manifesto SHA-256 limpo: {2}
SHA-256 manifest cleaned: {0} ||| Manifesto SHA-256 limpo: {0}
Yes ||| Sim
No entry found ||| Não havia registro
Sanitization finished with {0} warning(s): ||| Sanitização concluída com {0} aviso(s):
Select a .zip save from the list first. ||| Selecione um save .zip da lista primeiro.
Launch HiveQueen-Larp once to create the saves folder before importing a .zip. ||| Inicie o HiveQueen-Larp uma vez para criar a pasta de saves antes de importar um .zip.
No saves.old backup found. ||| Nenhum backup saves.old encontrado.
Restore the previous backup (saves.old)? ||| Restaurar o backup anterior (saves.old)?

# ---- Performance Diagnostics & Bottleneck Analyzer (SettingsView)
General & Paths ||| Geral & Caminhos
⚡ FPS & Bottleneck Diagnostics ||| ⚡ Diagnóstico de FPS & Gargalos
GTA VI folder, executable, offline policy, and hardware FPS & bottleneck diagnostics. ||| Pasta do GTA VI, executável, política offline e diagnóstico de FPS & gargalos de hardware.
Performance, FPS Drop & Bottleneck Diagnostics ||| Diagnóstico de Desempenho, Quedas de FPS & Gargalos
Checks integrated vs dedicated GPU (iGPU), VRAM spillover, ReBAR/PCIe, HAGS, NVIDIA Shader Heap, Pagefile, power plan, pipeline cache, and conflicting overlays. 100% local and on-demand. ||| Verifica GPU integrada vs dedicada (iGPU), estouro de VRAM, ReBAR/PCIe, HAGS, Shader Heap NVIDIA, Pagefile, plano de energia, cache de pipelines e overlays conflitantes. 100% local e sob demanda.
⚡ Run Diagnostics ||| ⚡ Executar Diagnóstico
Guide: 4–7 FPS Drops ||| Guia: Queda 4–7 FPS
Click 'Run Diagnostics' to inspect your hardware, Windows settings, and port configuration. ||| Clique em 'Executar Diagnóstico' para inspecionar seu hardware, Windows e configuração do port.
Analyzing hardware, Windows settings, drivers, and port configuration... ||| Analisando hardware, configurações do Windows, drivers e configuração do port...
  ·  [Hybrid iGPU + dGPU detected!] |||   ·  [Vídeo integrado + GPU dedicada detectados!]
{n0} Critical ||| {n0} Crítico(s)
{n0} Warning ||| {n0} Atenção
{n0} OK ||| {n0} OK
Diagnostics failed: {0} ||| Falha no diagnóstico: {0}
Close Guide ||| Fechar Guia
View Step-by-Step Tutorial ||| Ver Tutorial Passo a Passo
Severe FPS Drop Checklist (4–7 FPS on Strong GPUs) ||| Checklist de Queda Extrema (4–7 FPS em Placas Fortes)
""";
}
