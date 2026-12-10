# Changelog — Hive Queen Launcher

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

