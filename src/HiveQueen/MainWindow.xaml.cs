// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Navigation;
using System.Windows.Threading;
using HiveQueen.Controls;
using HiveQueen.Models;
using HiveQueen.Services;
using Microsoft.Win32;

namespace HiveQueen;

public partial class MainWindow : Window
{
    private readonly ConfigService _configService = new();
    private readonly RunnerService _runners = new();
    private readonly LaunchService _launcher = new();
    private readonly PortStatusService _portStatus = new();
    private readonly AppConfig _config;
    private readonly List<RunnerProfile> _profiles;
    private readonly List<RunnerProfile> _launchProfiles;   // _profiles without the Nvidia page runner
    private bool _portLoadedOnce;

    private Process? _runningProcess;
    private Task<bool>? _gitAvailability;
    private bool _reportedMissingGit;

    // Non-null from the moment Launch is clicked  until the game has exited or was stopped.
    private CancellationTokenSource? _launchCts;
    private RunnerProfile? _launchProfile;

    public MainWindow()
    {
        InitializeComponent();

        // 1600x900 by default, but never larger than the usable area of a smaller screen.
        Width = Math.Min(1600, SystemParameters.WorkArea.Width);
        Height = Math.Min(900, SystemParameters.WorkArea.Height);
        BuildNvOtherSettings();
        BuildCnfSettings();

        // The version always comes from the assembly (csproj), never from hard-coded text.
        var version = LauncherUpdateService.CurrentVersionString;
        Title = "HIVE QUEEN LAUNCHER";
        TitleBarText.Text = Title;
        SidebarVersionText.Text = $"v{version} · OFFLINE BLINDADO";
        LauncherUpdateStatusText.Text = $"v{version} — ZERO AUTO-UPDATE (Modo Offline Blindado)";

        _config = _configService.Load();
        _config.AutoUpdate = false;
        _profiles = ConfigService.LoadProfiles();
        foreach (var id in CustomIds)
        {
            var customProfile = _profiles.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
            var url = CustomUrl(id);
            if (customProfile != null && !string.IsNullOrWhiteSpace(url))
                customProfile.GitUrl = url;
            var (box, _) = CustomUi(id);
            if (box != null) box.Text = url;
        }
        _launchStore = LaunchOptionsStore.Load();   // never throws; an unreadable file is set aside
        if (_launchStore.LoadProblem != null) Log("[!] " + _launchStore.LoadProblem);

        // Darner has its own page (Launch > Darner), not a card.
        ApplyCustomRunnerNames();
        _launchProfiles = _profiles.Where(p => !IsNvidiaProfile(p)).ToList();
        RunnerBox.ItemsSource = _launchProfiles;
        RunnerService.CustomRunnersRoot = _config.CustomRunnersDir;
        RunnerService.CustomCacheRoot = _config.CustomCacheDir;

        RunnerBox.SelectedItem = _launchProfiles.FirstOrDefault(p => p.Id == _config.SelectedRunnerId) ?? _launchProfiles.FirstOrDefault();
        GameFolderBox.Text = _config.GameFolder;
        GameExeBox.Text = _config.GameExe;
        AutoUpdateToggle.IsChecked = false;
        AutoUpdateToggle.IsEnabled = false;

        // Restore the saved launcher language.
        _languageInit = true;
        LanguageBox.SelectedIndex = _config.Language == Localizer.Russian ? 1 : _config.Language == Localizer.Spanish ? 2 : _config.Language == Localizer.French ? 3 : _config.Language == Localizer.Turkish ? 4 : _config.Language == Localizer.Polish ? 5 : _config.Language == Localizer.Portuguese ? 6 : _config.Language == Localizer.SimplifiedChinese ? 7 : _config.Language == Localizer.Italian ? 8 : _config.Language == Localizer.Persian ? 9 : 0;
        _languageInit = false;
        Localizer.SetLanguage(_config.Language);
        Localizer.Apply(this);
        UseRecommendedToggle.IsChecked = _config.UseRecommended;
        UseRecommendedToggle.Content = _config.UseRecommended ? "Recommended settings: ON" : "Recommended settings: OFF";
        AutoUpdateToggle.Content = "Auto Update: OFF (LOCKED)";
        ReviewBeforeBuildToggle.IsChecked = _config.ReviewBeforeBuild;
        ApplyReviewBeforeBuild();
        UpdateMissingPathsBanner();
        UpdateConsoleState();
        UpdateGpuState();
        UpdateCustomDirBoxes();
        EnsureLogTimer();
        UpdateHomeSecurityStatus();

        Loaded += (_, _) => { LoadReleaseNotes(); UpdateOneClickState(); UpdateHomeSecurityStatus(); Localizer.ApplyAll(); };

        Loaded += async (_, _) => await CheckAllRunnersHealthAsync();
        UpdateRunnerLegendAndButtons(Selected);

        // Attached after the initial selection so it does not fire during setup.
        RunnerBox.SelectionChanged += async (_, _) =>
        {
            if (Selected is { } profile)
            {
                _config.SelectedRunnerId = profile.Id;
                _configService.Save(_config);
            }
            UpdateConsoleState();
            UpdateGpuState();
            UpdateRunnerLegendAndButtons(Selected);
            UpdateLeilaButtons();
            await RefreshVersionAsync();
        };
        Loaded += async (_, _) => await RefreshVersionAsync();
        Closing += (_, _) => FlushLaunchOptionsSave();   // a launch-options edit made just before closing is saved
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

    private RunnerProfile? Selected => RunnerBox.SelectedItem as RunnerProfile;

    // Queue both logs so runner output can be received independently of UI rendering.
    private readonly ConcurrentQueue<string> _logQueue = new();
    private readonly ConcurrentQueue<string> _nvidiaLogQueue = new();
    private DispatcherTimer? _logTimer;

    private void Log(string msg) => _logQueue.Enqueue(msg);

    private void EnsureLogTimer()
    {
        if (_logTimer != null) return;
        _logTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
        _logTimer.Tick += (_, _) =>
        {
            FlushLog(_logQueue, LogBox);
            FlushLog(_nvidiaLogQueue, NvidiaLogBox);
            FlushLog(_reviLogQueue, ReVIctoryLogBox);
            FlushLog(_cnfLogQueue, CnfLogBox);
        };
        _logTimer.Start();
        Closed += (_, _) => _logTimer!.Stop();
    }

    private static void FlushLog(ConcurrentQueue<string> queue, AnsiLogBox log)
    {
        if (queue.IsEmpty) return;
        var lines = new List<string>();
        while (lines.Count < 80 && queue.TryDequeue(out var line))
            lines.Add(line);
        log.AppendLines(lines);
    }

    private int _refreshCounter;

    private static Brush MakeFrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static readonly Brush PrimaryInkBrush = MakeFrozenBrush(0x2F, 0x1D, 0x0E);   // #2F1D0E Espresso
    private static readonly Brush SecondaryInkBrush = MakeFrozenBrush(0x6E, 0x4B, 0x2A); // #6E4B2A Chestnut
    private static readonly Brush StatusOkBrush = MakeFrozenBrush(0x15, 0x80, 0x3D);     // #15803D Meadow Green
    private static readonly Brush StatusWarnBrush = MakeFrozenBrush(0xB4, 0x53, 0x09);   // #B45309 Honey Amber
    private static readonly Brush StatusErrBrush = MakeFrozenBrush(0xB9, 0x1C, 0x1C);    // #B91C1C Crimson

    private void SetStatus(string text, Brush color)
    {
        StatusText.Text = text;
        StatusText.Foreground = color;
    }

    private void UpdateMissingPathsBanner()
    {
        if (MissingPathsBanner == null) return;
        var missing = string.IsNullOrWhiteSpace(_config.GameFolder) || string.IsNullOrWhiteSpace(_config.GameExe);
        MissingPathsBanner.Visibility = missing ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>"amd", "nvidia", or "off": the graphics card whose recommended settings are used for the selected runner.</summary>
    private static bool IsXcl(RunnerProfile p) => string.Equals(p.Id, "xcl", StringComparison.OrdinalIgnoreCase);

    private string SelectedGpu => Selected == null ? "amd" :
        _config.RunnerGpu.TryGetValue(Selected.Id, out var g) && (g == "amd" || g == "nvidia" || g == "off") ? g
        : "off"; // every runner starts with the GPU setting off; the user picks AMD or Nvidia

    private void UpdateGpuState()
    {
        if (GpuButton == null) return;
        // XCL and Leila have no AMD / Nvidia setting of their own: the button shows N/A and cannot be clicked.
        var noGpu = Selected != null && (IsLeila(Selected) || IsXcl(Selected));
        GpuButton.IsEnabled = Selected != null && !noGpu;
        GpuButton.Content = noGpu ? "GPU: N/A" : SelectedGpu switch
        {
            "nvidia" => "GPU: Nvidia",
            "off" => "GPU: Off",
            _ => "GPU: AMD"
        };
        GpuButton.ToolTip = "Choose your graphics card (AMD, Nvidia, or Off). When Off, recommended settings are disabled.";
        UpdateRecommendedText();
    }

    private void Gpu_Click(object sender, RoutedEventArgs e)
    {
        if (Selected == null) return;
        _config.RunnerGpu[Selected.Id] = SelectedGpu switch
        {
            "amd" => "nvidia",
            "nvidia" => "off",
            _ => "amd"
        };
        _configService.Save(_config);
        UpdateGpuState();
    }

    private void UseRecommended_Changed(object sender, RoutedEventArgs e)
    {
        if (UseRecommendedToggle == null) return;
        _config.UseRecommended = UseRecommendedToggle.IsChecked == true;
        UseRecommendedToggle.Content = _config.UseRecommended ? "Recommended settings: ON" : "Recommended settings: OFF";
        _configService.Save(_config);
    }

    /// <summary>Settings > Recommended Settings: what the selected runner's project recommends, and what each setting does.</summary>
    private void UpdateRecommendedText()
    {
        if (RecommendedTitleText == null || RecommendedBodyText == null) return;
        if (Selected is not { } profile)
        {
            RecommendedTitleText.Text = "";
            RecommendedBodyText.Text = "";
            return;
        }

        var gpu = SelectedGpu;
        var gpuLabel = gpu switch { "nvidia" => "Nvidia", "off" => "Off", _ => "AMD" };
        RecommendedTitleText.Text = $"{profile.Name} — {gpuLabel}";
        if (string.Equals(profile.Id, "nvidia", StringComparison.OrdinalIgnoreCase))
        {
            RecommendedBodyText.Text = Localizer.T("Recommended settings are disabled for Darner (the runner manages its own settings).");
            return;
        }
        if (gpu == "off")
        {
            RecommendedBodyText.Text = Localizer.T("GPU is set to Off — recommended settings are disabled.");
            return;
        }
        var preset = profile.PresetFor(gpu);
        if (preset == null)
        {
            RecommendedBodyText.Text = Localizer.T("This runner has no recommended settings.");
            return;
        }

        var sb = new System.Text.StringBuilder();
        sb.AppendLine(Localizer.T(preset.Summary));
        if (!string.IsNullOrWhiteSpace(preset.Args)) sb.AppendLine().AppendLine(Localizer.T($"Arguments: {preset.Args}"));
        if (preset.Env.Count == 0)
        {
            sb.AppendLine().Append(Localizer.T("Environment variables: none."));
        }
        else
        {
            sb.AppendLine().AppendLine(Localizer.T("Environment variables:"));
            foreach (var e in preset.Env)
                sb.AppendLine($"  {e.Name} = {e.Value}").AppendLine($"      {Localizer.T(e.Description)}");
        }
        RecommendedBodyText.Text = sb.ToString().TrimEnd();
    }

    /// <summary>The three Custom Runners (Settings has one section for each).</summary>
    private static readonly string[] CustomIds = { "custom", "custom2", "custom3" };

    private static bool IsCustomId(string? id) =>
        CustomIds.Any(c => string.Equals(c, id, StringComparison.OrdinalIgnoreCase));

    private string CustomUrl(string id) => id.ToLowerInvariant() switch
    {
        "custom2" => _config.CustomRunner2GitUrl,
        "custom3" => _config.CustomRunner3GitUrl,
        _ => _config.CustomRunnerGitUrl
    };

    private void SetCustomUrl(string id, string url)
    {
        switch (id.ToLowerInvariant())
        {
            case "custom2": _config.CustomRunner2GitUrl = url; break;
            case "custom3": _config.CustomRunner3GitUrl = url; break;
            default: _config.CustomRunnerGitUrl = url; break;
        }
    }

    private (System.Windows.Controls.TextBox? Box, System.Windows.Controls.TextBlock? Status) CustomUi(string id) => id.ToLowerInvariant() switch
    {
        "custom2" => (CustomRunner2UrlBox, CustomRunner2UrlStatusText),
        "custom3" => (CustomRunner3UrlBox, CustomRunner3UrlStatusText),
        _ => (CustomRunnerUrlBox, CustomRunnerUrlStatusText)
    };

    private void CustomRunnerUrlSave_Click(object sender, RoutedEventArgs e) =>
        SaveCustomUrl((sender as FrameworkElement)?.Tag as string ?? "custom");

    private void SaveCustomUrl(string id)
    {
        var (box, status) = CustomUi(id);
        var url = (box?.Text ?? "").Trim().TrimEnd('/');
        if (url.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            url = url[..^4];

        SetCustomUrl(id, url);
        _configService.Save(_config);

        var custom = _profiles.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        if (custom != null) custom.GitUrl = url;

        if (status != null)
        {
            status.Text = string.IsNullOrWhiteSpace(url)
                ? "Cleared. This Custom Runner's buttons are disabled until a GitHub URL is set."
                : $"Saved: {url}";
            status.Foreground = string.IsNullOrWhiteSpace(url) ? StatusWarnBrush : StatusOkBrush;
        }

        UpdateRunnerLegendAndButtons(Selected);
    }

    private void UpdateCustomDirBoxes()
    {
        if (CustomRunnersDirBox != null)
            CustomRunnersDirBox.Text = string.IsNullOrWhiteSpace(_config.CustomRunnersDir) ? Paths.Root : _config.CustomRunnersDir;
        if (CustomCacheDirBox != null)
            CustomCacheDirBox.Text = string.IsNullOrWhiteSpace(_config.CustomCacheDir) ? RunnerService.PipelineCacheDir : _config.CustomCacheDir;
    }

    private void BrowseCustomRunnersDir_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Localizer.T("Select Custom Runners Directory") };
        if (dlg.ShowDialog() == true)
        {
            _config.CustomRunnersDir = dlg.FolderName;
            RunnerService.CustomRunnersRoot = dlg.FolderName;
            _configService.Save(_config);
            UpdateCustomDirBoxes();
            RefreshStorage_Click(this, new RoutedEventArgs());
            _ = CheckAllRunnersHealthAsync();
            _ = RefreshVersionAsync();
        }
    }

    private void ResetCustomRunnersDir_Click(object sender, RoutedEventArgs e)
    {
        _config.CustomRunnersDir = "";
        RunnerService.CustomRunnersRoot = "";
        _configService.Save(_config);
        UpdateCustomDirBoxes();
        RefreshStorage_Click(this, new RoutedEventArgs());
        _ = CheckAllRunnersHealthAsync();
        _ = RefreshVersionAsync();
    }

    private void BrowseCustomCacheDir_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Localizer.T("Select Custom Pipeline / Shader Cache Directory") };
        if (dlg.ShowDialog() == true)
        {
            _config.CustomCacheDir = dlg.FolderName;
            RunnerService.CustomCacheRoot = dlg.FolderName;
            _configService.Save(_config);
            UpdateCustomDirBoxes();
            RefreshStorage_Click(this, new RoutedEventArgs());
        }
    }

    private void ResetCustomCacheDir_Click(object sender, RoutedEventArgs e)
    {
        _config.CustomCacheDir = "";
        RunnerService.CustomCacheRoot = "";
        _configService.Save(_config);
        UpdateCustomDirBoxes();
        RefreshStorage_Click(this, new RoutedEventArgs());
    }

    private void CoolStart_Click(object sender, RoutedEventArgs e)
    {
        var confirm = LocBox.Show(
            "Cool Start will delete all installed runners (Victory / XCL), pipeline/shader cache, and reset Hive Queen Launcher local files.\n\nAre you sure you want to start fresh?",
            "Cool Start (Clean Reset)",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] dirsToDelete =
            [
                Paths.Root,
                RunnerService.EffectiveRunnersRoot,
                RunnerService.PipelineCacheDir,
                Path.Combine(localAppData, "darner"),
                Path.Combine(localAppData, "victory"),   // the folder before the rename, if still there
                Path.Combine(localAppData, "xcl")
            ];

            foreach (var dir in dirsToDelete.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (Directory.Exists(dir))
                    RunnerService.DeleteDirectorySafe(dir);
            }

            _config.InstalledVersions.Clear();
            _config.CustomRunnersDir = "";
            _config.CustomCacheDir = "";
            RunnerService.CustomRunnersRoot = "";
            RunnerService.CustomCacheRoot = "";
            _configService.Save(_config);

            UpdateCustomDirBoxes();
            RefreshStorage_Click(this, new RoutedEventArgs());
            _ = CheckAllRunnersHealthAsync();
            _ = RefreshVersionAsync();
            LocBox.Show("Cool Start complete. All runners and local files have been reset.", "Cool Start", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            LocBox.Show("Cool Start failed: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private string SelectedConsoleMode
    {
        get
        {
            if (Selected == null) return "x";
            if (_config.ConsoleMode.TryGetValue(Selected.Id, out var m) && (m == "x" || m == "s" || m == "off"))
                return m;
            // Every runner starts with the console setting off; a choice the user made (or an old Series S choice) is kept.
            if (_config.SeriesS.TryGetValue(Selected.Id, out var s) && s)
                return "s";
            return "off";
        }
    }

    private void UpdateConsoleState()
    {
        if (ConsoleButton == null) return;
        var supported = Selected is { SupportsConsole: true };
        ConsoleButton.IsEnabled = supported && !IsLeila(Selected!);
        ConsoleButton.Content = !supported ? "Console: N/A" : SelectedConsoleMode switch
        {
            "s" => "Xbox Series S",
            "off" => "Console: OFF",
            _ => "Xbox Series X"
        };
        ConsoleButton.ToolTip = supported
            ? "Click to cycle between Xbox Series X, Xbox Series S, and OFF for this runner."
            : "This runner has no console selection.";
    }

    private void Console_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { SupportsConsole: true } profile) return;
        _config.ConsoleMode[profile.Id] = SelectedConsoleMode switch
        {
            "x" => "s",
            "s" => "off",
            _ => "x"
        };
        _configService.Save(_config);
        UpdateConsoleState();
    }

    private void SetUpdateIndicator(bool available)
    {
        if (TitleUpdateText != null) TitleUpdateText.Visibility = Visibility.Collapsed;
        if (SettingsUpdateDot != null) SettingsUpdateDot.Visibility = Visibility.Collapsed;
    }

    // ---- Darner page (Offline Hardened: local build from C:\Darner-HiveQueen + SHA-256 guard) ----

    private static bool IsNvidiaProfile(RunnerProfile p) => string.Equals(p.Id, "nvidia", StringComparison.OrdinalIgnoreCase);

    private string NvidiaExe => string.IsNullOrWhiteSpace(_config.NvidiaFolder) ? "" : Path.Combine(_config.NvidiaFolder, "darner.exe");

    private bool NvidiaInstalled => NvidiaExe != "" && File.Exists(NvidiaExe);

    private bool _nvidiaBusy;
    private bool _nvidiaRunning;
    private bool _preloadOnce;   // the Preload shaders button: for the next launch only
    private CancellationTokenSource? _nvidiaCts;
    private Action<string>? _nvidiaSend;

    private void UpdateNvidiaState()
    {
        if (NvidiaStatusText == null) return;
        var installed = NvidiaInstalled;
        if (!_nvidiaBusy)
        {
            var sha = installed ? SecurityService.ComputeSha256(NvidiaExe)[..12] + "..." : "";
            NvidiaStatusText.Text = installed
                ? $"Local ativo: {NvidiaExe} (SHA-256: {sha}) · Fonte: {_config.DarnerSourceDir}"
                : $"darner.exe não encontrado. Compile localmente a partir de {_config.DarnerSourceDir} ou aponte uma pasta local.";
        }
        if (NvidiaBuildLocalButton != null) NvidiaBuildLocalButton.IsEnabled = !_nvidiaBusy && !_nvidiaRunning;
        if (NvidiaPinHashButton != null) NvidiaPinHashButton.IsEnabled = !_nvidiaBusy && installed;
        NvidiaFramegenButton.IsEnabled = !_nvidiaBusy && !_nvidiaRunning && installed;
        NvidiaStopButton.IsEnabled = _nvidiaRunning;
        NvidiaPreloadButton.IsEnabled = !_nvidiaBusy && !_nvidiaRunning && installed;
    }

    private void NvidiaLog(string msg) => _nvidiaLogQueue.Enqueue(msg);

    private async void NvidiaBuildLocal_Click(object sender, RoutedEventArgs e) => await BuildLocalDarnerAsync();

    private void NvidiaSelectRepo_Click(object sender, RoutedEventArgs e)
    {
        NvidiaGearMenu.IsOpen = false;
        var dlg = new OpenFolderDialog
        {
            Title = "Selecionar repositório local Darner-HiveQueen",
            InitialDirectory = Directory.Exists(_config.DarnerSourceDir) ? _config.DarnerSourceDir : @"C:\"
        };
        if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FolderName)) return;
        _config.DarnerSourceDir = dlg.FolderName;
        _configService.Save(_config);
        UpdateNvidiaState();
    }

    private void NvidiaPinHash_Click(object sender, RoutedEventArgs e)
    {
        if (!NvidiaInstalled) return;
        var sha = SecurityService.RegisterBinary("darner", NvidiaExe, "local-manual");
        NvidiaLog($"[SHA-256] Registrado darner ({NvidiaExe}): {sha}");
        NvidiaStatusText.Text = $"SHA-256 registrado: {sha[..16]}...";
    }

    private void NvidiaGear_Click(object sender, RoutedEventArgs e) => NvidiaGearMenu.IsOpen = true;

    /// <summary>Gear > Delete darner.exe in folder: removes the darner.exe of the folder chosen.</summary>
    private void NvidiaDeleteExe_Click(object sender, RoutedEventArgs e)
    {
        NvidiaGearMenu.IsOpen = false;
        if (_nvidiaBusy || _nvidiaRunning)
        {
            LocBox.Show("Stop the game before deleting darner.exe.", "Darner", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var exe = NvidiaExe;
        if (exe == "" || !File.Exists(exe))
        {
            LocBox.Show("There is no darner.exe to delete yet.", "Darner", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            File.Delete(exe);
            if (File.Exists(exe + ".part")) File.Delete(exe + ".part");
            _config.NvidiaTag = "";
            _configService.Save(_config);
        }
        catch (Exception ex)
        {
            LocBox.Show("Could not delete darner.exe: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        UpdateNvidiaState();
    }

    /// <summary>Gear > Delete everything about darner: darner.exe, and the darner folder in %LOCALAPPDATA%.</summary>
    private void NvidiaDeleteAll_Click(object sender, RoutedEventArgs e)
    {
        NvidiaGearMenu.IsOpen = false;
        if (_nvidiaBusy || _nvidiaRunning)
        {
            LocBox.Show("Stop the game before deleting darner.", "Darner", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var localDarner = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "darner");
        var exe = NvidiaExe;
        if (exe == "" && !Directory.Exists(localDarner))
        {
            LocBox.Show("There is nothing to delete yet.", "Darner", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (LocBox.Show("This deletes darner.exe and the whole folder " + localDarner + ", including its settings, cache, NVIDIA files and any Darner saves. Continue?",
                "Darner", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        try
        {
            if (exe != "" && File.Exists(exe)) File.Delete(exe);
            if (exe != "" && File.Exists(exe + ".part")) File.Delete(exe + ".part");
            RunnerService.DeleteDirectorySafe(localDarner);
            _config.NvidiaTag = "";
            _config.AutoSaveInstalled.Remove(AutoSaveDarner);
            _configService.Save(_config);
            RebuildAutoSaveList();
        }
        catch (Exception ex)
        {
            LocBox.Show("Could not delete everything about darner: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        UpdateNvidiaState();
        LoadNvidiaSettings();
    }

    /// <summary>Gear > Change folder: sets the folder darner.exe is kept in. Nothing is downloaded or moved.</summary>
    private void NvidiaChangeFolder_Click(object sender, RoutedEventArgs e)
    {
        NvidiaGearMenu.IsOpen = false;
        if (_nvidiaBusy || _nvidiaRunning)
        {
            LocBox.Show("Wait until darner has finished.", "Darner", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var dlg = new OpenFolderDialog
        {
            Title = Localizer.T("Choose the folder with your game files and exe"),
            InitialDirectory = Directory.Exists(_config.NvidiaFolder) ? _config.NvidiaFolder
                : Directory.Exists(_config.GameFolder) ? _config.GameFolder : ""
        };
        if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FolderName)) return;

        _config.NvidiaFolder = dlg.FolderName;
        _configService.Save(_config);
        if (!File.Exists(NvidiaExe))
            LocBox.Show("No darner.exe is in that folder yet. Compile locally or place darner.exe there.", "Darner", MessageBoxButton.OK, MessageBoxImage.Information);
        UpdateNvidiaState();
    }

    private void NvidiaCheckManual_Click(object sender, RoutedEventArgs e)
    {
        NvidiaGearMenu.IsOpen = false;
        if (_nvidiaBusy || _nvidiaRunning)
        {
            LocBox.Show("Wait until darner has finished.", "Darner", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var dlg = new OpenFileDialog
        {
            Title = Localizer.T("Choose the darner.exe you added yourself"),
            Filter = "darner.exe|darner.exe",
            InitialDirectory = Directory.Exists(_config.NvidiaFolder) ? _config.NvidiaFolder
                : Directory.Exists(_config.GameFolder) ? _config.GameFolder : ""
        };
        if (dlg.ShowDialog(this) != true) return;

        var path = dlg.FileName;
        if (!string.Equals(Path.GetFileName(path), "darner.exe", StringComparison.OrdinalIgnoreCase))
        {
            LocBox.Show("The file must be darner.exe.", "Darner", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var hash = SecurityService.RegisterBinary("darner", path, "local-manual");
        _config.NvidiaFolder = Path.GetDirectoryName(path)!;
        _config.NvidiaTag = "local-manual";
        _configService.Save(_config);
        NvidiaLog($"[SHA-256] darner.exe registrado: {path} -> {hash}");
        if (!File.Exists(Path.Combine(_config.NvidiaFolder, "game_scarlett_master.exe")))
            LocBox.Show("darner.exe is set. Note: game_scarlett_master.exe was not found in that folder; darner must be in the game's folder.",
                "Darner", MessageBoxButton.OK, MessageBoxImage.Warning);
        UpdateNvidiaState();
    }

    private async void NvidiaFramegen_Click(object sender, RoutedEventArgs e)
    {
        if (!NvidiaInstalled || _nvidiaRunning || _nvidiaBusy) return;
        var exe = NvidiaExe;

        if (!SecurityService.VerifyBinaryBeforeLaunch(this, "darner", exe, "local-darner", NvidiaLog))
            return;
        if (!SecurityService.ScanThirdPartyBinariesAndWarn(this, _config.GameFolder, Path.GetDirectoryName(exe), NvidiaLog))
            return;

        var cts = new CancellationTokenSource();
        _nvidiaCts = cts;
        _nvidiaRunning = true;
        UpdateNvidiaState();
        NvidiaLog($"> {exe}");
        // "Preload shaders" is for this start only.
        var preload = _preloadOnce;
        _preloadOnce = false;
        if (preload)
        {
            NvidiaLog("Preloading shaders first (VICTORY_PRELOAD=1): this can take a while.");
        }
        try
        {
            var code = await ProcessRunner.RunInteractiveAsync(
                exe, "", Path.GetDirectoryName(exe), NvidiaLog,
                send => { _nvidiaSend = send; },
                cts.Token,
                preload ? new Dictionary<string, string?> { ["VICTORY_PRELOAD"] = "1" } : null);
            NvidiaLog($"darner.exe exited with code {code}.");
        }
        catch (OperationCanceledException)
        {
            NvidiaLog("Stopped.");
        }
        catch (Exception ex)
        {
            NvidiaLog("ERROR: " + ex.Message);
        }
        finally
        {
            _nvidiaSend = null;
            _nvidiaCts = null;
            cts.Dispose();
            _nvidiaRunning = false;
            UpdateNvidiaState();
            LoadNvidiaSettings();   // the first run creates the settings file
        }
    }

    private void NvidiaStop_Click(object sender, RoutedEventArgs e) => _nvidiaCts?.Cancel();

    private void NvidiaInputBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        e.Handled = true;
        SendNvidiaInput();
    }

    private void NvidiaInputSend_Click(object sender, RoutedEventArgs e) => SendNvidiaInput();

    private void SendNvidiaInput()
    {
        var text = NvidiaInputBox.Text;
        NvidiaInputBox.Clear();
        NvidiaLog($"> {text}");
        if (_nvidiaSend != null) _nvidiaSend(text);
        else NvidiaLog("(darner.exe is not running, so nothing received this.)");
    }

    // ---- Darner: DLSS settings (the game's own settings file) -----------------------------------

    /// <summary>The Series S scene size each DLSS mode saves as (DLAA's 1080 is not supported on Series S; it is shown disabled).</summary>
    private static readonly (string Size, string Mode)[] NvSeriesSModes =
        { ("720", "quality"), ("626", "balanced"), ("540", "performance"), ("360", "ultraperformance") };

    private bool _nvLoading;
    private bool _nvDirty;

    /// <summary>
    /// The file the game's F1 menu saves to, found the way darner.exe finds it: DARNER_MENU_FILE,
    /// else DARNER_HOME (or the older VICTORY_HOME), else %LOCALAPPDATA%\darner.
    /// </summary>
    private static string NvSettingsPath()
    {
        string? Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;
        if (Env("DARNER_MENU_FILE") is { } file) return file;
        var home = Env("DARNER_HOME") ?? Env("VICTORY_HOME")
            ?? Path.Combine(Env("LOCALAPPDATA") ?? "", "darner");
        return Path.Combine(home, "darner-settings.txt");
    }

    private string _nvFileStamp = "";
    private DispatcherTimer? _nvWatchTimer;

    /// <summary>Changes when the settings file is created or saved by the game (or by anything else).</summary>
    private static string NvSettingsStamp()
    {
        var path = NvSettingsPath();
        return File.Exists(path) ? path + "|" + File.GetLastWriteTimeUtc(path).Ticks : "";
    }

    /// <summary>While the Nvidia page is open, reloads the settings whenever the file appears or changes.</summary>
    private void NvWatchSettingsFile()
    {
        if (_nvWatchTimer != null) return;
        _nvWatchTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _nvWatchTimer.Tick += (_, _) =>
        {
            if (NvidiaNavButton.IsChecked != true || _nvLoading || _nvDirty) return;
            if (NvSettingsStamp() != _nvFileStamp) LoadNvidiaSettings();
        };
        _nvWatchTimer.Start();
    }

    /// <summary>KEY=value lines of the file (the last one of a key wins); a missing file is empty.</summary>
    private static Dictionary<string, string> NvReadSettings()
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            var path = NvSettingsPath();
            if (!File.Exists(path)) return d;
            foreach (var line in File.ReadAllLines(path))
            {
                var i = line.IndexOf('=');
                if (i <= 0) continue;
                var key = line[..i].Trim();
                if (key.StartsWith("DARNER_", StringComparison.Ordinal)) d[key] = line[(i + 1)..].Trim();
            }
        }
        catch { /* unreadable: the defaults are shown */ }
        return d;
    }

    private static string NvSelectedTag(System.Windows.Controls.ComboBox box) =>
        (box.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag as string ?? "";

    private static void NvSelectTag(System.Windows.Controls.ComboBox box, string tag, string fallback)
    {
        foreach (var o in box.Items)
            if (o is System.Windows.Controls.ComboBoxItem it && string.Equals(it.Tag as string, tag, StringComparison.Ordinal))
            {
                box.SelectedItem = it;
                return;
            }
        if (tag != fallback) NvSelectTag(box, fallback, fallback);
    }

    private static string NvSizeForMode(string mode) =>
        NvSeriesSModes.FirstOrDefault(m => m.Mode == mode).Size ?? "720";

    /// <summary>Shows what the settings file holds (the game's own defaults for what it does not hold).</summary>
    private void LoadNvidiaSettings()
    {
        if (NvDlssBox == null) return;
        NvWatchSettingsFile();
        _nvFileStamp = NvSettingsStamp();
        // The file is created by the game's first run: without it the settings stay locked.
        var exists = File.Exists(NvSettingsPath());
        NvSettingsBody.IsEnabled = exists;
        NvSettingsLockText.Visibility = exists ? Visibility.Collapsed : Visibility.Visible;
        if (!exists) { NvSettingsStatus.Text = ""; return; }
        if (_nvDirty) return;
        var d = NvReadSettings();
        string Get(string key, string def) => d.TryGetValue(key, out var v) ? v : def;

        _nvLoading = true;
        try
        {
            var dlss = Get("DARNER_MENU_DLSS", "quality");
            NvSelectTag(NvDlssBox, dlss, "quality");
            NvSelectTag(NvXInputBox, dlss, "quality");
            NvSelectTag(NvXInputBox, dlss, "quality");
            var fg = Get("DARNER_MENU_FRAMEGEN", "0");
            NvSelectTag(NvFramegenBox, fg == "1" ? "2" : fg, "0");   // "1" is from an older file: 2x
            NvSelectTag(NvFgTypeBox, Get("DARNER_MENU_FG_TYPE", "auto"), "auto");
            NvSelectTag(NvFpsBox, Get("DARNER_MENU_FPS", "1000"), "1000");
            NvSelectTag(NvReflexBox, Get("DARNER_REFLEX", ""), "");
            NvSelectTag(NvConsoleBox, Get("DARNER_MENU_CONSOLE", "series-x"), "series-x");
            NvSelectTag(NvXResBox, Get("DARNER_MENU_RES", "1440"), "1440");
            NvSelectTag(NvAspectBox, Get("DARNER_ASPECT", ""), "");
            NvSelectTag(NvSResBox, dlss, "quality");   // Series S input is the DLSS mode too
            NvSelectTag(NvSOutBox, Get("DARNER_MENU_S_OUT", ""), "");
            NvSelectTag(NvModelBox, Get("DARNER_DLSS_PRESET", ""), "");
            NvSelectTag(NvTexQualityBox, Get("DARNER_TEXTURE_QUALITY", "full"), "full");
            NvMfgCheck.IsChecked = Get("DARNER_MFG_UNLOCKER", "") == "1";
            NvFpsLineCheck.IsChecked = Get("DARNER_FPS_LINE", "1") != "0";
            NvPanelCheck.IsChecked = Get("DARNER_PANEL", "0") == "1";
            NvFullscreenCheck.IsChecked = Get("DARNER_FULLSCREEN", "") == "1";
            NvMouseCheck.IsChecked = Get("DARNER_MOUSE_CAPTURE", "") == "1";
            NvMnkCheck.IsChecked = Get("DARNER_MNK", "") == "1";
            LoadNvOther(d);
            NvUpdatePictureRows();
            UpdateUpscaleInfo();
        }
        finally { _nvLoading = false; }
        NvSettingsStatus.Text = "Loaded from " + NvSettingsPath();
    }

    private void NvSettingsExpander_Expanded(object sender, RoutedEventArgs e) => LoadNvidiaSettings();

    /// <summary>The default mouse and keyboard keys (bindings.ini); the game's F1 > KEY BINDINGS changes them.</summary>
    private void NvKeybinds_Click(object sender, RoutedEventArgs e)
    {
        new KeybindsWindow(Path.GetDirectoryName(NvSettingsPath()) ?? "") { Owner = this }.ShowDialog();
    }

    // ---- Darner: "Other settings" (the rest of the game's F1 menu) ---------------------------------

    private readonly Dictionary<string, FrameworkElement> _nvOtherControls = new();

    /// <summary>Builds the controls of every F1 menu setting that has no control of its own above.</summary>
    private void BuildNvOtherSettings()
    {
        foreach (var group in NvOtherSettings.All.GroupBy(d => d.Group))
        {
            NvOtherPanel.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = group.Key,
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                Foreground = PrimaryInkBrush,
                Margin = new Thickness(0, 8, 0, 8)
            });
            var wrap = new System.Windows.Controls.WrapPanel();
            foreach (var def in group) wrap.Children.Add(BuildNvOtherRow(def, SecondaryInkBrush));
            NvOtherPanel.Children.Add(wrap);
        }
    }

    private static bool NvIsSwitch(NvOtherSetting def) =>
        !def.IsText && def.Values.Length == 2 &&
        def.Values.Any(v => v.Label == "On") && def.Values.Any(v => v.Label == "Off");

    private FrameworkElement BuildNvOtherRow(NvOtherSetting def, Brush labelBrush)
    {
        if (NvIsSwitch(def))
        {
            var box = new System.Windows.Controls.CheckBox
            {
                Content = def.Label,
                ToolTip = def.Hint,
                Width = 270,
                Margin = new Thickness(0, 0, 24, 10),
                FontSize = 13
            };
            box.Checked += NvSetting_Changed;
            box.Unchecked += NvSetting_Changed;
            _nvOtherControls[def.Key] = box;
            return box;
        }

        var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(0, 0, 24, 12), Width = 270 };
        panel.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = def.Label.ToUpperInvariant(),
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = labelBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 4),
            ToolTip = def.Hint
        });

        if (def.IsText)
        {
            var text = new System.Windows.Controls.TextBox
            {
                Width = 260,
                FlowDirection = FlowDirection.LeftToRight,
                HorizontalAlignment = HorizontalAlignment.Left,
                ToolTip = def.Hint,
                FontSize = 13
            };
            if (TryFindResource("ModernTextBox") is Style textStyle) text.Style = textStyle;
            text.TextChanged += (_, _) => { if (!_nvLoading && IsLoaded) _nvDirty = true; };
            _nvOtherControls[def.Key] = text;
            panel.Children.Add(text);
            return panel;
        }

        var combo = new System.Windows.Controls.ComboBox { Width = 260, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = def.Hint };
        if (TryFindResource("ModernComboBox") is Style comboStyle) combo.Style = comboStyle;
        foreach (var (value, label) in def.Values)
            combo.Items.Add(new System.Windows.Controls.ComboBoxItem { Tag = value, Content = label });
        combo.SelectedIndex = 0;
        combo.SelectionChanged += NvSetting_Changed;
        _nvOtherControls[def.Key] = combo;
        panel.Children.Add(combo);
        return panel;
    }

    /// <summary>Shows what the settings file holds for the other settings (the game's own default for what it does not hold).</summary>
    private void LoadNvOther(Dictionary<string, string> file)
    {
        foreach (var def in NvOtherSettings.All)
        {
            if (!_nvOtherControls.TryGetValue(def.Key, out var control)) continue;
            var value = file.TryGetValue(def.Key, out var v) ? v : def.Default;
            // The game's own reading: water light is on unless "0"; an empty shadow lift is 0.
            if (def.Key == "DARNER_WATER_LIGHT" && value != "0") value = "";
            if (def.Key == "DARNER_SHADOW_LIFT" && value == "") value = "0";

            switch (control)
            {
                case System.Windows.Controls.CheckBox box:
                    box.IsChecked = value == def.Values.First(x => x.Label == "On").Value;
                    break;
                case System.Windows.Controls.TextBox text:
                    text.Text = value;
                    break;
                case System.Windows.Controls.ComboBox combo:
                    NvSelectTag(combo, value, def.Default);
                    break;
            }
        }
    }

    /// <summary>The key / value / game-default triples of the other settings, for the settings file.</summary>
    private IEnumerable<(string Key, string Value, string Default)> NvOtherWanted()
    {
        foreach (var def in NvOtherSettings.All)
        {
            if (!_nvOtherControls.TryGetValue(def.Key, out var control)) continue;
            string value = control switch
            {
                System.Windows.Controls.CheckBox box =>
                    def.Values.First(x => x.Label == (box.IsChecked == true ? "On" : "Off")).Value,
                System.Windows.Controls.TextBox text =>
                    text.Text.Replace("\r", "").Replace("\n", "").Trim(),
                System.Windows.Controls.ComboBox combo => NvSelectedTag(combo),
                _ => def.Default
            };
            yield return (def.Key, value, def.Default);
        }
    }

    private void NvUpdatePictureRows()
    {
        var s = NvSelectedTag(NvConsoleBox) == "series-s";
        NvSResRow.Visibility = s ? Visibility.Visible : Visibility.Collapsed;
        NvSOutRow.Visibility = s ? Visibility.Visible : Visibility.Collapsed;
        NvXInputRow.Visibility = s ? Visibility.Collapsed : Visibility.Visible;
        NvXResRow.Visibility = s ? Visibility.Collapsed : Visibility.Visible;
        NvAspectRow.Visibility = s ? Visibility.Collapsed : Visibility.Visible;
    }

    private void NvSetting_Changed(object sender, RoutedEventArgs e)
    {
        UpdateUpscaleInfo();
        if (!_nvLoading && IsLoaded) _nvDirty = true;
    }

    /// <summary>On Series S the picture size and the DLSS mode are one setting: DLSS sets the size, the size sets DLSS.</summary>
    private void NvDlss_Changed(object sender, RoutedEventArgs e)
    {
        UpdateUpscaleInfo();
        if (_nvLoading || !IsLoaded) return;   // (also skips the events of InitializeComponent)
        _nvDirty = true;
        var dlss = NvSelectedTag(NvDlssBox);
        _nvLoading = true;
        try
        {
            NvSelectTag(NvXInputBox, dlss, "quality");   // Series X input follows the DLSS mode
            if (NvSelectedTag(NvConsoleBox) == "series-s")
                NvSelectTag(NvSResBox, dlss, "quality");
        }
        finally { _nvLoading = false; }
        UpdateUpscaleInfo();
    }

    /// <summary>Series X input: picking it sets the DLSS mode, as the Series S picture does.</summary>
    private void NvXInput_Changed(object sender, RoutedEventArgs e)
    {
        if (_nvLoading || !IsLoaded) return;
        _nvDirty = true;
        if (NvSelectedTag(NvConsoleBox) == "series-s") return;
        _nvLoading = true;
        try { NvSelectTag(NvDlssBox, NvSelectedTag(NvXInputBox), "quality"); }
        finally { _nvLoading = false; }
        UpdateUpscaleInfo();
    }

    /// <summary>Series S input: picking it sets the DLSS mode, as the Series X input does.</summary>
    private void NvSRes_Changed(object sender, RoutedEventArgs e)
    {
        UpdateUpscaleInfo();
        if (_nvLoading || !IsLoaded) return;   // (also skips the events of InitializeComponent)
        _nvDirty = true;
        if (NvSelectedTag(NvConsoleBox) != "series-s") return;
        _nvLoading = true;
        try { NvSelectTag(NvDlssBox, NvSelectedTag(NvSResBox), "quality"); }
        finally { _nvLoading = false; }
        UpdateUpscaleInfo();
    }

    private void NvConsole_Changed(object sender, RoutedEventArgs e)
    {
        UpdateUpscaleInfo();
        if (_nvLoading || !IsLoaded) return;   // (also skips the events of InitializeComponent)
        _nvDirty = true;
        NvUpdatePictureRows();
    }

    /// <summary>Writes the settings above into darner-settings.txt; every other line of the file stays as it is.</summary>
    private void NvSaveSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dlss = NvSelectedTag(NvDlssBox);
            var series = NvSelectedTag(NvConsoleBox);
            // (key, value, the value the game assumes when the key is missing: then a missing key stays missing)
            var wanted = new List<(string Key, string Value, string Default)>
            {
                ("DARNER_MENU_DLSS", dlss, "quality"),
                ("DARNER_MENU_FRAMEGEN", NvSelectedTag(NvFramegenBox), "0"),
                ("DARNER_MENU_FG_TYPE", NvSelectedTag(NvFgTypeBox), "auto"),
                ("DARNER_MFG_UNLOCKER", NvMfgCheck.IsChecked == true ? "1" : "", ""),
                ("DARNER_MENU_FPS", NvSelectedTag(NvFpsBox), "1000"),
                ("DARNER_REFLEX", NvSelectedTag(NvReflexBox), ""),
                ("DARNER_FPS_LINE", NvFpsLineCheck.IsChecked == true ? "1" : "0", "1"),
                ("DARNER_PANEL", NvPanelCheck.IsChecked == true ? "1" : "0", "0"),
                ("DARNER_FULLSCREEN", NvFullscreenCheck.IsChecked == true ? "1" : "", ""),
                ("DARNER_MOUSE_CAPTURE", NvMouseCheck.IsChecked == true ? "1" : "", ""),
                ("DARNER_MNK", NvMnkCheck.IsChecked == true ? "1" : "", ""),
                ("DARNER_MENU_CONSOLE", series, "series-x"),
                ("DARNER_DLSS_PRESET", NvSelectedTag(NvModelBox), ""),
                ("DARNER_TEXTURE_QUALITY", NvSelectedTag(NvTexQualityBox), "full")
            };
            if (series == "series-s")
            {
                wanted.Add(("DARNER_MENU_S_RES", NvSizeForMode(dlss), NvSizeForMode(dlss)));
                wanted.Add(("DARNER_MENU_S_OUT", NvSelectedTag(NvSOutBox), ""));
            }
            else
                wanted.Add(("DARNER_MENU_RES", NvSelectedTag(NvXResBox), "1440"));
                wanted.Add(("DARNER_ASPECT", NvSelectedTag(NvAspectBox), ""));

            wanted.AddRange(NvOtherWanted());

            var path = NvSettingsPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();

            foreach (var (key, value, def) in wanted)
            {
                var found = false;
                for (var i = 0; i < lines.Count; i++)
                {
                    var eq = lines[i].IndexOf('=');
                    if (eq <= 0 || lines[i][..eq].Trim() != key) continue;
                    lines[i] = key + "=" + value;
                    found = true;
                }
                if (!found && value != def) lines.Add(key + "=" + value);
            }
            if (lines.Count == 0 || !lines.Any(l => l.Trim().Length > 0))
                lines.Insert(0, "# Saved by the F1 menu; applied over the play settings at every start (an empty value: unset).");

            File.WriteAllText(path, string.Join("\r\n", lines) + "\r\n", new System.Text.UTF8Encoding(false));
            _nvDirty = false;
            NvSettingsStatus.Text = "Saved. Applies at the next start of darner.exe.";
            NvidiaLog("Settings saved to " + path);
        }
        catch (Exception ex)
        {
            NvSettingsStatus.Text = "Could not save: " + ex.Message;
        }
    }

    // ---- Home: every release note ---------------------------------------------------------------------------------

    private bool _releaseNotesLoaded;

    private void LoadReleaseNotes()
    {
        if (_releaseNotesLoaded) return;
        _releaseNotesLoaded = true;
        try
        {
            var asm = typeof(MainWindow).Assembly;
            var notes = asm.GetManifestResourceNames()
                .Where(n => n.StartsWith("relnotes/", StringComparison.Ordinal) && n.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                .Select(n =>
                {
                    var tag = Path.GetFileNameWithoutExtension(n["relnotes/".Length..]);
                    Version.TryParse(tag.TrimStart('v', 'V'), out var v);
                    return (Name: n, Tag: tag, Version: v ?? new Version(0, 0));
                })
                .OrderByDescending(n => n.Version)
                .ToList();

            foreach (var note in notes)
            {
                using var stream = asm.GetManifestResourceStream(note.Name);
                if (stream == null) continue;
                using var reader = new StreamReader(stream);
                var lines = new List<string>();
                foreach (var raw in reader.ReadToEnd().Split('\n'))
                {
                    var line = raw.TrimEnd('\r');
                    if (line.StartsWith("Installation:", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("Disclaimer:", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("What's new", StringComparison.OrdinalIgnoreCase)) continue;
                    line = line.Replace("**", "").Replace("`", "");
                    var trimmed = line.TrimStart();
                    if (trimmed.StartsWith("- "))
                        line = new string(' ', line.Length - trimmed.Length) + "•  " + trimmed[2..];
                    lines.Add(line);
                }
                var body = string.Join(Environment.NewLine, lines).Trim();

                ReleaseNotesPanel.Children.Add(new System.Windows.Controls.TextBlock
                {
                    Text = note.Tag,
                    FontSize = 15,
                    FontWeight = FontWeights.Bold,
                    Foreground = PrimaryInkBrush,
                    Margin = new Thickness(0, 10, 0, 4)
                });
                ReleaseNotesPanel.Children.Add(new System.Windows.Controls.TextBlock
                {
                    Text = body,
                    FontSize = 12.5,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = SecondaryInkBrush
                });
            }
        }
        catch { /* release notes are optional */ }
    }

    private async void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (LaunchView == null || PortStatusView == null || SettingsView == null || NvidiaView == null || FoxHoundView == null || ReVIctoryView == null || CnfView == null || HomeView == null || SaveView == null || ModsView == null || InspectorView == null) return;
        FlushLaunchOptionsSave();
        HomeView.Visibility = HomeNavButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (HomeNavButton.IsChecked == true) { LoadReleaseNotes(); UpdateOneClickState(); UpdateHomeSecurityStatus(); }
        SaveView.Visibility = SaveNavButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (SaveNavButton.IsChecked == true) { RefreshSavePage(); RefreshVictorySavePage(); _ = RefreshAutoSaveListAsync(); }
        ModsView.Visibility = ModsNavButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (ModsNavButton.IsChecked == true) { RefreshModsPage(); RefreshVictoryModsPage(); }
        if (SaveNavButton.IsChecked == true || ModsNavButton.IsChecked == true) RefreshCnfPaths();
        LaunchView.Visibility = LaunchNavButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        NvidiaView.Visibility = NvidiaNavButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (NvidiaNavButton.IsChecked == true) { UpdateNvidiaState(); LoadNvidiaSettings(); }
        FoxHoundView.Visibility = FoxHoundNavButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (FoxHoundNavButton.IsChecked == true) { UpdateFoxHoundState(); LoadFoxSettings(); }
        ReVIctoryView.Visibility = ReVIctoryNavButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        CnfView.Visibility = CnfNavButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (CnfNavButton.IsChecked == true) { UpdateCnfState(); LoadCnfSettings(); }
        if (ReVIctoryNavButton.IsChecked == true) UpdateReVIctoryState();
        InspectorView.Visibility = InspectorNavButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (InspectorNavButton.IsChecked == true) InitInspectorIfNeeded();
        PortStatusView.Visibility = PortStatusNavButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = SettingsNavButton.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (Localizer.Translating) Localizer.ApplyAll();

        if (PortStatusNavButton.IsChecked == true && !_portLoadedOnce)
        {
            _portLoadedOnce = true;
            await LoadPortStatusAsync();
        }

        if (SettingsNavButton.IsChecked == true)
        {
            LoadLaunchOptionsEditor();
            await RefreshStorageAsync();
        }
    }

    // Settings > Launch Options: the runner shown in the editor and its variable rows. Changes save automatically.
    private readonly LaunchOptionsStore _launchStore;
    private RunnerProfile? _launchOptionsRunner;   // the runner whose rows the editor shows
    private RunnerProfile? _launchOptionsTarget;   // set by a card's gear: show this one next
    private readonly System.Collections.ObjectModel.ObservableCollection<EnvVarRow> _envRows = new();
    private bool _loadingLaunchOptions;
    private DispatcherTimer? _launchOptionsSaveTimer;

    /// <summary>
    /// Fills the runner dropdown with the installed runners and shows one runner's settings: the one already
    /// shown if it is still installed, else the runner selected on the Launch page, else the first installed one.
    /// </summary>
    private void LoadLaunchOptionsEditor()
    {
        FlushLaunchOptionsSave();
        LaunchEnvRows.ItemsSource = _envRows;

        var installed = _launchProfiles.Where(p => RunnerInstalled(p)).ToList();
        var requested = _launchOptionsTarget;
        _launchOptionsTarget = null;
        // Quick Play sets a runner up before it is installed: it is listed anyway.
        if (requested != null && installed.All(p => p.Id != requested.Id) && _launchProfiles.Any(p => p.Id == requested.Id))
            installed.Add(requested);
        var target = installed.FirstOrDefault(p => p.Id == requested?.Id)
                     ?? installed.FirstOrDefault(p => p.Id == _launchOptionsRunner?.Id)
                     ?? installed.FirstOrDefault(p => p.Id == Selected?.Id)
                     ?? installed.FirstOrDefault();

        _loadingLaunchOptions = true;
        LaunchOptionsRunnerBox.ItemsSource = installed;
        LaunchOptionsRunnerBox.SelectedItem = target;
        _loadingLaunchOptions = false;

        var enabled = target != null;
        LaunchOptionsRunnerBox.IsEnabled = LaunchOptionsArgsBox.IsEnabled = enabled;
        AddEnvRowButton.IsEnabled = PasteEnvListButton.IsEnabled = RemoveAllEnvRowsButton.IsEnabled = enabled;

        if (target == null)
        {
            _launchOptionsRunner = null;
            _loadingLaunchOptions = true;
            ClearEnvRows();
            LaunchOptionsArgsBox.Text = "";
            _loadingLaunchOptions = false;
            UpdateEnvRowsEmptyText();
            SetLaunchOptionsStatus("No runners are installed yet. Install one on the Launch page first.", SecondaryInkBrush);
            return;
        }

        ShowLaunchOptions(target);
    }

    /// <summary>Loads one runner's saved launch options into the editor.</summary>
    private void ShowLaunchOptions(RunnerProfile profile)
    {
        _launchOptionsRunner = profile;
        var options = _launchStore.Get(profile.Id);

        _loadingLaunchOptions = true;
        ClearEnvRows();
        if (options != null)
            foreach (var (name, value) in options.Env) AddEnvRow(name, value);
        LaunchOptionsArgsBox.Text = options?.ExtraArgs ?? "";
        _loadingLaunchOptions = false;

        UpdateEnvRowsEmptyText();
        if (_launchStore.LoadProblem is { } problem)
            SetLaunchOptionsStatus(problem, StatusWarnBrush);
        else
            SetLaunchOptionsStatus(DescribeLaunchOptions(options), SecondaryInkBrush);
    }

    /// <summary>The gear on a runner card: opens Settings with that runner's launch options (or Custom Runner settings).</summary>
    private void OpenRunnerSettings_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: RunnerProfile profile }) return;
        e.Handled = true;

        if (IsCustomId(profile.Id))
        {
            if (SettingsNavButton.IsChecked != true) SettingsNavButton.IsChecked = true;
            CustomRunnersExpander.IsExpanded = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => CustomRunnerCard.BringIntoView());
            return;
        }

        if (!RunnerInstalled(profile))
        {
            Log($"{profile.Name} is not installed yet. Install it to give it launch options.");
            return;
        }

        FlushLaunchOptionsSave();
        _launchOptionsTarget = profile;   // the editor switches to it when it next loads

        if (SettingsNavButton.IsChecked == true) LoadLaunchOptionsEditor();
        else SettingsNavButton.IsChecked = true;   // Nav_Checked loads the editor
        RunnerSettingsExpander.IsExpanded = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => LaunchOptionsCard.BringIntoView());
    }

    private void LaunchOptionsRunner_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loadingLaunchOptions || LaunchOptionsRunnerBox.SelectedItem is not RunnerProfile profile) return;
        if (profile.Id == _launchOptionsRunner?.Id) return;
        FlushLaunchOptionsSave();   // the previous runner's last edit is saved before switching
        ShowLaunchOptions(profile);
    }

    private EnvVarRow AddEnvRow(string name = "", string value = "")
    {
        var row = new EnvVarRow { Name = name, Value = value };
        row.PropertyChanged += EnvRow_PropertyChanged;
        _envRows.Add(row);
        UpdateEnvRowsEmptyText();
        return row;
    }

    private void ClearEnvRows()
    {
        foreach (var row in _envRows) row.PropertyChanged -= EnvRow_PropertyChanged;
        _envRows.Clear();
    }

    private void UpdateEnvRowsEmptyText()
    {
        var empty = _envRows.Count == 0;
        LaunchEnvEmptyText.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        LaunchEnvHeader.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
    }

    private void EnvRow_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EnvVarRow.Name) or nameof(EnvVarRow.Value)) ScheduleLaunchOptionsSave();
    }

    private void LaunchOptionsArgs_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        ScheduleLaunchOptionsSave();

    private void AddEnvRow_Click(object sender, RoutedEventArgs e) => AddEnvRow();

    private void RemoveEnvRow_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: EnvVarRow row }) return;
        row.PropertyChanged -= EnvRow_PropertyChanged;
        _envRows.Remove(row);
        UpdateEnvRowsEmptyText();
        ScheduleLaunchOptionsSave();
    }

    private void RemoveAllEnvRows_Click(object sender, RoutedEventArgs e)
    {
        if (_launchOptionsRunner is not { } profile || _envRows.Count == 0) return;
        var answer = LocBox.Show(this, $"Remove all {_envRows.Count} environment variable(s) for {profile.Name}?",
            "Remove all variables", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;
        ClearEnvRows();
        UpdateEnvRowsEmptyText();
        ScheduleLaunchOptionsSave();
    }

    /// <summary>Adds NAME=value lines from the clipboard; a name that already has a row gets the new value.</summary>
    private void PasteEnvList_Click(object sender, RoutedEventArgs e)
    {
        string text;
        try { text = Clipboard.GetText(); }
        catch { text = ""; }

        var env = LaunchOptionsService.ParseEnv(text, out var errors);
        if (env.Count == 0)
        {
            SetLaunchOptionsStatus("Nothing to paste: copy lines like NAME=value first.", StatusErrBrush);
            return;
        }

        // Drop empty rows left from "Add variable" so the pasted list is not split by blanks.
        foreach (var blank in _envRows.Where(r => r.Name.Trim() == "" && r.Value.Trim() == "").ToList())
        {
            blank.PropertyChanged -= EnvRow_PropertyChanged;
            _envRows.Remove(blank);
        }

        foreach (var (name, value) in env)
        {
            var existing = _envRows.FirstOrDefault(r => string.Equals(r.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));
            if (existing != null) existing.Value = value;
            else AddEnvRow(name, value);
        }

        UpdateEnvRowsEmptyText();
        FlushLaunchOptionsSave(force: true);
        if (errors.Count > 0)
            SetLaunchOptionsStatus(LaunchOptionsStatusText.Text + $" Skipped {errors.Count} line(s). {errors[0]}", StatusWarnBrush);
    }

    /// <summary>Copies the variables as NAME=value lines (what Paste list reads), plus the extra arguments as a comment.</summary>
    private void CopyEnvList_Click(object sender, RoutedEventArgs e)
    {
        var rows = _envRows.Where(r => r.Name.Trim() != "").ToList();
        var args = LaunchOptionsArgsBox.Text.Trim();
        if (rows.Count == 0 && args == "")
        {
            SetLaunchOptionsStatus("Nothing to copy yet.", SecondaryInkBrush);
            return;
        }

        var sb = new System.Text.StringBuilder();
        if (_launchOptionsRunner != null) sb.Append("# ").Append(_launchOptionsRunner.Name).AppendLine(" launch options");
        if (args != "") sb.Append("# Extra arguments: ").AppendLine(args);
        foreach (var row in rows) sb.Append(row.Name.Trim()).Append('=').AppendLine(row.Value);

        try
        {
            Clipboard.SetText(sb.ToString());
            SetLaunchOptionsStatus($"Copied {rows.Count} variable(s) to the clipboard.", StatusOkBrush);
        }
        catch (Exception ex)
        {
            SetLaunchOptionsStatus("Could not copy: " + ex.Message, StatusErrBrush);
        }
    }

    /// <summary>Saves shortly after the last change, so typing does not write the file on every key.</summary>
    private void ScheduleLaunchOptionsSave()
    {
        if (_loadingLaunchOptions || _launchOptionsRunner == null) return;
        if (_launchOptionsSaveTimer == null)
        {
            _launchOptionsSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _launchOptionsSaveTimer.Tick += (_, _) => FlushLaunchOptionsSave(force: true);
        }
        _launchOptionsSaveTimer.Stop();
        _launchOptionsSaveTimer.Start();
    }

    /// <summary>Saves now if a save is waiting (or always, with <paramref name="force"/>).</summary>
    private void FlushLaunchOptionsSave(bool force = false)
    {
        var pending = _launchOptionsSaveTimer?.IsEnabled == true;
        _launchOptionsSaveTimer?.Stop();
        if (pending || force) SaveLaunchOptions();
    }

    /// <summary>
    /// Saves the rows that are valid. A row with a missing, invalid or repeated name is marked and left out,
    /// and the status line says why. A fully empty row is ignored.
    /// </summary>
    private void SaveLaunchOptions()
    {
        if (_launchOptionsRunner is not { } profile) return;

        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var problems = 0;
        string? firstProblem = null;
        for (var i = 0; i < _envRows.Count; i++)
        {
            var row = _envRows[i];
            var name = row.Name.Trim();
            var value = row.Value;   // used exactly as typed: spaces can matter in a value

            if (name == "" && value.Trim() == "") { row.Error = null; continue; }
            if (name == "") row.Error = "Add a name.";
            else if (!LaunchOptionsService.IsValidName(name)) row.Error = "A name cannot contain =.";
            else if (env.ContainsKey(name)) row.Error = "This name is already in a row above.";
            else if (LaunchOptionsService.CheckValue(value) is { } valueProblem) row.Error = valueProblem;
            else { env[name] = value; row.Error = null; continue; }

            problems++;
            firstProblem ??= $"Row {i + 1}: {row.Error}";
        }

        var options = new RunnerLaunchOptions { Env = env, ExtraArgs = LaunchOptionsArgsBox.Text.Trim() };
        _launchStore.Set(profile.Id, options);
        if (_launchStore.Save() is { } saveError)
        {
            SetLaunchOptionsStatus("Not saved: " + saveError, StatusErrBrush);
            return;
        }

        var saved = "Saved. " + DescribeLaunchOptions(options);
        if (_launchStore.TakeNotice() is { } notice)
            SetLaunchOptionsStatus($"{saved} {notice}", StatusWarnBrush);
        else if (problems > 0)
            SetLaunchOptionsStatus($"{saved} {problems} row(s) skipped. {firstProblem}", StatusWarnBrush);
        else
            SetLaunchOptionsStatus(saved, StatusOkBrush);
    }

    private static string DescribeLaunchOptions(RunnerLaunchOptions? options)
    {
        if (options is not { IsEmpty: false }) return "No launch options. It starts normally.";
        var text = $"{options.Env.Count} variable(s)";
        if (!string.IsNullOrWhiteSpace(options.ExtraArgs)) text += $", arguments: {options.ExtraArgs.Trim()}";
        return text + ".";
    }

    private void SetLaunchOptionsStatus(string text, Brush color)
    {
        LaunchOptionsStatusText.Text = text;
        LaunchOptionsStatusText.Foreground = color;
    }

    private sealed record RunnerStorageItem(RunnerProfile? Profile, string Name, string SizeText, bool CanDelete, string Location = "");

    private async void RefreshStorage_Click(object sender, RoutedEventArgs e) => await RefreshStorageAsync();

    private async Task RefreshStorageAsync()
    {
        var cacheDir = RunnerService.PipelineCacheDir;
        PipelineCachePathText.Text = cacheDir;

        var (cacheBytes, items) = await Task.Run(() =>
        {
            var cBytes = RunnerService.GetDirectorySize(cacheDir);
            var list = _profiles.Select(p =>
            {
                var dir = RunnerService.SourceDir(p);
                var bytes = RunnerService.GetDirectorySize(dir);
                var exists = Directory.Exists(dir);
                return new RunnerStorageItem(
                    p,
                    p.Name,
                    exists ? RunnerService.FormatBytes(bytes) : "Not installed",
                    exists);
            }).ToList();
            // CNF is not a profile: its row shows the folder and can't be deleted from here.
            var cnfBytes = RunnerService.GetDirectorySize(CnfFolderPath);
            list.Add(new RunnerStorageItem(
                null,
                "CNF",
                Directory.Exists(CnfFolderPath) ? RunnerService.FormatBytes(cnfBytes) : "Not installed",
                false,
                "%LOCALAPPDATA%\\CNF-Larp"));
            return (cBytes, list);
        });

        PipelineCacheSizeText.Text = Directory.Exists(cacheDir) ? RunnerService.FormatBytes(cacheBytes) : "0 B";
        DeletePipelineCacheButton.IsEnabled = Directory.Exists(cacheDir);
        RunnerStorageList.ItemsSource = items;

        var darnerCache = DarnerCacheDir;
        var darnerBytes = await Task.Run(() => RunnerService.GetDirectorySize(darnerCache));
        DarnerCachePathText.Text = darnerCache;
        DarnerCacheSizeText.Text = Directory.Exists(darnerCache) ? RunnerService.FormatBytes(darnerBytes) : "0 B";
        DeleteDarnerCacheButton.IsEnabled = Directory.Exists(darnerCache);

        var cnfCache = CnfCacheDir;
        var cnfCacheBytes = await Task.Run(() => RunnerService.GetDirectorySize(cnfCache));
        CnfCachePathText.Text = cnfCache;
        CnfCacheSizeText.Text = Directory.Exists(cnfCache) ? RunnerService.FormatBytes(cnfCacheBytes) : "0 B";
        DeleteCnfCacheButton.IsEnabled = Directory.Exists(cnfCache);
    }

    /// <summary>%LOCALAPPDATA%\CNF-Larp\cache: the shared cache folder of CNF.</summary>
    private static string CnfCacheDir => Path.Combine(CnfFolderPath, "cache");

    private async void DeleteCnfCache_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await Task.Run(() => RunnerService.DeleteDirectorySafe(CnfCacheDir));
            await RefreshStorageAsync();
        }
        catch (Exception ex)
        {
            LocBox.Show("Failed to delete the CNF cache: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>%LOCALAPPDATA%\darner\cache: the shared cache folder inside the Darner folder.</summary>
    private static string DarnerCacheDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "darner", "cache");

    private async void DeleteDarnerCache_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await Task.Run(() => RunnerService.DeleteDirectorySafe(DarnerCacheDir));
            await RefreshStorageAsync();
        }
        catch (Exception ex)
        {
            LocBox.Show("Failed to delete Darner cache: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void DeletePipelineCache_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await Task.Run(() => RunnerService.DeleteDirectorySafe(RunnerService.PipelineCacheDir));
            await RefreshStorageAsync();
        }
        catch (Exception ex)
        {
            LocBox.Show("Failed to delete pipeline cache: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void DeleteRunner_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: RunnerProfile profile }) return;
        try
        {
            await Task.Run(() => RunnerService.DeleteDirectorySafe(RunnerService.SourceDir(profile)));
            _config.InstalledVersions.Remove(profile.Id);
            _configService.Save(_config);

            // Show it as not installed right away: card colour, its launch-options gear, and the Launch Options list.
            SyncCardInstallState(profile, installed: false);
            LoadLaunchOptionsEditor();

            await RefreshStorageAsync();
            await RefreshVersionAsync();
            await CheckAllRunnersHealthAsync();   // also refreshes anything else that counts installed runners
        }
        catch (Exception ex)
        {
            LocBox.Show($"Failed to delete {profile.Name}: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
    }

    private void PortRefresh_Click(object sender, RoutedEventArgs e) => _ = LoadPortStatusAsync();

    private async Task LoadPortStatusAsync()
    {
        var report = await _portStatus.FetchAsync();
        PortUpdatedText.Text = report.UpdatedAt;
        PortLeaderNameText.Text = "Modo Offline Blindado — Consultas remotas desativadas";
        PortOverallScoreText.Text = "OFFLINE";
        PortOverallProgressBar.Value = 0;
        PortTop3Text.Text = "Sem tráfego de rede externo";
        PortRaceList.ItemsSource = report.Race;
    }

    private void PortReport_Click(object sender, RoutedEventArgs e) =>
        LocBox.Show(this, "Modo Offline Blindado: links externos desativados.", "Hive Queen", MessageBoxButton.OK, MessageBoxImage.Information);

    private void PortRepo_Click(object sender, RoutedEventArgs e) { }

    private void CheckLauncherUpdate_Click(object sender, RoutedEventArgs e)
    {
        SetUpdateIndicator(false);
        LauncherUpdateStatusText.Text = $"v{LauncherUpdateService.CurrentVersionString} — ZERO AUTO-UPDATE (Modo Offline Blindado)";
        LauncherUpdateStatusText.Foreground = StatusOkBrush;
    }

    private void OpenRelease_Click(object sender, RoutedEventArgs e) { }

    private void UpdateHomeSecurityStatus()
    {
        if (HomeSecurityStatusText == null) return;
        var manifest = SecurityService.LoadManifest();
        var darnerStatus = manifest.TryGetValue("darner", out var d) ? d.Sha256[..12] + "..." : "inicializa no 1º build/uso";
        var cnfStatus = manifest.TryGetValue("cnf-larp", out var c) ? c.Sha256[..12] + "..." : "inicializa no 1º build/uso";
        HomeSecurityStatusText.Text =
            $"OFFLINE BLINDADO · ZERO AUTO-UPDATE · SHA-256 ATIVO\n" +
            $"Manifesto: {SecurityService.ManifestPath}";

        if (HomeDarnerStatusText != null)
        {
            HomeDarnerStatusText.Text = NvidiaInstalled
                ? $"Pronto: {NvidiaExe}\nSHA-256 pinned: {darnerStatus}"
                : $"darner.exe não encontrado. Compile em {_config.DarnerSourceDir}.";
        }
        if (HomeCnfStatusText != null)
        {
            HomeCnfStatusText.Text = CnfInstalled
                ? $"Pronto: {CnfExePath}\nSHA-256 pinned: {cnfStatus}"
                : $"larp.exe não encontrado. Compile em {_config.CnfSourceDir}.";
        }
    }

    private void OpenInspector_Click(object sender, RoutedEventArgs e)
    {
        if (InspectorNavButton != null) InspectorNavButton.IsChecked = true;
    }

    private void OpenDarnerNav_Click(object sender, RoutedEventArgs e)
    {
        if (NvidiaNavButton != null) NvidiaNavButton.IsChecked = true;
    }

    private void OpenCnfNav_Click(object sender, RoutedEventArgs e)
    {
        if (CnfNavButton != null) CnfNavButton.IsChecked = true;
    }

    private void OpenSettingsNav_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsNavButton != null) SettingsNavButton.IsChecked = true;
    }

    private void HomePlayDarner_Click(object sender, RoutedEventArgs e)
    {
        if (NvidiaNavButton != null) NvidiaNavButton.IsChecked = true;
        if (!NvidiaInstalled)
        {
            LocBox.Show(this, "darner.exe não encontrado. Use 'Compilar Localmente & Registrar SHA-256' primeiro.", "Darner — Hive Queen", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        NvidiaFramegen_Click(sender, e);
    }

    private void HomePlayCnfX_Click(object sender, RoutedEventArgs e)
    {
        if (CnfNavButton != null) CnfNavButton.IsChecked = true;
        if (!CnfInstalled)
        {
            LocBox.Show(this, "larp.exe não encontrado. Use 'Compilar Localmente & Registrar SHA-256' primeiro.", "CNF — Hive Queen", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        CnfPlayX_Click(sender, e);
    }

    private void HomePlayCnfS_Click(object sender, RoutedEventArgs e)
    {
        if (CnfNavButton != null) CnfNavButton.IsChecked = true;
        if (!CnfInstalled)
        {
            LocBox.Show(this, "larp.exe não encontrado. Use 'Compilar Localmente & Registrar SHA-256' primeiro.", "CNF — Hive Queen", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        CnfPlayS_Click(sender, e);
    }

    private bool _languageInit;

    private void Language_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_languageInit || !IsLoaded || LanguageBox.SelectedItem is not System.Windows.Controls.ComboBoxItem { Tag: string language }) return;
        _config.Language = language;
        _configService.Save(_config);
        Localizer.SetLanguage(language);
        UpdateRecommendedText();
        if (!CnfSaveOpenButton.IsEnabled)
        {
            CnfSavePathBox.Text = Localizer.T("Not found yet. Start CNF once so its data\\TITLE_ID\\saves folder is created, then press Refresh.");
            CnfSavePathBox.FlowDirection = Localizer.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        }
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

    private void ReviewBeforeBuild_Changed(object sender, RoutedEventArgs e)
    {
        var enabled = ReviewBeforeBuildToggle.IsChecked == true;
        if (_config.ReviewBeforeBuild == enabled) return;   // set at startup
        _config.ReviewBeforeBuild = enabled;
        _configService.Save(_config);
        ApplyReviewBeforeBuild();
        _ = RefreshVersionAsync();
    }

    /// <summary>
    /// Off: one "Install / Update" button (download and build). On: "Update Source" (download only)
    /// and "Build" (build the downloaded source only), so new runner code can be checked in between.
    /// </summary>
    private void ApplyReviewBeforeBuild()
    {
        var review = _config.ReviewBeforeBuild;
        ReviewBeforeBuildToggle.Content = review ? "Review Before Build: ON" : "Review Before Build: OFF";
        UpdateSourceButton.Visibility = review ? Visibility.Visible : Visibility.Collapsed;
        InstallButton.Content = review ? "⚙  Build" : "Install / Update";
        InstallButton.ToolTip = review ? "Build the source that is already downloaded. The source is not updated." : null;
        UpdateRunnerLegendAndButtons(Selected);
    }

    /// <summary>One line of the Runners card: the runner's name, its address and the page it opens.</summary>
    private sealed record RunnerLink(string Name, string Description, string Url);

    /// <summary>Local hardened repositories and configured Custom Runners.</summary>
    private List<RunnerLink> BuildRunnerLinks()
    {
        var links = new List<RunnerLink>
        {
            new("Darner (Hive Queen Hardened)", _config.DarnerSourceDir, _config.DarnerSourceDir),
            new("CNF-Larp (Hive Queen Hardened)", _config.CnfSourceDir, _config.CnfSourceDir),
            new("Hive Queen Launcher", Paths.ResolveOriginPath("HiveQueen-Launcher"), Paths.ResolveOriginPath("HiveQueen-Launcher"))
        };
        foreach (var p in _profiles.Where(p => p.IsCustom))
        {
            var url = (p.GitUrl ?? "").Trim();
            links.Add(new RunnerLink(p.Name, url.Length == 0 ? "No repository set yet." : url, url));
        }
        return links;
    }

    private void RunnersExpander_Expanded(object sender, RoutedEventArgs e) =>
        RunnersDirectoryList.ItemsSource = BuildRunnerLinks();

    private void OpenRunnerGithub_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: RunnerLink link }) return;
        var target = link.Url.Trim();
        if (string.IsNullOrWhiteSpace(target))
        {
            LocBox.Show("No path or URL is set for this runner yet.", "Runners", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (Directory.Exists(target))
        {
            OpenFolder(target);
            return;
        }
        LocBox.Show("Modo Offline Blindado: abertura automática de URLs externas desativada.\nAlvo: " + target, "Runners", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>
    /// Keeps a runner card in step with what is on disk after an install or delete (its colour and its
    /// launch-options gear). Only the installed / not installed change is made: any other state the
    /// startup health check set (an update, a broken repository) is left as it is.
    /// </summary>
    private void SyncCardInstallState(RunnerProfile profile, bool installed, bool updateAvailable = false, bool checkedUpstream = false)
    {
        var before = profile.HealthState;
        if (!installed && before != RunnerHealthState.NotInstalled && before != RunnerHealthState.Broken)
            profile.HealthState = RunnerHealthState.NotInstalled;
        else if (installed && before == RunnerHealthState.NotInstalled)
            profile.HealthState = updateAvailable ? RunnerHealthState.UpdateAvailable : RunnerHealthState.UpToDate;
        else if (installed && checkedUpstream && before == RunnerHealthState.UpdateAvailable && !updateAvailable)
            profile.HealthState = RunnerHealthState.UpToDate;   // it was updated: the yellow card turns green again

        if (profile.HealthState != before && Selected?.Id == profile.Id) UpdateRunnerLegendAndButtons(profile);
    }

    private async Task<bool> CanCheckRunnerUpdatesAsync()
    {
        if (_gitAvailability is null || _gitAvailability.IsCompleted)
            _gitAvailability = DependencyService.IsCommandAvailableAsync("git.exe");

        var available = await _gitAvailability;
        if (!available && !_reportedMissingGit)
            Log("[!] Git is unavailable. Install Git or add it to PATH, then reopen Hive Queen Launcher to check for runner updates.");

        _reportedMissingGit = !available;
        return available;
    }

    /// <summary>Shows the installed version and whether a newer one exists upstream.</summary>
    private async Task RefreshVersionAsync()
    {
        var ticket = ++_refreshCounter;   // ignore results if the selection changed meanwhile

        if (Selected is not { } profile)
        {
            VersionText.Text = "Emulator version: -";
            SetStatus("", SecondaryInkBrush);
            return;
        }

        try
        {
            var gitAvailable = await CanCheckRunnerUpdatesAsync();
            if (ticket != _refreshCounter) return;
            if (!gitAvailable)
            {
                VersionText.Text = RunnerInstalled(profile)
                    ? "Emulator version: " + (BuiltVersion(profile) ?? "unknown")
                    : "Emulator version: not installed";
                SetStatus("Git is unavailable", SecondaryInkBrush);
                return;
            }

            if (!RunnerInstalled(profile))
            {
                var source = await _runners.GetSourceVersionAsync(profile);
                if (ticket != _refreshCounter) return;
                if (source != "")
                {
                    VersionText.Text = $"Source: {source} · not built yet";
                    SetStatus("Downloaded, not built", StatusWarnBrush);
                }
                else
                {
                    VersionText.Text = "Emulator version: not installed";
                    SetStatus("Not installed", SecondaryInkBrush);
                }
                SyncCardInstallState(profile, installed: false);
                return;
            }

            var version = await _runners.GetInstalledVersionAsync(profile);
            if (ticket != _refreshCounter) return;
            var built = BuiltVersion(profile);
            var needsBuild = built != null && version != "" && !string.Equals(built, version, StringComparison.OrdinalIgnoreCase);
            VersionText.Text = needsBuild
                ? $"Source: {version} · built: {built}"
                : "Emulator version: " + (version == "" ? "unknown" : version);
            SetStatus("Checking for updates...", SecondaryInkBrush);

            var status = await _runners.CheckForUpdateAsync(profile);
            if (ticket != _refreshCounter) return;
            SyncCardInstallState(profile, installed: true,
                updateAvailable: status == UpdateStatus.UpdateAvailable || needsBuild,
                checkedUpstream: status != UpdateStatus.Unknown);

            switch (status)
            {
                case UpdateStatus.UpToDate when needsBuild:
                    SetStatus("Source newer than build", StatusWarnBrush);
                    break;
                case UpdateStatus.UpToDate:
                    SetStatus("Up to date", StatusOkBrush);
                    break;
                case UpdateStatus.UpdateAvailable:
                    SetStatus("New update available", StatusWarnBrush);
                    break;
                default:
                    SetStatus("Could not check for updates", SecondaryInkBrush);
                    break;
            }
        }
        catch
        {
            if (ticket == _refreshCounter) SetStatus("Could not check for updates", SecondaryInkBrush);
        }
    }

    /// <summary>The short revision this runner was last built from, or null if the launcher does not know.</summary>
    private string? BuiltVersion(RunnerProfile profile) =>
        _config.InstalledVersions.TryGetValue(profile.Id, out var v) && !string.IsNullOrWhiteSpace(v) ? v : null;

    private bool IsMissingCustomUrl(RunnerProfile? profile) =>
        profile != null &&
        IsCustomId(profile.Id) &&
        string.IsNullOrWhiteSpace(CustomUrl(profile.Id));

    private void SetBusy(bool busy)
    {
        var isBroken = Selected?.HealthState == RunnerHealthState.Broken;
        var missingCustom = IsMissingCustomUrl(Selected);
        UpdateSourceButton.IsEnabled = !busy && !isBroken && !missingCustom;
        InstallButton.IsEnabled = !busy && !isBroken && !missingCustom;
        LaunchButton.IsEnabled = !busy && !missingCustom;
        RunnerBox.IsEnabled = !busy;
        Progress.IsIndeterminate = busy;
        UpdateLeilaButtons();
    }

    /// <summary>Switches the Launch button between "Launch Game" and "Stop Game" and locks the rest of the UI.</summary>
    private void SetLaunchUi(bool active)
    {
        var isBroken = Selected?.HealthState == RunnerHealthState.Broken;
        var missingCustom = IsMissingCustomUrl(Selected);
        LaunchButton.Content = active ? "■  Stop Game" : "▶  Launch Game";
        LaunchButton.IsEnabled = active || !missingCustom;   // while active this is the Stop button, so it must stay clickable
        UpdateSourceButton.IsEnabled = !active && !isBroken && !missingCustom;
        InstallButton.IsEnabled = !active && !isBroken && !missingCustom;
        RunnerBox.IsEnabled = !active;
        Progress.IsIndeterminate = active;
        UpdateLeilaButtons();
    }

    private void EndLaunch(CancellationTokenSource cts)
    {
        if (!ReferenceEquals(_launchCts, cts)) return;   // already ended
        _launchCts = null;
        _launchProfile = null;
        _runningProcess = null;
        SetLogInputSender(null);
        cts.Dispose();
        SetLaunchUi(false);
    }

    /// <summary>
    /// Works at any time after Launch was clicked: while the game runs.
    /// Stops the game and any leftover process of the runner's exe (e.g. darner.exe).
    /// </summary>
    private void StopGame()
    {
        var cts = _launchCts;
        var profile = _launchProfile;
        if (cts == null) return;

        Log("Stopping...");
        LaunchButton.IsEnabled = false;   // prevent double clicks until the launch has fully ended

        try { cts.Cancel(); } catch (ObjectDisposedException) { }

        try { _runningProcess?.Kill(entireProcessTree: true); }
        catch { /* already exited */ }

        if (profile != null)
        {
            var killed = RunnerService.KillRunnerProcesses(profile);
            if (killed > 0) Log($"Closed {killed} background {profile.Name} process(es).");
        }

        Log("Stopped.");
        EndLaunch(cts);
    }

    private async Task CheckAllRunnersHealthAsync()
    {
        if (!await CanCheckRunnerUpdatesAsync()) return;

        var tasks = _launchProfiles.Select(async p =>
        {
            var state = await _runners.CheckHealthAsync(p);
            // Source already updated but not built yet: show it like an update (yellow).
            if (state == RunnerHealthState.UpToDate && BuiltVersion(p) is { } built)
            {
                var source = await _runners.GetSourceVersionAsync(p);
                if (source != "" && !string.Equals(source, built, StringComparison.OrdinalIgnoreCase))
                    state = RunnerHealthState.UpdateAvailable;
            }
            Dispatcher.Invoke(() =>
            {
                p.HealthState = state;
                if (Selected?.Id == p.Id)
                    UpdateRunnerLegendAndButtons(p);
            });
        });
        await Task.WhenAll(tasks);
    }

    private void UpdateRunnerLegendAndButtons(RunnerProfile? profile)
    {
        if (profile == null)
        {
            RunnerColorLegendText.Text = "Please select a runner";
            UpdateSourceButton.IsEnabled = false;
            InstallButton.IsEnabled = false;
            return;
        }

        var review = _config.ReviewBeforeBuild;
        RunnerColorLegendText.Text = profile.HealthState switch
        {
            RunnerHealthState.UpToDate => "Green: Runner is installed and up to date.",
            RunnerHealthState.Broken => "Red: Runner repository was deleted or is no longer working.",
            RunnerHealthState.UpdateAvailable => review
                ? "Yellow: New source upstream (Update Source), or downloaded but not built yet (Build)."
                : "Yellow: Runner is installed, but an update is available.",
            _ => review ? "Black: Runner is not built yet." : "Black: Runner is not installed yet."
        };

        var missingCustom = IsMissingCustomUrl(profile);
        var enabled = profile.HealthState != RunnerHealthState.Broken && !Progress.IsIndeterminate && !missingCustom;
        UpdateSourceButton.IsEnabled = enabled;
        InstallButton.IsEnabled = enabled;
        LaunchButton.IsEnabled = !Progress.IsIndeterminate && !missingCustom;
    }

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = Localizer.T("Select the game folder") };
        if (dlg.ShowDialog() == true)
        {
            GameFolderBox.Text = _config.GameFolder = dlg.FolderName;
            _configService.Save(_config);
            UpdateMissingPathsBanner();
        }
    }

    private void BrowseExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = Localizer.T("Select the game exe (Game.exe)"),
            Filter = Localizer.T("Game executable (*.exe)") + "|*.exe|" + Localizer.T("All files") + "|*.*"
        };
        if (!string.IsNullOrWhiteSpace(_config.GameFolder) && Directory.Exists(_config.GameFolder))
            dlg.InitialDirectory = _config.GameFolder;

        if (dlg.ShowDialog() == true)
        {
            GameExeBox.Text = _config.GameExe = dlg.FileName;

            // Convenience: if no folder was chosen yet, use the exe's folder.
            if (string.IsNullOrWhiteSpace(_config.GameFolder))
                GameFolderBox.Text = _config.GameFolder = Path.GetDirectoryName(dlg.FileName) ?? "";

            _configService.Save(_config);
            UpdateMissingPathsBanner();
        }
    }

    private async void UpdateSource_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } profile) return;
        SetBusy(true);
        try
        {
            var ok = await _runners.UpdateSourceAsync(profile, Log);
            _config.SelectedRunnerId = profile.Id;
            _configService.Save(_config);
            if (!ok) Log("Source update did not finish. Check the messages above.");

            await RefreshVersionAsync();
            await CheckAllRunnersHealthAsync();
        }
        catch (Exception ex)
        {
            Log("ERROR: " + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>"Install / Update" (download and build), or "Build" (build only) with Review Before Build on.</summary>
    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } profile) return;
        if (IsLeila(profile)) { LeilaInstallLast_Click(sender, e); return; }
        SetBusy(true);
        try
        {
            if (!_config.ReviewBeforeBuild)
            {
                var updated = await _runners.UpdateSourceAsync(profile, Log, reviewStep: false);
                if (!updated)
                {
                    Log("Setup did not finish while updating source.");
                    return;
                }
            }

            var sourceDir = RunnerService.SourceDir(profile);
            var (proceed, breachCount) = await SecurityService.RunPreBuildBreachGateAsync(this, sourceDir, Log, showGreenDialog: true);
            if (!proceed)
            {
                Log(breachCount > 0
                    ? $"[BLOQUEADO] Compilação abortada por {breachCount} brecha(s) detectada(s) em {sourceDir}."
                    : "Compilação cancelada pelo usuário.");
                return;
            }

            var ok = await _runners.BuildAsync(profile, _config, Log);
            _config.SelectedRunnerId = profile.Id;
            _configService.Save(_config);

            if (ok)
            {
                var runnerExe = RunnerService.ExePath(profile);
                if (File.Exists(runnerExe))
                {
                    var shaderDir = Path.Combine(sourceDir, "target", "shader-replace");
                    var commit = await SecurityService.TryReadGitCommitAsync(sourceDir);
                    var sha = SecurityService.RegisterCompiledBinary($"runner-{profile.Id}", runnerExe, sourceDir, Directory.Exists(shaderDir) ? shaderDir : null, commit, breachCount);
                    Log($"[SHA-256] Registrado em security-manifest.json ({commit ?? "local"}): {sha}");
                }
                Log("Done. You can launch the game now.");
                if (!string.IsNullOrWhiteSpace(profile.Notes)) Log("NOTE: " + profile.Notes);
            }
            else
            {
                Log("Setup did not finish. Check the messages above.");
            }

            await RefreshVersionAsync();
            await CheckAllRunnersHealthAsync();   // recolours the cards (yellow -> green after an update)
        }
        catch (Exception ex)
        {
            Log("ERROR: " + ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void Launch_Click(object sender, RoutedEventArgs e)
    {
        // The button is "Stop Game" from the first moment of the launch.
        if (_launchCts != null)
        {
            StopGame();
            return;
        }

        if (Selected is not { } profile) return;
        FlushLaunchOptionsSave();

        if (IsLeila(profile))
        {
            if (!LeilaInstalled) { Log("Click 'Install last' first."); return; }
            LaunchLeila(profile);
            return;
        }

        if (!RunnerInstalled(profile))
        {
            Log(_config.ReviewBeforeBuild ? "Click 'Update Source', then 'Build' first." : "Click 'Install / Update' first.");
            return;
        }
        if (string.IsNullOrWhiteSpace(_config.GameFolder) || string.IsNullOrWhiteSpace(_config.GameExe))
        {
            UpdateMissingPathsBanner();
            Log("Game Folder and Game Exe are not selected. Please select them in Settings.");
            return;
        }

        var folder = Path.GetFullPath(_config.GameFolder).TrimEnd('\\') + "\\";
        var exe = Path.GetFullPath(_config.GameExe);
        if (!exe.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
        {
            Log("The game exe must be inside the selected game folder.");
            return;
        }

        var runnerExe = RunnerService.ExePath(profile);
        if (!SecurityService.VerifyBinaryBeforeLaunch(this, $"runner-{profile.Id}", runnerExe, "local-runner", Log))
            return;
        if (!SecurityService.ScanThirdPartyBinariesAndWarn(this, _config.GameFolder, Path.GetDirectoryName(runnerExe), Log))
            return;

        // Tell the player what changed before the game starts; Cancel keeps the game from starting.
        var notice = LocBox.Show(
            "Before the game starts:\n\n" +
            "• The Pipeline option no longer exists. The game already collects its cache while you play. " +
            "By the second or third time you play, the pipelines are built.\n\n" +
            "• The Xbox Series S / X option does not work with some runners. If you get a black screen or a crash, " +
            "try the other Xbox Series version.\n\n" +
            "• Using each runner's recommended settings is advised. You can see the recommended settings and what " +
            "they do in Settings.",
            "Before you launch", MessageBoxButton.OKCancel, MessageBoxImage.Information);
        if (notice != MessageBoxResult.OK) return;

        var cts = new CancellationTokenSource();
        _launchCts = cts;
        _launchProfile = profile;
        SetLaunchUi(true);

        try
        {
            var options = _launchStore.Get(profile.Id);
            var process = await _launcher.Launch(
                profile, _config.GameFolder, _config.GameExe, Log,
                onExited: () =>
                {
                    try { Dispatcher.Invoke(() => EndLaunch(cts)); }
                    catch { /* the window is closing */ }
                },
                ct: cts.Token,
                options: options,
                consoleMode: SelectedConsoleMode,
                gpu: SelectedGpu,
                useRecommended: _config.UseRecommended);

            // Stop was clicked just as the game process was being started: close it right away.
            if (!ReferenceEquals(_launchCts, cts))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* already exited */ }
                return;
            }

            _runningProcess = process;
            // The log's input box writes to the game's input.
            SetLogInputSender(text =>
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.StandardInput.WriteLine(text);
                        process.StandardInput.Flush();
                    }
                }
                catch { /* the game has exited */ }
            });
            Log("Started.");
        }
        catch (OperationCanceledException)
        {
            // Stop Game: StopGame() has already cleaned up and logged.
            EndLaunch(cts);
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(_launchCts, cts)) Log("ERROR: " + ex.Message);
            EndLaunch(cts);
        }
    }

    private Action<string>? _sendLogInput;

    private void SetLogInputSender(Action<string>? sender)
    {
        _sendLogInput = sender;
        Dispatcher.Invoke(() =>
        {
            if (sender != null)
                LogInputBox?.Focus();
        });
    }

    private void LogInputBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter)
        {
            e.Handled = true;
            SendCurrentLogInput();
        }
    }

    private void LogInputSend_Click(object sender, RoutedEventArgs e) => SendCurrentLogInput();

    private void SendCurrentLogInput()
    {
        if (LogInputBox == null) return;
        var text = LogInputBox.Text;
        LogInputBox.Clear();
        Log($"> {text}");
        if (_sendLogInput != null) _sendLogInput(text);
        else Log("(Nothing is running that can receive this.)");
    }

}
