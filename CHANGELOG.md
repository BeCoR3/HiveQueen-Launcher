# Changelog — Hive Queen Launcher

## [v2.4.5] - 2026-12-12
### Correções Críticas (Atualizador Single-File + Diagnóstico ReBAR/PCIe Real)
- **Corrigido definitivamente o bug de versão voltando para build antiga (ex.: v2.2.1 ↔ v2.4.4):**
  - Identificada a causa raiz: misturar builds **Single-File** (`HiveQueen.exe` 2.2 MB) com resíduos de builds multi-arquivo (`HiveQueen.dll`, `.deps.json`, `.runtimeconfig.json`) na mesma pasta `C:\GTA 6 ORIGIN\HiveQueen`.
  - `OriginSetupService.CopyLauncherDirectory` e `CleanupOldUpdateFiles` agora **removem automaticamente** quaisquer `HiveQueen.dll`, `HiveQueen.deps.json` e `HiveQueen.runtimeconfig.json` órfãos ao instalar ou iniciar um executável Single-File, com retry em caso de lock do Windows/antivírus.
  - A release oficial passa a ser sempre publicada como **Single-File (`HiveQueen.exe`)** + atualização obrigatória do atalho da Área de Trabalho + validação de `FileVersion` em disco antes de reiniciar.
- **Detecção real de Resizable BAR (BAR1) & PCIe Link Width via `System32\nvidia-smi.exe`:**
  - Agora o diagnóstico em **Configurações -> `⚡ Diagnóstico de FPS & Gargalos`** lê diretamente o tamanho real do `BAR1` (`16384 MiB` = **OK Verde**, `256 MiB` = **CRÍTICO Vermelho**) e a largura real do slot PCIe (`x16`/`x8` vs slot degradado `x1`/`x4`), eliminando o falso aviso amarelo em PCs com ReBAR já ativo na BIOS.

---

## [v2.4.4] - 2026-12-12
### Aba de Diagnóstico de FPS, Gargalos & Tutoriais de Hardware (em Configurações)
- **Nova sub-aba `⚡ Diagnóstico de FPS & Gargalos` em Configurações (`PerformanceDiagnosticsService`):** 100% local e sob demanda (nunca roda em segundo plano), com 12 verificações profundas para identificar causas de quedas para 4–7 FPS, travamentos e baixo desempenho em ports do GTA VI:
  - **iGPU vs GPU Dedicada (Hybrid Graphics):** detecta sistemas com vídeo integrado + placa dedicada e oferece **1-clique seguro (`HKCU\...\UserGpuPreferences`)** para travar `larp.exe` e ports compilados em *Alto Desempenho* (`GpuPreference=2;`, sem precisar de Admin).
  - **Estouro de VRAM (ex: RTX 5060 Ti 8 GB / 4060):** cruza a VRAM real com `settings.ini` (`texture_detail`, resolução, FG) e oferece **1-clique** para aplicar um preset seguro que evita paginação pela PCIe.
  - **Resizable BAR (ReBAR / Above 4G Decoding) & PCIe x16:** orienta com tutorial específico por fabricante de placa-mãe (ASUS, MSI, Gigabyte, ASRock) + checagem de *Bus Interface* no GPU-Z e Painel NVIDIA.
  - **HAGS (`HwSchMode`), NVIDIA Shader Heap (`0x001ABC0F`), Cache de Pipelines Frio, Plano de Energia / PCIe ASPM, Modo de Jogo, RAM & Pagefile, Espaço em Disco, DLSS/DLSS-G Oficiais e Overlays DX12 (RTSS/Afterburner/Discord/NVIDIA Overlay).**
  - **Guia Dedicado `Queda 4–7 FPS`:** checklist interativo específico para GPUs fortes rodando abaixo do esperado.

---

## [v2.4.3] - 2026-12-12
### Motor de Auto-Preset 1-Clique (Hardware × Engine da Build)
- **Novo `SmartPresetEngineService`:** detecta localmente a geração da GPU (RTX 50/40/30/20/GTX, RX 9000/7000/6000/5000, Intel Arc), VRAM (≤6 GB / 8 GB / 10–12 GB / 16+ GB) e RAM sob clique, cruzando com a engine real de cada build (`Larp-Family` F10 `settings.ini`, `Darner` F1 ou `VIctory-Family`).
- **3 Perfis 1-Clique na página de cada build:** **Desempenho (Max FPS)**, **Balanceado (Recomendado)** e **Qualidade (Visual)** — previne gargalos de VRAM em placas de 6–8 GB (`texture_detail` ajustado automaticamente), escolhe `DLSS` vs `FSR` e `FG` compatível com a arquitetura da placa e aplica com backup `.hq.bak` (ou *staged* antes da 1ª execução).

---

## [v2.4.2] - 2026-12-12
### Correções Críticas
- **Sincronização Automática Pré-Compilação (`HiveQueen-Larp`):** clicar em **Auditar & Compilar** agora busca automaticamente o último commit corrigido do GitHub (`git fetch` + `git reset --hard FETCH_HEAD` no clone isolado), eliminando falhas silenciosas de `merge --ff-only` e evitando que o usuário precise clicar em *Sanitizar Build* ou recompilar pipelines para receber correções de segurança.
- **Corrigido Bug do Atualizador do Launcher ("volta pra versão anterior e depois pra nova"):**
  - `CopyLauncherDirectory` agora captura `UnauthorizedAccessException` além de `IOException` ao substituir `HiveQueen.exe`/`HiveQueen.dll` em uso, usando backups com sufixo único (`*.<guid>.old`).
  - O atualizador agora sincroniza tanto `C:\GTA 6 ORIGIN\HiveQueen` quanto a pasta atual em execução (caso diferentes) e atualiza o atalho da Área de Trabalho, sempre consultando metadados frescos do GitHub.
- **Rebaixamento do Darner no Ranking:** removido o destaque positivo do Darner na Home e Sidebar; movido para o **último lugar** entre os ports ativos com aviso transparente dos 33 alertas estáticos no scanner (mantendo **HiveQueen-Larp** como único port em destaque com 0 brechas).

---

## [v2.4.1] - 2026-12-12
### Segurança & Remediação de Instalações Anteriores
- **Limpeza Automática de Resíduos Legados (`CleanLegacyHardeningArtifacts`):** ao iniciar o launcher e ao atualizar/compilar o `HiveQueen-Larp` ou qualquer port isolado, remove automaticamente scripts `.bat`/`.ps1` inseguros e move quaisquer DLLs proxy/hijack não assinadas (`winmm.dll`, `dxgi.dll`, `version.dll`, `dbghelp.dll`, `wininet.dll`, `winhttp.dll`, `sdl3.dll`, `optiscaler.dll`, `nvapi64.dll`, `_nvngx.dll`) encontradas na raiz da build para `%LOCALAPPDATA%\HiveQueen\Quarantine\` (preservando 100% os saves e DLLs assinadas da Microsoft/NVIDIA/AMD).
- **Novos Detectores no `SecurityService`:** detecção de proxy DLLs do OptiScaler/hijack, `LoadLibraryW` sem flags seguras em `SDL3`/`Aftermath`/`PIX`, `Command::new("powershell"|"cmd")` em código Rust de produção (fora de testes) e dependências `git =` externas em `Cargo.toml`.

---

## [v2.4.0] - 2026-12-12
### Novidades Principais / What's New
- **Community Hub Zero-Server (Notas 5★ & Presets de Hardware via GitHub):**
  - Sistema completo de avaliação comunitária **5 estrelas** (`FPS`, `Estabilidade`, `Visual`, `Input`) com média ponderada e **Bayesian Score** exibido nos cards da Home, barra lateral e detalhes de cada build (sem backend próprio — sincronização manual HTTPS com `data/community-hub.json` no GitHub + seed offline embutido e submissão segura via Issue Template + GitHub Actions `community-ingest.yml`).
  - Ranking e biblioteca de **Presets de Hardware** (incluindo baselines verificados para `HiveQueen-Larp`, `Darner` e `LarpCity`, com exportação/importação `.hqpreset` e allowlist estrita de chaves INI).
- **Detector de Hardware Opt-In & Config/FPS Pós-1ª-Execução (`PortSettingsService`):**
  - Detecção local **100% opt-in e não-invasiva** (`HardwareProbeService.DetectLocalHardwareOptIn()`, nunca executada silenciosamente na inicialização, zero seriais/MAC/usernames) lendo apenas CPU, RAM total e GPU/VRAM para calcular a compatibilidade (`% Match`) com presets da comunidade.
  - Inspeção e aplicação segura de configurações pós-1ª-execução (`settings.ini` / `darner-settings.txt`) com backup `.hq.bak`, **Staged Presets** automáticos quando a pasta `data\<TITLE_ID>` ainda não existir e toggle direto de **Overlay de FPS no jogo**.
- **Localização Bidirecional 100% PT-BR / EN:**
  - Tradução completa e em tempo real de toda a interface, diálogos, badges dinâmicos, tooltips, logs e janelas auxiliares (`Localizer.cs` + `Localizer.HiveQueen.cs`) entre **Português (BR)** e **English**.
- **Layout Moderno Gaming / Community Hub + Atalhos de Teclado:**
  - Nova aba **Comunidade & Presets** (`Ctrl+2`), busca rápida (`Ctrl+F`), navegação completa por teclado (`Ctrl+1`..`Ctrl+6`), atualização manual (`F5`), ajuda rápida (`F1`), seletor de identidade opcional (`Anônimo` / `@X` / `@GitHub`) e modo **Reduzir Animações**.
- **Abelha Cyber-Queen 60 FPS & `KeybindsWindow` Dark Cyber-Hive:**
  - Novo overlay vetorial **`CyberBeeOverlay`** com animação fluida GPU/60 FPS (pausada automaticamente ao minimizar ou quando *Reduzir Animações* estiver ativo).
  - Janela **`KeybindsWindow`** redesenhada no tema **Dark Cyber-Hive** com atalhos do Launcher, hotkeys do `HiveQueen-Larp` (`F9`/`F10`) e controles do `Darner` (`F1`/`F2`/`F3`).

### Segurança & Integridade
- Mantidas todas as proteções do `SecurityService`, bloqueio de quarentena (`VODKA` impedido de receber votos, presets ou execução), zero auto-update e operação offline-first.

---

## [v2.2.1] - 2026-12-10
### Correções de Bugs
- **Pipelines muito lentos na primeira vez:** os compiladores de pipeline agora rodam com prioridade normal durante o carregamento no menu (antes ficavam abaixo do normal e perdiam CPU) e com número de workers ajustado à CPU e RAM do PC.

### Mudanças
- Novo botão **Pré-compilar Pipelines (sem jogar)** no menu de engrenagem da aba HiveQueen-Larp: compila e salva os pipelines conhecidos no cache e fecha sozinho.

### O que muda para usar
- Nada obrigatório. Os pipelines continuam salvos no cache (%LOCALAPPDATA%\HiveQueen-Larp\cache\pipelines); a partir da segunda abertura eles carregam do disco em segundos.
- Recomendado: no Painel de Controle NVIDIA, defina **Tamanho do cache de sombreador = Ilimitado**.
# Changelog â€” Hive Queen Launcher

## [v2.2.0] - 2026-12-10
### MudanÃ§as e Novidades
- **Base AutomÃ¡tica `C:\GTA 6 ORIGIN` e Atalho na Ãrea de Trabalho:** ao abrir o `HiveQueen.exe` de qualquer pasta (ex.: `.zip` extraÃ­do ou build local), o launcher oferece instalar/centralizar tudo em `C:\GTA 6 ORIGIN\HiveQueen` e criar o atalho na Ãrea de Trabalho via API nativa do Windows (zero scripts ocultos para evitar falsos positivos de antivÃ­rus).
- **InstalaÃ§Ã£o Segura de Ferramentas (Primeira Vez):** novo painel em `ConfiguraÃ§Ãµes` (e assistente automÃ¡tico ao compilar) para instalar oficialmente **Rust**, **Git** e **Visual Studio C++ Build Tools** via Microsoft Winget â€” ou baixar a **Release PrÃ©-Compilada Oficial (SHA-256)** do `HiveQueen-Larp` para quem nÃ£o quiser instalar compiladores.
- **Verificador e Atualizador Manual em ConfiguraÃ§Ãµes:** ao iniciar, o launcher verifica apenas se existe nota de nova release no GitHub (sem baixar nada). Em `ConfiguraÃ§Ãµes`, novos botÃµes permitem **Procurar AtualizaÃ§Ãµes (Ver Notas)** e **Atualizar Launcher Agora (SHA-256)** mantendo a polÃ­tica 100% nÃ£o-automÃ¡tica.
- **Guia de Primeiro Uso no README:** instruÃ§Ãµes claras passo a passo adicionadas na pÃ¡gina inicial do repositÃ³rio.

### CorreÃ§Ãµes de Bugs
- Corrigido o botÃ£o de atualizaÃ§Ã£o na aba `ConfiguraÃ§Ãµes` que antes exibia apenas status estÃ¡tico.

### O que muda para usar
- **Primeira vez / Novo PC:** basta extrair o `.zip` em qualquer lugar, abrir o `HiveQueen.exe` e aceitar a criaÃ§Ã£o da base `C:\GTA 6 ORIGIN\HiveQueen` + atalho na Ãrea de Trabalho.
- **Quem jÃ¡ usa:** substitua pelo novo `.zip` (ou use o botÃ£o manual de atualizar a partir desta versÃ£o). Seus saves e configuraÃ§Ãµes em `%LOCALAPPDATA%\HiveQueen` continuam intactos.

---

## [v2.1.2] - 2026-12-10
### MudanÃ§as e Novidades
- **ContenÃ§Ã£o em Conta PadrÃ£o (Sandbox):** `CargoHome`, `CargoTarget`, `Git Fetch` e o `Cofre de Saves` agora operam 100% isolados dentro do `%LOCALAPPDATA%` de cada usuÃ¡rio do Windows quando a pasta `C:\GTA 6 ORIGIN` estÃ¡ protegida como somente leitura (`RX`).

### CorreÃ§Ãµes de Bugs
- Evita erros de *Acesso Negado* ao compilar ou sincronizar ports em contas Windows sem privilÃ©gio de Administrador.

### O que muda para usar
- Se vocÃª joga em um usuÃ¡rio padrÃ£o separado por seguranÃ§a, mantenha `C:\GTA 6 ORIGIN` e a pasta do jogo como *Somente Leitura e ExecuÃ§Ã£o (`RX`)* â€” o launcher isola tudo automaticamente na conta padrÃ£o.

---

## [v2.1.1] - 2026-12-10
### MudanÃ§as e Novidades
- **Compatibilidade Multi-UsuÃ¡rio e Modo Offline:** detecÃ§Ã£o automÃ¡tica de `cargo.exe`, `rustc.exe` e `git.exe` em mÃºltiplos caminhos + fallback `--offline` automÃ¡tico para compilar sem internet.
- **Cache Local Assinado de DLSS / Streamline:** suporte a instalaÃ§Ã£o offline das DLLs NVIDIA mantendo validaÃ§Ã£o Authenticode.

### CorreÃ§Ãµes de Bugs
- Corrigido o **erro `9009`** ao compilar em outro usuÃ¡rio do Windows onde o Rust/Git nÃ£o estava no `%USERPROFILE%` daquela conta.
- Melhorada a seleÃ§Ã£o do executÃ¡vel principal e argumentos de CLI para diferentes ports do ranking PortWatch.

### O que muda para usar
- Nenhuma aÃ§Ã£o extra necessÃ¡ria; a compilaÃ§Ã£o funciona direto em qualquer conta do PC.

---

## [v2.1.0] - 2026-12-10
### MudanÃ§as e Novidades
- **Visual Cyber-Hive Vivo & Compacto:** `HiveQueen-Larp` fixado no topo com reflexo dourado animado, fundo com pulsos elÃ©tricos na colmeia, brilho no emblema/tÃ­tulo e animaÃ§Ã£o sutil nÃ£o-repetitiva da abelha vetorial.
- **Ranking PortWatch VI Integrado:** placas gamer animadas para o Top 5 (*Platina, Ouro, Prata, Bronze, Ferro*), indicadores `NV` / `AMD`, botÃ£o Git por port e remoÃ§Ã£o de ports inativos (*Darner, Leila, FoxHound, ReVIctory*).
- **Isolamento Total de Pastas & Cofre de Saves Compartilhado:** `HiveQueen-Larp` instala em `%LOCALAPPDATA%\HiveQueen-Larp` e cada port do PortWatch em `%LOCALAPPDATA%\HiveQueen\Ports\<slug>`, com sincronizaÃ§Ã£o de saves em `%LOCALAPPDATA%\HiveQueen\SharedSaves`.
- **Idiomas Limpos:** mantidos apenas **PortuguÃªs (BR)** e **English** 100% funcionais.

### O que muda para usar
- Os ports agora usam pastas isoladas (`%LOCALAPPDATA%\HiveQueen-Larp` e `Ports\<slug>`) para que um nunca sobrescreva o outro. Use a aba `Saves` para sincronizar seu progresso entre ports.

---

## [v2.0.1] - 2026-12-10
### CorreÃ§Ãµes de Bugs e Melhorias
- Corrigido erro `would clobber existing tag (v1.1.0)` no `git fetch` usando `--no-tags`.
- Adicionado verificador manual de Notas da Release (zero auto-update).
- Corrigido corte de texto nos nomes da barra lateral.

---

## [v2.0.0] - 2026-12-10
### MudanÃ§as Principais
- Redesign **Dark Cyber-Hive** (100% vetorial SVG, zero emojis), campo hÃ­brido (pasta local ou URL Git), instalador oficial de DLSS/Streamline com verificaÃ§Ã£o Authenticode, controles de HDR10/Frame Generation e workflow de Release no GitHub Actions com `SHA256SUMS.txt`.

