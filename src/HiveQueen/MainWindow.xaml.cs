// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using HiveQueen.Controls;
using HiveQueen.Models;
using HiveQueen.Services;
using Microsoft.Win32;

namespace HiveQueen;

public partial class MainWindow : Window
{
    private readonly ConfigService _configService = new();
    private readonly AppConfig _config;
    private bool _languageInit;
    private DispatcherTimer? _logTimer;

    private static Brush MakeFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static readonly Brush PrimaryInkBrush = MakeFrozenBrush(0xF8, 0xFA, 0xFC);   // #F8FAFC
    private static readonly Brush SecondaryInkBrush = MakeFrozenBrush(0x94, 0xA3, 0xB8); // #94A3B8
    private static readonly Brush StatusOkBrush = MakeFrozenBrush(0x4A, 0xDE, 0x80);     // #4ADE80
    private static readonly Brush StatusWarnBrush = MakeFrozenBrush(0xFB, 0xBF, 0x24);   // #FBBF24
    private static readonly Brush StatusErrBrush = MakeFrozenBrush(0xFC, 0xA5, 0xA5);    // #FCA5A5

    public MainWindow()
    {
        InitializeComponent();

        Width = Math.Min(1540, SystemParameters.WorkArea.Width);
        Height = Math.Min(880, SystemParameters.WorkArea.Height);
        BuildCnfSettings();

        var version = LauncherUpdateService.CurrentVersionString;
        Title = "HIVE QUEEN LAUNCHER";
        TitleBarText.Text = Title;
        SidebarVersionText.Text = $"v{version} · OFFLINE BLINDADO";
        LauncherUpdateStatusText.Text = $"v{version} — ZERO AUTO-UPDATE (Modo Offline Blindado)";

        _config = _configService.Load();
        _config.AutoUpdate = false;
        _config.Language = Localizer.NormalizeLanguage(_config.Language);

        GameFolderBox.Text = _config.GameFolder;
        GameExeBox.Text = _config.GameExe;
        AutoUpdateToggle.IsChecked = false;
        AutoUpdateToggle.IsEnabled = false;
        AutoUpdateToggle.Content = "Auto Update: OFF (LOCKED)";

        // Strict EN + PT-BR language selector
        _languageInit = true;
        LanguageBox.SelectedIndex = _config.Language == Localizer.Portuguese ? 1 : 0;
        _languageInit = false;
        Localizer.SetLanguage(_config.Language);
        Localizer.Apply(this);

        InitPortWatchUi();
        UpdateMissingPathsBanner();
        EnsureLogTimer();
        UpdateHomeSecurityStatus();

        Loaded += (_, _) =>
        {
            UpdateHomeSecurityStatus();
            Localizer.ApplyAll();
            InitLivingBee();
        };

        StateChanged += (_, _) =>
        {
            var isMax = WindowState == WindowState.Maximized;
            RootGrid.Margin = isMax ? new Thickness(7) : new Thickness(0);
            MaxRestoreIcon.Data = Geometry.Parse(isMax ? "M0,2 H7 V9 H0 Z M2,2 V0 H9 V7 H7" : "M0,0 H9 V9 H0 Z");
        };
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void EnsureLogTimer()
    {
        if (_logTimer != null) return;
        _logTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
        _logTimer.Tick += (_, _) =>
        {
            FlushLog(_cnfLogQueue, CnfLogBox);
            FlushLog(_pwLogQueue, PortWatchLogBox);
        };
        _logTimer.Start();
        Closed += (_, _) => _logTimer!.Stop();
    }

    private static void FlushLog(ConcurrentQueue<string> queue, AnsiLogBox log)
    {
        if (queue.IsEmpty || log == null) return;
        var lines = new List<string>();
        while (lines.Count < 80 && queue.TryDequeue(out var line))
            lines.Add(line);
        log.AppendLines(lines);
    }

    private void UpdateMissingPathsBanner()
    {
        if (MissingPathsBanner == null) return;
        var missing = string.IsNullOrWhiteSpace(_config.GameFolder) || string.IsNullOrWhiteSpace(_config.GameExe);
        MissingPathsBanner.Visibility = missing ? Visibility.Visible : Visibility.Collapsed;
    }

    private void HideAllViews()
    {
        if (HomeView != null) HomeView.Visibility = Visibility.Collapsed;
        if (CnfView != null) CnfView.Visibility = Visibility.Collapsed;
        if (PortWatchDetailView != null) PortWatchDetailView.Visibility = Visibility.Collapsed;
        if (SaveView != null) SaveView.Visibility = Visibility.Collapsed;
        if (ModsView != null) ModsView.Visibility = Visibility.Collapsed;
        if (InspectorView != null) InspectorView.Visibility = Visibility.Collapsed;
        if (SettingsView != null) SettingsView.Visibility = Visibility.Collapsed;
    }

    private async void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (HomeView == null || CnfView == null || SaveView == null || ModsView == null || InspectorView == null || SettingsView == null)
            return;

        foreach (var item in _portWatchNavItems)
            item.IsSelected = false;

        HideAllViews();

        if (HomeNavButton.IsChecked == true)
        {
            HomeView.Visibility = Visibility.Visible;
            UpdateHomeSecurityStatus();
        }
        else if (CnfNavButton.IsChecked == true)
        {
            CnfView.Visibility = Visibility.Visible;
            UpdateCnfState();
            LoadCnfSettings();
        }
        else if (SaveNavButton.IsChecked == true)
        {
            SaveView.Visibility = Visibility.Visible;
            RefreshSharedSaveView();
            await RefreshAutoSaveListAsync();
        }
        else if (ModsNavButton.IsChecked == true)
        {
            ModsView.Visibility = Visibility.Visible;
            RefreshModsPage();
        }
        else if (InspectorNavButton.IsChecked == true)
        {
            InspectorView.Visibility = Visibility.Visible;
            InitInspectorIfNeeded();
        }
        else if (SettingsNavButton.IsChecked == true)
        {
            SettingsView.Visibility = Visibility.Visible;
            await RefreshStorageAsync();
        }

        if (Localizer.Translating) Localizer.ApplyAll();
    }

    private void UpdateHomeSecurityStatus()
    {
        if (HomeSecurityStatusText == null) return;
        var manifest = SecurityService.LoadManifest();
        var larpStatus = manifest.TryGetValue(Paths.HiveQueenLarpSlug, out var c)
            ? c.Sha256[..12] + "..."
            : manifest.TryGetValue("cnf-larp", out var oldC)
                ? oldC.Sha256[..12] + "..."
                : "inicializa no 1º build";
        var vault = SharedSaveService.GetVaultStats();

        HomeSecurityStatusText.Text =
            $"OFFLINE BLINDADO · ZERO AUTO-UPDATE · SHA-256 ATIVO\n" +
            $"Cofre de Saves: {vault.FileCount} arquivo(s) em {vault.VaultPath}";

        if (HomeCnfStatusText != null)
        {
            HomeCnfStatusText.Text = CnfInstalled
                ? $"Pronto: {CnfExePath}\nSHA-256: {larpStatus}"
                : $"larp.exe não compilado ainda em {CnfFolderPath}. Clique em 'Ajustes & Compilar'.";
        }
    }

    private void OpenInspector_Click(object sender, RoutedEventArgs e)
    {
        if (InspectorNavButton != null) InspectorNavButton.IsChecked = true;
    }

    private void OpenCnfNav_Click(object sender, RoutedEventArgs e)
    {
        if (CnfNavButton != null) CnfNavButton.IsChecked = true;
    }

    private void OpenSaveNav_Click(object sender, RoutedEventArgs e)
    {
        if (SaveNavButton != null) SaveNavButton.IsChecked = true;
    }

    private void OpenSettingsNav_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsNavButton != null) SettingsNavButton.IsChecked = true;
    }

    private void HomePlayCnfX_Click(object sender, RoutedEventArgs e)
    {
        if (CnfNavButton != null) CnfNavButton.IsChecked = true;
        if (!CnfInstalled)
        {
            LocBox.Show(this, "larp.exe não encontrado. Clique em 'Auditar & Compilar' primeiro.", "HiveQueen-Larp", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        CnfPlayX_Click(sender, e);
    }

    private void HomePlayCnfS_Click(object sender, RoutedEventArgs e)
    {
        if (CnfNavButton != null) CnfNavButton.IsChecked = true;
        if (!CnfInstalled)
        {
            LocBox.Show(this, "larp.exe não encontrado. Clique em 'Auditar & Compilar' primeiro.", "HiveQueen-Larp", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        CnfPlayS_Click(sender, e);
    }

    private void Language_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_languageInit || !IsLoaded || LanguageBox.SelectedItem is not ComboBoxItem { Tag: string language }) return;
        _config.Language = Localizer.NormalizeLanguage(language);
        _configService.Save(_config);
        Localizer.SetLanguage(_config.Language);
        PopulatePortWatchItems(PortWatchService.GetPorts());
        if (_selectedPortWatch != null && PortWatchDetailView.Visibility == Visibility.Visible)
            BindPortWatchDetail(_selectedPortWatch);
        if (SaveView.Visibility == Visibility.Visible)
            RefreshSharedSaveView();
    }

    private void CheckLauncherUpdate_Click(object sender, RoutedEventArgs e)
    {
        LauncherUpdateStatusText.Text = $"v{LauncherUpdateService.CurrentVersionString} — ZERO AUTO-UPDATE (Modo Offline Blindado)";
        LauncherUpdateStatusText.Foreground = StatusOkBrush;
    }

    private void AutoUpdate_Changed(object sender, RoutedEventArgs e)
    {
        if (AutoUpdateToggle == null) return;
        AutoUpdateToggle.IsChecked = false;
        AutoUpdateToggle.IsEnabled = false;
        AutoUpdateToggle.Content = "Auto Update: OFF (LOCKED)";
        _config.AutoUpdate = false;
        _configService.Save(_config);
    }

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = Localizer.T("Select Game Folder"),
            InitialDirectory = Directory.Exists(_config.GameFolder) ? _config.GameFolder : ""
        };
        if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FolderName)) return;

        _config.GameFolder = dlg.FolderName;
        var autoExe = Path.Combine(dlg.FolderName, "game_scarlett_master.exe");
        if (File.Exists(autoExe))
            _config.GameExe = autoExe;
        _configService.Save(_config);
        GameFolderBox.Text = _config.GameFolder;
        GameExeBox.Text = _config.GameExe;
        UpdateMissingPathsBanner();
    }

    private void BrowseExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = Localizer.T("Select Game Executable"),
            Filter = "Executable (*.exe)|*.exe",
            InitialDirectory = Directory.Exists(_config.GameFolder) ? _config.GameFolder : ""
        };
        if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FileName)) return;

        _config.GameExe = dlg.FileName;
        if (string.IsNullOrWhiteSpace(_config.GameFolder))
            _config.GameFolder = Path.GetDirectoryName(dlg.FileName) ?? "";
        _configService.Save(_config);
        GameFolderBox.Text = _config.GameFolder;
        GameExeBox.Text = _config.GameExe;
        UpdateMissingPathsBanner();
    }

    private static string CnfCacheDir => Path.Combine(CnfFolderPath, "cache");

    private async Task RefreshStorageAsync()
    {
        if (CnfCachePathText == null || CnfCacheSizeText == null) return;
        CnfCachePathText.Text = CnfCacheDir;
        var bytes = await Task.Run(() => RunnerService.GetDirectorySize(CnfCacheDir));
        CnfCacheSizeText.Text = Directory.Exists(CnfCacheDir) ? RunnerService.FormatBytes(bytes) : "0 B";
        DeleteCnfCacheButton.IsEnabled = Directory.Exists(CnfCacheDir) && bytes > 0;
    }

    private async void RefreshStorage_Click(object sender, RoutedEventArgs e) => await RefreshStorageAsync();

    private async void DeleteCnfCache_Click(object sender, RoutedEventArgs e)
    {
        if (!Directory.Exists(CnfCacheDir)) return;
        if (LocBox.Show($"Limpar o cache de shaders em {CnfCacheDir}?", "Cache", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        try
        {
            RunnerService.DeleteDirectorySafe(CnfCacheDir);
            await RefreshStorageAsync();
        }
        catch (Exception ex)
        {
            LocBox.Show("Erro ao limpar cache: " + ex.Message, "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
