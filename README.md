# Hive Queen Launcher

An offline-hardened, security-audited Windows WPF launcher for locally compiled Xbox Series X|S (GDK) compatibility layers and runners — built with SHA-256 binary pinning, Win32 Authenticode verification, and static source breach scanning.

> This project is intended **only for games you legally own**, unpacked on your own PC. Hive Queen Launcher does **not** include, download, or distribute games, keys, or console SDK files.

## Features

- **Offline-Hardened Architecture:** Zero auto-updates, zero background telemetry, and zero unsolicited remote binary downloads.
- **Honeycomb UI:** Warm dark obsidian & honey-gold interface with custom window controls, Quick Play hub, and multi-language support.
- **Local Compilation & SHA-256 Guard:**
  - Compiles runners locally from source (`C:\GTA 6 ORIGIN\Darner-HiveQueen`, `C:\GTA 6 ORIGIN\CNF-Larp`, or local user-configured Git slots) after running a static pre-build security breach gate (`SecurityService.ScanRepoForBreaches`).
  - Pins executable and `shader-replace` SHA-256 hashes in `%LocalAppData%\HiveQueen\security-manifest.json` and verifies integrity before every launch.
- **Inspeção & Mudanças (Repo & Security Inspector):** Built-in `git status`, `git log`, `git diff` viewer, and 1-click Authenticode + static source security scanner.
- **Pre-Launch DLL / ASI Scanner:** Scans game, runner, and `mods` directories for unexpected or high-risk `.dll` / `.asi` modules before launch.
- **Official Vendor SDK Transparency:** Optional Windows 10 D3D12 Agility SDK (`Microsoft.Direct3D.D3D12` from `nuget.org` with pinned archive SHA-256 + Microsoft Authenticode signature verification) and official Darner vendor SDK commands (`get-dlss`, `get-fsr`) behind explicit confirmation dialogs.
- **Integrated Console Output & Input:** Streams runner build and game logs directly inside the launcher with interactive stdin support.
- **Darner & CNF Settings Editors:** Full UI editors for `darner-settings.txt`, `settings.ini`, `series-x.cmd` / `series-s.cmd`, saves, and mods folders.
- **Custom Runners:** Three local-user Custom Runner slots in `src/HiveQueen/Data/runners.json` for your own locally audited repositories.

## Supported Runners (`src/HiveQueen/Data/runners.json`)

| Runner | Mode | Description |
|---|---|---|
| **Darner (Hardened Local)** | Local source build (`Darner-HiveQueen`) | Compiled locally from `C:\GTA 6 ORIGIN\Darner-HiveQueen` and verified by SHA-256 |
| **CNF-Larp** | Local source build (`CNF-Larp` / `HiveQueen-CNF-Fork`) | Compiled locally and launched via `series-x.cmd` / `series-s.cmd` |
| **Leila (Local Only)** | Local prebuilt executable | User-selected local `leila.exe` verified by SHA-256 (remote downloads disabled) |
| **Custom Runner 1 / 2 / 3** | User-configured Git slots | Empty by default; configure your own locally audited repository URL in **Settings > Custom Runners** |

## Requirements

- Windows 10/11 (64-bit)
- [.NET 8 SDK](https://dotnet.microsoft.com/download) to build the launcher from source
- Visual Studio C++ Build Tools, Windows 10/11 SDK, Git, and Rust (`rustup`) when compiling runners locally from source

## Building the Launcher

```powershell
cd src/HiveQueen
dotnet build HiveQueen.csproj -c Release
```

To create a self-contained or framework-dependent release publish:

```powershell
dotnet publish HiveQueen.csproj -c Release -r win-x64 --self-contained false -o publish
```

## Configuration & Data Paths

- Launcher configuration, logs, and security manifest: `%LocalAppData%\HiveQueen\`
- Runner configuration: [`src/HiveQueen/Data/runners.json`](src/HiveQueen/Data/runners.json)

## License

[GNU GPL v2/v3](LICENSE).

## Disclaimer

Hive Queen Launcher is an independent open-source project and has **no affiliation, association, authorization, endorsement, or connection whatsoever with Grand Theft Auto (GTA), Rockstar Games, or Take-Two Interactive**. Use of pirated or leaked content is not supported.
