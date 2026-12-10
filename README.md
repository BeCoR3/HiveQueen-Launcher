# Hive Queen Launcher — v2.0.0 (Cyber-Hive Edition)

Launcher Windows (WPF / .NET 8) focado em **segurança, transparência e execução offline**, criado como fork endurecido (*hardened*) do **AmericasLauncher** sob a licença **GPL-2.0-only**.

---

## Créditos e Licença
- **Projeto original:** Baseado no código-fonte open-source de **AmericasLauncher** (todos os créditos aos autores originais preservados no histórico Git e nos cabeçalhos `SPDX-License-Identifier: GPL-2.0-only`).
- **Licença:** GNU General Public License v2.0 (`GPL-2.0-only`) — veja o arquivo [`LICENSE`](LICENSE).
- **Modificações deste fork:** Rebranding completo para **Hive Queen (Cyber-Hive Dark UI)**, remoção de downloads automáticos não auditados e patches externos, adição de scanner de brechas pré-build, manifesto criptográfico SHA-256, gerenciamento transparente de Perfil NVIDIA, instalador oficial de componentes com validação Authenticode e suporte a origem híbrida (pasta local ou URL Git). Veja o histórico detalhado em [`CHANGELOG.md`](CHANGELOG.md).

---

## Principais Recursos (v2.0.0)
- **Design Dark Cyber-Hive (Obsidiana & Ouro Elétrico):** interface escura de alto contraste, ícones vetoriais SVG (zero emojis) e emblema integrado sem caixa.
- **100% Transparente & Offline-First:** zero downloads ocultos e zero telemetria; nada é baixado sem confirmação explícita do usuário.
- **Scanner de Brechas Pré-Build (`SecurityService.ScanRepoForBreaches`):** varre o código-fonte antes de compilar e bloqueia scripts `.bat` perigosos, manipulação do Windows Defender, UAC oculto, `PEB.Ldr` spoofing, `/DELAYLOAD:winmm.dll`, escrita oculta no driver NVIDIA e Unicode Bidi.
- **Manifesto de Integridade SHA-256 (`security-manifest.json`):** valida o SHA-256 do executável **e** da pasta `shader-replace` antes de cada lançamento.
- **Origem Híbrida (Pasta Local ou Link Git):** aceita tanto uma pasta local (`C:\...`) quanto uma URL Git (`https://...` / `http://...`), com `git fetch` seguro e compilação local auditada.
- **Componentes Oficiais por Port (`OfficialComponentsService`):** instalação opt-in de `nvngx_dlss.dll` (`github.com/NVIDIA/DLSS`), `nvngx_dlssg.dll` (DriverStore local WHQL) e `NVIDIA Streamline SDK x64` (`github.com/NVIDIAGameWorks/Streamline`) com validação obrigatória **Win32 Authenticode** (`NVIDIA Corporation` / `Microsoft WHQL`).
- **Opções Avançadas Opt-In:**
  - **Perfil NVIDIA Shader Heap (`0x001ABC0F`):** usa exclusivamente `System32\nvapi64.dll` mediante confirmação explícita.
  - **HDR10 (`LARP_HDR=1`, Paper White, Max Nits)** e seletor de **Backend Frame Generation** (`auto` / `ngx` / `streamline`).
  - **MFG Unlocker (RTX 20/30 — Opt-In):** desligado por padrão; só carrega DLL selecionada manualmente com trava dupla de SHA-256.

---

## Aviso sobre Windows SmartScreen e Compilação Própria
Como este é um projeto open-source sem certificado comercial EV pago, o Windows SmartScreen pode exibir o aviso padrão na primeira execução de uma release baixada do GitHub.
- Todas as releases oficiais são compiladas automaticamente via **GitHub Actions** (`.github/workflows/release-hivequeen.yml`) com **`SHA256SUMS.txt`** e **GitHub Build Provenance Attestation**.
- Se preferir compilar você mesmo a partir do código-fonte (requer [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)):
  ```powershell
  dotnet build src\HiveQueen\HiveQueen.csproj -c Release
  dotnet publish src\HiveQueen\HiveQueen.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
  ```
- Se preferir baixar o compilado oficial via **GitHub Actions** estão logo abaixo:
https://github.com/BeCoR3/HiveQueen-Launcher/releases/download/v2.0.0/HiveQueen-Launcher-v2.0.0-windows-x64.zip sha256:8e590762f2aaf1d4c87e02a9169367cc5e24367892771338530ba8f099552f5c
https://github.com/BeCoR3/HiveQueen-Launcher/releases/download/v2.0.0/SHA256SUMS.txt sha256:f62552da7195e32a369ac660e3547ba80515ccd18f96cece8670e1187ab02442
https://github.com/BeCoR3/HiveQueen-Launcher/archive/refs/tags/v2.0.0.zip 
https://github.com/BeCoR3/HiveQueen-Launcher/archive/refs/tags/v2.0.0.tar.gz
