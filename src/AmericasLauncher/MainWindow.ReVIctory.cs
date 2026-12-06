// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Windows;
using AmericasLauncher.Services;
using Microsoft.Win32;

namespace AmericasLauncher;

/// <summary>
/// Offline-hardened ReVIctory support: remote GitHub prebuilt downloads are disabled.
/// Keeps local victory.exe selection, SHA-256 registration/guard, launch, stop, and delete.
/// </summary>
public partial class MainWindow
{
    private const string ReVIctoryExeName = "victory.exe";

    private bool _reviRunning;
    private CancellationTokenSource? _reviCts;
    private string? _reviNote;
    private Action<string>? _reviSend;
    private readonly ConcurrentQueue<string> _reviLogQueue = new();

    private void ReVIctoryLog(string msg) => _reviLogQueue.Enqueue(msg);

    private string ReVIctoryExe => string.IsNullOrWhiteSpace(_config.ReVIctoryFolder) ? "" : Path.Combine(_config.ReVIctoryFolder, ReVIctoryExeName);

    private bool ReVIctoryInstalled => ReVIctoryExe != "" && File.Exists(ReVIctoryExe);

    private void UpdateReVIctoryState()
    {
        if (ReVIctoryStatusText == null) return;
        var installed = ReVIctoryInstalled;
        if (_reviNote != null) ReVIctoryStatusText.Text = _reviNote;
        else if (_reviRunning) ReVIctoryStatusText.Text = "Running...";
        else ReVIctoryStatusText.Text = installed
            ? $"Instalado localmente: {ReVIctoryExe} (OFFLINE BLINDADO)"
            : "Nenhum victory.exe local configurado. Use 'Selecionar victory.exe local...'.";

        if (ReVIctorySelectButton != null) ReVIctorySelectButton.IsEnabled = !_reviRunning;
        ReVIctoryPlayButton.IsEnabled = !_reviRunning && installed;
        ReVIctoryStopButton.IsEnabled = _reviRunning;
    }

    private async void ReVIctoryPlay_Click(object sender, RoutedEventArgs e)
    {
        if (!ReVIctoryInstalled || _reviRunning) return;
        var exe = ReVIctoryExe;
        if (!SecurityService.VerifyBinaryBeforeLaunch(this, "revictory", exe, "local-manual", ReVIctoryLog))
            return;
        if (!SecurityService.ScanThirdPartyBinariesAndWarn(this, _config.GameFolder, Path.GetDirectoryName(exe), ReVIctoryLog))
            return;

        var cts = new CancellationTokenSource();
        _reviCts = cts;
        _reviRunning = true;
        _reviNote = null;
        UpdateReVIctoryState();
        try
        {
            const string args = "";
            ReVIctoryLog($"> {exe}");
            var code = await ProcessRunner.RunInteractiveAsync(
                exe, args, Path.GetDirectoryName(exe), ReVIctoryLog,
                send => { _reviSend = send; },
                cts.Token);
            _reviNote = $"victory.exe exited with code {code}.";
            ReVIctoryLog(_reviNote);
        }
        catch (OperationCanceledException)
        {
            _reviNote = "Stopped.";
            ReVIctoryLog(_reviNote);
        }
        catch (Exception ex)
        {
            _reviNote = "ERROR: " + ex.Message;
            ReVIctoryLog(_reviNote);
        }
        finally
        {
            _reviSend = null;
            _reviCts = null;
            cts.Dispose();
            _reviRunning = false;
            UpdateReVIctoryState();
        }
    }

    private void ReVIctoryStop_Click(object sender, RoutedEventArgs e) => _reviCts?.Cancel();

    private static string ReVIctoryLocalFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "revictory");

    private void ReVIctoryGear_Click(object sender, RoutedEventArgs e) => ReVIctoryGearMenu.IsOpen = true;

    /// <summary>Select local victory.exe and register its SHA-256 in the Hive Queen manifest (no network calls).</summary>
    private void ReVIctoryCheckManual_Click(object sender, RoutedEventArgs e)
    {
        ReVIctoryGearMenu.IsOpen = false;
        if (_reviRunning) { LocBox.Show("Wait until victory.exe has finished.", "ReVIctory", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var dlg = new OpenFileDialog
        {
            Title = "Selecionar victory.exe local e registrar SHA-256",
            Filter = "victory.exe|victory.exe",
            InitialDirectory = Directory.Exists(_config.ReVIctoryFolder) ? _config.ReVIctoryFolder
                : Directory.Exists(_config.GameFolder) ? _config.GameFolder : ""
        };
        if (dlg.ShowDialog(this) != true) return;
        var path = dlg.FileName;
        if (!string.Equals(Path.GetFileName(path), ReVIctoryExeName, StringComparison.OrdinalIgnoreCase))
        {
            LocBox.Show("The file must be victory.exe.", "ReVIctory", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var hash = SecurityService.RegisterBinary("revictory", path, "local-manual");
        _config.ReVIctoryFolder = Path.GetDirectoryName(path)!;
        _config.ReVIctoryTag = "local";
        _configService.Save(_config);
        _reviNote = $"victory.exe registrado (SHA-256: {hash[..16]}...).";
        ReVIctoryLog($"[SHA-256] {path} -> {hash}");
        UpdateReVIctoryState();
    }

    private void ReVIctoryDeleteExe_Click(object sender, RoutedEventArgs e)
    {
        ReVIctoryGearMenu.IsOpen = false;
        if (_reviRunning) { LocBox.Show("Stop the game before deleting victory.exe.", "ReVIctory", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var exe = ReVIctoryExe;
        if (exe == "" || !File.Exists(exe)) { LocBox.Show("There is no victory.exe to delete yet.", "ReVIctory", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        try
        {
            File.Delete(exe);
            if (File.Exists(exe + ".part")) File.Delete(exe + ".part");
            _config.ReVIctoryTag = "";
            _configService.Save(_config);
        }
        catch (Exception ex) { LocBox.Show("Could not delete victory.exe: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
        UpdateReVIctoryState();
    }

    private void ReVIctoryDeleteAll_Click(object sender, RoutedEventArgs e)
    {
        ReVIctoryGearMenu.IsOpen = false;
        if (_reviRunning) { LocBox.Show("Stop the game before deleting ReVIctory.", "ReVIctory", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var local = ReVIctoryLocalFolder;
        var exe = ReVIctoryExe;
        if (exe == "" && !Directory.Exists(local)) { LocBox.Show("There is nothing to delete yet.", "ReVIctory", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        if (LocBox.Show("This deletes victory.exe and the whole folder " + local + ", including its settings, cache and saves. Continue?",
                "ReVIctory", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try
        {
            if (exe != "" && File.Exists(exe)) File.Delete(exe);
            if (exe != "" && File.Exists(exe + ".part")) File.Delete(exe + ".part");
            RunnerService.DeleteDirectorySafe(local);
            _config.ReVIctoryTag = "";
            _config.ReVIctoryFolder = "";
            _configService.Save(_config);
        }
        catch (Exception ex) { LocBox.Show("Could not delete everything about ReVIctory: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
        UpdateReVIctoryState();
    }

    private void ReVIctoryInputBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        e.Handled = true;
        SendReVIctoryInput();
    }

    private void ReVIctorySend_Click(object sender, RoutedEventArgs e) => SendReVIctoryInput();

    private void SendReVIctoryInput()
    {
        var text = ReVIctoryInputBox.Text;
        ReVIctoryInputBox.Clear();
        ReVIctoryLog($"> {text}");
        if (_reviSend != null) _reviSend(text);
        else ReVIctoryLog("(victory.exe is not running, so nothing received this.)");
    }
}
