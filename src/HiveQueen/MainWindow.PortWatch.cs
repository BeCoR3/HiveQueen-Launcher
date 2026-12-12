// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HiveQueen.Models;
using HiveQueen.Services;
using Microsoft.Win32;

namespace HiveQueen;

/// <summary>
/// PortWatch VI Ranked Nameplates (Sidebar + Home Top Strip) and Unified PortWatchDetailView:
/// - Metallic gaming rank nameplates for Top 5 (#1 Platina, #2 Ouro, #3 Prata, #4 Bronze, #5 Ferro) and clean slate for #6+.
/// - Strict directory isolation (%LOCALAPPDATA%\HiveQueen\Ports\&lt;slug&gt; &amp; Sources\&lt;slug&gt;).
/// - Shared Save Vault pre-launch &amp; post-launch sync.
/// </summary>
public partial class MainWindow
{
    public sealed class PortWatchNavItem : INotifyPropertyChanged
    {
        private bool _isSelected;
        public PortWatchEntry Entry { get; }

        public PortWatchNavItem(PortWatchEntry entry)
        {
            Entry = entry;
            (PlateBackground, PlateBorder, RankBadgeBackground, RankBadgeBorder, RankBadgeForeground, TierAccentForeground, HasMetallicSheen) =
                entry.IsQuarantined ? BuildQuarantineTheme() : BuildTierTheme(entry.Tier);
        }

        public bool IsQuarantined => Entry.IsQuarantined;
        public bool NotQuarantined => !Entry.IsQuarantined;

        public Brush PlateBackground { get; }
        public Brush PlateBorder { get; }
        public Brush RankBadgeBackground { get; }
        public Brush RankBadgeBorder { get; }
        public Brush RankBadgeForeground { get; }
        public Brush TierAccentForeground { get; }
        public bool HasMetallicSheen { get; }

        public string RankTierLabel => Entry.IsQuarantined
            ? Localizer.T("BLOCKED · UNDER REVIEW")
            : $"{Entry.RankLabel} {Entry.LocalizedTierLabel}";
        public string SubLabel => Entry.IsQuarantined
            ? Localizer.T("UNDER REVIEW · BLOCKED")
            : $"{Entry.LocalizedTierLabel} · {Entry.ProgressText}";
        public string GitTooltip => Entry.IsQuarantined
            ? Localizer.T("BLOCKED — Under security review")
            : (Entry.HasGitUrl ? string.Format(Localizer.T("Open Git: {0}"), Entry.GitUrl) : Localizer.T("No Git repository"));

        public string StarBadgeText => Entry.IsQuarantined
            ? ""
            : CommunityHubService.GetRatingForPort(Entry.Slug).StarBadgeText;

        public string StarPillLabel
        {
            get
            {
                if (Entry.IsQuarantined) return "";
                var r = CommunityHubService.GetRatingForPort(Entry.Slug);
                return string.IsNullOrEmpty(r.VoteCountText) ? r.StarBadgeText : $"{r.StarBadgeText} {r.VoteCountText}";
            }
        }

        public void NotifyRatingChanged()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StarBadgeText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StarPillLabel)));
        }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private static (Brush Bg, Brush Border, Brush BadgeBg, Brush BadgeBorder, Brush BadgeFg, Brush AccentFg, bool Sheen)
            BuildQuarantineTheme() => (
                MakeGrad("#2E0B10", "#190609", "#24080C"),
                MakeSolid("#DC2626"),
                MakeSolid("#44DC2626"),
                MakeSolid("#EF4444"),
                MakeSolid("#FECACA"),
                MakeSolid("#FCA5A5"),
                false);

        private static (Brush Bg, Brush Border, Brush BadgeBg, Brush BadgeBorder, Brush BadgeFg, Brush AccentFg, bool Sheen)
            BuildTierTheme(PortWatchTier tier) => tier switch
        {
            PortWatchTier.Platinum => (
                MakeGrad("#1B2D3E", "#132030", "#19293A"),
                MakeSolid("#7DD3FC"),
                MakeSolid("#2238BDF8"),
                MakeSolid("#7DD3FC"),
                MakeSolid("#E0F2FE"),
                MakeSolid("#7DD3FC"),
                true),
            PortWatchTier.Gold => (
                MakeGrad("#2E230D", "#1E170A", "#261D0B"),
                MakeSolid("#F59E0B"),
                MakeSolid("#26F59E0B"),
                MakeSolid("#FBBF24"),
                MakeSolid("#FEF08A"),
                MakeSolid("#FBBF24"),
                true),
            PortWatchTier.Silver => (
                MakeGrad("#242B38", "#181E29", "#202733"),
                MakeSolid("#CBD5E1"),
                MakeSolid("#24CBD5E1"),
                MakeSolid("#CBD5E1"),
                MakeSolid("#F1F5F9"),
                MakeSolid("#CBD5E1"),
                true),
            PortWatchTier.Bronze => (
                MakeGrad("#2B1D14", "#1D140E", "#241810"),
                MakeSolid("#CD7F32"),
                MakeSolid("#28CD7F32"),
                MakeSolid("#D98A4A"),
                MakeSolid("#FED7AA"),
                MakeSolid("#FDBA74"),
                true),
            PortWatchTier.Iron => (
                MakeGrad("#1E242E", "#151921", "#1B202A"),
                MakeSolid("#64748B"),
                MakeSolid("#2464748B"),
                MakeSolid("#94A3B8"),
                MakeSolid("#CBD5E1"),
                MakeSolid("#94A3B8"),
                true),
            _ => (
                MakeSolid("#111622"),
                MakeSolid("#253045"),
                MakeSolid("#182030"),
                MakeSolid("#334155"),
                MakeSolid("#94A3B8"),
                MakeSolid("#64748B"),
                false)
        };

        private static SolidColorBrush MakeSolid(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            b.Freeze();
            return b;
        }

        private static LinearGradientBrush MakeGrad(string c1, string c2, string c3)
        {
            var g = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1)
            };
            g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c1)!, 0.0));
            g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c2)!, 0.55));
            g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(c3)!, 1.0));
            g.Freeze();
            return g;
        }
    }

    private readonly ObservableCollection<PortWatchNavItem> _portWatchNavItems = new();
    private readonly ObservableCollection<PortWatchNavItem> _homePortWatchTopItems = new();
    private readonly ConcurrentQueue<string> _pwLogQueue = new();
    private PortWatchEntry? _selectedPortWatch;
    private bool _pwBusy;
    private bool _pwRunning;
    private CancellationTokenSource? _pwCts;
    private Action<string>? _pwSend;

    private void InitPortWatchUi()
    {
        if (PortWatchNavList != null) PortWatchNavList.ItemsSource = _portWatchNavItems;
        if (HomePortWatchTopList != null) HomePortWatchTopList.ItemsSource = _homePortWatchTopItems;
        PopulatePortWatchItems(PortWatchService.GetPorts());
    }

    private void PopulatePortWatchItems(IReadOnlyList<PortWatchEntry> ports)
    {
        var selectedSlug = _selectedPortWatch?.Slug;
        _portWatchNavItems.Clear();
        _homePortWatchTopItems.Clear();

        foreach (var port in ports)
        {
            var item = new PortWatchNavItem(port)
            {
                IsSelected = selectedSlug != null && string.Equals(port.Slug, selectedSlug, StringComparison.OrdinalIgnoreCase)
            };
            _portWatchNavItems.Add(item);
            if (!port.IsQuarantined && _homePortWatchTopItems.Count < 4)
                _homePortWatchTopItems.Add(new PortWatchNavItem(port));
        }

        if (HomePortWatchUpdatedText != null)
            HomePortWatchUpdatedText.Text = $"· {PortWatchService.LastUpdatedLabel}";
        UpdateHomeDarnerStatus();
    }

    private void UpdateHomeDarnerStatus()
    {
        if (HomeDarnerStatusText == null) return;
        var darner = PortWatchService.GetBySlug(PortWatchService.DarnerSlug);
        if (darner == null) return;
        var exe = PortWatchService.FindInstalledExecutable(darner);
        if (exe != null && File.Exists(exe))
        {
            var sha = SecurityService.ComputeSha256(exe)[..12] + "...";
            HomeDarnerStatusText.Text = string.Format(Localizer.T("Ready (isolated · Hardened): {0} (SHA-256: {1})"), exe, sha);
        }
        else
        {
            HomeDarnerStatusText.Text = string.Format(Localizer.T("Not compiled yet in {0}. Click 'Settings & Build' to audit and compile."), darner.IsolatedInstallDir);
        }
    }

    private void OpenDarnerNav_Click(object sender, RoutedEventArgs e)
    {
        var darner = PortWatchService.GetBySlug(PortWatchService.DarnerSlug);
        if (darner != null) SelectPortWatchEntry(darner);
    }

    private void DarnerFeaturedGit_Click(object sender, RoutedEventArgs e)
    {
        if (!GitSourceService.OpenGitUrlInBrowser(PortWatchService.DarnerGitUrl, out var err) && err != null)
            LocBox.Show(this, err, "Git", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void HomePlayDarnerX_Click(object sender, RoutedEventArgs e)
    {
        var darner = PortWatchService.GetBySlug(PortWatchService.DarnerSlug);
        if (darner == null) return;
        SelectPortWatchEntry(darner);
        var exe = PortWatchService.FindInstalledExecutable(darner);
        if (exe != null && File.Exists(exe))
            _ = LaunchPortWatchAsync("series-x");
    }

    private void HomePlayDarnerS_Click(object sender, RoutedEventArgs e)
    {
        var darner = PortWatchService.GetBySlug(PortWatchService.DarnerSlug);
        if (darner == null) return;
        SelectPortWatchEntry(darner);
        var exe = PortWatchService.FindInstalledExecutable(darner);
        if (exe != null && File.Exists(exe))
            _ = LaunchPortWatchAsync("series-s");
    }

    private void PwLog(string msg) => _pwLogQueue.Enqueue(msg);

    private void HiveQueenLarpGit_Click(object sender, RoutedEventArgs e)
    {
        if (!GitSourceService.OpenGitUrlInBrowser(Paths.DefaultHiveQueenLarpGitUrl, out var err) && err != null)
            LocBox.Show(this, err, "Git", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void PortWatchItemGit_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not Button { Tag: PortWatchEntry entry }) return;
        if (!GitSourceService.OpenGitUrlInBrowser(entry.GitUrl, out var err) && err != null)
            LocBox.Show(this, err, "Git", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void HomePortWatchCard_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: PortWatchEntry entry }) return;
        SelectPortWatchEntry(entry);
    }

    private void SelectPortWatchEntry(PortWatchEntry entry)
    {
        _selectedPortWatch = entry;
        foreach (var item in _portWatchNavItems)
            item.IsSelected = string.Equals(item.Entry.Slug, entry.Slug, StringComparison.OrdinalIgnoreCase);
        ShowPortWatchDetailView(entry);
    }

    private void PortWatchNav_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton { Tag: PortWatchEntry entry }) return;
        _selectedPortWatch = entry;
        ShowPortWatchDetailView(entry);
    }

    private void ShowPortWatchDetailView(PortWatchEntry entry)
    {
        HideAllViews();
        if (PortWatchDetailView != null) PortWatchDetailView.Visibility = Visibility.Visible;
        BindPortWatchDetail(entry);
        AnimateViewTransition(PortWatchDetailView);
        if (Localizer.Translating) Localizer.ApplyAll();
    }

    private void BindPortWatchDetail(PortWatchEntry entry)
    {
        if (PwPortNameText == null) return;

        var navTheme = new PortWatchNavItem(entry);
        PwHeaderBorder.BorderBrush = navTheme.PlateBorder;
        PwRankBadge.Background = navTheme.RankBadgeBackground;
        PwRankBadge.BorderBrush = navTheme.RankBadgeBorder;
        PwRankTierText.Foreground = navTheme.RankBadgeForeground;
        PwRankTierText.Text = navTheme.RankTierLabel;

        PwPortNameText.Text = entry.Name;
        PwProgressText.Text = entry.ProgressText;
        PwNvPill.Visibility = entry.SupportsNvidia ? Visibility.Visible : Visibility.Collapsed;
        PwAmdPill.Visibility = entry.SupportsAmd ? Visibility.Visible : Visibility.Collapsed;
        PwOpenGitButton.IsEnabled = entry.HasGitUrl;
        PwOpenGitButton.ToolTip = entry.GitUrl;

        PwSummaryText.Text = entry.Summary;
        PwDetailsText.Text = entry.Details;
        PwInstallDirBox.Text = entry.IsolatedInstallDir;

        if (PwQuarantineBanner != null)
        {
            PwQuarantineBanner.Visibility = entry.IsQuarantined ? Visibility.Visible : Visibility.Collapsed;
            if (entry.IsQuarantined && PwQuarantineReasonText != null)
                PwQuarantineReasonText.Text = entry.QuarantineReason ?? Localizer.T("Port blocked under security review.");
        }

        var effectiveSource = PortWatchService.GetEffectiveSource(entry, _config);
        if (!PwSourceBox.IsKeyboardFocusWithin)
            PwSourceBox.Text = effectiveSource;

        UpdatePortWatchControlsState();
        RefreshPortWatchRatingAndConfigCard(entry);
    }

    private void UpdatePortWatchControlsState()
    {
        if (_selectedPortWatch is not { } entry || PwStatusText == null) return;

        if (entry.IsQuarantined)
        {
            PwStatusText.Text = Localizer.T("BLOCKED BY SECURITY QUARANTINE — Sync, compilation and execution prevented (Under Review).");
            PwSharedSaveStatusText.Text = Localizer.T("Shared Save Vault: blocked for this quarantined port.");
            PwPlayXButton.IsEnabled = false;
            PwPlaySButton.IsEnabled = false;
            PwStopButton.IsEnabled = false;
            PwGitSyncButton.IsEnabled = false;
            PwBuildButton.IsEnabled = false;
            PwSyncSaveButton.IsEnabled = false;
            if (PwSanitizeButton != null) PwSanitizeButton.IsEnabled = !_pwBusy && !_pwRunning;
            PwSourceBox.IsEnabled = false;
            if (PwBrowseSourceButton != null) PwBrowseSourceButton.IsEnabled = false;
            RefreshPortWatchRatingAndConfigCard(entry);
            return;
        }

        if (!_pwRunning)
            PortSettingsService.TryApplyStagedPresetIfReady(entry.Slug, entry.IsolatedInstallDir);

        PwSourceBox.IsEnabled = true;
        if (PwBrowseSourceButton != null) PwBrowseSourceButton.IsEnabled = true;

        var exe = PortWatchService.FindInstalledExecutable(entry);
        var installed = exe != null && File.Exists(exe);

        if (_pwBusy)
            PwStatusText.Text = Localizer.T("Syncing / compiling isolated port...");
        else if (_pwRunning)
            PwStatusText.Text = string.Format(Localizer.T("Running: {0}"), exe);
        else if (installed)
        {
            var sha = SecurityService.ComputeSha256(exe!)[..12] + "...";
            PwStatusText.Text = string.Format(Localizer.T("Ready (isolated): {0} (SHA-256: {1})"), exe, sha);
        }
        else
        {
            PwStatusText.Text = string.Format(Localizer.T("Not compiled yet in {0}. Click 'Git Sync' or 'Audit & Build'."), entry.IsolatedInstallDir);
        }

        var saveDir = SharedSaveService.DiscoverPortSaveDir(entry.Slug, entry.IsolatedInstallDir);
        PwSharedSaveStatusText.Text = saveDir != null
            ? string.Format(Localizer.T("Shared Save Vault: {0} ({1})"),
                SharedSaveService.IsJunctionToVault(saveDir) ? Localizer.T("Linked (Junction)") : Localizer.T("Auto-Sync Active"),
                saveDir)
            : string.Format(Localizer.T("Shared Save Vault: auto-sync active ({0})"), SharedSaveService.VaultDir);

        PwPlayXButton.IsEnabled = installed && !_pwBusy && !_pwRunning;
        PwPlaySButton.IsEnabled = installed && !_pwBusy && !_pwRunning;
        PwStopButton.IsEnabled = _pwRunning;
        PwGitSyncButton.IsEnabled = !_pwBusy && !_pwRunning;
        PwBuildButton.IsEnabled = !_pwBusy && !_pwRunning;
        PwSyncSaveButton.IsEnabled = !_pwBusy && !_pwRunning;
        if (PwSanitizeButton != null) PwSanitizeButton.IsEnabled = !_pwBusy && !_pwRunning;
        UpdateHomeDarnerStatus();
        RefreshPortWatchRatingAndConfigCard(entry);
    }

    private async void PortWatchManualRefresh_Click(object sender, RoutedEventArgs e)
    {
        if (PortWatchRefreshSidebarBtn != null) PortWatchRefreshSidebarBtn.IsEnabled = false;
        try
        {
            var (ok, ports, msg) = await PortWatchService.RefreshManuallyAsync();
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
            PwLog($"[PORTWATCH] {msg}");
            if (!ok)
                LocBox.Show(this, msg, "PortWatch VI", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            if (PortWatchRefreshSidebarBtn != null) PortWatchRefreshSidebarBtn.IsEnabled = true;
        }
    }

    private void PwOpenGit_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPortWatch == null) return;
        if (!GitSourceService.OpenGitUrlInBrowser(_selectedPortWatch.GitUrl, out var err) && err != null)
            LocBox.Show(this, err, "Git", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void PwOpenInstallDir_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPortWatch == null) return;
        Directory.CreateDirectory(_selectedPortWatch.IsolatedInstallDir);
        OpenFolder(_selectedPortWatch.IsolatedInstallDir);
    }

    private void PwSourceBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_selectedPortWatch == null || PwSourceBox == null) return;
        var val = PwSourceBox.Text.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(val)) return;
        _config.PortSourceOverrides[_selectedPortWatch.Slug] = val;
        _configService.Save(_config);
    }

    private void PwBrowseSource_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPortWatch == null) return;
        var dlg = new OpenFolderDialog { Title = string.Format(Localizer.T("Select local source folder for {0}"), _selectedPortWatch.Name) };
        if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FolderName)) return;
        _config.PortSourceOverrides[_selectedPortWatch.Slug] = dlg.FolderName;
        _configService.Save(_config);
        PwSourceBox.Text = dlg.FolderName;
    }

    private bool RejectIfQuarantined(PortWatchEntry entry, string action)
    {
        if (!entry.IsQuarantined) return false;
        var msg = string.Format(Localizer.T("[QUARANTINE] Action '{0}' blocked for {1}.\n\n{2}"), action, entry.Name, entry.QuarantineReason);
        PwLog(msg);
        LocBox.Show(this, msg, string.Format(Localizer.T("Hive Queen — Quarantine ({0})"), entry.Name), MessageBoxButton.OK, MessageBoxImage.Warning);
        return true;
    }

    private async void PwGitSync_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPortWatch is not { } entry || _pwBusy || _pwRunning) return;
        if (RejectIfQuarantined(entry, "Git Sync")) return;
        _pwBusy = true;
        UpdatePortWatchControlsState();
        PwLog($"=== [{entry.Name}] Git Sync (Isolado: {entry.IsolatedSourceDir}) ===");
        try
        {
            var resolved = await GitSourceService.ResolveOrSyncPortAsync(entry.Slug, entry.GitUrl, _config, fetchUpdates: true, PwLog);
            if (resolved != null)
            {
                SecurityService.NeutralizeUnsafeScripts(resolved, PwLog);
                var rev = await GitSourceService.GetHeadRevisionAsync(resolved);
                if (!string.IsNullOrWhiteSpace(rev))
                {
                    _config.PortInstalledRevisions[entry.Slug] = rev;
                    _configService.Save(_config);
                }
                PwLog($"[OK] Código-fonte pronto em: {resolved} (rev: {rev ?? "local"})");
            }
        }
        finally
        {
            _pwBusy = false;
            UpdatePortWatchControlsState();
        }
    }

    private async void PwBuild_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPortWatch is not { } entry || _pwBusy || _pwRunning) return;
        if (RejectIfQuarantined(entry, "Auditar & Compilar")) return;
        _pwBusy = true;
        UpdatePortWatchControlsState();
        PwLog($"=== [{entry.Name}] Auditoria & Compilação Isolada ===");
        try
        {
            var repoDir = await GitSourceService.ResolveOrSyncPortAsync(entry.Slug, entry.GitUrl, _config, fetchUpdates: false, PwLog);
            if (string.IsNullOrWhiteSpace(repoDir) || !Directory.Exists(repoDir))
            {
                PwLog("[ERRO] Não foi possível resolver o código-fonte.");
                return;
            }

            // Strip any Windows Defender exclusion .bat before auditing/building (Hive Queen Hardening)
            SecurityService.NeutralizeUnsafeScripts(repoDir, PwLog);

            var (proceed, breachCount) = await SecurityService.RunPreBuildBreachGateAsync(this, repoDir, PwLog, showGreenDialog: true);
            if (!proceed)
            {
                PwLog($"[BLOQUEADO] Compilação cancelada/bloqueada ({breachCount} achado(s)).");
                return;
            }

            if (!File.Exists(Path.Combine(repoDir, "Cargo.toml")))
            {
                PwLog($"[AVISO] Cargo.toml não encontrado na raiz de {repoDir}. Verifique a estrutura de build deste port.");
                return;
            }

            if (DependencyService.FindCargoToolchain() == null)
            {
                var askRust = LocBox.Show(
                    this,
                    $"O compilador Rust (cargo) não foi encontrado neste PC para compilar {entry.Name}.\n\n" +
                    "Deseja que o Hive Queen Launcher instale oficialmente o Rust, Git e C++ Build Tools (via Microsoft Winget) agora?",
                    $"Instalar Rust Oficial — {entry.Name}",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (askRust != MessageBoxResult.Yes)
                {
                    PwLog("[CANCELADO] Instalação do Rust recusada pelo usuário.");
                    return;
                }
                if (!await ToolchainProvisioningService.ProvisionMissingToolchainAsync(this, PwLog))
                {
                    PwLog("[ERRO] Não foi possível concluir a instalação do Rust.");
                    return;
                }
            }

            var (code, targetDir) = await RunCargoReleaseBuildAsync(repoDir, entry.Slug, packageName: "", PwLog);
            if (code != 0)
            {
                PwLog($"[ERRO] cargo build --release falhou com código {code}.");
                return;
            }

            var releaseDir = Path.Combine(targetDir, "release");
            var builtExe = SelectBuiltRunnerExe(releaseDir, entry.Slug);
            if (builtExe == null)
            {
                PwLog($"[ERRO] Nenhum .exe principal encontrado em {releaseDir}.");
                return;
            }

            Directory.CreateDirectory(entry.IsolatedInstallDir);
            var destExe = Path.Combine(entry.IsolatedInstallDir, Path.GetFileName(builtExe));
            File.Copy(builtExe, destExe, overwrite: true);

            var shaderSrc = Path.Combine(targetDir, "shader-replace");
            if (!Directory.Exists(shaderSrc))
                shaderSrc = Path.Combine(repoDir, "target", "shader-replace");
            var shaderDst = Path.Combine(entry.IsolatedInstallDir, "shader-replace");
            if (Directory.Exists(shaderSrc))
                CopyDirectoryRecursive(shaderSrc, shaderDst);

            if (!string.IsNullOrWhiteSpace(_config.GameFolder) && Directory.Exists(_config.GameFolder))
                File.WriteAllText(Path.Combine(entry.IsolatedInstallDir, "game-dir.txt"), _config.GameFolder);

            var gitCommit = await SecurityService.TryReadGitCommitAsync(repoDir);
            var sha = SecurityService.RegisterCompiledBinary(
                entry.Slug, destExe, repoDir,
                Directory.Exists(shaderDst) ? shaderDst : null,
                gitCommit, breachCount);

            if (gitCommit != null)
            {
                _config.PortInstalledRevisions[entry.Slug] = gitCommit;
                _configService.Save(_config);
            }

            PwLog($"[OK] Implantado isoladamente em: {destExe}");
            PwLog($"[SHA-256] Registrado ({entry.Slug}): {sha}");
        }
        catch (Exception ex)
        {
            PwLog("[ERRO] " + ex.Message);
        }
        finally
        {
            _pwBusy = false;
            UpdatePortWatchControlsState();
        }
    }

    private void PwPlayX_Click(object sender, RoutedEventArgs e) => _ = LaunchPortWatchAsync("series-x");
    private void PwPlayS_Click(object sender, RoutedEventArgs e) => _ = LaunchPortWatchAsync("series-s");

    private async Task LaunchPortWatchAsync(string consoleMode)
    {
        if (_selectedPortWatch is not { } entry || _pwBusy || _pwRunning) return;
        if (RejectIfQuarantined(entry, "Executar")) return;
        var exe = PortWatchService.FindInstalledExecutable(entry);
        if (exe == null || !File.Exists(exe)) return;

        var (gameFolder, gameExe) = ResolveCnfGameTarget();
        if (string.IsNullOrWhiteSpace(gameFolder) || !File.Exists(gameExe))
        {
            LocBox.Show(this, "Pasta do GTA (game_scarlett_master.exe) não configurada. Selecione em Configurações.", entry.Name, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SecurityService.NeutralizeUnsafeScripts(entry.IsolatedInstallDir, PwLog);

        if (!SecurityService.VerifyBinaryBeforeLaunch(this, entry.Slug, exe, $"portwatch-{entry.Slug}", PwLog))
            return;
        if (!SecurityService.ScanThirdPartyBinariesAndWarn(this, gameFolder, entry.IsolatedInstallDir, PwLog))
            return;

        // Shared Save Vault pre-launch sync
        await SharedSaveService.PreLaunchSyncAsync(entry.Slug, entry.IsolatedInstallDir, _config, PwLog);

        var dataDir = Path.Combine(entry.IsolatedInstallDir, "data");
        var cacheDir = Path.Combine(entry.IsolatedInstallDir, "cache");
        var shaderDir = Path.Combine(entry.IsolatedInstallDir, "shader-replace");
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(cacheDir);

        var env = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["LARP_GAME_DIR"] = gameFolder,
            ["LARP_DATA_DIR"] = dataDir,
            ["LARP_CACHE_DIR"] = cacheDir,
            ["DARNER_HOME"] = entry.IsolatedInstallDir,
            ["DARNER_GAME_DIR"] = gameFolder,
            ["DARNER_DATA_DIR"] = dataDir,
            ["DARNER_CACHE_DIR"] = cacheDir,
            ["DARNER_UPDATE_CHECK"] = "0",
            ["XCL_DEVICE_TYPE"] = consoleMode == "series-s" ? "lockhart" : "anaconda"
        };
        if (Directory.Exists(shaderDir))
        {
            env["LARP_SHADER_REPLACE"] = shaderDir;
            env["DARNER_SHADER_REPLACE"] = shaderDir;
        }
        ApplyPipelineTurbo(env, PwLog);

        var args = await BuildPortWatchLaunchArgsAsync(exe, gameExe, consoleMode);
        var cts = new CancellationTokenSource();
        _pwCts = cts;
        _pwRunning = true;
        var autoStopped = false;
        UpdatePortWatchControlsState();

        PwLog($"> \"{exe}\" {args}");
        try
        {
            void Line(string line)
            {
                PwLog(line);
                var plain = TerminalText.StripControlSequences(line).Trim();
                if (!autoStopped && (Regex.IsMatch(plain, @"^exit\s+-?\d+$", RegexOptions.IgnoreCase) || plain.Contains("Press any key", StringComparison.OrdinalIgnoreCase)))
                {
                    autoStopped = true;
                    cts.Cancel();
                }
            }
            var code = await ProcessRunner.RunInteractiveAsync(exe, args, entry.IsolatedInstallDir, Line, send => _pwSend = send, cts.Token, environment: env);
            PwLog($"[{entry.Name}] finalizado com código {code}.");
        }
        catch (OperationCanceledException)
        {
            PwLog($"[{entry.Name}] encerrado.");
        }
        catch (Exception ex)
        {
            PwLog("[ERRO] " + ex.Message);
        }
        finally
        {
            _pwSend = null;
            _pwCts = null;
            cts.Dispose();
            _pwRunning = false;
            await SharedSaveService.PostLaunchSyncAsync(entry.Slug, entry.IsolatedInstallDir, _config, PwLog);
            PortSettingsService.TryApplyStagedPresetIfReady(entry.Slug, entry.IsolatedInstallDir);
            UpdatePortWatchControlsState();
        }
    }

    private static async Task<string> BuildPortWatchLaunchArgsAsync(string exePath, string gameExe, string consoleMode)
    {
        // Probe --help quickly so both Larp-family ("run <exe> --console series-x --execute")
        // and VIctory/MiniXS-family ("<exe>" or "--console series-x <exe>") runners receive valid CLI flags.
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            var help = await ProcessRunner.RunAndCaptureAsync(exePath, "--help", Path.GetDirectoryName(exePath), cts.Token);
            if (!string.IsNullOrWhiteSpace(help))
            {
                var hasRunSubcmd = Regex.IsMatch(help, @"(^\s*run\b|\bCommands:[\s\S]*?\brun\b)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                var hasConsoleFlag = help.Contains("--console", StringComparison.OrdinalIgnoreCase);
                var hasExecuteFlag = help.Contains("--execute", StringComparison.OrdinalIgnoreCase);

                if (hasRunSubcmd)
                {
                    var cmd = $"run \"{gameExe}\"";
                    if (hasConsoleFlag) cmd += $" --console {consoleMode}";
                    if (hasExecuteFlag) cmd += " --execute";
                    return cmd;
                }

                if (hasConsoleFlag)
                    return $"\"{gameExe}\" --console {consoleMode}";

                return $"\"{gameExe}\"";
            }
        }
        catch { /* fall back to standard larp/victory conventions */ }

        var exeName = Path.GetFileNameWithoutExtension(exePath);
        if (exeName.Contains("victory", StringComparison.OrdinalIgnoreCase) ||
            exeName.Contains("minixs", StringComparison.OrdinalIgnoreCase))
        {
            return $"\"{gameExe}\"";
        }
        return $"run \"{gameExe}\" --console {consoleMode} --execute";
    }

    private void PwStop_Click(object sender, RoutedEventArgs e) => _pwCts?.Cancel();

    private async void PwSyncSaves_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPortWatch is not { } entry || _pwBusy || _pwRunning) return;
        if (RejectIfQuarantined(entry, "Sincronizar Saves")) return;
        var preferJunction = SharedSaveService.GetEffectiveMode(entry.Slug, _config) == SaveSyncMode.Junction;
        var res = await Task.Run(() => SharedSaveService.SyncPortSaves(entry.Slug, null, entry.IsolatedInstallDir, preferJunction, PwLog));
        PwLog($"[SAVES] {res.Message}");
        UpdatePortWatchControlsState();
    }

    private async void PwSanitizeBuild_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedPortWatch is not { } entry || _pwBusy || _pwRunning) return;

        var cargoTarget = Path.Combine(Paths.Root, "CargoTarget", Paths.SanitizeSlug(entry.Slug));
        var msg = string.Format(
            Localizer.T("Are you sure you want to completely SANITIZE the '{0}' build?\n\nThis action will DELETE the entire file chain for this build at:\n• Install/Cache/Binaries: {1}\n• Git Source: {2}\n• Rust Compile Cache: {3}\n• SHA-256 security manifest entry and saved revision.\n\nYOUR SAVES in Shared Save Vault and the original GTA VI folder will NOT be touched."),
            entry.Name, entry.IsolatedInstallDir, entry.IsolatedSourceDir, cargoTarget);

        if (LocBox.Show(this, msg, string.Format(Localizer.T("Sanitize Build — {0}"), entry.Name), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        _pwBusy = true;
        UpdatePortWatchControlsState();
        PwLog($"=== [{entry.Name}] FULL BUILD SANITIZATION ===");
        try
        {
            var result = await Task.Run(() => SecurityService.SanitizeBuild(entry.Slug, entry.IsolatedInstallDir, entry.IsolatedSourceDir, PwLog));

            _config.PortInstalledRevisions.Remove(entry.Slug);
            _config.PortSourceOverrides.Remove(entry.Slug);
            _configService.Save(_config);

            var summary = result.Errors.Count == 0
                ? string.Format(Localizer.T("Sanitization finished for {0}!\n\nRemoved directories: {1}\nSHA-256 manifest cleaned: {2}"),
                    entry.Name, result.DeletedDirectories, result.ManifestEntryRemoved ? Localizer.T("Yes") : Localizer.T("No entry found"))
                : string.Format(Localizer.T("Sanitization finished with {0} warning(s):\n"), result.Errors.Count) + string.Join("\n", result.Errors);

            PwLog($"[SANITIZE][OK] Completed ({result.DeletedDirectories} dir(s) removed).");
            LocBox.Show(this, summary, string.Format(Localizer.T("Sanitize Build — {0}"), entry.Name), MessageBoxButton.OK,
                result.Errors.Count == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        finally
        {
            _pwBusy = false;
            UpdatePortWatchControlsState();
        }
    }

    private void PwInputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        SendPwInput();
    }

    private void PwSend_Click(object sender, RoutedEventArgs e) => SendPwInput();

    private void SendPwInput()
    {
        var text = PortWatchInputBox.Text;
        PortWatchInputBox.Clear();
        PwLog($"> {text}");
        if (_pwSend != null) _pwSend(text);
        else PwLog("(O port não está em execução.)");
    }
}
