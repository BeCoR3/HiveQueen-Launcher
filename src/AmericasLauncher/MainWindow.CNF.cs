// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Concurrent;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using AmericasLauncher.Services;
using Microsoft.Win32;

namespace AmericasLauncher;

/// <summary>
/// Offline-hardened CNF-Larp management: remote zip downloads and community patch downloaders
/// are completely removed. Compiles locally from C:\CNF-Larp, pins SHA-256 in security-manifest.json,
/// verifies SHA-256 + third-party DLLs before launch, and runs series-s.cmd / series-x.cmd.
/// </summary>
public partial class MainWindow
{
    private bool _cnfBusy;
    private bool _cnfRunning;
    private string? _cnfNote;
    private Action<string>? _cnfSend;
    private CancellationTokenSource? _cnfCts;
    private readonly ConcurrentQueue<string> _cnfLogQueue = new();

    private static string CnfFolderPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CNF-Larp");

    private static string CnfExePath
    {
        get
        {
            var rootExe = Path.Combine(CnfFolderPath, "larp.exe");
            if (File.Exists(rootExe)) return rootExe;
            var binExe = Path.Combine(CnfFolderPath, "bin", "larp.exe");
            return File.Exists(binExe) ? binExe : rootExe;
        }
    }

    private bool CnfInstalled => Directory.Exists(CnfFolderPath) && File.Exists(CnfExePath);

    private void CnfLog(string msg) => _cnfLogQueue.Enqueue(msg);

    private void UpdateCnfState()
    {
        if (CnfStatusText == null) return;
        var installed = CnfInstalled;
        var sha = installed ? SecurityService.ComputeSha256(CnfExePath)[..12] + "..." : "";

        if (_cnfNote != null) CnfStatusText.Text = _cnfNote;
        else if (_cnfBusy) CnfStatusText.Text = "Compilando / verificando...";
        else if (_cnfRunning) CnfStatusText.Text = "Em execução...";
        else if (!installed)
        {
            CnfStatusText.Text =
                $"Fonte configurada: {_config.CnfSourceDir}\n" +
                $"Saída esperada (.exe): {Path.Combine(CnfFolderPath, "larp.exe")} (não encontrado — clique em Compilar Localmente)";
        }
        else
        {
            var gameDir = !string.IsNullOrWhiteSpace(_config.GameFolder) ? _config.GameFolder : "(não selecionada)";
            CnfStatusText.Text =
                $"Fonte: {_config.CnfSourceDir}\n" +
                $"Saída (.exe): {CnfExePath} (SHA-256: {sha})\n" +
                $"Jogo (GTA): {gameDir}";
        }

        if (CnfBuildLocalButton != null) CnfBuildLocalButton.IsEnabled = !_cnfBusy && !_cnfRunning;
        if (CnfPinHashButton != null) CnfPinHashButton.IsEnabled = installed && !_cnfBusy && !_cnfRunning;
        CnfPlaySButton.IsEnabled = installed && !_cnfBusy && !_cnfRunning;
        CnfPlayXButton.IsEnabled = installed && !_cnfBusy && !_cnfRunning;
        CnfStopButton.IsEnabled = _cnfRunning;
    }

    private void CnfGear_Click(object sender, RoutedEventArgs e) => CnfGearMenu.IsOpen = true;

    private void CnfChangeGameFolder_Click(object sender, RoutedEventArgs e)
    {
        CnfGearMenu.IsOpen = false;
        if (_cnfBusy || _cnfRunning)
        {
            LocBox.Show("Wait until CNF has finished.", "CNF", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var dlg = new OpenFolderDialog
        {
            Title = "Choose the game folder",
            InitialDirectory = Directory.Exists(_config.GameFolder) ? _config.GameFolder : ""
        };
        if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FolderName)) return;

        _config.GameFolder = dlg.FolderName;
        _configService.Save(_config);
        GameFolderBox.Text = _config.GameFolder;
        UpdateMissingPathsBanner();

        if (!Directory.Exists(CnfFolderPath))
        {
            CnfLog($"Game folder set to {_config.GameFolder}. game-dir.txt is written when CNF is deployed.");
            return;
        }
        File.WriteAllText(Path.Combine(CnfFolderPath, "game-dir.txt"), _config.GameFolder);
        CnfLog($"Game folder set to {_config.GameFolder}. game-dir.txt was updated.");
    }

    private void CnfSelectRepo_Click(object sender, RoutedEventArgs e)
    {
        CnfGearMenu.IsOpen = false;
        var dlg = new OpenFolderDialog
        {
            Title = "Selecionar repositório local CNF-Larp",
            InitialDirectory = Directory.Exists(_config.CnfSourceDir) ? _config.CnfSourceDir : @"C:\"
        };
        if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FolderName)) return;
        _config.CnfSourceDir = dlg.FolderName;
        _configService.Save(_config);
        UpdateCnfState();
    }

    private async void CnfPinHash_Click(object sender, RoutedEventArgs e)
    {
        if (!CnfInstalled || _cnfBusy || _cnfRunning) return;
        var shaderDir = Path.Combine(CnfFolderPath, "shader-replace");
        var gitCommit = await SecurityService.TryReadGitCommitAsync(_config.CnfSourceDir);
        var sha = SecurityService.RegisterCompiledBinary(
            "cnf-larp",
            CnfExePath,
            _config.CnfSourceDir,
            Directory.Exists(shaderDir) ? shaderDir : null,
            gitCommit,
            breachCount: 0);
        _cnfNote = $"SHA-256 registrado: {sha[..16]}...";
        CnfLog($"[SHA-256] Registrado cnf-larp ({CnfExePath}) | Shaders + Commit ({gitCommit ?? "local"}): {sha}");
        UpdateCnfState();
    }

    private void CnfOpenOutputFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(CnfFolderPath);
        OpenFolder(CnfFolderPath);
    }

    private void CnfOpenSourceFolder_Click(object sender, RoutedEventArgs e)
    {
        CnfGearMenu.IsOpen = false;
        if (!string.IsNullOrWhiteSpace(_config.CnfSourceDir) && Directory.Exists(_config.CnfSourceDir))
            OpenFolder(_config.CnfSourceDir);
        else
            LocBox.Show(this, $"Pasta fonte não encontrada:\n{_config.CnfSourceDir}", "CNF — Hive Queen", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private async void CnfBuildLocal_Click(object sender, RoutedEventArgs e) => await BuildLocalCnfAsync();

    private void CnfPlayS_Click(object sender, RoutedEventArgs e) => _ = CnfLaunchDirectAsync("series-s");

    private void CnfPlayX_Click(object sender, RoutedEventArgs e) => _ = CnfLaunchDirectAsync("series-x");

    private (string GameFolder, string GameExe) ResolveCnfGameTarget()
    {
        var gameFolder = _config.GameFolder;
        if (string.IsNullOrWhiteSpace(gameFolder) || !Directory.Exists(gameFolder))
        {
            var gameDirFile = Path.Combine(CnfFolderPath, "game-dir.txt");
            if (File.Exists(gameDirFile))
                gameFolder = File.ReadAllText(gameDirFile).Trim().Trim('"').TrimEnd('\\', '/');
        }

        var gameExe = _config.GameExe;
        if ((string.IsNullOrWhiteSpace(gameExe) || !File.Exists(gameExe)) && !string.IsNullOrWhiteSpace(gameFolder))
            gameExe = Path.Combine(gameFolder, "game_scarlett_master.exe");

        return (gameFolder ?? "", gameExe ?? "");
    }

    private async Task CnfLaunchDirectAsync(string consoleMode)
    {
        if (!CnfInstalled || _cnfRunning || _cnfBusy) return;

        var (gameFolder, gameExe) = ResolveCnfGameTarget();
        if (string.IsNullOrWhiteSpace(gameFolder) || !Directory.Exists(gameFolder) ||
            string.IsNullOrWhiteSpace(gameExe) || !File.Exists(gameExe))
        {
            LocBox.Show(
                this,
                "Pasta do GTA (game_scarlett_master.exe) não encontrada.\nSelecione a pasta do jogo em Settings ou na engrenagem (⚙) desta aba.",
                "CNF — Hive Queen",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (!SecurityService.VerifyBinaryBeforeLaunch(this, "cnf-larp", CnfExePath, "local-cnf", CnfLog))
            return;
        if (!SecurityService.ScanThirdPartyBinariesAndWarn(this, gameFolder, CnfFolderPath, CnfLog))
            return;

        var dataDir = Path.Combine(CnfFolderPath, "data");
        var cacheDir = Path.Combine(CnfFolderPath, "cache");
        var logsDir = Path.Combine(CnfFolderPath, "logs");
        var shaderDir = Path.Combine(CnfFolderPath, "shader-replace");
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(cacheDir);
        Directory.CreateDirectory(logsDir);
        try { File.WriteAllText(Path.Combine(CnfFolderPath, "game-dir.txt"), gameFolder); } catch { /* best-effort */ }

        var env = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["LARP_GAME_DIR"] = gameFolder,
            ["LARP_DATA_DIR"] = dataDir,
            ["LARP_CACHE_DIR"] = cacheDir
        };
        if (Directory.Exists(shaderDir))
            env["LARP_SHADER_REPLACE"] = shaderDir;
        else
            CnfLog($"[AVISO] Pasta shader-replace não encontrada em {shaderDir}.");

        var args = $"run \"{gameExe}\" --console {consoleMode} --execute";

        var cts = new CancellationTokenSource();
        _cnfCts = cts;
        _cnfRunning = true;
        var autoStopped = false;
        _cnfNote = null;
        UpdateCnfState();

        CnfLog($"[FONTE]   {_config.CnfSourceDir}");
        CnfLog($"[BINÁRIO] {CnfExePath}");
        if (Directory.Exists(shaderDir)) CnfLog($"[SHADERS] {shaderDir}");
        CnfLog($"[JOGO]    {gameExe}");
        CnfLog($"> \"{CnfExePath}\" {args}");
        try
        {
            void Line(string line)
            {
                CnfLog(line);
                var plain = TerminalText.StripControlSequences(line).Trim();
                var exited = Regex.IsMatch(plain, @"^exit\s+-?\d+$", RegexOptions.IgnoreCase)
                             || plain.Contains("Press any key", StringComparison.OrdinalIgnoreCase);
                if (!autoStopped && exited)
                {
                    autoStopped = true;
                    cts.Cancel();
                }
            }
            var code = await ProcessRunner.RunInteractiveAsync(
                CnfExePath, args, CnfFolderPath, Line,
                send => { _cnfSend = send; }, cts.Token, environment: env);
            CnfLog(autoStopped
                ? $"larp.exe ({consoleMode}) encerrado: o jogo foi fechado."
                : $"larp.exe ({consoleMode}) finalizado com código {code}.");
        }
        catch (OperationCanceledException)
        {
            CnfLog(autoStopped
                ? $"larp.exe ({consoleMode}) encerrado: o jogo foi fechado."
                : $"larp.exe ({consoleMode}) interrompido.");
        }
        catch (Exception ex)
        {
            CnfLog("ERROR: " + ex.Message);
        }
        finally
        {
            _cnfSend = null;
            _cnfCts = null;
            cts.Dispose();
            _cnfRunning = false;
            UpdateCnfState();
            LoadCnfSettings();
        }
    }

    private void CnfStop_Click(object sender, RoutedEventArgs e) => _cnfCts?.Cancel();

    private static string? CnfSavesPath => FindSavesFolderIn(Path.Combine(CnfFolderPath, "data"));

    private static string CnfModsPath => Path.Combine(CnfFolderPath, "mods");

    private void RefreshCnfPaths()
    {
        if (CnfSavePathBox == null || CnfModsPathBox == null) return;
        var saves = CnfSavesPath;
        CnfSavePathBox.Text = saves ?? Localizer.T("Not found yet. Start CNF once so its data\\TITLE_ID\\saves folder is created, then press Refresh.");
        CnfSavePathBox.FlowDirection = saves == null && Localizer.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        CnfSaveOpenButton.IsEnabled = saves != null;
        CnfModsPathBox.Text = CnfModsPath;
        try
        {
            Directory.CreateDirectory(CnfModsPath);
            CnfModsOpenButton.IsEnabled = true;
        }
        catch (Exception ex)
        {
            CnfModsOpenButton.IsEnabled = false;
            CnfLog("The CNF folders could not be created: " + ex.Message);
        }
    }

    private void CnfSaveOpen_Click(object sender, RoutedEventArgs e)
    {
        if (CnfSavesPath is string saves) OpenFolder(saves);
    }

    private void CnfSaveRefresh_Click(object sender, RoutedEventArgs e) => RefreshCnfPaths();

    private void CnfModsOpen_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(CnfModsPath);
        OpenFolder(CnfModsPath);
    }

    private void CnfInputBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        e.Handled = true;
        SendCnfInput();
    }

    private void CnfSend_Click(object sender, RoutedEventArgs e) => SendCnfInput();

    private void SendCnfInput()
    {
        var text = CnfInputBox.Text;
        CnfInputBox.Clear();
        CnfLog($"> {text}");
        if (_cnfSend != null) _cnfSend(text);
        else CnfLog("(No script is running, so nothing received this.)");
    }
}
