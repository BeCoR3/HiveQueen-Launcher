// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Services;
using Microsoft.Win32;

namespace AmericasLauncher;

/// <summary>
/// Offline-hardened Auto Save: remote GitHub zip downloads are removed.
/// Reads save .zip files from local directories (e.g. .\saves or %LOCALAPPDATA%\HiveQueen\saves)
/// or via local "Import Save (.zip)...", keeping saves.old backup and Re-Save 100% functional.
/// </summary>
public partial class MainWindow
{
    private const string AutoSaveDarner = "Darner";
    private const string AutoSaveVictory = "VIctory";
    private const string AutoSaveCnf = "CNF";
    private const string AutoSaveBackupName = "saves.old";

    public sealed record AutoSaveItem(string Name, string LocalZipPath, string InstalledOn);

    private bool _autoSaveBusy;
    private List<(string Name, string LocalZipPath)> _autoSaveSaves = new();

    private static string? AutoSaveSavesFolder(string label)
    {
        if (label == AutoSaveDarner) return FindSavesFolder();
        if (label == AutoSaveCnf) return CnfSavesPath;
        return FindSavesFolderIn(Path.Combine(VictoryBasedHome(), "data"));
    }

    private static string AutoSaveBackupPath(string saves) =>
        Path.Combine(Path.GetDirectoryName(saves)!, AutoSaveBackupName);

    private static bool AutoSaveHasBackup()
    {
        foreach (var label in new[] { AutoSaveDarner, AutoSaveVictory, AutoSaveCnf })
        {
            var saves = AutoSaveSavesFolder(label);
            if (saves != null && Directory.Exists(AutoSaveBackupPath(saves))) return true;
        }
        return false;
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
            var runners = new List<string>();
            if (installed.TryGetValue(AutoSaveDarner, out var d) && d == save.Name) runners.Add(AutoSaveDarner);
            if (installed.TryGetValue(AutoSaveVictory, out var v) && v == save.Name) runners.Add(AutoSaveVictory);
            if (installed.TryGetValue(AutoSaveCnf, out var c) && c == save.Name) runners.Add(AutoSaveCnf);
            return new AutoSaveItem(save.Name, save.LocalZipPath, runners.Count == 0 ? "" : "   Installed: " + string.Join(", ", runners));
        }).ToList();
    }

    private async void AutoSaveImportLocal_Click(object sender, RoutedEventArgs e)
    {
        if (_autoSaveBusy) return;
        var dlg = new OpenFileDialog
        {
            Title = "Selecionar arquivo .zip de save local",
            Filter = "Save Archive (*.zip)|*.zip"
        };
        if (dlg.ShowDialog(this) != true) return;
        await InstallLocalSaveZipAsync(Path.GetFileNameWithoutExtension(dlg.FileName), dlg.FileName);
    }

    private async void AutoSaveInstall_Click(object sender, RoutedEventArgs e)
    {
        if (_autoSaveBusy) return;
        if (AutoSaveListBox.SelectedItem is not AutoSaveItem save)
        {
            LocBox.Show("Escolha um save na lista ou clique em 'Importar .zip Local...'.", "Auto Save", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        await InstallLocalSaveZipAsync(save.Name, save.LocalZipPath);
    }

    private async Task InstallLocalSaveZipAsync(string saveName, string zipPath)
    {
        if (!File.Exists(zipPath))
        {
            LocBox.Show("Arquivo de save não encontrado: " + zipPath, "Auto Save", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var made = new List<string>();
        try
        {
            foreach (var label in new[] { AutoSaveDarner, AutoSaveVictory, AutoSaveCnf })
            {
                var saves = AutoSaveSavesFolder(label);
                if (saves == null) continue;
                var backup = AutoSaveBackupPath(saves);
                if (Directory.Exists(backup)) continue;
                await Task.Run(() => CopyAutoSaveBackup(saves, backup));
                made.Add(label);
            }
        }
        catch (Exception ex)
        {
            LocBox.Show("Could not make the saves.old backup: " + ex.Message, "Auto Save", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        if (made.Count > 0)
        {
            LocBox.Show(
                "Your current save was kept in a backup folder called saves.old, next to the saves folder, for: " +
                string.Join(", ", made) + ".\n\n" +
                "This backup stays the same from now on, however often you install. To bring your current save back, press Re-Save.",
                "Auto Save", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        var darnerBox = new CheckBox { Content = "Darner", IsChecked = true, Margin = new Thickness(0, 0, 0, 8), FontSize = 13, Foreground = System.Windows.Media.Brushes.White };
        var victoryBox = new CheckBox { Content = "VIctory Based Runners", IsChecked = false, Margin = new Thickness(0, 0, 0, 8), FontSize = 13, Foreground = System.Windows.Media.Brushes.White };
        var ok = new Button { Content = "Install", Style = (Style)FindResource("PatriotBlueButton"), Padding = new Thickness(18, 8, 18, 8), IsDefault = true };
        var cancel = new Button { Content = "Cancel", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 8, 18, 8), IsCancel = true };
        var cnfBox = new CheckBox { Content = "CNF", IsChecked = false, Margin = new Thickness(0, 0, 0, 8), FontSize = 13, Foreground = System.Windows.Media.Brushes.White };
        var win = NewDialog("Install local save", 460, 300);
        var picked = false;
        ok.Click += (_, _) =>
        {
            if (darnerBox.IsChecked != true && victoryBox.IsChecked != true && cnfBox.IsChecked != true)
            {
                LocBox.Show(win, "Choose at least one runner.", "Auto Save", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            picked = true;
            win.Close();
        };
        win.Content = DialogLayout(new UIElement[]
        {
            Txt("Install \"" + saveName + "\" into:", 14, "#F8FAFC"),
            darnerBox,
            victoryBox,
            cnfBox
        }, ok, cancel);
        win.ShowDialog();
        if (!picked) return;

        var targets = new List<string>();
        if (darnerBox.IsChecked == true) targets.Add(AutoSaveDarner);
        if (victoryBox.IsChecked == true) targets.Add(AutoSaveVictory);
        if (cnfBox.IsChecked == true) targets.Add(AutoSaveCnf);
        var missing = targets.Where(t => AutoSaveSavesFolder(t) == null).ToList();
        if (missing.Count > 0)
        {
            LocBox.Show("Start " + string.Join(" and ", missing) + " once first, so its saves folder (data\\<TITLE_ID>\\saves) is created. Nothing was installed there.",
                "Auto Save", MessageBoxButton.OK, MessageBoxImage.Information);
            targets = targets.Except(missing).ToList();
            if (targets.Count == 0) return;
        }

        _autoSaveBusy = true;
        UpdateAutoSaveButtons();
        var done = new List<string>();
        try
        {
            AutoSaveInfoText.Text = "Installing " + saveName + "...";
            foreach (var label in targets)
            {
                var saves = AutoSaveSavesFolder(label)!;
                await Task.Run(() => ReplaceSavesFolder(zipPath, saves));
                _config.AutoSaveInstalled[label] = saveName;
                done.Add(label);
            }
            AutoSaveInfoText.Text = "Installed " + saveName + " into " + string.Join(", ", done) + ".";
        }
        catch (Exception ex)
        {
            LocBox.Show("Install failed: " + ex.Message, "Auto Save", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            if (done.Count > 0) _configService.Save(_config);
            _autoSaveBusy = false;
            UpdateAutoSaveButtons();
            RebuildAutoSaveList();
        }
    }

    private List<string>? PickReSaveTargets(List<string> labels)
    {
        List<string>? result = null;
        var win = NewDialog("Re-Save", 420, 340);
        var stack = new StackPanel();
        void Add(string text, List<string> chosen)
        {
            var button = new Button
            {
                Content = text,
                Style = (Style)FindResource("SecondaryButton"),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 0, 0, 6)
            };
            button.Click += (_, _) => { result = chosen; win.Close(); };
            stack.Children.Add(button);
        }
        foreach (var label in labels) Add(label, new List<string> { label });
        if (labels.Count > 1) Add("All (" + string.Join(", ", labels) + ")", new List<string>(labels));
        var close = new Button { Content = "Cancel", Style = (Style)FindResource("SecondaryButton"), Padding = new Thickness(18, 8, 18, 8), IsCancel = true };
        win.Content = DialogLayout(new UIElement[] { Txt("Which runner's saves do you want to bring back?", 14, "#F8FAFC"), stack }, close);
        win.ShowDialog();
        return result;
    }

    private async void AutoSaveReSave_Click(object sender, RoutedEventArgs e)
    {
        if (_autoSaveBusy) return;
        if (!AutoSaveHasBackup()) { UpdateAutoSaveButtons(); return; }
        var backups = new List<(string Label, string Saves, string Backup)>();
        foreach (var label in new[] { AutoSaveDarner, AutoSaveVictory, AutoSaveCnf })
        {
            var saves = AutoSaveSavesFolder(label);
            if (saves == null) continue;
            var backup = AutoSaveBackupPath(saves);
            if (Directory.Exists(backup)) backups.Add((label, saves, backup));
        }
        if (backups.Count == 0)
        {
            LocBox.Show("There is no saves.old backup to bring back yet.", "Re-Save", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (backups.Count > 1)
        {
            var picked = PickReSaveTargets(backups.Select(b => b.Label).ToList());
            if (picked == null) return;
            backups = backups.Where(b => picked.Contains(b.Label)).ToList();
        }
        var names = string.Join(", ", backups.Select(b => b.Label));
        if (LocBox.Show("Re-Save brings back the saves from before Install for: " + names + ". The current saves folder is deleted. Continue?",
                "Re-Save", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        _autoSaveBusy = true;
        UpdateAutoSaveButtons();
        try
        {
            await Task.Run(() =>
            {
                foreach (var b in backups)
                {
                    if (Directory.Exists(b.Saves)) Directory.Delete(b.Saves, true);
                    Directory.Move(b.Backup, b.Saves);
                }
            });
            foreach (var b in backups) _config.AutoSaveInstalled.Remove(b.Label);
            _configService.Save(_config);
            AutoSaveInfoText.Text = "Re-Saved: " + names + ".";
        }
        catch (Exception ex)
        {
            LocBox.Show("Re-Save failed: " + ex.Message, "Re-Save", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _autoSaveBusy = false;
            UpdateAutoSaveButtons();
            RebuildAutoSaveList();
        }
    }

    private static void CopyAutoSaveBackup(string saves, string backup)
    {
        var temp = backup + ".tmp";
        if (Directory.Exists(temp)) Directory.Delete(temp, true);
        Directory.CreateDirectory(temp);
        foreach (var dir in Directory.EnumerateDirectories(saves, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(temp, Path.GetRelativePath(saves, dir)));
        foreach (var file in Directory.EnumerateFiles(saves, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(temp, Path.GetRelativePath(saves, file)), true);
        Directory.Move(temp, backup);
    }

    private static void ReplaceSavesFolder(string zipPath, string saves)
    {
        var staging = saves + ".new";
        if (Directory.Exists(staging)) Directory.Delete(staging, true);
        Directory.CreateDirectory(staging);
        try
        {
            var root = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
            using var zip = ZipFile.OpenRead(zipPath);
            foreach (var entry in zip.Entries)
            {
                var name = entry.FullName.Replace('\\', '/');
                if (!name.StartsWith("saves/", StringComparison.OrdinalIgnoreCase)) continue;
                var relative = name["saves/".Length..];
                if (relative.Length == 0) continue;
                var target = Path.GetFullPath(Path.Combine(staging, relative.Replace('/', Path.DirectorySeparatorChar)));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Unsafe path in the save: " + entry.FullName);
                if (name.EndsWith('/'))
                {
                    Directory.CreateDirectory(target);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, overwrite: true);
            }
        }
        catch
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            throw;
        }
        if (Directory.Exists(saves)) Directory.Delete(saves, true);
        Directory.Move(staging, saves);
    }
}
