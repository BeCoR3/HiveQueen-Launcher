// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.IO.Compression;
using System.Windows;
using HiveQueen.Services;
using Microsoft.Win32;

namespace HiveQueen;

/// <summary>
/// Offline local save .zip importer with automatic saves.old backup and Re-Save restoration,
/// integrated with HiveQueen-Larp and the Shared Save Vault.
/// </summary>
public partial class MainWindow
{
    private const string AutoSaveLarp = "HiveQueen-Larp";
    private const string AutoSaveBackupName = "saves.old";

    public sealed record AutoSaveItem(string Name, string LocalZipPath, string InstalledOn);

    private bool _autoSaveBusy;
    private List<(string Name, string LocalZipPath)> _autoSaveSaves = new();

    private static string? AutoSaveTargetFolder() =>
        CnfSavesPath ?? SharedSaveService.DiscoverPortSaveDir(Paths.HiveQueenLarpSlug, Paths.HiveQueenLarpDir);

    private static string AutoSaveBackupPath(string saves) =>
        Path.Combine(Path.GetDirectoryName(saves)!, AutoSaveBackupName);

    private static bool AutoSaveHasBackup()
    {
        var saves = AutoSaveTargetFolder();
        return saves != null && Directory.Exists(AutoSaveBackupPath(saves));
    }

    private void UpdateAutoSaveButtons()
    {
        if (AutoSaveInstallButton == null) return;
        AutoSaveInstallButton.IsEnabled = !_autoSaveBusy;
        AutoSaveReSaveButton.IsEnabled = !_autoSaveBusy && AutoSaveHasBackup();
    }

    private Task RefreshAutoSaveListAsync()
    {
        if (AutoSaveListBox == null) return Task.CompletedTask;
        var dirs = new[]
        {
            Path.Combine(LauncherUpdateService.InstallDir, "saves"),
            Path.Combine(SecurityService.HiveQueenDataDir, "saves"),
            Path.Combine(Paths.ResolveOriginPath("HiveQueen-Launcher"), "saves")
        }.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);

        var list = new List<(string Name, string LocalZipPath)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in dirs)
        {
            foreach (var zip in Directory.EnumerateFiles(dir, "*.zip", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileNameWithoutExtension(zip);
                if (seen.Add(name)) list.Add((name, zip));
            }
        }
        _autoSaveSaves = list.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
        AutoSaveInfoText.Text = _autoSaveSaves.Count == 0
            ? "Modo offline: nenhum .zip local na pasta saves\\. Use 'Importar .zip Local...'."
            : $"{_autoSaveSaves.Count} save(s) locais disponíveis (100% offline).";
        RebuildAutoSaveList();
        return Task.CompletedTask;
    }

    private void RebuildAutoSaveList()
    {
        if (AutoSaveListBox == null) return;
        UpdateAutoSaveButtons();
        var installed = _config.AutoSaveInstalled;
        AutoSaveListBox.ItemsSource = _autoSaveSaves.Select(save =>
        {
            var tag = installed.TryGetValue(AutoSaveLarp, out var c) && c == save.Name
                ? "   Instalado: HiveQueen-Larp"
                : "";
            return new AutoSaveItem(save.Name, save.LocalZipPath, tag);
        }).ToList();
    }

    private async void AutoSaveImportLocal_Click(object sender, RoutedEventArgs e)
    {
        if (_autoSaveBusy) return;
        var dlg = new OpenFileDialog
        {
            Title = "Importar arquivo de save local (.zip)",
            Filter = "Arquivos ZIP (*.zip)|*.zip"
        };
        if (dlg.ShowDialog(this) != true || !File.Exists(dlg.FileName)) return;

        var destDir = Path.Combine(SecurityService.HiveQueenDataDir, "saves");
        Directory.CreateDirectory(destDir);
        var destZip = Path.Combine(destDir, Path.GetFileName(dlg.FileName));
        if (!string.Equals(Path.GetFullPath(dlg.FileName), Path.GetFullPath(destZip), StringComparison.OrdinalIgnoreCase))
            File.Copy(dlg.FileName, destZip, overwrite: true);

        await RefreshAutoSaveListAsync();
        AutoSaveInfoText.Text = $"Importado localmente: {Path.GetFileName(destZip)}";
    }

    private async void AutoSaveInstall_Click(object sender, RoutedEventArgs e)
    {
        if (_autoSaveBusy) return;
        if (AutoSaveListBox.SelectedItem is not AutoSaveItem save)
        {
            LocBox.Show("Selecione um save .zip da lista primeiro.", "Saves", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var savesDir = AutoSaveTargetFolder();
        if (savesDir == null)
        {
            LocBox.Show("Inicie o HiveQueen-Larp uma vez para criar a pasta de saves antes de importar um .zip.", "Saves", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _autoSaveBusy = true;
        UpdateAutoSaveButtons();
        AutoSaveInfoText.Text = $"Instalando {save.Name}...";
        try
        {
            await Task.Run(() => InstallZipIntoSaves(save.LocalZipPath, savesDir));
            _config.AutoSaveInstalled[AutoSaveLarp] = save.Name;
            _configService.Save(_config);
            AutoSaveInfoText.Text = $"{save.Name} instalado em HiveQueen-Larp (backup em saves.old).";
            RefreshSharedSaveView();
        }
        catch (Exception ex)
        {
            AutoSaveInfoText.Text = "Erro ao instalar save: " + ex.Message;
        }
        finally
        {
            _autoSaveBusy = false;
            RebuildAutoSaveList();
        }
    }

    private static void InstallZipIntoSaves(string zipPath, string savesDir)
    {
        var backup = AutoSaveBackupPath(savesDir);
        if (!Directory.Exists(backup) && Directory.Exists(savesDir))
        {
            Directory.CreateDirectory(backup);
            foreach (var f in Directory.EnumerateFiles(savesDir, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(savesDir, f);
                var dst = Path.Combine(backup, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(f, dst, overwrite: true);
            }
        }

        Directory.CreateDirectory(savesDir);
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;
            var fullDest = Path.GetFullPath(Path.Combine(savesDir, entry.FullName));
            var fullRoot = Path.GetFullPath(savesDir) + Path.DirectorySeparatorChar;
            if (!fullDest.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(fullDest)!);
            entry.ExtractToFile(fullDest, overwrite: true);
        }
    }

    private async void AutoSaveReSave_Click(object sender, RoutedEventArgs e)
    {
        if (_autoSaveBusy) return;
        var savesDir = AutoSaveTargetFolder();
        if (savesDir == null || !Directory.Exists(AutoSaveBackupPath(savesDir)))
        {
            LocBox.Show("Nenhum backup saves.old encontrado.", "Re-Save", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (LocBox.Show("Restaurar o backup anterior (saves.old)?", "Re-Save", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _autoSaveBusy = true;
        UpdateAutoSaveButtons();
        try
        {
            var backup = AutoSaveBackupPath(savesDir);
            await Task.Run(() =>
            {
                if (Directory.Exists(savesDir)) Directory.Delete(savesDir, recursive: true);
                Directory.Move(backup, savesDir);
            });
            _config.AutoSaveInstalled.Remove(AutoSaveLarp);
            _configService.Save(_config);
            AutoSaveInfoText.Text = "Backup saves.old restaurado.";
            RefreshSharedSaveView();
        }
        catch (Exception ex)
        {
            AutoSaveInfoText.Text = "Falha ao restaurar: " + ex.Message;
        }
        finally
        {
            _autoSaveBusy = false;
            RebuildAutoSaveList();
        }
    }
}
