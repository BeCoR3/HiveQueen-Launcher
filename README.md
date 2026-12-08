# Hive Queen Launcher — v1.0.0

Launcher offline, auditado e focado em segurança para executar o fork endurecido **Hive Queen CNF-Larp (`v1.0.0`, base `larpcity/larp@37fa8a2` / `v1.2.6-rc.1`)**.

## Principais Recursos (v1.0.0)
- **100% Offline & Sem Downloads Ocultos:** Não baixa executáveis, zips ou patches de terceiros automaticamente.
- **Trava de Integridade SHA-256 (`security-manifest.json`):** Verifica o SHA-256 do `larp.exe` **e** da pasta `shader-replace` antes de cada execução; bloqueia imediatamente qualquer divergência.
- **Scanner de Brechas Pré-Build (`SecurityService.ScanRepoForBreaches`):** Audita o repositório fonte antes de compilar (bloqueia scripts `.bat` perigosos, manipulação do Windows Defender, UAC oculto, `PEB.Ldr`, DLL hijacking, etc.).
- **Lançamento Direto do `larp.exe`:** Elimina a dependência de scripts `.bat` — passa `LARP_GAME_DIR`, `LARP_DATA_DIR`, `LARP_CACHE_DIR` e `LARP_SHADER_REPLACE` diretamente ao processo.
- **Opções Avançadas (Opt-In Transparente — Desligadas por Padrão):**
  1. **Perfil NVIDIA Shader Heap (`0x001ABC0F`):** Permite consultar, aplicar (`1024 MB` / `2048 MB`) ou remover o perfil DRS do `larp.exe` usando exclusivamente `System32\nvapi64.dll` (`LOAD_LIBRARY_SEARCH_SYSTEM32`), mediante diálogo de confirmação transparente — mantendo o `larp.exe` 100% somente leitura e eliminando scripts `.bat` de Admin.
  2. **MFG Unlocker para Placas RTX 20/30 (Opt-In com Trava SHA-256):** Desativado por padrão. Usuários que precisem de MFG em GPUs mais antigas podem selecionar manualmente sua própria DLL auditada; o Hive Queen fixa o SHA-256 e passa `HIVEQUEEN_EXPLICIT_MFG_DLL` + `HIVEQUEEN_EXPLICIT_MFG_SHA256` ao `larp.exe`, que recalcula o hash em disco antes de carregar e recusa qualquer divergência.

## Compilação
```powershell
dotnet build src\HiveQueen\HiveQueen.csproj -c Release
dotnet publish src\HiveQueen\HiveQueen.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```
