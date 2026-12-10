// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using HiveQueen.Services;

namespace HiveQueen;

/// <summary>
/// Shared Save Vault (SaveView) and Mods folder helpers.
/// Integrates SharedSaveService (%LOCALAPPDATA%\HiveQueen\SharedSaves) with 1-click sync across all ports.
/// </summary>
public partial class MainWindow
{
    private bool _sharedSaveUiUpdating;

    private static string? FindSavesFolderIn(string data)
    {
        try
        {
            if (!Directory.Exists(data)) return null;
            return Directory.EnumerateDirectories(data)
                .Select(d => Path.Combine(d, "saves"))
                .Where(Directory.Exists)
                .OrderByDescending(Directory.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch { return null; }
    }

    private static void OpenFolder(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true }); }
        catch (Exception ex) { LocBox.Show("Could not open the folder: " + ex.Message, "Open folder", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void RefreshSharedSaveView()
    {
        if (SharedVaultPathBox == null) return;
        SharedSaveService.EnsureVaultExists();
        var stats = SharedSaveService.GetVaultStats();
        SharedVaultPathBox.Text = stats.VaultPath;

        var sizeText = RunnerService.FormatBytes(stats.TotalBytes);
        var updated = stats.LastWriteUtc.HasValue
            ? stats.LastWriteUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
            : Localizer.T("Empty");
        SharedVaultStatsText.Text = $"{stats.FileCount} arquivo(s) · {sizeText} · Última atualização: {updated}";

        _sharedSaveUiUpdating = true;
        try
        {
            if (AutoSyncOnLaunchCheck != null)
                AutoSyncOnLaunchCheck.IsChecked = _config.AutoSyncSavesOnLaunch;
            if (SharedSaveModeBox != null)
            {
                var mode = (_config.SharedSaveMode ?? "auto-sync").Trim().ToLowerInvariant();
                SharedSaveModeBox.SelectedIndex = mode == "junction" ? 1 : 0;
            }
        }
        finally
        {
            _sharedSaveUiUpdating = false;
        }

        if (PortSaveStatusList != null)
            PortSaveStatusList.ItemsSource = SharedSaveService.GetAllPortSaveStatuses(PortWatchService.GetPorts());
    }

    private void SharedSaveMode_Changed(object sender, RoutedEventArgs e)
    {
        if (_sharedSaveUiUpdating || !IsLoaded) return;
        _config.AutoSyncSavesOnLaunch = AutoSyncOnLaunchCheck?.IsChecked == true;
        if (SharedSaveModeBox?.SelectedItem is ComboBoxItem { Tag: string tag })
            _config.SharedSaveMode = tag;
        _configService.Save(_config);
        UpdateCnfState();
        UpdatePortWatchControlsState();
    }

    private async void SharedSaveSyncNow_Click(object sender, RoutedEventArgs e)
    {
        if (SharedSaveSyncNowButton != null) SharedSaveSyncNowButton.IsEnabled = false;
        if (SharedSaveResultText != null) SharedSaveResultText.Text = "Sincronizando saves de todos os ports com o Cofre...";
        try
        {
            var preferJunction = string.Equals(_config.SharedSaveMode, "junction", StringComparison.OrdinalIgnoreCase);
            var ports = PortWatchService.GetPorts();
            var results = await Task.Run(() => SharedSaveService.SyncAllPorts(ports, preferJunction, CnfLog));
            var toVault = results.Sum(r => r.CopiedToVault);
            var toPort = results.Sum(r => r.CopiedToPort);
            var backups = results.Sum(r => r.BackedUpFiles);
            var okCount = results.Count(r => r.Success);

            if (SharedSaveResultText != null)
                SharedSaveResultText.Text = $"Sincronização concluída ({okCount}/{results.Count} ports): {toVault} -> Cofre, {toPort} -> Ports, {backups} backup(s).";

            RefreshSharedSaveView();
            UpdateHomeSecurityStatus();
        }
        finally
        {
            if (SharedSaveSyncNowButton != null) SharedSaveSyncNowButton.IsEnabled = true;
        }
    }

    private async void PortSaveSyncOne_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PortSaveStatus st }) return;
        var preferJunction = SharedSaveService.GetEffectiveMode(st.PortSlug, _config) == SaveSyncMode.Junction;
        var res = await Task.Run(() => SharedSaveService.SyncPortSaves(st.PortSlug, st.PortSaveDir, Paths.GetPortInstallDir(st.PortSlug), preferJunction, CnfLog));
        if (SharedSaveResultText != null)
            SharedSaveResultText.Text = $"[{st.PortName}] {res.Message}";
        RefreshSharedSaveView();
    }

    private void PortSaveOpenOne_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PortSaveStatus { PortSaveDir: string dir } } && Directory.Exists(dir))
            OpenFolder(dir);
    }

    private void SharedSaveRefresh_Click(object sender, RoutedEventArgs e) => RefreshSharedSaveView();

    private void SharedVaultOpen_Click(object sender, RoutedEventArgs e)
    {
        SharedSaveService.EnsureVaultExists();
        OpenFolder(SharedSaveService.VaultDir);
    }

    private void SharedVaultOpenBackups_Click(object sender, RoutedEventArgs e)
    {
        SharedSaveService.EnsureVaultExists();
        OpenFolder(SharedSaveService.BackupsDir);
    }

    private void RefreshModsPage()
    {
        RefreshLocalModsScanner();
        RefreshCnfPaths();
    }
}
