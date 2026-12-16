// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HiveQueen.Models;
using HiveQueen.Services;
using Microsoft.Win32;

namespace HiveQueen;

/// <summary>
/// Community Hub, 5-Star Ratings, Opt-In Hardware Matcher, .hqpreset Import/Export,
/// In-Game FPS Overlay &amp; INI Inspection/Staging, and In-App Community Submission Modal.
/// </summary>
public partial class MainWindow
{
    public sealed class CommunityPresetItem
    {
        public HardwarePresetEntry Entry { get; }
        public int SimilarityScore { get; }

        public CommunityPresetItem(HardwarePresetEntry entry, int similarityScore)
        {
            Entry = entry;
            SimilarityScore = similarityScore;
        }

        public string HardwareHeadline => Entry.HardwareHeadline;
        public string PortDisplayName => string.IsNullOrWhiteSpace(Entry.PortDisplayName) ? Entry.PortSlug : Entry.PortDisplayName;
        public string Title => Entry.Title;
        public string ConsoleBadge => Entry.ConsoleBadge;
        public string Resolution => Entry.Resolution;
        public string CreatorBadge => Entry.CreatorBadge;
        public string StarDisplay => Entry.StarDisplay;
        public string UsedDisplay => Entry.UsedDisplay;
        public string FpsBadgeNative => Entry.FpsBadgeNative;
        public string FpsBadgeUpscaled => Entry.FpsBadgeUpscaled;
        public string SpecsSubline => Entry.SpecsSubline;
        public string Notes => string.IsNullOrWhiteSpace(Entry.Notes)
            ? Localizer.T("No additional notes.")
            : Entry.Notes;
        public bool IsVerifiedBaseline => Entry.IsVerifiedBaseline;
        public bool HasSimilarityBadge => SimilarityScore > 0;
        public string SimilarityBadgeText => string.Format(Localizer.T("{0}% Match"), SimilarityScore);

        public Brush CreatorForeground => Entry.CreatorMode switch
        {
            "x" or "github" => CommunityCyanCreatorBrush,
            "hivelab" => CommunityGoldCreatorBrush,
            _ => SecondaryInkBrush
        };
    }

    private static readonly Brush CommunityCyanCreatorBrush = MakeFrozenBrush(0x38, 0xBD, 0xF8);
    private static readonly Brush CommunityGoldCreatorBrush = MakeFrozenBrush(0xFD, 0xE0, 0x47);
    private static readonly Brush StarActiveBgBrush = MakeFrozenBrush(0x36, 0x26, 0x0A);
    private static readonly Brush StarActiveBorderBrush = MakeFrozenBrush(0xF5, 0x9E, 0x0B);
    private static readonly Brush StarActiveFgBrush = MakeFrozenBrush(0xFD, 0xE0, 0x47);
    private static readonly Brush StarDimBgBrush = MakeFrozenBrush(0x15, 0x1C, 0x2B);
    private static readonly Brush StarDimBorderBrush = MakeFrozenBrush(0x33, 0x41, 0x55);
    private static readonly Brush StarDimFgBrush = MakeFrozenBrush(0x64, 0x74, 0x8B);

    private HardwareRigInfo? _detectedUserRig;
    private bool _communityUiInit;
    private bool _communitySyncBusy;
    private bool _rigUiUpdating;
    private bool _settingsIdentityUpdating;
    private bool _fpsOverlayUpdating;

    private int _submitFpsStars = 5;
    private int _submitStabStars = 5;
    private int _submitVisStars = 5;
    private int _submitInputStars = 5;
    private Dictionary<string, string> _submitIniSettings = new(StringComparer.OrdinalIgnoreCase);

    private void InitCommunityUi()
    {
        if (_communityUiInit) return;
        _communityUiInit = true;

        CommunityHubService.LoadCachedOrSeed();
        PopulateCommunityPortSelectors();
        if (CommunityConsoleFilterBox is { SelectedIndex: < 0, Items.Count: > 0 }) CommunityConsoleFilterBox.SelectedIndex = 0;
        if (CommunityResFilterBox is { SelectedIndex: < 0, Items.Count: > 0 }) CommunityResFilterBox.SelectedIndex = 0;
        if (CommunityGpuFilterBox is { SelectedIndex: < 0, Items.Count: > 0 }) CommunityGpuFilterBox.SelectedIndex = 0;
        if (CommunitySortBox is { SelectedIndex: < 0, Items.Count: > 0 }) CommunitySortBox.SelectedIndex = 0;
        LoadSettingsInterfaceAndIdentityUi();
        RefreshSidebarIdentity();
        RefreshCommunityUi();
        RefreshAllRatingBadges();
    }

    private void PopulateCommunityPortSelectors()
    {
        var items = new List<(string Slug, string Name)>
        {
            (Paths.HiveQueenLarpSlug, "HiveQueen-Larp")
        };

        foreach (var p in PortWatchService.GetPorts())
        {
            if (p.IsQuarantined || PortWatchService.IsQuarantinedSlug(p.Slug)) continue;
            if (items.Any(i => string.Equals(i.Slug, p.Slug, StringComparison.OrdinalIgnoreCase))) continue;
            items.Add((p.Slug, p.Name));
        }

        if (CommunityPortFilterBox != null)
        {
            var currentTag = GetSelectedComboTag(CommunityPortFilterBox) ?? "all";
            CommunityPortFilterBox.Items.Clear();
            CommunityPortFilterBox.Items.Add(new ComboBoxItem { Tag = "all", Content = Localizer.T("All Builds") });
            foreach (var (slug, name) in items)
                CommunityPortFilterBox.Items.Add(new ComboBoxItem { Tag = slug, Content = name });
            SelectComboByTag(CommunityPortFilterBox, currentTag);
        }

        if (SubmitPortBox != null)
        {
            var currentTag = GetSelectedComboTag(SubmitPortBox) ?? Paths.HiveQueenLarpSlug;
            SubmitPortBox.Items.Clear();
            foreach (var (slug, name) in items)
                SubmitPortBox.Items.Add(new ComboBoxItem { Tag = slug, Content = name });
            SelectComboByTag(SubmitPortBox, currentTag);
        }
    }

    private static string? GetSelectedComboTag(ComboBox? box) =>
        (box?.SelectedItem as ComboBoxItem)?.Tag as string;

    private static void SelectComboByTag(ComboBox? box, string tag)
    {
        if (box == null || box.Items.Count == 0) return;
        for (var i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is ComboBoxItem item &&
                string.Equals(item.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                box.SelectedIndex = i;
                return;
            }
        }
        box.SelectedIndex = 0;
    }

    private void RefreshCommunityUi()
    {
        if (CommunityPresetsList == null) return;

        var db = CommunityHubService.LoadCachedOrSeed();
        if (CommunitySidebarBadgeText != null)
            CommunitySidebarBadgeText.Text = db.Presets.Count.ToString();

        if (CommunitySyncStatusText != null)
            CommunitySyncStatusText.Text = string.Format(
                Localizer.T("Sync status: {0} · {1} preset(s) available offline"),
                CommunityHubService.LastSyncedLabel,
                db.Presets.Count);

        var search = CommunitySearchBox?.Text?.Trim();
        var portSlug = GetSelectedComboTag(CommunityPortFilterBox);
        if (string.Equals(portSlug, "all", StringComparison.OrdinalIgnoreCase)) portSlug = null;

        var consoleMode = GetSelectedComboTag(CommunityConsoleFilterBox);
        if (string.Equals(consoleMode, "all", StringComparison.OrdinalIgnoreCase)) consoleMode = null;

        var resolution = GetSelectedComboTag(CommunityResFilterBox);
        if (string.Equals(resolution, "all", StringComparison.OrdinalIgnoreCase)) resolution = null;

        var gpuVendor = GetSelectedComboTag(CommunityGpuFilterBox);
        if (string.Equals(gpuVendor, "all", StringComparison.OrdinalIgnoreCase)) gpuVendor = null;

        var sortBy = GetSelectedComboTag(CommunitySortBox) ?? "stars";
        var matchRig = CommunityMatchMyPcToggle?.IsChecked == true ? _detectedUserRig : null;

        var filtered = CommunityHubService.QueryPresets(
            searchQuery: search,
            portSlug: portSlug,
            consoleMode: consoleMode,
            resolution: resolution,
            gpuVendor: gpuVendor,
            matchRig: matchRig ?? (sortBy == "match" ? _detectedUserRig : null),
            sortBy: sortBy);

        var cards = filtered.Select(p =>
        {
            var score = _detectedUserRig != null
                ? HardwareProbeService.ComputeRigSimilarityScore(_detectedUserRig, p)
                : 0;
            return new CommunityPresetItem(p, score);
        }).ToList();

        CommunityPresetsList.ItemsSource = cards;

        if (CommunityEmptyState != null)
            CommunityEmptyState.Visibility = cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (CommunityResultCountText != null)
            CommunityResultCountText.Text = string.Format(Localizer.T("{0} preset(s) found"), cards.Count);

        if (CommunitySearchPlaceholder != null)
            CommunitySearchPlaceholder.Visibility = string.IsNullOrEmpty(CommunitySearchBox?.Text)
                ? Visibility.Visible
                : Visibility.Collapsed;
    }

    private void RefreshAllRatingBadges()
    {
        var larpSummary = CommunityHubService.GetRatingForPort(Paths.HiveQueenLarpSlug);
        var victorySummary = CommunityHubService.GetRatingForPort(Paths.HiveQueenVictorySlug);
        var darnerSummary = CommunityHubService.GetRatingForPort(PortWatchService.DarnerSlug);

        if (CnfNavButton != null)
        {
            CnfNavButton.ApplyTemplate();
            if (CnfNavButton.Template?.FindName("CnfSidebarStarText", CnfNavButton) is TextBlock cnfStarText)
                cnfStarText.Text = larpSummary.StarBadgeText;
        }
        if (VictorySidebarStarText != null)
            VictorySidebarStarText.Text = victorySummary.StarBadgeText;
        if (DarnerSidebarStarText != null)
            DarnerSidebarStarText.Text = darnerSummary.StarBadgeText;

        if (HomeVictoryStarText != null)
            HomeVictoryStarText.Text = string.IsNullOrEmpty(victorySummary.VoteCountText)
                ? victorySummary.StarBadgeText
                : $"{victorySummary.StarBadgeText} {victorySummary.VoteCountText}";

        if (HomeLarpStarText != null)
            HomeLarpStarText.Text = string.IsNullOrEmpty(larpSummary.VoteCountText)
                ? larpSummary.StarBadgeText
                : $"{larpSummary.StarBadgeText} {larpSummary.VoteCountText}";

        if (HomeDarnerStarText != null)
            HomeDarnerStarText.Text = string.IsNullOrEmpty(darnerSummary.VoteCountText)
                ? darnerSummary.StarBadgeText
                : $"{darnerSummary.StarBadgeText} {darnerSummary.VoteCountText}";

        foreach (var item in _portWatchNavItems)
            item.NotifyRatingChanged();
        foreach (var item in _homePortWatchTopItems)
            item.NotifyRatingChanged();

        var db = CommunityHubService.LoadCachedOrSeed();
        if (CommunitySidebarBadgeText != null)
            CommunitySidebarBadgeText.Text = db.Presets.Count.ToString();

        RefreshCnfRatingAndConfigCard();
        if (_selectedPortWatch != null)
            RefreshPortWatchRatingAndConfigCard(_selectedPortWatch);
    }

    private void RefreshCnfRatingAndConfigCard()
    {
        if (CnfRatingScoreText == null) return;

        var summary = CommunityHubService.GetRatingForPort(Paths.HiveQueenLarpSlug);
        CnfRatingScoreText.Text = summary.FullRatingLine;
        CnfRatingFpsText.Text = summary.VoteCount > 0
            ? $"FPS {summary.AvgFps:0.0}"
            : "FPS —";
        CnfRatingStabText.Text = summary.VoteCount > 0
            ? $"{Localizer.T("Stability")} {summary.AvgStability:0.0}"
            : $"{Localizer.T("Stability")} —";
        CnfRatingVisText.Text = summary.VoteCount > 0
            ? $"{Localizer.T("Visual")} {summary.AvgVisual:0.0}"
            : $"{Localizer.T("Visual")} —";
        CnfRatingInputText.Text = summary.VoteCount > 0
            ? $"Input {summary.AvgInput:0.0}"
            : "Input —";

        var cfgStatus = PortSettingsService.InspectPortConfig(Paths.HiveQueenLarpSlug, CnfFolderPath, _config);
        if (CnfInGameHintText != null)
            CnfInGameHintText.Text = cfgStatus.InGameShortcutsLabel;

        _fpsOverlayUpdating = true;
        try
        {
            if (CnfFpsOverlayCheckBox != null)
                CnfFpsOverlayCheckBox.IsChecked = cfgStatus.FpsOverlayEnabled;
        }
        finally
        {
            _fpsOverlayUpdating = false;
        }

        if (CnfIniStatusText != null)
        {
            if (cfgStatus.HasStagedPreset)
                CnfIniStatusText.Text = Localizer.T("Staged preset queued for next launch");
            else if (cfgStatus.HasFirstRunConfig)
                CnfIniStatusText.Text = string.Format(Localizer.T("{0}: ready"), Path.GetFileName(cfgStatus.ConfigFilePath));
            else
                CnfIniStatusText.Text = Localizer.T("settings.ini pending 1st launch");
        }
    }

    private void RefreshPortWatchRatingAndConfigCard(PortWatchEntry entry)
    {
        if (PwRatingCard == null) return;

        if (entry.IsQuarantined)
        {
            PwRatingCard.Visibility = Visibility.Collapsed;
            return;
        }

        PwRatingCard.Visibility = Visibility.Visible;
        var summary = CommunityHubService.GetRatingForPort(entry.Slug);

        PwRatingScoreText.Text = summary.FullRatingLine;
        PwRatingFpsText.Text = summary.VoteCount > 0
            ? $"FPS {summary.AvgFps:0.0}"
            : "FPS —";
        PwRatingStabText.Text = summary.VoteCount > 0
            ? $"{Localizer.T("Stability")} {summary.AvgStability:0.0}"
            : $"{Localizer.T("Stability")} —";
        PwRatingVisText.Text = summary.VoteCount > 0
            ? $"{Localizer.T("Visual")} {summary.AvgVisual:0.0}"
            : $"{Localizer.T("Visual")} —";
        PwRatingInputText.Text = summary.VoteCount > 0
            ? $"Input {summary.AvgInput:0.0}"
            : "Input —";

        var cfgStatus = PortSettingsService.InspectPortConfig(entry.Slug, entry.IsolatedInstallDir, _config);
        if (PwInGameHintText != null)
            PwInGameHintText.Text = cfgStatus.InGameShortcutsLabel;

        _fpsOverlayUpdating = true;
        try
        {
            if (PwFpsOverlayCheckBox != null)
                PwFpsOverlayCheckBox.IsChecked = cfgStatus.FpsOverlayEnabled;
        }
        finally
        {
            _fpsOverlayUpdating = false;
        }

        if (PwIniStatusText != null)
        {
            if (cfgStatus.HasStagedPreset)
                PwIniStatusText.Text = Localizer.T("Staged preset queued for next launch");
            else if (cfgStatus.HasFirstRunConfig)
                PwIniStatusText.Text = string.Format(Localizer.T("{0}: ready"), Path.GetFileName(cfgStatus.ConfigFilePath));
            else
                PwIniStatusText.Text = Localizer.T("Config pending 1st launch");
        }
    }

    private void OpenCommunityFilteredToPort(string portSlug)
    {
        PopulateCommunityPortSelectors();
        SelectComboByTag(CommunityPortFilterBox, portSlug);
        if (CommunityNavButton != null)
            CommunityNavButton.IsChecked = true;
        RefreshCommunityUi();
    }

    private void HomeLarpPresets_Click(object sender, RoutedEventArgs e) =>
        OpenCommunityFilteredToPort(Paths.HiveQueenLarpSlug);

    private void HomeVictoryPresets_Click(object sender, RoutedEventArgs e) =>
        OpenCommunityFilteredToPort(Paths.HiveQueenVictorySlug);

    private void HomeDarnerPresets_Click(object sender, RoutedEventArgs e) =>
        OpenCommunityFilteredToPort(PortWatchService.DarnerSlug);

    private void HomePortWatchPresets_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Button { Tag: PortWatchEntry entry })
            OpenCommunityFilteredToPort(entry.Slug);
    }

    private void CnfRateBuild_Click(object sender, RoutedEventArgs e) =>
        OpenCommunitySubmitModal(Paths.HiveQueenLarpSlug, loadCurrentIni: false);

    private void CnfShareConfig_Click(object sender, RoutedEventArgs e) =>
        OpenCommunitySubmitModal(Paths.HiveQueenLarpSlug, loadCurrentIni: true);

    private void PwRateBuild_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPortWatch != null && !_selectedPortWatch.IsQuarantined)
            OpenCommunitySubmitModal(_selectedPortWatch.Slug, loadCurrentIni: false);
    }

    private void PwViewPresets_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPortWatch != null)
            OpenCommunityFilteredToPort(_selectedPortWatch.Slug);
    }

    private void PwShareConfig_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPortWatch != null && !_selectedPortWatch.IsQuarantined)
            OpenCommunitySubmitModal(_selectedPortWatch.Slug, loadCurrentIni: true);
    }

    private void CnfSmartPerf_Click(object sender, RoutedEventArgs e) =>
        ApplySmartPresetForPort(Paths.HiveQueenLarpSlug, "HiveQueen-Larp", CnfFolderPath, SmartPresetProfile.Performance);

    private void CnfSmartBalanced_Click(object sender, RoutedEventArgs e) =>
        ApplySmartPresetForPort(Paths.HiveQueenLarpSlug, "HiveQueen-Larp", CnfFolderPath, SmartPresetProfile.Balanced);

    private void CnfSmartQuality_Click(object sender, RoutedEventArgs e) =>
        ApplySmartPresetForPort(Paths.HiveQueenLarpSlug, "HiveQueen-Larp", CnfFolderPath, SmartPresetProfile.Quality);

    private void PwSmartPerf_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPortWatch != null)
            ApplySmartPresetForPort(_selectedPortWatch.Slug, _selectedPortWatch.Name, _selectedPortWatch.IsolatedInstallDir, SmartPresetProfile.Performance);
    }

    private void PwSmartBalanced_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPortWatch != null)
            ApplySmartPresetForPort(_selectedPortWatch.Slug, _selectedPortWatch.Name, _selectedPortWatch.IsolatedInstallDir, SmartPresetProfile.Balanced);
    }

    private void PwSmartQuality_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPortWatch != null)
            ApplySmartPresetForPort(_selectedPortWatch.Slug, _selectedPortWatch.Name, _selectedPortWatch.IsolatedInstallDir, SmartPresetProfile.Quality);
    }

    private void ApplySmartPresetForPort(string portSlug, string displayName, string installDir, SmartPresetProfile profile)
    {
        if (PortWatchService.IsQuarantinedSlug(portSlug))
        {
            LocBox.Show(this, Localizer.T("Blocked: cannot apply presets to a quarantined build."), "Hive Queen", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var plan = SmartPresetEngineService.BuildRecommendedPreset(portSlug, displayName, profile, _detectedUserRig);
        _detectedUserRig = plan.Rig;

        var ask = LocBox.Show(
            this,
            $"{plan.HumanSummary}\n\n" +
            string.Format(Localizer.T("Apply these {0} optimized settings to {1} now? (Creates automatic .hq.bak backup)"), plan.Preset.IniSettings.Count, displayName),
            Localizer.T("1-Click Smart Hardware Preset"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (ask != MessageBoxResult.Yes) return;

        var (ok, msg) = PortSettingsService.ApplyPresetToPort(portSlug, installDir, plan.Preset);
        if (ok)
        {
            if (string.Equals(CommunityHubService.NormalizePortSlug(portSlug), Paths.HiveQueenLarpSlug, StringComparison.OrdinalIgnoreCase))
            {
                LoadCnfSettings();
                RefreshCnfRatingAndConfigCard();
            }
            else if (_selectedPortWatch != null)
            {
                RefreshPortWatchRatingAndConfigCard(_selectedPortWatch);
            }
        }

        LocBox.Show(this, msg, Localizer.T("1-Click Smart Hardware Preset"), MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void CnfFpsOverlay_Changed(object sender, RoutedEventArgs e)
    {
        if (_fpsOverlayUpdating || !IsLoaded) return;
        var enabled = CnfFpsOverlayCheckBox?.IsChecked == true;
        var (ok, msg) = PortSettingsService.SetInGameFpsOverlay(Paths.HiveQueenLarpSlug, CnfFolderPath, _config, enabled);
        _configService.Save(_config);
        CnfLog($"[FPS-OVERLAY] {msg}");
        if (!ok)
            LocBox.Show(this, msg, "HiveQueen-Larp", MessageBoxButton.OK, MessageBoxImage.Warning);
        RefreshAllRatingBadges();
    }

    private void PwFpsOverlay_Changed(object sender, RoutedEventArgs e)
    {
        if (_fpsOverlayUpdating || !IsLoaded || _selectedPortWatch == null) return;
        var enabled = PwFpsOverlayCheckBox?.IsChecked == true;
        var (ok, msg) = PortSettingsService.SetInGameFpsOverlay(_selectedPortWatch.Slug, _selectedPortWatch.IsolatedInstallDir, _config, enabled);
        _configService.Save(_config);
        PwLog($"[FPS-OVERLAY] {msg}");
        if (!ok)
            LocBox.Show(this, msg, _selectedPortWatch.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
        RefreshAllRatingBadges();
    }

    private void CnfEditExportConfig_Click(object sender, RoutedEventArgs e)
    {
        if (CnfSettingsExpander != null)
        {
            CnfSettingsExpander.IsExpanded = true;
            CnfSettingsExpander.BringIntoView();
        }
        LoadCnfSettings();
        EditOrExportPortConfig(Paths.HiveQueenLarpSlug, "HiveQueen-Larp", CnfFolderPath);
    }

    private void PwEditExportConfig_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPortWatch == null || _selectedPortWatch.IsQuarantined) return;
        EditOrExportPortConfig(_selectedPortWatch.Slug, _selectedPortWatch.Name, _selectedPortWatch.IsolatedInstallDir);
    }

    private void EditOrExportPortConfig(string portSlug, string displayName, string installDir)
    {
        var st = PortSettingsService.InspectPortConfig(portSlug, installDir, _config);
        if (!st.HasFirstRunConfig)
        {
            LocBox.Show(
                this,
                string.Format(Localizer.T("First-run config file not created yet for {0}. Launch the game once or apply a community preset (it will be staged automatically)."), displayName),
                displayName,
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var choice = LocBox.Show(
            this,
            string.Format(Localizer.T("Config found: {0}\n\n• Click [Yes] to export this config as a shareable .hqpreset file.\n• Click [No] to open the config file folder.\n• Click [Cancel] to close."), st.ConfigFilePath),
            $"{displayName} — Config",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question);

        if (choice == MessageBoxResult.Yes)
        {
            var ini = PortSettingsService.ReadCurrentIniValues(portSlug, installDir);
            var preset = new HardwarePresetEntry
            {
                Id = $"local-{portSlug}-{DateTime.UtcNow:yyyyMMddHHmmss}",
                PortSlug = portSlug,
                PortDisplayName = displayName,
                Title = $"{displayName} — Local Config",
                CpuModel = _detectedUserRig?.CpuModel ?? "Custom CPU",
                GpuModel = _detectedUserRig?.GpuModel ?? "Custom GPU",
                GpuVendor = _detectedUserRig?.GpuVendor ?? "Unknown",
                VramGb = _detectedUserRig?.VramGb ?? 8,
                RamGb = _detectedUserRig?.RamGb ?? 16,
                ConsoleMode = "series-x",
                Resolution = ini.TryGetValue("resolution", out var res) && !string.IsNullOrWhiteSpace(res) ? res : "2560x1440",
                UpscalerSummary = ini.TryGetValue("upscaler", out var up) ? up.ToUpperInvariant() : "Custom",
                CreatorMode = _config.CommunityCreatorMode,
                CreatorHandle = _config.CommunityCreatorHandle,
                IniSettings = ini,
                UpdatedAtUtc = DateTime.UtcNow
            };
            ExportPresetWithDialog(preset);
        }
        else if (choice == MessageBoxResult.No)
        {
            var dir = Path.GetDirectoryName(st.ConfigFilePath);
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                OpenFolder(dir);
        }
    }

    // ---- CommunityView Filter & Hardware Rig Handlers ----

    private void CommunityDetectHardware_Click(object sender, RoutedEventArgs e)
    {
        var rig = HardwareProbeService.DetectLocalHardwareOptIn();
        _detectedUserRig = rig;
        BindDetectedRigBanner(rig);
        if (CommunityMatchMyPcToggle != null)
            CommunityMatchMyPcToggle.IsChecked = true;
        SelectComboByTag(CommunitySortBox, "match");
        RefreshCommunityUi();
    }

    private void BindDetectedRigBanner(HardwareRigInfo rig)
    {
        if (CommunityRigBanner == null) return;
        _rigUiUpdating = true;
        try
        {
            CommunityRigBanner.Visibility = Visibility.Visible;
            if (CommunityRigCpuBox != null) CommunityRigCpuBox.Text = rig.CpuModel;
            if (CommunityRigGpuBox != null) CommunityRigGpuBox.Text = rig.GpuModel;
            SelectComboByTag(CommunityRigVendorBox, rig.GpuVendor);
            if (CommunityRigVramBox != null) CommunityRigVramBox.Text = rig.VramGb.ToString();
            if (CommunityRigRamBox != null) CommunityRigRamBox.Text = rig.RamGb.ToString();
        }
        finally
        {
            _rigUiUpdating = false;
        }
    }

    private void SyncEditedRigFromBanner()
    {
        if (_rigUiUpdating || _detectedUserRig == null) return;
        _ = int.TryParse(CommunityRigVramBox?.Text, out var vram);
        _ = int.TryParse(CommunityRigRamBox?.Text, out var ram);
        var cpu = (CommunityRigCpuBox?.Text ?? "").Trim();
        var gpu = (CommunityRigGpuBox?.Text ?? "").Trim();
        var vendor = GetSelectedComboTag(CommunityRigVendorBox) ?? "Unknown";

        _detectedUserRig = new HardwareRigInfo
        {
            CpuModel = cpu,
            GpuModel = gpu,
            GpuVendor = vendor,
            VramGb = Math.Max(0, vram),
            RamGb = Math.Max(0, ram),
            SummaryLine = $"{cpu} + {gpu} ({vram} GB VRAM / {ram} GB RAM)"
        };
        RefreshCommunityUi();
    }

    private void CommunityRigField_Changed(object sender, RoutedEventArgs e) => SyncEditedRigFromBanner();

    private void CommunityRigVendor_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_rigUiUpdating && IsLoaded)
            SyncEditedRigFromBanner();
    }

    private void CommunityClearRig_Click(object sender, RoutedEventArgs e)
    {
        _detectedUserRig = null;
        if (CommunityRigBanner != null) CommunityRigBanner.Visibility = Visibility.Collapsed;
        if (CommunityMatchMyPcToggle != null) CommunityMatchMyPcToggle.IsChecked = false;
        if (string.Equals(GetSelectedComboTag(CommunitySortBox), "match", StringComparison.OrdinalIgnoreCase))
            SelectComboByTag(CommunitySortBox, "stars");
        RefreshCommunityUi();
    }

    private void CommunitySearchBox_TextChanged(object sender, TextChangedEventArgs e) =>
        RefreshCommunityUi();

    private void CommunityFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
            RefreshCommunityUi();
    }

    private void CommunityResetFilters_Click(object sender, RoutedEventArgs e)
    {
        if (CommunitySearchBox != null) CommunitySearchBox.Text = "";
        SelectComboByTag(CommunityPortFilterBox, "all");
        SelectComboByTag(CommunityConsoleFilterBox, "all");
        SelectComboByTag(CommunityResFilterBox, "all");
        SelectComboByTag(CommunityGpuFilterBox, "all");
        if (CommunityMatchMyPcToggle != null) CommunityMatchMyPcToggle.IsChecked = false;
        SelectComboByTag(CommunitySortBox, "stars");
        RefreshCommunityUi();
    }

    private async void CommunitySyncGitHub_Click(object sender, RoutedEventArgs e) =>
        await SyncCommunityAndPortWatchAsync(includePortWatch: false, showFeedback: true);

    private async Task SyncCommunityAndPortWatchAsync(bool includePortWatch, bool showFeedback)
    {
        if (_communitySyncBusy) return;
        _communitySyncBusy = true;
        if (CommunitySyncGitHubButton != null) CommunitySyncGitHubButton.IsEnabled = false;
        if (CommunitySyncStatusText != null)
            CommunitySyncStatusText.Text = Localizer.T("Syncing community database from GitHub...");
        try
        {
            var (ok, msg, _) = await CommunityHubService.RefreshFromGitHubAsync();
            if (includePortWatch)
            {
                var (pwOk, ports, pwMsg) = await PortWatchService.RefreshManuallyAsync();
                PopulatePortWatchItems(ports);
                if (_selectedPortWatch != null)
                {
                    var updated = PortWatchService.GetBySlug(_selectedPortWatch.Slug);
                    if (updated != null)
                    {
                        _selectedPortWatch = updated;
                        BindPortWatchDetail(updated);
                    }
                }
                PwLog($"[PORTWATCH] {pwMsg}");
                if (!pwOk && showFeedback)
                    msg = $"{msg}\nPortWatch: {pwMsg}";
            }

            PopulateCommunityPortSelectors();
            RefreshCommunityUi();
            RefreshAllRatingBadges();

            if (showFeedback)
            {
                LocBox.Show(
                    this,
                    msg,
                    Localizer.T("Community & Presets"),
                    MessageBoxButton.OK,
                    ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
        }
        finally
        {
            _communitySyncBusy = false;
            if (CommunitySyncGitHubButton != null) CommunitySyncGitHubButton.IsEnabled = true;
        }
    }

    private void CommunityImportPreset_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = Localizer.T("Import Community Preset (.hqpreset)"),
            Filter = "HiveQueen Preset (*.hqpreset;*.json)|*.hqpreset;*.json",
            CheckFileExists = true
        };
        if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FileName)) return;

        var (ok, msg, preset) = CommunityHubService.ImportPresetFile(dlg.FileName);
        if (!ok || preset == null)
        {
            LocBox.Show(this, msg, Localizer.T("Import .hqpreset"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var (savedOk, saveMsg, _) = CommunityHubService.SubmitPreset(preset, optionalRating: null, prepareGitHubIssue: false);
        RefreshCommunityUi();
        RefreshAllRatingBadges();
        LocBox.Show(
            this,
            savedOk ? string.Format(Localizer.T("Preset '{0}' imported and saved locally!"), preset.Title) : saveMsg,
            Localizer.T("Import .hqpreset"),
            MessageBoxButton.OK,
            savedOk ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void CommunityApplyPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: HardwarePresetEntry entry }) return;
        var (slug, installDir, displayName) = ResolvePortInstallTarget(entry.PortSlug);

        if (PortWatchService.IsQuarantinedSlug(slug))
        {
            LocBox.Show(this, Localizer.T("Blocked: this port is under security quarantine."), displayName, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var (ok, msg) = PortSettingsService.ApplyPresetToPort(slug, installDir, entry);
        if (ok)
        {
            CommunityHubService.RecordPresetApplied(entry.Id);
            if (string.Equals(slug, Paths.HiveQueenLarpSlug, StringComparison.OrdinalIgnoreCase))
                LoadCnfSettings();
            RefreshCommunityUi();
            RefreshAllRatingBadges();
        }

        LocBox.Show(
            this,
            msg,
            $"{displayName} — {entry.Title}",
            MessageBoxButton.OK,
            ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void CommunityInspectIni_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: HardwarePresetEntry entry }) return;
        var sb = new StringBuilder();
        sb.AppendLine($"{entry.Title}");
        sb.AppendLine($"{entry.HardwareHeadline} · {entry.ConsoleBadge} · {entry.Resolution}");
        sb.AppendLine($"{entry.FpsBadgeNative} | {entry.FpsBadgeUpscaled}");
        sb.AppendLine();
        if (entry.IniSettings.Count == 0)
        {
            sb.AppendLine(Localizer.T("(No INI overrides stored in this preset.)"));
        }
        else
        {
            foreach (var kv in entry.IniSettings.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                sb.AppendLine($"{kv.Key} = {kv.Value}");
        }
        LocBox.Show(this, sb.ToString(), Localizer.T("Inspect INI"), MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void CommunityExportPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: HardwarePresetEntry entry }) return;
        ExportPresetWithDialog(entry);
    }

    private void ExportPresetWithDialog(HardwarePresetEntry entry)
    {
        var safeName = Paths.SanitizeSlug(string.IsNullOrWhiteSpace(entry.Title) ? entry.PortSlug : entry.Title);
        var dlg = new SaveFileDialog
        {
            Title = Localizer.T("Export Preset (.hqpreset)"),
            Filter = "HiveQueen Preset (*.hqpreset)|*.hqpreset|JSON (*.json)|*.json",
            FileName = $"{safeName}.hqpreset",
            DefaultExt = ".hqpreset"
        };
        if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FileName)) return;

        var (ok, msg) = CommunityHubService.ExportPresetFile(entry, dlg.FileName);
        LocBox.Show(this, msg, Localizer.T("Export .hqpreset"), MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private (string Slug, string InstallDir, string DisplayName) ResolvePortInstallTarget(string portSlug)
    {
        var norm = (portSlug ?? "").Trim().ToLowerInvariant();
        if (norm is "" or "cnf" or Paths.HiveQueenLarpSlug)
            return (Paths.HiveQueenLarpSlug, CnfFolderPath, "HiveQueen-Larp");

        var pw = PortWatchService.GetBySlug(norm);
        if (pw != null)
            return (pw.Slug, pw.IsolatedInstallDir, pw.Name);

        return (norm, Paths.GetPortInstallDir(norm), norm);
    }

    // ---- In-App CommunitySubmitModal ----

    private void CommunityOpenSubmit_Click(object sender, RoutedEventArgs e) =>
        OpenCommunitySubmitModal(null, loadCurrentIni: false);

    private void OpenCommunitySubmitModal(string? defaultPortSlug, bool loadCurrentIni)
    {
        if (CommunitySubmitModal == null) return;

        PopulateCommunityPortSelectors();
        if (!string.IsNullOrWhiteSpace(defaultPortSlug))
            SelectComboByTag(SubmitPortBox, defaultPortSlug);

        _submitFpsStars = 5;
        _submitStabStars = 5;
        _submitVisStars = 5;
        _submitInputStars = 5;
        UpdateSubmitStarsUi();

        if (SubmitCommentBox != null) SubmitCommentBox.Text = "";
        if (SubmitNotesBox != null) SubmitNotesBox.Text = "";
        if (SubmitIncludePresetCheck != null) SubmitIncludePresetCheck.IsChecked = true;
        if (SubmitPresetFieldsPanel != null) SubmitPresetFieldsPanel.Visibility = Visibility.Visible;

        SelectComboByTag(SubmitCreatorModeBox, _config.CommunityCreatorMode);
        if (SubmitCreatorHandleBox != null)
        {
            SubmitCreatorHandleBox.Text = _config.CommunityCreatorHandle;
            SubmitCreatorHandleBox.IsEnabled = !string.Equals(_config.CommunityCreatorMode, "anonymous", StringComparison.OrdinalIgnoreCase);
        }

        if (_detectedUserRig != null)
            ApplyRigToSubmitFields(_detectedUserRig);

        if (loadCurrentIni)
            LoadCurrentIniIntoSubmitModal();
        else
        {
            _submitIniSettings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            UpdateSubmitIniStatusLabel();
        }

        CommunitySubmitModal.Visibility = Visibility.Visible;
    }

    private void CommunityModalClose_Click(object sender, RoutedEventArgs e)
    {
        if (CommunitySubmitModal != null)
            CommunitySubmitModal.Visibility = Visibility.Collapsed;
    }

    private void SubmitPortBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CommunitySubmitModal?.Visibility != Visibility.Visible) return;
        UpdateSubmitIniStatusLabel();
    }

    private void SubmitStar_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;
        var parts = tag.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[1], out var val)) return;
        val = Math.Clamp(val, 1, 5);

        switch (parts[0])
        {
            case "fps": _submitFpsStars = val; break;
            case "stab": _submitStabStars = val; break;
            case "vis": _submitVisStars = val; break;
            case "input": _submitInputStars = val; break;
        }
        UpdateSubmitStarsUi();
    }

    private void UpdateSubmitStarsUi()
    {
        PaintStarRow(new[] { StarFps1, StarFps2, StarFps3, StarFps4, StarFps5 }, _submitFpsStars);
        PaintStarRow(new[] { StarStab1, StarStab2, StarStab3, StarStab4, StarStab5 }, _submitStabStars);
        PaintStarRow(new[] { StarVis1, StarVis2, StarVis3, StarVis4, StarVis5 }, _submitVisStars);
        PaintStarRow(new[] { StarInput1, StarInput2, StarInput3, StarInput4, StarInput5 }, _submitInputStars);

        var weighted = Math.Round(
            0.30 * _submitFpsStars + 0.30 * _submitStabStars + 0.25 * _submitVisStars + 0.15 * _submitInputStars, 2);
        if (SubmitWeightedScoreText != null)
            SubmitWeightedScoreText.Text = $"★ {weighted:0.00} / 5.0";
    }

    private static void PaintStarRow(Button?[] buttons, int count)
    {
        for (var i = 0; i < buttons.Length; i++)
        {
            var btn = buttons[i];
            if (btn == null) continue;
            var active = i < count;
            btn.Background = active ? StarActiveBgBrush : StarDimBgBrush;
            btn.BorderBrush = active ? StarActiveBorderBrush : StarDimBorderBrush;
            btn.Foreground = active ? StarActiveFgBrush : StarDimFgBrush;
        }
    }

    private void SubmitIncludePreset_Changed(object sender, RoutedEventArgs e)
    {
        if (SubmitPresetFieldsPanel != null)
            SubmitPresetFieldsPanel.Visibility = SubmitIncludePresetCheck?.IsChecked == true
                ? Visibility.Visible
                : Visibility.Collapsed;
    }

    private void SubmitDetectHardware_Click(object sender, RoutedEventArgs e)
    {
        var rig = HardwareProbeService.DetectLocalHardwareOptIn();
        _detectedUserRig = rig;
        BindDetectedRigBanner(rig);
        ApplyRigToSubmitFields(rig);
    }

    private void ApplyRigToSubmitFields(HardwareRigInfo rig)
    {
        if (SubmitCpuBox != null) SubmitCpuBox.Text = rig.CpuModel;
        if (SubmitGpuBox != null) SubmitGpuBox.Text = rig.GpuModel;
        SelectComboByTag(SubmitGpuVendorBox, rig.GpuVendor);
        if (SubmitVramBox != null) SubmitVramBox.Text = rig.VramGb.ToString();
        if (SubmitRamBox != null) SubmitRamBox.Text = rig.RamGb.ToString();
        if (SubmitTitleBox != null && string.IsNullOrWhiteSpace(SubmitTitleBox.Text))
        {
            var res = GetSelectedComboTag(SubmitResolutionBox) ?? "2560x1440";
            SubmitTitleBox.Text = $"{rig.GpuModel} · {res}";
        }
    }

    private void SubmitLoadCurrentIni_Click(object sender, RoutedEventArgs e) =>
        LoadCurrentIniIntoSubmitModal();

    private void LoadCurrentIniIntoSubmitModal()
    {
        var slug = GetSelectedComboTag(SubmitPortBox) ?? Paths.HiveQueenLarpSlug;
        var (_, installDir, _) = ResolvePortInstallTarget(slug);
        _submitIniSettings = PortSettingsService.ReadCurrentIniValues(slug, installDir);

        if (_submitIniSettings.TryGetValue("resolution", out var res) && !string.IsNullOrWhiteSpace(res))
            SelectComboByTag(SubmitResolutionBox, res);

        if (_submitIniSettings.TryGetValue("upscaler", out var up) && !string.IsNullOrWhiteSpace(up))
        {
            var upMode = _submitIniSettings.TryGetValue("upscaler_mode", out var m) ? m : "";
            var fg = _submitIniSettings.TryGetValue("frame_generation", out var f) ? f : "";
            var parts = new List<string> { up.ToUpperInvariant() };
            if (!string.IsNullOrWhiteSpace(upMode) && upMode != "default") parts.Add(upMode);
            if (!string.IsNullOrWhiteSpace(fg) && fg != "off" && fg != "default") parts.Add($"FG {fg}");
            if (SubmitUpscalerBox != null) SubmitUpscalerBox.Text = string.Join(" ", parts);
        }

        UpdateSubmitIniStatusLabel();
    }

    private void UpdateSubmitIniStatusLabel()
    {
        if (SubmitIniStatusText != null)
            SubmitIniStatusText.Text = string.Format(Localizer.T("{0} INI key(s) loaded"), _submitIniSettings.Count);
    }

    private void SubmitCreatorMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (SubmitCreatorHandleBox == null) return;
        var mode = GetSelectedComboTag(SubmitCreatorModeBox) ?? "anonymous";
        SubmitCreatorHandleBox.IsEnabled = !string.Equals(mode, "anonymous", StringComparison.OrdinalIgnoreCase);
    }

    private void SubmitSaveOffline_Click(object sender, RoutedEventArgs e) =>
        ProcessCommunitySubmission(publishToGitHub: false);

    private void SubmitPublishGitHub_Click(object sender, RoutedEventArgs e) =>
        ProcessCommunitySubmission(publishToGitHub: true);

    private void ProcessCommunitySubmission(bool publishToGitHub)
    {
        var slug = GetSelectedComboTag(SubmitPortBox) ?? Paths.HiveQueenLarpSlug;
        if (PortWatchService.IsQuarantinedSlug(slug))
        {
            LocBox.Show(this, Localizer.T("Blocked: this port is under security quarantine."), Localizer.T("Community & Presets"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var creatorMode = GetSelectedComboTag(SubmitCreatorModeBox) ?? "anonymous";
        var creatorHandle = creatorMode == "anonymous" ? "" : (SubmitCreatorHandleBox?.Text ?? "").Trim();

        // Persist default identity for convenience
        _config.CommunityCreatorMode = creatorMode;
        _config.CommunityCreatorHandle = creatorHandle;
        _configService.Save(_config);
        LoadSettingsInterfaceAndIdentityUi();
        RefreshSidebarIdentity();

        var rating = new BuildRatingSubmission
        {
            Id = $"rate-{Guid.NewGuid():N}"[..16],
            PortSlug = slug,
            CreatorMode = creatorMode,
            CreatorHandle = creatorHandle,
            FpsStars = _submitFpsStars,
            StabilityStars = _submitStabStars,
            VisualStars = _submitVisStars,
            InputStars = _submitInputStars,
            Comment = (SubmitCommentBox?.Text ?? "").Trim(),
            SubmittedAtUtc = DateTime.UtcNow
        };

        bool ok;
        string msg;
        string? issueUrl;

        if (SubmitIncludePresetCheck?.IsChecked == true)
        {
            var cpu = (SubmitCpuBox?.Text ?? "").Trim();
            var gpu = (SubmitGpuBox?.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(cpu) || string.IsNullOrWhiteSpace(gpu))
            {
                LocBox.Show(
                    this,
                    Localizer.T("Please fill in CPU and GPU (or click 'Fill Hardware from This PC'), or uncheck 'Include Hardware Preset' to submit rating only."),
                    Localizer.T("Community & Presets"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            _ = int.TryParse(SubmitVramBox?.Text, out var vram);
            _ = int.TryParse(SubmitRamBox?.Text, out var ram);
            _ = int.TryParse(SubmitFpsNativeBox?.Text, out var fpsNative);
            _ = int.TryParse(SubmitFpsUpscaledBox?.Text, out var fpsUpscaled);

            var (_, _, displayName) = ResolvePortInstallTarget(slug);
            var res = GetSelectedComboTag(SubmitResolutionBox) ?? "2560x1440";
            var title = (SubmitTitleBox?.Text ?? "").Trim();
            if (string.IsNullOrWhiteSpace(title))
                title = $"{gpu} · {res}";

            var preset = new HardwarePresetEntry
            {
                Id = $"usr-{slug}-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6]}",
                PortSlug = slug,
                PortDisplayName = displayName,
                Title = title,
                CpuModel = cpu,
                GpuModel = gpu,
                GpuVendor = GetSelectedComboTag(SubmitGpuVendorBox) ?? "Unknown",
                VramGb = Math.Clamp(vram <= 0 ? 8 : vram, 1, 128),
                RamGb = Math.Clamp(ram <= 0 ? 16 : ram, 4, 512),
                ConsoleMode = GetSelectedComboTag(SubmitConsoleBox) ?? "series-x",
                Resolution = res,
                UpscalerSummary = (SubmitUpscalerBox?.Text ?? "").Trim(),
                FpsNative = Math.Clamp(fpsNative, 0, 500),
                FpsUpscaled = Math.Clamp(fpsUpscaled, 0, 500),
                StarScore = rating.WeightedScore,
                VoteCount = 1,
                UsedCount = 1,
                CreatorMode = creatorMode,
                CreatorHandle = creatorHandle,
                Notes = (SubmitNotesBox?.Text ?? "").Trim(),
                IsVerifiedBaseline = false,
                IniSettings = new Dictionary<string, string>(_submitIniSettings, StringComparer.OrdinalIgnoreCase),
                UpdatedAtUtc = DateTime.UtcNow
            };

            (ok, msg, issueUrl) = CommunityHubService.SubmitPreset(preset, rating, publishToGitHub);
        }
        else
        {
            (ok, msg, issueUrl) = CommunityHubService.SubmitRating(rating, publishToGitHub);
        }

        if (!ok)
        {
            LocBox.Show(this, msg, Localizer.T("Community & Presets"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (CommunitySubmitModal != null)
            CommunitySubmitModal.Visibility = Visibility.Collapsed;

        RefreshCommunityUi();
        RefreshAllRatingBadges();

        if (publishToGitHub &&
            !string.IsNullOrWhiteSpace(issueUrl) &&
            Uri.TryCreate(issueUrl, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps &&
            string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                LocBox.Show(this, $"{msg}\n\n{ex.Message}", Localizer.T("Community & Presets"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }

        LocBox.Show(this, msg, Localizer.T("Community & Presets"), MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ---- SettingsView Interface / Animations & Identity ----

    private void LoadSettingsInterfaceAndIdentityUi()
    {
        _settingsIdentityUpdating = true;
        try
        {
            if (SettingsAnimationsCheckBox != null)
                SettingsAnimationsCheckBox.IsChecked = !_config.ReduceAnimations;
            SelectComboByTag(SettingsCreatorModeBox, _config.CommunityCreatorMode);
            if (SettingsCreatorHandleBox != null)
            {
                SettingsCreatorHandleBox.Text = _config.CommunityCreatorHandle;
                SettingsCreatorHandleBox.IsEnabled = !string.Equals(_config.CommunityCreatorMode, "anonymous", StringComparison.OrdinalIgnoreCase);
            }
        }
        finally
        {
            _settingsIdentityUpdating = false;
        }
    }

    private void SettingsAnimations_Changed(object sender, RoutedEventArgs e)
    {
        if (_settingsIdentityUpdating || !IsLoaded) return;
        var enabled = SettingsAnimationsCheckBox?.IsChecked == true;
        _config.ReduceAnimations = !enabled;
        _configService.Save(_config);
        SetLivingBeeEnabled(enabled);
    }

    private void SettingsCreatorIdentity_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_settingsIdentityUpdating || !IsLoaded) return;
        SaveSettingsIdentityFromUi();
    }

    private void SettingsCreatorHandle_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_settingsIdentityUpdating || !IsLoaded) return;
        SaveSettingsIdentityFromUi();
    }

    private void SettingsSaveIdentity_Click(object sender, RoutedEventArgs e)
    {
        SaveSettingsIdentityFromUi();
        LocBox.Show(this, Localizer.T("Community identity saved."), Localizer.T("Community Identity"), MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void SaveSettingsIdentityFromUi()
    {
        var mode = GetSelectedComboTag(SettingsCreatorModeBox) ?? "anonymous";
        var handle = mode == "anonymous" ? "" : (SettingsCreatorHandleBox?.Text ?? "").Trim();
        if (SettingsCreatorHandleBox != null)
            SettingsCreatorHandleBox.IsEnabled = !string.Equals(mode, "anonymous", StringComparison.OrdinalIgnoreCase);

        _config.CommunityCreatorMode = mode;
        _config.CommunityCreatorHandle = handle;
        _configService.Save(_config);
        RefreshSidebarIdentity();
    }

    private void RefreshSidebarIdentity()
    {
        if (SidebarIdentityText == null) return;
        if (string.Equals(_config.CommunityCreatorMode, "anonymous", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(_config.CommunityCreatorHandle))
        {
            SidebarIdentityText.Text = Localizer.T("Anonymous");
        }
        else
        {
            var handle = _config.CommunityCreatorHandle.Trim();
            SidebarIdentityText.Text = _config.CommunityCreatorMode == "github" && !handle.StartsWith("@")
                ? $"gh:{handle}"
                : (handle.StartsWith("@") ? handle : $"@{handle}");
        }
    }

    private void SidebarIdentity_Click(object sender, RoutedEventArgs e)
    {
        if (SettingsNavButton != null)
            SettingsNavButton.IsChecked = true;
    }

    private void OpenKeybinds_Click(object sender, RoutedEventArgs e) =>
        OpenKeybindsModal();

    private void OpenKeybindsModal()
    {
        var dlg = new KeybindsWindow(Paths.HiveQueenLarpDir) { Owner = this };
        dlg.ShowDialog();
    }
}
