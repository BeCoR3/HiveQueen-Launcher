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
        else if (_cnfRunning) CnfStatusText.Text = "Running...";
        else if (!installed) CnfStatusText.Text = $"larp.exe não encontrado em {CnfFolderPath}. Compile localmente a partir de {_config.CnfSourceDir}.";
        else CnfStatusText.Text = $"Local ativo: {CnfExePath} (SHA-256: {sha}) · Fonte: {_config.CnfSourceDir}";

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

    private void CnfPinHash_Click(object sender, RoutedEventArgs e)
    {
        if (!CnfInstalled) return;
        var sha = SecurityService.RegisterBinary("cnf-larp", CnfExePath, "local-manual");
        _cnfNote = $"SHA-256 registrado: {sha[..16]}...";
        CnfLog($"[SHA-256] Registrado cnf-larp ({CnfExePath}): {sha}");
        UpdateCnfState();
    }

    private async void CnfBuildLocal_Click(object sender, RoutedEventArgs e) => await BuildLocalCnfAsync();

    private void CnfPlayS_Click(object sender, RoutedEventArgs e) => _ = CnfRunAsync("series-s.cmd");

    private void CnfPlayX_Click(object sender, RoutedEventArgs e) => _ = CnfRunAsync("series-x.cmd");

    private async Task CnfRunAsync(string script)
    {
        if (!CnfInstalled || _cnfRunning || _cnfBusy) return;
        var path = Path.Combine(CnfFolderPath, script);
        if (!File.Exists(path))
        {
            LocBox.Show($"{script} is not in {CnfFolderPath}.", "CNF", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!SecurityService.VerifyBinaryBeforeLaunch(this, "cnf-larp", CnfExePath, "local-cnf", CnfLog))
            return;
        if (!SecurityService.ScanThirdPartyBinariesAndWarn(this, _config.GameFolder, CnfFolderPath, CnfLog))
            return;

        var cts = new CancellationTokenSource();
        _cnfCts = cts;
        _cnfRunning = true;
        var autoStopped = false;
        _cnfNote = null;
        UpdateCnfState();
        CnfLog($"> {script}");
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
            var code = await ProcessRunner.RunInteractiveAsync("cmd.exe", $"/c {script}", CnfFolderPath, Line,
                send => { _cnfSend = send; }, cts.Token);
            CnfLog(autoStopped ? $"{script} closed: the game has exited, so the window was stopped." : $"{script} finished with code {code}.");
        }
        catch (OperationCanceledException)
        {
            CnfLog(autoStopped ? $"{script} closed: the game has exited, so the window was stopped." : $"{script} stopped.");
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
