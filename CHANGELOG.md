# Changelog — Hive Queen Launcher

## v2.0.0 (2026-12-10)
- **Redesign Dark Cyber-Hive:** tema escuro Obsidiana + Ouro Elétrico, papel de parede hexagonal 3D em carbono, emblema vetorial flutuante (zero caixa) e ícone multi-resolução transparente (`16/32/48/256`).
- **100% Ícones Vetoriais SVG:** removidos emojis da barra lateral e dos cartões principais; aba `Builds Customizadas` destacada.
- **Campo Híbrido (`GitSourceService.cs`):** aceita pasta local (`C:\...`) ou URL Git (`https://...` / `http://...`) com `git fetch` seguro e compilação auditada.
- **Instalador de Componentes Oficiais (`OfficialComponentsService.cs`):** instalação opt-in de DLSS, DLSS-G (DriverStore WHQL) e Streamline SDK x64 por port, com validação obrigatória Win32 Authenticode.
- **Controles de HDR10 & Frame Generation:** toggle `LARP_HDR=1`, `LARP_HDR_PAPER_WHITE`, `LARP_HDR_MAX_NITS` e seletor `LARP_FG_BACKEND`.
- **GitHub Actions (`.github/workflows/release-hivequeen.yml`):** build reproduzível na nuvem com `SHA256SUMS.txt` e *Build Provenance Attestation*.

## v1.0.0 (2026-12-08)
- Rebranding completo a partir do `AmericasLauncher` (`GPL-2.0-only`).
- Adicionado `SecurityService.ScanRepoForBreaches` e manifesto SHA-256 (`security-manifest.json`).
- Adicionado `NvProfileService.cs` (`System32\nvapi64.dll`, `0x001ABC0F`) e MFG Opt-In com trava SHA-256.
