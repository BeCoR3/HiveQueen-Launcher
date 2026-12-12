// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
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

        _config = _configService.Load();
        _config.AutoUpdate = false;
        _config.Language = Localizer.NormalizeLanguage(_config.Language);

        // Strict EN + PT-BR language selector
        _languageInit = true;
        LanguageBox.SelectedIndex = _config.Language == Localizer.Portuguese ? 1 : 0;
        _languageInit = false;
        Localizer.SetLanguage(_config.Language);

        BuildCnfSettings();

        Title = "HIVE QUEEN LAUNCHER";
        TitleBarText.Text = Title;
        RefreshHeaderAndIdentityTexts();

        GameFolderBox.Text = _config.GameFolder;
        GameExeBox.Text = _config.GameExe;
        AutoUpdateToggle.IsChecked = false;
        AutoUpdateToggle.IsEnabled = false;
        AutoUpdateToggle.Content = Localizer.T("Auto Update: OFF (LOCKED)");

        Localizer.Apply(this);

        InitPortWatchUi();
        InitCommunityUi();
        UpdateMissingPathsBanner();
        EnsureLogTimer();
        UpdateHomeSecurityStatus();

        Loaded += (_, _) =>
        {
            Localizer.ApplyAll();
            RebuildCnfSettingsLocalized();
            UpdateHomeSecurityStatus();
            UpdateHomeDarnerStatus();
            RefreshOriginBaseUiStatus();
            RefreshCommunityUi();
            RefreshAllRatingBadges();
            RefreshHeaderAndIdentityTexts();
            InitLivingBee();
            _ = Task.Run(() => SecurityService.RunStartupLegacyRemediation());
            OriginSetupService.PromptFirstRunSetupIfNeeded(this, _config, _configService);
            _ = RunStartupMetadataReleaseCheckAsync();
            _ = RefreshToolchainStatusAsync();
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
        if (CommunityView != null) CommunityView.Visibility = Visibility.Collapsed;
        if (CnfView != null) CnfView.Visibility = Visibility.Collapsed;
        if (PortWatchDetailView != null) PortWatchDetailView.Visibility = Visibility.Collapsed;
        if (SaveView != null) SaveView.Visibility = Visibility.Collapsed;
        if (ModsView != null) ModsView.Visibility = Visibility.Collapsed;
        if (InspectorView != null) InspectorView.Visibility = Visibility.Collapsed;
        if (SettingsView != null) SettingsView.Visibility = Visibility.Collapsed;
    }

    private async void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (HomeView == null || CommunityView == null || CnfView == null || SaveView == null || ModsView == null || InspectorView == null || SettingsView == null)
            return;

        foreach (var item in _portWatchNavItems)
            item.IsSelected = false;

        HideAllViews();

        UIElement? activeView = null;
        if (HomeNavButton.IsChecked == true)
        {
            HomeView.Visibility = Visibility.Visible;
            activeView = HomeView;
            UpdateHomeSecurityStatus();
            UpdateHomeDarnerStatus();
            RefreshAllRatingBadges();
        }
        else if (CommunityNavButton?.IsChecked == true)
        {
            CommunityView.Visibility = Visibility.Visible;
            activeView = CommunityView;
            RefreshCommunityUi();
        }
        else if (CnfNavButton.IsChecked == true)
        {
            CnfView.Visibility = Visibility.Visible;
            activeView = CnfView;
            UpdateCnfState();
            LoadCnfSettings();
        }
        else if (SaveNavButton.IsChecked == true)
        {
            SaveView.Visibility = Visibility.Visible;
            activeView = SaveView;
            RefreshSharedSaveView();
            await RefreshAutoSaveListAsync();
        }
        else if (ModsNavButton.IsChecked == true)
        {
            ModsView.Visibility = Visibility.Visible;
            activeView = ModsView;
            RefreshModsPage();
        }
        else if (InspectorNavButton.IsChecked == true)
        {
            InspectorView.Visibility = Visibility.Visible;
            activeView = InspectorView;
            InitInspectorIfNeeded();
        }
        else if (SettingsNavButton.IsChecked == true)
        {
            SettingsView.Visibility = Visibility.Visible;
            activeView = SettingsView;
            LoadSettingsInterfaceAndIdentityUi();
            RefreshOriginBaseUiStatus();
            _ = RefreshToolchainStatusAsync();
            await RefreshStorageAsync();
        }

        AnimateViewTransition(activeView);
        if (Localizer.Translating) Localizer.ApplyAll();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && CommunitySubmitModal?.Visibility == Visibility.Visible)
        {
            CommunitySubmitModal.Visibility = Visibility.Collapsed;
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F1)
        {
            OpenKeybindsModal();
            e.Handled = true;
            return;
        }

        var isTyping = e.OriginalSource is TextBoxBase;
        if (e.Key == Key.F5 && !isTyping)
        {
            _ = SyncCommunityAndPortWatchAsync(includePortWatch: true, showFeedback: true);
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.F:
                    if (CommunityNavButton != null) CommunityNavButton.IsChecked = true;
                    Dispatcher.BeginInvoke(() =>
                    {
                        CommunitySearchBox?.Focus();
                        CommunitySearchBox?.SelectAll();
                    });
                    e.Handled = true;
                    break;
                case Key.D1:
                case Key.NumPad1:
                    if (HomeNavButton != null) HomeNavButton.IsChecked = true;
                    e.Handled = true;
                    break;
                case Key.D2:
                case Key.NumPad2:
                    if (CommunityNavButton != null) CommunityNavButton.IsChecked = true;
                    e.Handled = true;
                    break;
                case Key.D3:
                case Key.NumPad3:
                    if (CnfNavButton != null) CnfNavButton.IsChecked = true;
                    e.Handled = true;
                    break;
                case Key.D4:
                case Key.NumPad4:
                    if (SaveNavButton != null) SaveNavButton.IsChecked = true;
                    e.Handled = true;
                    break;
                case Key.D5:
                case Key.NumPad5:
                    if (ModsNavButton != null) ModsNavButton.IsChecked = true;
                    e.Handled = true;
                    break;
                case Key.D6:
                case Key.NumPad6:
                    if (InspectorNavButton != null) InspectorNavButton.IsChecked = true;
                    e.Handled = true;
                    break;
            }
        }
    }

    private void RefreshHeaderAndIdentityTexts()
    {
        var version = LauncherUpdateService.CurrentVersionString;
        if (AutoUpdateToggle != null)
            AutoUpdateToggle.Content = Localizer.T("Auto Update: OFF (LOCKED)");

        if (ManualReleaseCheckService.LatestLauncherRelease is { } meta)
        {
            ApplyLauncherReleaseMetadataToUi(meta);
        }
        else
        {
            if (SidebarVersionText != null)
                SidebarVersionText.Text = string.Format(Localizer.T("v{0} · OFFLINE HARDENED"), version);
            if (LauncherUpdateStatusText != null)
                LauncherUpdateStatusText.Text = string.Format(Localizer.T("v{0} — ZERO AUTO-UPDATE (Offline Hardened Mode)"), version);
        }

        RefreshSidebarIdentity();
    }

    private void UpdateHomeSecurityStatus()
    {
        if (HomeSecurityStatusText == null) return;
        var manifest = SecurityService.LoadManifest();
        var larpStatus = manifest.TryGetValue(Paths.HiveQueenLarpSlug, out var c)
            ? c.Sha256[..12] + "..."
            : manifest.TryGetValue("cnf-larp", out var oldC)
                ? oldC.Sha256[..12] + "..."
                : Localizer.T("initializes on 1st build");
        var vault = SharedSaveService.GetVaultStats();

        HomeSecurityStatusText.Text =
            Localizer.T("OFFLINE HARDENED · ZERO AUTO-UPDATE · SHA-256 ACTIVE") + "\n" +
            string.Format(Localizer.T("Save Vault: {0} file(s) in {1}"), vault.FileCount, vault.VaultPath);

        if (HomeCnfStatusText != null)
        {
            HomeCnfStatusText.Text = CnfInstalled
                ? string.Format(Localizer.T("Ready: {0}\nSHA-256: {1}"), CnfExePath, larpStatus)
                : string.Format(Localizer.T("larp.exe not compiled yet in {0}. Click 'Settings & Build'."), CnfFolderPath);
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
        Localizer.ApplyAll();
        RebuildCnfSettingsLocalized();
        PopulatePortWatchItems(PortWatchService.GetPorts());
        if (_selectedPortWatch != null)
            BindPortWatchDetail(_selectedPortWatch);
        UpdateHomeSecurityStatus();
        UpdateHomeDarnerStatus();
        UpdateCnfState();
        RefreshOriginBaseUiStatus();
        PopulateCommunityPortSelectors();
        RefreshCommunityUi();
        RefreshAllRatingBadges();
        RefreshHeaderAndIdentityTexts();
        if (SaveView.Visibility == Visibility.Visible)
            RefreshSharedSaveView();
        if (ModsView.Visibility == Visibility.Visible)
            RefreshModsPage();
    }

    private async Task RunStartupMetadataReleaseCheckAsync()
    {
        var meta = await ManualReleaseCheckService.CheckLauncherMetadataOnlyAsync(LauncherUpdateService.CurrentVersionString);
        ApplyLauncherReleaseMetadataToUi(meta);
    }

    private void ApplyLauncherReleaseMetadataToUi(ReleaseMetadata? meta)
    {
        var cur = $"v{LauncherUpdateService.CurrentVersionString}";
        if (meta == null)
        {
            if (LauncherUpdateStatusText != null)
            {
                LauncherUpdateStatusText.Text = string.Format(Localizer.T("{0} — Manual Policy (click 'Check for Updates' when online)"), cur);
                LauncherUpdateStatusText.Foreground = StatusOkBrush;
            }
            return;
        }

        if (meta.IsNewerThanCurrent)
        {
            if (SettingsUpdateDot != null) SettingsUpdateDot.Visibility = Visibility.Visible;
            if (SidebarVersionText != null)
            {
                SidebarVersionText.Text = string.Format(Localizer.T("{0} -> {1} AVAILABLE"), cur, meta.Tag);
                SidebarVersionText.Foreground = StatusWarnBrush;
            }
            if (LauncherUpdateStatusText != null)
            {
                LauncherUpdateStatusText.Text = string.Format(Localizer.T("New version found: {0} (installed: {1}) — Nothing downloaded. Click to view notes or update manually."), meta.Tag, cur);
                LauncherUpdateStatusText.Foreground = StatusWarnBrush;
            }
            if (SettingsApplyUpdateButton != null)
                SettingsApplyUpdateButton.Content = string.Format(Localizer.T("Update to {0} Now (SHA-256)"), meta.Tag);
        }
        else
        {
            if (SettingsUpdateDot != null) SettingsUpdateDot.Visibility = Visibility.Collapsed;
            if (SidebarVersionText != null)
            {
                SidebarVersionText.Text = string.Format(Localizer.T("{0} · UP TO DATE"), cur);
                SidebarVersionText.Foreground = SecondaryInkBrush;
            }
            if (LauncherUpdateStatusText != null)
            {
                LauncherUpdateStatusText.Text = string.Format(Localizer.T("You are on the latest official version ({0}) · Auto-Update DISABLED."), meta.Tag);
                LauncherUpdateStatusText.Foreground = StatusOkBrush;
            }
        }
    }

    private async void SettingsApplyLauncherUpdate_Click(object sender, RoutedEventArgs e)
    {
        var cur = $"v{LauncherUpdateService.CurrentVersionString}";
        var meta = ManualReleaseCheckService.LatestLauncherRelease
                   ?? await ManualReleaseCheckService.FetchLatestMetadataAsync(ManualReleaseCheckService.LauncherRepo, cur);
        if (meta == null)
        {
            LocBox.Show(this, "Could not query the latest Launcher release (check your connection).", "Update Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ApplyLauncherReleaseMetadataToUi(meta);
        if (!meta.IsNewerThanCurrent)
        {
            ManualReleaseCheckService.ShowReleaseNotesDialog(
                this, "Hive Queen Launcher", cur, meta,
                m => ManualReleaseCheckService.DownloadAndApplyLauncherUpdateAsync(this, m));
            return;
        }

        await ManualReleaseCheckService.DownloadAndApplyLauncherUpdateAsync(this, meta);
    }

    private void RefreshOriginBaseUiStatus()
    {
        if (SettingsOriginBaseStatusText == null) return;
        var inOrigin = OriginSetupService.IsRunningFromCanonicalDir();
        var hasShortcut = File.Exists(OriginSetupService.DesktopShortcutPath);
        SettingsOriginBaseStatusText.Text =
            string.Format(Localizer.T("Running from: {0} {1}"),
                LauncherUpdateService.InstallDir,
                inOrigin ? Localizer.T("(Official Base C:\\GTA 6 ORIGIN)") : Localizer.T("(Outside Official Base)")) + "\n" +
            string.Format(Localizer.T("Desktop Shortcut: {0}"),
                hasShortcut ? Localizer.T("Present (Hive Queen Launcher.lnk)") : Localizer.T("Not created yet"));
    }

    private void SettingsInstallOrigin_Click(object sender, RoutedEventArgs e)
    {
        if (OriginSetupService.InstallToCanonicalOrigin(createShortcut: true, out var err))
        {
            RefreshOriginBaseUiStatus();
            LocBox.Show(
                this,
                string.Format(Localizer.T("Base installed/synced successfully in:\n{0}\n\nDesktop shortcut updated!"), OriginSetupService.CanonicalLauncherDir),
                "Base C:\\GTA 6 ORIGIN",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        else
        {
            LocBox.Show(
                this,
                string.Format(Localizer.T("Could not write to {0}:\n{1}"), OriginSetupService.CanonicalLauncherDir, err),
                "Base C:\\GTA 6 ORIGIN",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void SettingsCreateShortcut_Click(object sender, RoutedEventArgs e)
    {
        if (OriginSetupService.CreateDesktopShortcut(null, out var err))
        {
            RefreshOriginBaseUiStatus();
            LocBox.Show(
                this,
                string.Format(Localizer.T("Shortcut created on Desktop:\n{0}"), OriginSetupService.DesktopShortcutPath),
                "Shortcut Created",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        else
        {
            LocBox.Show(this, string.Format(Localizer.T("Failed to create shortcut:\n{0}"), err), "Shortcut", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SettingsOpenOrigin_Click(object sender, RoutedEventArgs e)
    {
        OriginSetupService.TryEnsureOriginSubfolders();
        var dir = Directory.Exists(OriginSetupService.CanonicalOriginRoot)
            ? OriginSetupService.CanonicalOriginRoot
            : LauncherUpdateService.InstallDir;
        OpenFolder(dir);
    }

    private async Task RefreshToolchainStatusAsync()
    {
        if (SettingsToolchainStatusText == null) return;
        var st = await ToolchainProvisioningService.InspectAsync();
        SettingsToolchainStatusText.Text = st.ToDisplayLine();
        SettingsToolchainStatusText.Foreground = st.AllReady ? StatusOkBrush : StatusWarnBrush;
    }

    private async void SettingsRefreshToolchain_Click(object sender, RoutedEventArgs e) =>
        await RefreshToolchainStatusAsync();

    private async void SettingsInstallToolchain_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsInstallToolchainButton != null) SettingsInstallToolchainButton.IsEnabled = false;
        try
        {
            await ToolchainProvisioningService.ProvisionMissingToolchainAsync(this, CnfLog);
            await RefreshToolchainStatusAsync();
            var st = await ToolchainProvisioningService.InspectAsync();
            LocBox.Show(
                this,
                st.ToDisplayLine(),
                Localizer.T("Ferramentas de Compilação — Hive Queen"),
                MessageBoxButton.OK,
                st.AllReady ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally
        {
            if (SettingsInstallToolchainButton != null) SettingsInstallToolchainButton.IsEnabled = true;
        }
    }

    private void AutoUpdate_Changed(object sender, RoutedEventArgs e)
    {
        if (AutoUpdateToggle == null) return;
        AutoUpdateToggle.IsChecked = false;
        AutoUpdateToggle.IsEnabled = false;
        AutoUpdateToggle.Content = Localizer.T("Auto Update: OFF (LOCKED)");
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
        if (LocBox.Show(string.Format(Localizer.T("Clear the shader cache in {0}?"), CnfCacheDir), "Cache", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        try
        {
            RunnerService.DeleteDirectorySafe(CnfCacheDir);
            await RefreshStorageAsync();
        }
        catch (Exception ex)
        {
            LocBox.Show(string.Format(Localizer.T("Error clearing cache: {0}"), ex.Message), "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
