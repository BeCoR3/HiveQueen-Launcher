# Hive Queen Launcher — v2.4.0 (Cyber-Hive Community Edition)

Launcher Windows (WPF / .NET 8) independente focado em **segurança, isolamento total entre ports, transparência e contenção contra supply-chain**, distribuído sob a licença **GPL-2.0-only**.

---

## ⬇️ DOWNLOAD DIRETO DO LAUNCHER (1 CLIQUE)

### 👉 [**CLIQUE AQUI PARA BAIXAR O `.ZIP` DIRETO (`HiveQueen-Launcher-windows-x64.zip`)**](https://github.com/BeCoR3/HiveQueen-Launcher/releases/latest/download/HiveQueen-Launcher-windows-x64.zip)

*Não precisa procurar a aba Releases — o link acima baixa sempre a última versão compilada direto no seu navegador.*
*(Para conferir todas as versões e o `SHA256SUMS.txt`, veja também a aba [**Releases**](https://github.com/BeCoR3/HiveQueen-Launcher/releases).)*

---

## Novidades da v2.4.0
* **Community Hub Zero-Server (Avaliações 5★ & Ranking de Hardware via GitHub):** avalie ports em 4 critérios (`FPS`, `Estabilidade`, `Visual`, `Input`) com cálculo **Bayesian Score** exibido na Home, barra lateral e detalhes do port. Compartilhe e aplique **Presets de Hardware** (`.hqpreset` ou via Issue Template + GitHub Actions `community-ingest.yml`), sempre offline-first e com allowlist estrita de chaves INI.
* **Detector de Hardware Opt-In & Config/FPS Pós-1ª-Execução:** botão opcional **Detectar Meu PC** (nunca roda em segundo plano nem coleta seriais/MAC/usuário) que lê apenas CPU, RAM e GPU/VRAM para ranquear presets por `% Match`. Aplica presets diretamente no `settings.ini` / `darner-settings.txt` (com backup `.hq.bak` e *Staged Presets* antes da 1ª execução) e inclui toggle para o **Overlay de FPS no jogo**.
* **Localização 100% Bidirecional PT-BR / EN:** alternância instantânea e completa entre **Português (BR)** e **English** em todas as abas, cards, badges, diálogos e janelas.
* **Layout Moderno Gaming / Community Hub + Atalhos:** nova aba **Comunidade & Presets**, identidade opcional (`Anônimo` / `@X` / `@GitHub`), opção **Reduzir Animações** e atalhos rápidos (`Ctrl+1`..`Ctrl+6`, `Ctrl+F`, `F5`, `F1`).
* **Cyber-Queen Mecha-Bee 60 FPS & `KeybindsWindow` Dark Cyber-Hive:** mascote vetorial `CyberBeeOverlay` em 60 FPS (com pausa automática ao minimizar) e modal `KeybindsWindow` atualizado com os atalhos do Launcher, `HiveQueen-Larp` (`F9`/`F10`) e `Darner` (`F1`/`F2`/`F3`).

## Novidades Anteriores (v2.3.0)
* **Darner (TrustNo1) em Destaque no Topo (#1 Platina):** integrado ao lado do **HiveQueen-Larp** com todas as camadas de proteção Hive Queen (`DARNER_UPDATE_CHECK=0`, isolamento `DARNER_HOME`, SHA-256 pinning e Shared Save Vault).
* **Neutralização Automática Pré-Compilação (Hive-Shield):** remove scripts `.bat`/`.ps1` perigosos ou de elevação antes de auditar e compilar qualquer port.
* **Botão "Sanitizar Build" & Quarentena (`VODKA`):** limpeza completa por build preservando o **Shared Save Vault**, e bloqueio total de builds em quarentena (inclusive contra votos e presets).

---

## Guia Rápido: Como Usar pela Primeira Vez

### 1. Instalação da Base (`C:\GTA 6 ORIGIN`) e Atalho na Área de Trabalho
1. Clique no link [**Baixar `.ZIP` Direto**](https://github.com/BeCoR3/HiveQueen-Launcher/releases/latest/download/HiveQueen-Launcher-windows-x64.zip) acima, extraia em qualquer pasta e execute o **`HiveQueen.exe`**.
   *(Nota: se o Windows pedir o [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/8.0), instale-o uma única vez).*
2. Na primeira abertura fora da pasta base, o Launcher pergunta de forma transparente se você deseja criar a estrutura centralizada em **`C:\GTA 6 ORIGIN\HiveQueen`** e enviar o atalho **`Hive Queen Launcher`** para a sua **Área de Trabalho** (usando apenas APIs nativas do Windows/.NET, zero scripts ocultos `.bat`/`.ps1` para não gerar falsos positivos de antivírus).
3. Você também pode refazer isso a qualquer momento em **Configurações → Instalar / Sincronizar em `C:\GTA 6 ORIGIN`** ou **Enviar Atalho para Área de Trabalho**.

### 2. Selecionar a Pasta do Jogo (GTA VI)
1. Vá em **Configurações → Selecionar Pasta do Jogo** e aponte para a pasta onde está o `game_scarlett_master.exe` (o Launcher também detecta automaticamente se estiver em `C:\GTA 6 ORIGIN\GTA6...` ou `C:\GTA6...`).

### 3. Preparar o Port (Com ou Sem Instalar o Compilador Rust)
Na barra lateral você tem no topo em destaque o nosso fork auditado **[HiveQueen-Larp](https://github.com/BeCoR3/HiveQueen-Larp)** (0 brechas) e, logo abaixo, o ranking dos ports ativos do **PortWatch VI**, cada um rodando em **diretório 100% isolado** para que um nunca sobrescreva o outro:

* **Opção A — Rápida (Sem precisar instalar Rust / Visual Studio C++):**
  Na aba **HiveQueen-Larp**, clique em **Notas de Release** (ou clique em **Auditar & Compilar** e escolha *Baixar Release Pré-Compilada*) para baixar e instalar o pacote oficial compilado pelo GitHub Actions de `BeCoR3/HiveQueen-Larp`, validado automaticamente contra o `SHA256SUMS.txt`.
* **Opção B — Compilar Localmente do Código-Fonte (Primeira Vez no PC):**
  Se você quiser auditar e compilar localmente o `HiveQueen-Larp` ou qualquer port do ranking **PortWatch VI** e ainda não tiver o **Rust**, **Git** ou **Visual Studio C++ Build Tools**, o próprio Launcher instala tudo de forma segura pelos pacotes oficiais assinados do **Microsoft Winget** (`Git.Git`, `Rustlang.Rustup`, `Microsoft.VisualStudio.2022.BuildTools`):
  * Basta clicar em **Configurações → Instalar Rust, Git & C++ Oficialmente** (ou aceitar o assistente automático ao clicar em **Auditar & Compilar**).

### 4. Componentes Oficiais NVIDIA (DLSS · Frame Generation · Streamline)
Por segurança, scripts automáticos de terceiros foram removidos do runner. Na aba **HiveQueen-Larp → Componentes Oficiais**, você pode instalar com 1 clique as DLLs oficiais (`nvngx_dlss.dll`, `nvngx_dlssg.dll` e `Streamline SDK x64`), todas verificadas por assinatura digital **Win32 Authenticode** (`NVIDIA Corporation` / `Microsoft WHQL`).

### 5. Cofre de Saves Compartilhado & Atualizações Manuais
* **Saves Compartilhados (`Saves`):** Seus saves ficam protegidos em um cofre central por usuário (`%LOCALAPPDATA%\HiveQueen\SharedSaves`) e são sincronizados/compartilhados automaticamente entre diferentes ports com backup prévio antes de qualquer sobrescrita.
* **Política Não-Automática de Updates:** Ao abrir, o Launcher faz apenas uma leitura leve das notas da última release no GitHub (sem baixar nenhum binário). Se houver versão nova, ele avisa em **Configurações**, onde você lê as notas da release e decide manualmente se quer clicar em **Atualizar Launcher Agora (SHA-256)**.

---

## Isolamento de Diretórios & Contenção Multi-Usuário
* **HiveQueen-Larp (Nosso Fork Blindado):** `%LOCALAPPDATA%\HiveQueen-Larp`
* **Ports do Ranking PortWatch VI (ex.: LarpCity original, MiniXS, larp-amd, vodka, etc.):** `%LOCALAPPDATA%\HiveQueen\Ports\<slug>` e fontes em `%LOCALAPPDATA%\HiveQueen\Sources\<slug>`
* **Dica de Segurança Avançada:** Recomendamos jogar em uma conta padrão do Windows (sem privilégios de Administrador) mantendo `C:\GTA 6 ORIGIN` e a pasta do jogo como *Somente Leitura e Execução (`RX`)*. O Launcher detecta permissões restritas automaticamente e isola `CargoHome`, `CargoTarget` e `SharedSaves` dentro do `%LOCALAPPDATA%` daquele usuário.

---

## Como Compilar o Próprio Launcher do Código-Fonte
Requer [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0):
```powershell
dotnet build src\HiveQueen\HiveQueen.csproj -c Release
```
O executável compilado fica em `src\HiveQueen\bin\Release\net8.0-windows\HiveQueen.exe`. Ao abri-lo pela primeira vez, ele oferecerá instalar automaticamente na base `C:\GTA 6 ORIGIN\HiveQueen` e criar o atalho na Área de Trabalho.

---

## Créditos e Licença
* **Licença:** Distribuído sob a GNU General Public License v2.0 (`GPL-2.0-only`) — veja [`LICENSE`](LICENSE).
* **Agradecimento & Independência:** Agradecemos aos autores do projeto open-source **AmericasLauncher** (`GPL-2.0-only`) pela inspiração inicial e pela base mais antiga sobre a qual este repositório foi iniciado (com histórico Git preservado). O **Hive Queen Launcher** é um projeto **totalmente independente**, sem vínculo ou afiliação com o AmericasLauncher, tendo seguido um caminho próprio (~70% de código novo/reescrito) focado em segurança, auditoria pré-build, quarentena, isolamento total entre ports e sanitização.
* **Principais recursos do Hive Queen Launcher:** Interface Dark Cyber-Hive (EN / PT-BR), scanner de brechas pré-build, neutralização automática de scripts `.bat`/`.ps1` inseguros, botão **Sanitizar Build**, manifesto SHA-256, isolamento total por port, ranking PortWatch VI integrado com **Darner (TrustNo1)** no topo e quarentena de builds sob revisão, cofre de saves compartilhado, instalador oficial de toolchain (Winget) e componentes NVIDIA Authenticode.
