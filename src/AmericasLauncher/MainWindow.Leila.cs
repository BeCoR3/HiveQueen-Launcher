// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using System.Windows;
using AmericasLauncher.Models;
using AmericasLauncher.Services;
using Microsoft.Win32;

namespace AmericasLauncher;

/// <summary>
/// Offline-hardened Leila support: remote GitHub binary downloads are disabled.
/// Local leila.exe (if selected by the user) can still be verified via SHA-256 and launched.
/// </summary>
public partial class MainWindow
{
    private const string LeilaId = "leila";
    private const string LeilaExeName = "leila.exe";

    private static bool IsLeila(RunnerProfile p) => string.Equals(p.Id, LeilaId, StringComparison.OrdinalIgnoreCase);

    private string LeilaExe => string.IsNullOrWhiteSpace(_config.LeilaFolder) ? "" : Path.Combine(_config.LeilaFolder, LeilaExeName);
    private bool LeilaInstalled => LeilaExe != "" && File.Exists(LeilaExe);

    /// <summary>Installed: Leila by its leila.exe in the chosen folder; every other runner by its own check.</summary>
    private bool RunnerInstalled(RunnerProfile p) => IsLeila(p) ? LeilaInstalled : _runners.IsInstalled(p);

    private void UpdateLeilaButtons()
    {
        if (LeilaInstallLastButton == null) return;
        var leila = Selected is { } p && IsLeila(p);
        InstallButton.Visibility = leila ? Visibility.Collapsed : Visibility.Visible;
        LeilaInstallLastButton.Visibility = leila ? Visibility.Visible : Visibility.Collapsed;
        LeilaInstallOldButton.Visibility = Visibility.Collapsed;
        LeilaInstallLastButton.Content = "Selecionar leila.exe local...";
        LeilaInstallLastButton.ToolTip = "Modo offline blindado: selecione um leila.exe local já auditado.";
        LeilaInstallLastButton.IsEnabled = _launchCts == null;
    }

    private void LeilaInstallLast_Click(object sender, RoutedEventArgs e)
    {
        if (_launchCts != null) return;
        var dlg = new OpenFileDialog
        {
            Title = "Selecionar leila.exe local",
            Filter = "leila.exe|leila.exe|Executables (*.exe)|*.exe",
            InitialDirectory = Directory.Exists(_config.LeilaFolder) ? _config.LeilaFolder : ""
        };
        if (dlg.ShowDialog(this) != true) return;
        _config.LeilaFolder = Path.GetDirectoryName(dlg.FileName) ?? "";
        var sha = SecurityService.RegisterBinary("leila", dlg.FileName, "local-manual");
        _config.LeilaTag = "local";
        _configService.Save(_config);
        Log($"[OK] Leila local registrado ({dlg.FileName}, SHA-256: {sha}).");
        UpdateLeilaButtons();
        _ = RefreshVersionAsync();
    }

    private void LeilaInstallOld_Click(object sender, RoutedEventArgs e) { }

    /// <summary>Launch for Leila: verifies SHA-256 first, then starts leila.exe locally.</summary>
    private void LaunchLeila(RunnerProfile profile)
    {
        if (!SecurityService.VerifyBinaryBeforeLaunch(this, "leila", LeilaExe, "local-manual", Log))
            return;
        if (!SecurityService.ScanThirdPartyBinariesAndWarn(this, _config.GameFolder, _config.LeilaFolder, Log))
            return;

        var cts = new CancellationTokenSource();
        _launchCts = cts;
        _launchProfile = profile;
        SetLaunchUi(true);
        try
        {
            var process = Process.Start(new ProcessStartInfo(LeilaExe)
            {
                WorkingDirectory = _config.LeilaFolder,
                UseShellExecute = false
            }) ?? throw new InvalidOperationException("leila.exe did not start");
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) =>
            {
                try { Dispatcher.Invoke(() => EndLaunch(cts)); }
                catch { /* window closing */ }
            };
            _runningProcess = process;
            Log("Started leila.exe.");
        }
        catch (Exception ex)
        {
            Log("ERROR: " + ex.Message);
            EndLaunch(cts);
        }
    }
}
