// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Text;
using System.Windows;
using HiveQueen.Services;

namespace HiveQueen;

/// <summary>
/// Local source compilation ("Auditar, Compilar &amp; Registrar SHA-256") for HiveQueen-Larp
/// and PortWatch isolated ports, plus local Mods security scanner on the Mods page.
/// </summary>
public partial class MainWindow
{
    private async Task BuildLocalCnfAsync()
    {
        if (_cnfBusy || _cnfRunning) return;
        var rawInput = (CnfSourceHybridBox?.Text ?? _config.CnfSourceDir).Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(rawInput))
            rawInput = Paths.ResolveOriginPath("HiveQueen-CNF-Fork");

        _cnfBusy = true;
        _cnfNote = GitSourceService.IsGitUrl(rawInput)
            ? $"Clonando/atualizando repositório Git ({rawInput})..."
            : $"Verificando origem local ({rawInput})...";
        UpdateCnfState();
        CnfLog("=== Auditoria & Compilação HiveQueen-Larp (Pasta Isolada) ===");
        try
        {
            // Always fetch the latest hardened commit when source is a Git URL so users never compile stale/unpatched code
            var shouldFetch = GitSourceService.IsGitUrl(rawInput);
            var repoDir = await GitSourceService.ResolveOrSyncAsync(rawInput, Paths.HiveQueenLarpSlug, fetchUpdates: shouldFetch, CnfLog);
            if (string.IsNullOrWhiteSpace(repoDir) || !Directory.Exists(repoDir) || !File.Exists(Path.Combine(repoDir, "Cargo.toml")))
            {
                _cnfNote = "Repositório/Cargo.toml não encontrado na origem informada.";
                LocBox.Show($"Repositório válido (com Cargo.toml) não encontrado:\n{rawInput}", "HiveQueen-Larp — Compilar", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            // Strip unsafe .bat/.ps1 scripts and remediate legacy unsigned hijack/proxy DLLs from previous installs
            SecurityService.NeutralizeUnsafeScripts(repoDir, CnfLog);
            var cleanedLegacy = SecurityService.CleanLegacyHardeningArtifacts(CnfFolderPath, CnfLog);
            if (cleanedLegacy > 0)
                CnfLog($"[HIVE-SHIELD] Remediação de instalação anterior concluída ({cleanedLegacy} item(ns) limpo(s)/isolado(s)).");

            _cnfNote = $"Auditando segurança de {repoDir} antes de compilar...";
            UpdateCnfState();
            CnfLog($"[FONTE]   {repoDir}");
            CnfLog($"[SAÍDA]   {CnfFolderPath}");
            var (proceed, breachCount) = await SecurityService.RunPreBuildBreachGateAsync(this, repoDir, CnfLog, showGreenDialog: true);
            if (!proceed)
            {
                _cnfNote = breachCount > 0
                    ? $"Compilação bloqueada ({breachCount} brecha(s) detectada(s))."
                    : "Compilação cancelada pelo usuário.";
                return;
            }

            // First-time PC onboarding: if Rust (cargo.exe) is missing and no pre-built binary exists locally,
            // offer either safe official Rust/Git/C++ provisioning OR downloading the official SHA-256 pre-compiled release!
            if (DependencyService.FindCargoToolchain() == null &&
                !File.Exists(Path.Combine(repoDir, "target", "release", "larp.exe")))
            {
                var ask = LocBox.Show(
                    this,
                    "O compilador Rust (cargo) ainda não está instalado neste PC.\n\n" +
                    "• Clique em [Sim] para instalar oficialmente o Rust, Git e C++ Build Tools (via Microsoft Winget) e compilar o código.\n" +
                    "• Clique em [Não] para baixar e instalar a Release Pré-Compilada Oficial do HiveQueen-Larp (verificada com SHA-256, sem precisar instalar Rust).\n" +
                    "• Clique em [Cancelar] para voltar.",
                    "Primeira Instalação — Rust ou Release Pré-Compilada",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Question);

                if (ask == MessageBoxResult.Cancel)
                {
                    _cnfNote = "Operação cancelada pelo usuário.";
                    return;
                }
                if (ask == MessageBoxResult.No)
                {
                    _cnfNote = "Baixando e verificando Release Pré-Compilada Oficial (SHA-256)...";
                    UpdateCnfState();
                    var okPrebuilt = await ToolchainProvisioningService.InstallOfficialPrebuiltLarpAsync(
                        this, CnfFolderPath, _config.GameFolder, CnfLog);
                    if (okPrebuilt)
                    {
                        DeployCleanCnfLaunchScripts(repoDir, CnfFolderPath);
                        _config.CnfTag = "release-oficial";
                        _configService.Save(_config);
                        UpdateHomeSecurityStatus();
                        _cnfNote = $"HiveQueen-Larp instalado via Release Oficial verificada (SHA-256) em {CnfFolderPath}.";
                    }
                    else
                    {
                        _cnfNote = "Instalação da Release Pré-Compilada cancelada ou falhou.";
                    }
                    return;
                }

                _cnfNote = "Instalando ferramentas oficiais (Rust / Git / C++ Build Tools)...";
                UpdateCnfState();
                var okTools = await ToolchainProvisioningService.ProvisionMissingToolchainAsync(this, CnfLog);
                if (!okTools)
                {
                    _cnfNote = "Ferramentas de compilação não instaladas.";
                    return;
                }
            }

            _cnfNote = $"Compilando {repoDir} (cargo build --release -p larp)...";
            UpdateCnfState();
            var (code, targetDir) = await RunCargoReleaseBuildAsync(repoDir, Paths.HiveQueenLarpSlug, "larp", CnfLog);
            if (code != 0)
            {
                _cnfNote = $"Falha na compilação (código {code}).";
                CnfLog($"[!!] cargo build falhou com código {code}.");
                return;
            }

            var builtExe = Path.Combine(targetDir, "release", "larp.exe");
            if (!File.Exists(builtExe))
            {
                _cnfNote = "larp.exe não encontrado após o build.";
                return;
            }

            Directory.CreateDirectory(CnfFolderPath);
            var destExe = Path.Combine(CnfFolderPath, "larp.exe");
            File.Copy(builtExe, destExe, overwrite: true);

            var shaderSrc = Path.Combine(targetDir, "shader-replace");
            if (!Directory.Exists(shaderSrc))
                shaderSrc = Path.Combine(repoDir, "target", "shader-replace");
            var shaderDst = Path.Combine(CnfFolderPath, "shader-replace");
            if (Directory.Exists(shaderSrc))
                CopyDirectoryRecursive(shaderSrc, shaderDst);

            if (!string.IsNullOrWhiteSpace(_config.GameFolder) && Directory.Exists(_config.GameFolder))
                File.WriteAllText(Path.Combine(CnfFolderPath, "game-dir.txt"), _config.GameFolder);

            DeployCleanCnfLaunchScripts(repoDir, CnfFolderPath);

            var gitCommit = await SecurityService.TryReadGitCommitAsync(repoDir);
            var sha = SecurityService.RegisterCompiledBinary(Paths.HiveQueenLarpSlug, destExe, repoDir, Directory.Exists(shaderDst) ? shaderDst : null, gitCommit, breachCount);
            _config.CnfSourceDir = repoDir;
            _config.CnfTag = gitCommit != null ? $"local-{gitCommit}" : "local-hivequeen";
            _configService.Save(_config);
            UpdateHomeSecurityStatus();

            CnfLog($"[FONTE]   {repoDir}");
            CnfLog($"[SAÍDA]   {destExe}");
            if (Directory.Exists(shaderDst)) CnfLog($"[SHADERS] {shaderDst}");
            if (!string.IsNullOrWhiteSpace(_config.GameFolder)) CnfLog($"[JOGO]    {_config.GameFolder}");
            CnfLog($"[SHA-256] Binário + Shaders + Commit ({gitCommit ?? "local"}) registrados: {sha}");
            _cnfNote = breachCount == 0
                ? $"0 brechas | Fonte: {Path.GetFileName(repoDir)} | Saída: {destExe}\nSHA-256: {sha[..16]}..."
                : $"Compilado ({breachCount} alerta(s)) | Saída: {destExe} | SHA-256: {sha[..16]}...";
        }
        catch (Exception ex)
        {
            _cnfNote = "Erro na compilação: " + ex.Message;
            CnfLog("[!!] " + ex.Message);
        }
        finally
        {
            _cnfBusy = false;
            UpdateCnfState();
        }
    }

    private async void CnfSanitizeBuild_Click(object sender, RoutedEventArgs e)
    {
        if (_cnfBusy || _cnfRunning) return;

        var sourceDir = Paths.GetPortSourceDir(Paths.HiveQueenLarpSlug);
        var cargoTarget = Path.Combine(Paths.Root, "CargoTarget", Paths.SanitizeSlug(Paths.HiveQueenLarpSlug));
        var msg =
            "Tem certeza que deseja SANITIZAR completamente a build 'HiveQueen-Larp'?\n\n" +
            "Esta ação vai EXCLUIR toda a cadeia de arquivos desta build nos seguintes locais:\n" +
            $"• Instalação/Cache/Binários: {CnfFolderPath}\n" +
            $"• Código-Fonte Git isolado: {sourceDir}\n" +
            $"• Cache de Compilação Rust: {cargoTarget}\n" +
            "• Entrada SHA-256 no manifesto de segurança.\n\n" +
            "SEUS SAVES no Shared Save Vault e a pasta original do GTA VI NÃO serão tocados.";

        if (LocBox.Show(this, msg, "Sanitizar Build — HiveQueen-Larp", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        _cnfBusy = true;
        _cnfNote = "Sanitizando build HiveQueen-Larp...";
        UpdateCnfState();
        CnfLog("=== [HiveQueen-Larp] SANITIZAÇÃO COMPLETA DA BUILD ===");
        try
        {
            var result = await Task.Run(() =>
            {
                var r = SecurityService.SanitizeBuild(Paths.HiveQueenLarpSlug, CnfFolderPath, sourceDir, CnfLog);
                // Also clean legacy "cnf" manifest key if present
                var manifest = SecurityService.LoadManifest();
                if (manifest.Remove("cnf"))
                    SecurityService.SaveManifest(manifest);
                return r;
            });

            _config.CnfTag = "";
            _configService.Save(_config);
            UpdateHomeSecurityStatus();

            _cnfNote = $"Build sanitizada ({result.DeletedDirectories} diretório(s) removido(s)).";
            CnfLog($"[SANITIZAR][OK] {_cnfNote}");
            var summary = result.Errors.Count == 0
                ? $"Sanitização concluída para HiveQueen-Larp!\n\nDiretórios removidos: {result.DeletedDirectories}"
                : $"Sanitização concluída com {result.Errors.Count} aviso(s):\n" + string.Join("\n", result.Errors);

            LocBox.Show(this, summary, "Sanitizar Build — HiveQueen-Larp", MessageBoxButton.OK,
                result.Errors.Count == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally
        {
            _cnfBusy = false;
            UpdateCnfState();
        }
    }

    private static void DeployCleanCnfLaunchScripts(string repoDir, string cnfFolder)
    {
        var pairs = new[]
        {
            ("series-s.cmd", "Play-SeriesS.cmd", "series-s"),
            ("series-x.cmd", "Play-SeriesX.cmd", "series-x")
        };

        foreach (var (targetName, repoScriptName, consoleArg) in pairs)
        {
            var dest = Path.Combine(cnfFolder, targetName);
            var src = Path.Combine(repoDir, "docs", "launchers", repoScriptName);
            if (File.Exists(src))
            {
                File.Copy(src, dest, overwrite: true);
                continue;
            }

            var content = string.Join("\r\n", new[]
            {
                "@echo off",
                "setlocal",
                $"REM Hive Queen Hardened Launcher Script ({consoleArg}) - Zero PowerShell, Zero Admin, Offline Enforced",
                "set \"LARP_ROOT=%~dp0\"",
                "if \"%LARP_ROOT:~-1%\"==\"\\\" set \"LARP_ROOT=%LARP_ROOT:~0,-1%\"",
                "set \"GAME_DIR=\"",
                "if exist \"%LARP_ROOT%\\game-dir.txt\" set /p GAME_DIR=<\"%LARP_ROOT%\\game-dir.txt\"",
                "if \"%GAME_DIR%\"==\"\" (",
                "    echo Create game-dir.txt next to this script containing the full path to your game folder.",
                "    pause",
                "    exit /b 1",
                ")",
                "set \"LARP_GAME_DIR=%GAME_DIR%\"",
                "set \"LARP_DATA_DIR=%LARP_ROOT%\\data\"",
                "set \"LARP_CACHE_DIR=%LARP_ROOT%\\cache\"",
                "set \"LARP_SHADER_REPLACE=%LARP_ROOT%\\shader-replace\"",
                $"\"%LARP_ROOT%\\larp.exe\" run \"%GAME_DIR%\\game_scarlett_master.exe\" --console {consoleArg} --execute %*",
                "exit /b %errorlevel%",
                ""
            });
            File.WriteAllText(dest, content, new UTF8Encoding(false));
        }
    }

    /// <summary>
    /// Universal multi-user Cargo release builder:
    /// - Resolves cargo.exe/rustc.exe across current user, C:\GTA 6 ORIGIN\Tools, ProgramData, Program Files, and PATH (eliminates exit code 9009).
    /// - Uses a per-user writable CARGO_TARGET_DIR fallback if &lt;repoDir&gt;\target is locked or owned by another Windows account.
    /// - Automatically retries with --offline if network crate check fails while offline and Cargo.lock + crate cache exist.
    /// </summary>
    private static async Task<(int ExitCode, string TargetDir)> RunCargoReleaseBuildAsync(
        string repoDir,
        string portSlug,
        string packageName,
        Action<string> log)
    {
        var defaultTargetDir = Path.Combine(repoDir, "target");
        var tc = DependencyService.FindCargoToolchain();
        if (tc == null || !File.Exists(tc.CargoExe))
        {
            // Fallback: if a pre-built release binary already exists in repoDir\target\release, allow offline deployment!
            var prebuiltRelease = Path.Combine(defaultTargetDir, "release");
            var prebuiltExe = SelectBuiltRunnerExe(prebuiltRelease, portSlug, packageName);
            if (prebuiltExe != null && File.Exists(prebuiltExe))
            {
                log($"[OFFLINE] Compilador Rust (cargo.exe) não instalado neste usuário, mas binário já compilado encontrado em: {prebuiltExe}");
                return (0, defaultTargetDir);
            }

            log("[ERRO] Compilador Rust (cargo.exe) não encontrado neste usuário ou em C:\\GTA 6 ORIGIN\\Tools.");
            log("[DICA] Para jogar sem instalar Rust, clique em 'Verificar Release (Notas)' para baixar o .zip pré-compilado oficial, ou instale Rust (https://rustup.rs).");
            return (1, defaultTargetDir);
        }

        // Determine writable CARGO_TARGET_DIR and CARGO_HOME so sandboxed standard Windows accounts
        // never write outside %LOCALAPPDATA% and never hit Access Denied when C:\GTA 6 ORIGIN is Read-Only (RX).
        var effectiveTargetDir = ResolveWritableCargoTargetDir(repoDir, portSlug, log);
        var effectiveCargoHome = ResolveWritableCargoHome(tc.CargoHome, log);

        // Auto-detect package name when building Cargo workspaces (e.g. larpcity/larp, larp-amd, vodka, JustCity)
        var effectivePackage = ResolveEffectiveCargoPackage(repoDir, packageName);

        var vcvars = await DependencyService.FindVcvars64Async(CancellationToken.None);
        var manualEnv = vcvars == null ? DependencyService.FindMsvcEnvironment() : null;
        var safeSlug = Paths.SanitizeSlug(portSlug);
        var hasLockfile = File.Exists(Path.Combine(repoDir, "Cargo.lock"));

        async Task<(int Code, bool NetworkError)> RunOnceAsync(bool offlineFlag)
        {
            var buildScript = Path.Combine(Path.GetTempPath(), $"HiveQueen-build-{safeSlug}-{(offlineFlag ? "offline" : "std")}.cmd");
            var lines = new List<string> { "@echo off", "chcp 65001 >NUL" };
            if (vcvars != null)
            {
                lines.Add("set \"VSCMD_SKIP_SENDTELEMETRY=1\"");
                lines.Add($"call \"{vcvars}\" >NUL 2>&1");
            }
            if (manualEnv is { } env)
            {
                lines.Add($"set \"LIB={env.Lib};%LIB%\"");
                lines.Add($"set \"INCLUDE={env.Include};%INCLUDE%\"");
            }
            if (!string.IsNullOrWhiteSpace(effectiveCargoHome))
                lines.Add($"set \"CARGO_HOME={effectiveCargoHome}\"");
            if (!string.IsNullOrWhiteSpace(tc.RustupHome))
                lines.Add($"set \"RUSTUP_HOME={tc.RustupHome}\"");

            lines.Add($"set \"CARGO_TARGET_DIR={effectiveTargetDir}\"");
            lines.Add($"set \"RUSTC={tc.RustcExe}\"");

            var extraPath = !string.IsNullOrWhiteSpace(tc.ToolchainBinDir)
                ? $"{tc.ToolchainBinDir};{tc.BinDir}"
                : tc.BinDir;
            lines.Add($"set \"PATH={extraPath};%PATH%\"");

            var pkgArg = string.IsNullOrWhiteSpace(effectivePackage) ? "" : $" -p {effectivePackage}";
            var offArg = offlineFlag ? " --offline" : "";
            var cargoArgs = $"build --release{pkgArg}{offArg}";
            lines.Add($"\"{tc.CargoExe}\" {cargoArgs}");
            lines.Add("exit /b %ERRORLEVEL%");
            await File.WriteAllLinesAsync(buildScript, lines, new UTF8Encoding(false));

            log($"> \"{tc.CargoExe}\" {cargoArgs}");
            log($"  (cwd: {repoDir} | target: {effectiveTargetDir})");

            var netErr = false;
            void CaptureLine(string line)
            {
                if (line.Contains("failed to download", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("Could not resolve host", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("failed to query replaced source", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("spurious network error", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("failed to fetch `https://github.com/rust-lang/crates.io-index`", StringComparison.OrdinalIgnoreCase))
                {
                    netErr = true;
                }
                log(line);
            }

            var comspec = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";
            var rc = await ProcessRunner.RunAsync(comspec, $"/d /c \"\"{buildScript}\"\"", repoDir, CaptureLine);
            return (rc, netErr);
        }

        var (exitCode, sawNetworkError) = await RunOnceAsync(offlineFlag: false);
        if (exitCode != 0 && sawNetworkError && hasLockfile)
        {
            log("[OFFLINE] Sem acesso à rede durante verificação do Cargo; tentando novamente em modo 100% offline (--offline)...");
            (exitCode, _) = await RunOnceAsync(offlineFlag: true);
        }

        return (exitCode, effectiveTargetDir);
    }

    private static string? ResolveWritableCargoHome(string? detectedCargoHome, Action<string> log)
    {
        if (string.IsNullOrWhiteSpace(detectedCargoHome))
            return null;

        if (Paths.IsDirectoryWritable(detectedCargoHome))
            return detectedCargoHome;

        // Shared read-only Cargo cache (e.g. C:\GTA 6 ORIGIN\Tools\cargo with RX ACL for standard user):
        // create an isolated writable CARGO_HOME inside %LOCALAPPDATA%\HiveQueen\CargoHome and seed registry\{cache,index} (~32 MB) once.
        var userCargoHome = Path.Combine(Paths.Root, "CargoHome");
        Directory.CreateDirectory(userCargoHome);

        foreach (var sub in new[] { Path.Combine("registry", "cache"), Path.Combine("registry", "index"), "git" })
        {
            var srcDir = Path.Combine(detectedCargoHome, sub);
            if (!Directory.Exists(srcDir)) continue;
            var dstDir = Path.Combine(userCargoHome, sub);
            foreach (var srcFile in Directory.EnumerateFiles(srcDir, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(srcDir, srcFile);
                var dstFile = Path.Combine(dstDir, rel);
                if (!File.Exists(dstFile))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dstFile)!);
                    File.Copy(srcFile, dstFile, overwrite: false);
                }
            }
        }

        log($"[SANDBOX][CARGO] Cache base somente leitura; usando CARGO_HOME isolado deste usuário: {userCargoHome}");
        return userCargoHome;
    }

    private static string ResolveWritableCargoTargetDir(string repoDir, string portSlug, Action<string> log)
    {
        var repoTarget = Path.Combine(repoDir, "target");
        try
        {
            if (!Directory.Exists(repoTarget))
            {
                if (Paths.IsDirectoryWritable(repoDir))
                {
                    Directory.CreateDirectory(repoTarget);
                    return repoTarget;
                }
            }
            else if (Paths.IsDirectoryWritable(repoTarget))
            {
                var lockFile = Path.Combine(repoTarget, ".cargo-lock");
                if (!File.Exists(lockFile) || CanOpenForWrite(lockFile))
                    return repoTarget;
            }
        }
        catch { /* fall back to per-user CargoTarget */ }

        var userTarget = Path.Combine(Paths.Root, "CargoTarget", Paths.SanitizeSlug(portSlug));
        Directory.CreateDirectory(userTarget);
        log($"[TARGET ISOLADO] Usando pasta de build gravável deste usuário: {userTarget}");
        return userTarget;
    }

    private static bool CanOpenForWrite(string filePath)
    {
        try
        {
            using var fs = new FileStream(filePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string ResolveEffectiveCargoPackage(string repoDir, string requestedPackage)
    {
        if (!string.IsNullOrWhiteSpace(requestedPackage))
            return requestedPackage;

        // If the repo has apps\bogdy\Cargo.toml (HiveQueen-Victory-Bogdy / VIctory Bogdy V2.4 workspace layout),
        // target "-p bogdy" directly.
        if (File.Exists(Path.Combine(repoDir, "apps", "bogdy", "Cargo.toml")))
            return "bogdy";

        // If the repo has apps\darner\Cargo.toml (TrustNo1/Darner workspace layout),
        // target "-p darner" directly.
        if (File.Exists(Path.Combine(repoDir, "apps", "darner", "Cargo.toml")))
            return "darner";

        // If the repo has apps\larp\Cargo.toml or crates\larp\Cargo.toml (LarpCity / larp-amd / JustCity),
        // targeting "-p larp" builds only the runner binary instead of optional dev/CI tools that may fail.
        if (File.Exists(Path.Combine(repoDir, "apps", "larp", "Cargo.toml")) ||
            File.Exists(Path.Combine(repoDir, "crates", "larp", "Cargo.toml")))
            return "larp";

        return "";
    }

    internal static string? SelectBuiltRunnerExe(string releaseDir, string portSlug, string? preferredPackage = null)
    {
        if (string.IsNullOrWhiteSpace(releaseDir) || !Directory.Exists(releaseDir))
            return null;

        var candidates = Directory.EnumerateFiles(releaseDir, "*.exe", SearchOption.TopDirectoryOnly)
            .Where(f =>
            {
                var n = Path.GetFileNameWithoutExtension(f);
                return !n.StartsWith("build-script", StringComparison.OrdinalIgnoreCase)
                    && !n.Equals("xtask", StringComparison.OrdinalIgnoreCase)
                    && !n.Equals("queue-report", StringComparison.OrdinalIgnoreCase)
                    && !n.StartsWith("test", StringComparison.OrdinalIgnoreCase)
                    && !n.StartsWith("bench", StringComparison.OrdinalIgnoreCase);
            })
            .ToList();

        if (candidates.Count == 0) return null;

        var cleanSlug = Paths.SanitizeSlug(portSlug).Replace("-", "");
        string[] priorityNames =
        [
            preferredPackage ?? "",
            portSlug,
            cleanSlug,
            "bogdy",
            "victory-amd",
            "darner",
            "larp",
            "minixs",
            "vodka",
            "victory",
            "justcity"
        ];

        foreach (var prio in priorityNames.Where(s => !string.IsNullOrWhiteSpace(s)))
        {
            var exact = candidates.FirstOrDefault(f =>
                string.Equals(Path.GetFileNameWithoutExtension(f).Replace("-", ""), prio.Replace("-", ""), StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;
        }

        return candidates
            .OrderByDescending(f => new FileInfo(f).Length)
            .FirstOrDefault();
    }

    private static void CopyDirectoryRecursive(string srcDir, string dstDir)
    {
        Directory.CreateDirectory(dstDir);
        foreach (var dir in Directory.EnumerateDirectories(srcDir, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(dstDir, Path.GetRelativePath(srcDir, dir)));
        foreach (var file in Directory.EnumerateFiles(srcDir, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(dstDir, Path.GetRelativePath(srcDir, file)), overwrite: true);
    }

    // ---- Local Mods Security Scanner ----

    private void RefreshLocalModsScanner()
    {
        if (LocalModsListBox == null) return;
        var folders = new List<(string Runner, string Dir)>
        {
            ("HiveQueen-Larp mods", Path.Combine(Paths.HiveQueenLarpDir, "mods"))
        };
        if (Directory.Exists(Paths.PortsRootDir))
        {
            foreach (var portDir in Directory.EnumerateDirectories(Paths.PortsRootDir))
                folders.Add(($"{Path.GetFileName(portDir)} mods", Path.Combine(portDir, "mods")));
        }

        var lines = new List<string>();
        foreach (var (runner, dir) in folders)
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories))
            {
                var ext = Path.GetExtension(file);
                if (!ext.Equals(".dll", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".asi", StringComparison.OrdinalIgnoreCase))
                    continue;
                var sha = SecurityService.ComputeSha256(file);
                var (valid, status, signer) = SecurityService.CheckAuthenticode(file);
                var sig = valid ? $"Signed: {signer}" : $"Unsigned ({status})";
                lines.Add($"[{runner}] {Path.GetFileName(file)} | {sig} | SHA-256: {sha[..16]}...");
            }
        }
        LocalModsListBox.ItemsSource = lines.Count == 0
            ? new[] { "Nenhuma DLL/ASI externa detectada nas pastas de mods locais." }
            : lines;
    }

    private void RefreshLocalMods_Click(object sender, RoutedEventArgs e) => RefreshLocalModsScanner();
}
