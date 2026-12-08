# Changelog — Hive Queen Launcher

## v1.0.0 (2026-12-08)
- **Sincronizado com Hive Queen CNF-Larp `v1.0.0`** (base `larpcity/larp@37fa8a2` / `v1.2.6-rc.1`).
- **Novo `NvProfileService.cs`:** gerenciamento transparente e opt-in do Perfil NVIDIA Shader Heap (`0x001ABC0F`) carregando `nvapi64.dll` exclusivamente de `System32` (`LOAD_LIBRARY_SEARCH_SYSTEM32`), com diálogo de confirmação explícito (1024 MB / 2048 MB / Remover) e consulta somente leitura.
- **Novo MFG Opt-In com Trava SHA-256:** na aba CNF (`2b. Opções Avançadas`), permite que usuários de placas RTX 20/30 selecionem manualmente uma DLL MFG auditada, exibindo caminho completo + SHA-256 fixado e validando o hash tanto no Launcher quanto dentro do `larp.exe` (`HIVEQUEEN_EXPLICIT_MFG_DLL` + `HIVEQUEEN_EXPLICIT_MFG_SHA256`).
- **Padrão `CnfSourceDir`** atualizado para `C:\GTA 6 ORIGIN\HiveQueen-CNF-Fork`.
- **Versão do assembly** unificada para `1.0.0`.
