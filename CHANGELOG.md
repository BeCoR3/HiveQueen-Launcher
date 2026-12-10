# Changelog — Hive Queen Launcher

## [v2.2.0] - 2026-12-10
### Mudanças e Novidades
- **Base Automática `C:\GTA 6 ORIGIN` e Atalho na Área de Trabalho:** ao abrir o `HiveQueen.exe` de qualquer pasta (ex.: `.zip` extraído ou build local), o launcher oferece instalar/centralizar tudo em `C:\GTA 6 ORIGIN\HiveQueen` e criar o atalho na Área de Trabalho via API nativa do Windows (zero scripts ocultos para evitar falsos positivos de antivírus).
- **Instalação Segura de Ferramentas (Primeira Vez):** novo painel em `Configurações` (e assistente automático ao compilar) para instalar oficialmente **Rust**, **Git** e **Visual Studio C++ Build Tools** via Microsoft Winget — ou baixar a **Release Pré-Compilada Oficial (SHA-256)** do `HiveQueen-Larp` para quem não quiser instalar compiladores.
- **Verificador e Atualizador Manual em Configurações:** ao iniciar, o launcher verifica apenas se existe nota de nova release no GitHub (sem baixar nada). Em `Configurações`, novos botões permitem **Procurar Atualizações (Ver Notas)** e **Atualizar Launcher Agora (SHA-256)** mantendo a política 100% não-automática.
- **Guia de Primeiro Uso no README:** instruções claras passo a passo adicionadas na página inicial do repositório.

### Correções de Bugs
- Corrigido o botão de atualização na aba `Configurações` que antes exibia apenas status estático.

### O que muda para usar
- **Primeira vez / Novo PC:** basta extrair o `.zip` em qualquer lugar, abrir o `HiveQueen.exe` e aceitar a criação da base `C:\GTA 6 ORIGIN\HiveQueen` + atalho na Área de Trabalho.
- **Quem já usa:** substitua pelo novo `.zip` (ou use o botão manual de atualizar a partir desta versão). Seus saves e configurações em `%LOCALAPPDATA%\HiveQueen` continuam intactos.

---

## [v2.1.2] - 2026-12-10
### Mudanças e Novidades
- **Contenção em Conta Padrão (Sandbox):** `CargoHome`, `CargoTarget`, `Git Fetch` e o `Cofre de Saves` agora operam 100% isolados dentro do `%LOCALAPPDATA%` de cada usuário do Windows quando a pasta `C:\GTA 6 ORIGIN` está protegida como somente leitura (`RX`).

### Correções de Bugs
- Evita erros de *Acesso Negado* ao compilar ou sincronizar ports em contas Windows sem privilégio de Administrador.

### O que muda para usar
- Se você joga em um usuário padrão separado por segurança, mantenha `C:\GTA 6 ORIGIN` e a pasta do jogo como *Somente Leitura e Execução (`RX`)* — o launcher isola tudo automaticamente na conta padrão.

---

## [v2.1.1] - 2026-12-10
### Mudanças e Novidades
- **Compatibilidade Multi-Usuário e Modo Offline:** detecção automática de `cargo.exe`, `rustc.exe` e `git.exe` em múltiplos caminhos + fallback `--offline` automático para compilar sem internet.
- **Cache Local Assinado de DLSS / Streamline:** suporte a instalação offline das DLLs NVIDIA mantendo validação Authenticode.

### Correções de Bugs
- Corrigido o **erro `9009`** ao compilar em outro usuário do Windows onde o Rust/Git não estava no `%USERPROFILE%` daquela conta.
- Melhorada a seleção do executável principal e argumentos de CLI para diferentes ports do ranking PortWatch.

### O que muda para usar
- Nenhuma ação extra necessária; a compilação funciona direto em qualquer conta do PC.

---

## [v2.1.0] - 2026-12-10
### Mudanças e Novidades
- **Visual Cyber-Hive Vivo & Compacto:** `HiveQueen-Larp` fixado no topo com reflexo dourado animado, fundo com pulsos elétricos na colmeia, brilho no emblema/título e animação sutil não-repetitiva da abelha vetorial.
- **Ranking PortWatch VI Integrado:** placas gamer animadas para o Top 5 (*Platina, Ouro, Prata, Bronze, Ferro*), indicadores `NV` / `AMD`, botão Git por port e remoção de ports inativos (*Darner, Leila, FoxHound, ReVIctory*).
- **Isolamento Total de Pastas & Cofre de Saves Compartilhado:** `HiveQueen-Larp` instala em `%LOCALAPPDATA%\HiveQueen-Larp` e cada port do PortWatch em `%LOCALAPPDATA%\HiveQueen\Ports\<slug>`, com sincronização de saves em `%LOCALAPPDATA%\HiveQueen\SharedSaves`.
- **Idiomas Limpos:** mantidos apenas **Português (BR)** e **English** 100% funcionais.

### O que muda para usar
- Os ports agora usam pastas isoladas (`%LOCALAPPDATA%\HiveQueen-Larp` e `Ports\<slug>`) para que um nunca sobrescreva o outro. Use a aba `Saves` para sincronizar seu progresso entre ports.

---

## [v2.0.1] - 2026-12-10
### Correções de Bugs e Melhorias
- Corrigido erro `would clobber existing tag (v1.1.0)` no `git fetch` usando `--no-tags`.
- Adicionado verificador manual de Notas da Release (zero auto-update).
- Corrigido corte de texto nos nomes da barra lateral.

---

## [v2.0.0] - 2026-12-10
### Mudanças Principais
- Redesign **Dark Cyber-Hive** (100% vetorial SVG, zero emojis), campo híbrido (pasta local ou URL Git), instalador oficial de DLSS/Streamline com verificação Authenticode, controles de HDR10/Frame Generation e workflow de Release no GitHub Actions com `SHA256SUMS.txt`.
