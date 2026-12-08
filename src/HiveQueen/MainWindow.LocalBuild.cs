// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Text;
using System.Windows;
using HiveQueen.Services;
using Microsoft.Win32;

namespace HiveQueen;

/// <summary>
/// Local source compilation ("Compilar Localmente & Registrar SHA-256") for C:\Darner-HiveQueen
/// and C:\CNF-Larp, plus local Mods security scanner on the Mods page.
/// </summary>
public partial class MainWindow
{
    private async Task BuildLocalDarnerAsync()
    {
        if (_nvidiaBusy || _nvidiaRunning) return;
        var repoDir = !string.IsNullOrWhiteSpace(_config.DarnerSourceDir) && Directory.Exists(_config.DarnerSourceDir)
            ? _config.DarnerSourceDir
            : Paths.ResolveOriginPath("Darner-HiveQueen");
        if (!Directory.Exists(repoDir) || !File.Exists(Path.Combine(repoDir, "Cargo.toml")))
        {
            LocBox.Show($"Repositório local não encontrado:\n{repoDir}", "Darner — Compilar Localmente", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var targetFolder = !string.IsNullOrWhiteSpace(_config.NvidiaFolder) && Directory.Exists(_config.NvidiaFolder)
            ? _config.NvidiaFolder
            : !string.IsNullOrWhiteSpace(_config.GameFolder) && Directory.Exists(_config.GameFolder)
                ? _config.GameFolder
                : "";
        if (string.IsNullOrWhiteSpace(targetFolder))
        {
            var dlg = new OpenFolderDialog { Title = "Escolha a pasta do jogo onde darner.exe será implantado" };
            if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FolderName)) return;
            targetFolder = dlg.FolderName;
        }

        _nvidiaBusy = true;
        UpdateNvidiaState();
        NvidiaStatusText.Text = $"Auditando segurança de {repoDir} antes de compilar...";
        NvidiaLog($"=== Auditoria & Compilar Localmente: {repoDir} ===");
        try
        {
            var (proceed, breachCount) = await SecurityService.RunPreBuildBreachGateAsync(this, repoDir, NvidiaLog, showGreenDialog: true);
            if (!proceed)
            {
                NvidiaStatusText.Text = breachCount > 0
                    ? $"Compilação bloqueada ({breachCount} brecha(s) detectada(s))."
                    : "Compilação cancelada pelo usuário.";
                return;
            }

            NvidiaStatusText.Text = $"Compilando {repoDir} (cargo build --release -p darner)...";
            var code = await RunCargoReleaseBuildAsync(repoDir, "darner", NvidiaLog);
            if (code != 0)
            {
                NvidiaStatusText.Text = $"Falha na compilação (código {code}).";
                NvidiaLog($"[!!] cargo build falhou com código {code}.");
                return;
            }

            var builtExe = Path.Combine(repoDir, "target", "release", "darner.exe");
            if (!File.Exists(builtExe))
            {
                NvidiaStatusText.Text = "darner.exe não encontrado após o build.";
                return;
            }

            var destExe = Path.Combine(targetFolder, "darner.exe");
            File.Copy(builtExe, destExe, overwrite: true);

            var shaderSrc = Path.Combine(repoDir, "target", "shader-replace");
            var shaderDst = Path.Combine(targetFolder, "shader-replace");
            if (Directory.Exists(shaderSrc))
                CopyDirectoryRecursive(shaderSrc, shaderDst);

            var gitCommit = await SecurityService.TryReadGitCommitAsync(repoDir);
            var sha = SecurityService.RegisterCompiledBinary("darner", destExe, repoDir, Directory.Exists(shaderDst) ? shaderDst : null, gitCommit, breachCount);
            _config.NvidiaFolder = targetFolder;
            _config.NvidiaTag = gitCommit != null ? $"local-{gitCommit}" : "local-hivequeen";
            _configService.Save(_config);
            UpdateHomeSecurityStatus();

            NvidiaLog($"[OK] Implantado: {destExe}");
            NvidiaLog($"[SHA-256] Binário + Shaders + Commit ({gitCommit ?? "local"}) registrados: {sha}");
            NvidiaStatusText.Text = breachCount == 0
                ? $"✔ 0 brechas | Compilado & SHA-256 registrado: {sha[..16]}..."
                : $"Compilado ({breachCount} alerta(s)) | SHA-256: {sha[..16]}...";
        }
        catch (Exception ex)
        {
            NvidiaStatusText.Text = "Erro na compilação: " + ex.Message;
            NvidiaLog("[!!] " + ex.Message);
        }
        finally
        {
            _nvidiaBusy = false;
            UpdateNvidiaState();
        }
    }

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
        CnfLog("=== Auditoria & Compilação (Origem Híbrida: Pasta Local ou Git) ===");
        try
        {
            var repoDir = await GitSourceService.ResolveOrSyncAsync(rawInput, "cnf-larp", fetchUpdates: false, CnfLog);
            if (string.IsNullOrWhiteSpace(repoDir) || !Directory.Exists(repoDir) || !File.Exists(Path.Combine(repoDir, "Cargo.toml")))
            {
                _cnfNote = "Repositório/Cargo.toml não encontrado na origem informada.";
                LocBox.Show($"Repositório válido (com Cargo.toml) não encontrado:\n{rawInput}", "CNF — Compilar", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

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

            _cnfNote = $"Compilando {repoDir} (cargo build --release -p larp)...";
            UpdateCnfState();
            var code = await RunCargoReleaseBuildAsync(repoDir, "larp", CnfLog);
            if (code != 0)
            {
                _cnfNote = $"Falha na compilação (código {code}).";
                CnfLog($"[!!] cargo build falhou com código {code}.");
                return;
            }

            var builtExe = Path.Combine(repoDir, "target", "release", "larp.exe");
            if (!File.Exists(builtExe))
            {
                _cnfNote = "larp.exe não encontrado após o build.";
                return;
            }

            Directory.CreateDirectory(CnfFolderPath);
            var destExe = Path.Combine(CnfFolderPath, "larp.exe");
            File.Copy(builtExe, destExe, overwrite: true);

            var shaderSrc = Path.Combine(repoDir, "target", "shader-replace");
            var shaderDst = Path.Combine(CnfFolderPath, "shader-replace");
            if (Directory.Exists(shaderSrc))
                CopyDirectoryRecursive(shaderSrc, shaderDst);

            if (!string.IsNullOrWhiteSpace(_config.GameFolder) && Directory.Exists(_config.GameFolder))
                File.WriteAllText(Path.Combine(CnfFolderPath, "game-dir.txt"), _config.GameFolder);

            DeployCleanCnfLaunchScripts(repoDir, CnfFolderPath);

            var gitCommit = await SecurityService.TryReadGitCommitAsync(repoDir);
            var sha = SecurityService.RegisterCompiledBinary("cnf-larp", destExe, repoDir, Directory.Exists(shaderDst) ? shaderDst : null, gitCommit, breachCount);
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
                ? $"✔ 0 brechas | Fonte: {Path.GetFileName(repoDir)} | Saída: {destExe}\nSHA-256: {sha[..16]}..."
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

    private static async Task<int> RunCargoReleaseBuildAsync(string repoDir, string packageName, Action<string> log)
    {
        var vcvars = await DependencyService.FindVcvars64Async(CancellationToken.None);
        var manualEnv = vcvars == null ? DependencyService.FindMsvcEnvironment() : null;
        var buildScript = Path.Combine(Path.GetTempPath(), $"HiveQueen-build-{packageName}.cmd");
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
        lines.Add("set \"HQ_CARGO_BIN=%USERPROFILE%\\.cargo\\bin\"");
        lines.Add("if defined CARGO_HOME set \"HQ_CARGO_BIN=%CARGO_HOME%\\bin\"");
        lines.Add("if exist \"%HQ_CARGO_BIN%\\rustup.exe\" set \"PATH=%HQ_CARGO_BIN%;%PATH%\"");
        lines.Add($"cargo build --release -p {packageName}");
        lines.Add("exit /b %ERRORLEVEL%");
        await File.WriteAllLinesAsync(buildScript, lines, new UTF8Encoding(false));

        log($"> cargo build --release -p {packageName}  (cwd: {repoDir})");
        return await ProcessRunner.RunAsync("cmd.exe", $"/d /c \"\"{buildScript}\"\"", repoDir, log);
    }

    private static void CopyDirectoryRecursive(string srcDir, string dstDir)
    {
        Directory.CreateDirectory(dstDir);
        foreach (var dir in Directory.EnumerateDirectories(srcDir, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(dstDir, Path.GetRelativePath(srcDir, dir)));
        foreach (var file in Directory.EnumerateFiles(srcDir, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(dstDir, Path.GetRelativePath(srcDir, file)), overwrite: true);
    }

    // ---- Local Mods Security Scanner (replaces removed remote ViceX / WorldSmith downloaders) ----

    private void RefreshLocalModsScanner()
    {
        if (LocalModsListBox == null) return;
        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var folders = new (string Runner, string Dir)[]
        {
            ("Darner mods", Path.Combine(localApp, "darner", "mods")),
            ("Darner mfg-unlocker", Path.Combine(localApp, "darner", "mfg-unlocker")),
            ("VIctory mods", Path.Combine(localApp, "victory", "mods")),
            ("CNF mods", Path.Combine(localApp, "CNF-Larp", "mods"))
        };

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
