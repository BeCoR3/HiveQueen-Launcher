// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Concurrent;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using HiveQueen.Services;
using Microsoft.Win32;

namespace HiveQueen;

/// <summary>
/// Offline-hardened CNF-Larp management: remote zip downloads and community patch downloaders
/// are completely removed. Compiles locally from C:\CNF-Larp, pins SHA-256 in security-manifest.json,
/// verifies SHA-256 + third-party DLLs before launch, and runs larp.exe directly (no .cmd/.ps1).
/// </summary>
public partial class MainWindow
{
    private bool _cnfBusy;
    private bool _cnfRunning;
    private string? _cnfNote;
    private Action<string>? _cnfSend;
    private CancellationTokenSource? _cnfCts;
    private readonly ConcurrentQueue<string> _cnfLogQueue = new();

    private static string CnfFolderPath => Paths.HiveQueenLarpDir;

    private static string CnfExePath
    {
        get
        {
            var rootExe = Path.Combine(CnfFolderPath, "larp.exe");
            if (File.Exists(rootExe)) return rootExe;
            var binExe = Path.Combine(CnfFolderPath, "bin", "larp.exe");
            return File.Exists(binExe) ? binExe : rootExe;
        }
    }

    private bool CnfInstalled => Directory.Exists(CnfFolderPath) && File.Exists(CnfExePath);

    private void CnfLog(string msg) => _cnfLogQueue.Enqueue(msg);

    private void UpdateCnfState()
    {
        if (CnfStatusText == null) return;
        if (!_cnfRunning)
            PortSettingsService.TryApplyStagedPresetIfReady(Paths.HiveQueenLarpSlug, CnfFolderPath);

        var installed = CnfInstalled;
        var sha = installed ? SecurityService.ComputeSha256(CnfExePath)[..12] + "..." : "";

        if (_cnfNote != null) CnfStatusText.Text = _cnfNote;
        else if (_cnfBusy) CnfStatusText.Text = Localizer.T("Compiling / verifying...");
        else if (_cnfRunning) CnfStatusText.Text = Localizer.T("Running...");
        else if (!installed)
        {
            CnfStatusText.Text =
                string.Format(Localizer.T("Configured source: {0}"), _config.CnfSourceDir) + "\n" +
                string.Format(Localizer.T("Expected output (.exe): {0} (not found — click 'Audit & Build')"), Path.Combine(CnfFolderPath, "larp.exe"));
        }
        else
        {
            var gameDir = !string.IsNullOrWhiteSpace(_config.GameFolder) ? _config.GameFolder : Localizer.T("(not selected)");
            CnfStatusText.Text =
                string.Format(Localizer.T("Source: {0}"), _config.CnfSourceDir) + "\n" +
                string.Format(Localizer.T("Output (.exe): {0} (SHA-256: {1})"), CnfExePath, sha) + "\n" +
                string.Format(Localizer.T("Game (GTA): {0}"), gameDir);
        }

        if (CnfBuildLocalButton != null) CnfBuildLocalButton.IsEnabled = !_cnfBusy && !_cnfRunning;
        if (CnfGitSyncButton != null) CnfGitSyncButton.IsEnabled = !_cnfBusy && !_cnfRunning;
        if (CnfInstallDlssButton != null) CnfInstallDlssButton.IsEnabled = !_cnfBusy && !_cnfRunning;
        if (CnfInstallStreamlineButton != null) CnfInstallStreamlineButton.IsEnabled = !_cnfBusy && !_cnfRunning;
        if (CnfPinHashButton != null) CnfPinHashButton.IsEnabled = installed && !_cnfBusy && !_cnfRunning;
        CnfPlaySButton.IsEnabled = installed && !_cnfBusy && !_cnfRunning;
        CnfPlayXButton.IsEnabled = installed && !_cnfBusy && !_cnfRunning;
        CnfStopButton.IsEnabled = _cnfRunning;
        if (CnfSourceHybridBox != null && !CnfSourceHybridBox.IsKeyboardFocusWithin)
            CnfSourceHybridBox.Text = _config.CnfSourceDir;
        if (CnfSharedSaveBadgeText != null)
        {
            var mode = SharedSaveService.GetEffectiveMode(Paths.HiveQueenLarpSlug, _config);
            CnfSharedSaveBadgeText.Text = mode == SaveSyncMode.Junction
                ? Localizer.T("Shared Save Vault: Junction")
                : Localizer.T("Shared Save Vault: Auto-Sync");
        }
        UpdateCnfComponentsStatus();
        UpdateCnfOptInState();
        RefreshCnfRatingAndConfigCard();
    }

    private void UpdateCnfComponentsStatus()
    {
        if (CnfComponentsStatusText == null) return;
        var st = OfficialComponentsService.InspectPort(CnfFolderPath);
        CnfComponentsStatusText.Text = st.Summary;
    }

    private void CnfSourceHybridBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (CnfSourceHybridBox == null) return;
        var val = CnfSourceHybridBox.Text.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(val) || string.Equals(val, _config.CnfSourceDir, StringComparison.Ordinal))
            return;
        _config.CnfSourceDir = val;
        _configService.Save(_config);
        CnfLog(GitSourceService.IsGitUrl(val)
            ? $"[ORIGEM GIT] Configurado repositório remoto: {val}"
            : $"[ORIGEM LOCAL] Configurada pasta fonte: {val}");
        UpdateCnfState();
    }

    private async void CnfGitSync_Click(object sender, RoutedEventArgs e)
    {
        if (_cnfBusy || _cnfRunning) return;
        var input = (CnfSourceHybridBox?.Text ?? _config.CnfSourceDir).Trim();
        _config.CnfSourceDir = input;
        _configService.Save(_config);
        _cnfBusy = true;
        _cnfNote = Localizer.T("Syncing Git source...");
        UpdateCnfState();
        try
        {
            var resolved = await GitSourceService.ResolveOrSyncAsync(input, Paths.HiveQueenLarpSlug, fetchUpdates: true, CnfLog);
            _cnfNote = resolved != null
                ? string.Format(Localizer.T("Source ready: {0}"), resolved)
                : Localizer.T("Failed to sync Git source (check log below).");
        }
        finally
        {
            _cnfBusy = false;
            UpdateCnfState();
        }
    }

    private async void CnfInstallDlss_Click(object sender, RoutedEventArgs e)
    {
        if (_cnfBusy || _cnfRunning) return;
        _cnfBusy = true;
        _cnfNote = Localizer.T("Installing official NVIDIA DLSS + DLSS-G (Authenticode)...");
        UpdateCnfState();
        try
        {
            var ok = await OfficialComponentsService.InstallDlssAsync(this, CnfFolderPath, CnfLog);
            _cnfNote = ok ? Localizer.T("Official DLSS + DLSS-G installed and verified.") : Localizer.T("DLSS installation cancelled or blocked.");
        }
        catch (Exception ex)
        {
            CnfLog("[ERRO][DLSS] " + ex.Message);
            _cnfNote = string.Format(Localizer.T("Error installing DLSS: {0}"), ex.Message);
        }
        finally
        {
            _cnfBusy = false;
            UpdateCnfState();
        }
    }

    private async void CnfInstallStreamline_Click(object sender, RoutedEventArgs e)
    {
        if (_cnfBusy || _cnfRunning) return;
        _cnfBusy = true;
        _cnfNote = Localizer.T("Installing official NVIDIA Streamline SDK x64 (Authenticode)...");
        UpdateCnfState();
        try
        {
            var ok = await OfficialComponentsService.InstallStreamlineAsync(this, CnfFolderPath, CnfLog);
            _cnfNote = ok ? Localizer.T("Official Streamline SDK x64 installed and verified.") : Localizer.T("Streamline installation cancelled or blocked.");
        }
        catch (Exception ex)
        {
            CnfLog("[ERRO][STREAMLINE] " + ex.Message);
            _cnfNote = string.Format(Localizer.T("Error installing Streamline: {0}"), ex.Message);
        }
        finally
        {
            _cnfBusy = false;
            UpdateCnfState();
        }
    }

    private async void CnfCheckRelease_Click(object sender, RoutedEventArgs e)
    {
        var cur = string.IsNullOrWhiteSpace(_config.CnfTag) ? "v1.1.1" : _config.CnfTag;
        await ManualReleaseCheckService.CheckAndShowDialogAsync(
            this,
            ManualReleaseCheckService.LarpRepo,
            "HiveQueen-Larp",
            cur,
            CnfLog,
            onManualInstallRequested: async meta =>
            {
                var ok = await ToolchainProvisioningService.InstallOfficialPrebuiltLarpAsync(
                    this, CnfFolderPath, _config.GameFolder, CnfLog);
                if (ok)
                {
                    _config.CnfTag = meta.Tag;
                    _configService.Save(_config);
                    UpdateCnfState();
                    UpdateHomeSecurityStatus();
                }
            });
    }

    private async void LauncherCheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        var cur = $"v{LauncherUpdateService.CurrentVersionString}";
        await ManualReleaseCheckService.CheckAndShowDialogAsync(
            this,
            ManualReleaseCheckService.LauncherRepo,
            "Hive Queen Launcher",
            cur,
            CnfLog,
            onManualInstallRequested: meta => ManualReleaseCheckService.DownloadAndApplyLauncherUpdateAsync(this, meta));
        ApplyLauncherReleaseMetadataToUi(ManualReleaseCheckService.LatestLauncherRelease);
    }

    private void CnfRefreshComponents_Click(object sender, RoutedEventArgs e)
    {
        UpdateCnfComponentsStatus();
        CnfLog("[COMPONENTES] " + (CnfComponentsStatusText?.Text ?? ""));
    }

    private bool _cnfOptInUpdating;

    private void UpdateCnfOptInState()
    {
        if (CnfMfgOptInCheckBox == null) return;
        _cnfOptInUpdating = true;
        try
        {
            var hasDll = !string.IsNullOrWhiteSpace(_config.CnfMfgDllPath) &&
                         !string.IsNullOrWhiteSpace(_config.CnfMfgDllSha256);
            CnfMfgOptInCheckBox.IsChecked = _config.CnfMfgOptInEnabled && hasDll;
            CnfMfgOptInCheckBox.IsEnabled = hasDll && !_cnfRunning;
            CnfMfgPathText.Text = hasDll
                ? string.Format(Localizer.T("Selected DLL: {0}"), _config.CnfMfgDllPath)
                : Localizer.T("Selected DLL: (none — disabled by default)");
            CnfMfgShaText.Text = hasDll
                ? string.Format(Localizer.T("Pinned SHA-256:  {0}"), _config.CnfMfgDllSha256)
                : Localizer.T("Pinned SHA-256:  (none)");
            if (CnfHdrCheckBox != null) CnfHdrCheckBox.IsChecked = _config.CnfHdrEnabled;
            if (CnfHdrPaperWhiteBox != null) CnfHdrPaperWhiteBox.Text = string.IsNullOrWhiteSpace(_config.CnfHdrPaperWhite) ? "150" : _config.CnfHdrPaperWhite;
            if (CnfHdrMaxNitsBox != null) CnfHdrMaxNitsBox.Text = _config.CnfHdrMaxNits ?? "";
            if (CnfFgBackendCombo != null)
            {
                var fg = string.IsNullOrWhiteSpace(_config.CnfFgBackend) ? "auto" : _config.CnfFgBackend;
                var idx = 0;
                for (var i = 0; i < CnfFgBackendCombo.Items.Count; i++)
                {
                    if (CnfFgBackendCombo.Items[i] is System.Windows.Controls.ComboBoxItem item &&
                        string.Equals((string?)item.Tag, fg, StringComparison.OrdinalIgnoreCase))
                    {
                        idx = i;
                        break;
                    }
                }
                CnfFgBackendCombo.SelectedIndex = idx;
            }
        }
        finally
        {
            _cnfOptInUpdating = false;
        }
    }

    private void CnfDisplayOpt_Changed(object sender, RoutedEventArgs e)
    {
        if (_cnfOptInUpdating || !IsLoaded) return;
        _config.CnfHdrEnabled = CnfHdrCheckBox?.IsChecked == true;
        _config.CnfHdrPaperWhite = (CnfHdrPaperWhiteBox?.Text ?? "150").Trim();
        _config.CnfHdrMaxNits = (CnfHdrMaxNitsBox?.Text ?? "").Trim();
        if (CnfFgBackendCombo?.SelectedItem is System.Windows.Controls.ComboBoxItem { Tag: string tag })
            _config.CnfFgBackend = tag;
        _configService.Save(_config);
    }

    private void CnfNvRefresh_Click(object sender, RoutedEventArgs e)
    {
        var st = NvProfileService.QueryStatus("larp.exe");
        if (CnfNvProfileStatusText != null) CnfNvProfileStatusText.Text = st.Message;
        CnfLog($"[NV-PROFILE] {st.Message}");
    }

    private void CnfNvApply1024_Click(object sender, RoutedEventArgs e) => ApplyNvShaderHeapWithConsent(1024);

    private void CnfNvApply2048_Click(object sender, RoutedEventArgs e) => ApplyNvShaderHeapWithConsent(2048);

    private void ApplyNvShaderHeapWithConsent(uint mb)
    {
        var confirm = LocBox.Show(
            this,
            $"Deseja aplicar o Perfil NVIDIA Shader Heap para larp.exe?\n\n" +
            $"• Biblioteca usada: System32\\nvapi64.dll (somente System32)\n" +
            $"• Perfil DRS: HiveQueen Larp\n" +
            $"• Executável alvo: larp.exe\n" +
            $"• ID da configuração: 0x001ABC0F (Shader Heap Size)\n" +
            $"• Novo valor: {mb} MB (0x{mb << 20:X8} bytes)\n\n" +
            $"Nenhum script .bat será executado e o larp.exe continua somente leitura.",
            "Confirmar Perfil NVIDIA — Hive Queen",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        var (ok, msg) = NvProfileService.ApplyShaderHeapMb(mb, "larp.exe");
        if (CnfNvProfileStatusText != null) CnfNvProfileStatusText.Text = msg;
        CnfLog($"[NV-PROFILE] {(ok ? "OK" : "ERRO")}: {msg}");
        LocBox.Show(this, msg, "Perfil NVIDIA — Hive Queen", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void CnfNvRemove_Click(object sender, RoutedEventArgs e)
    {
        var confirm = LocBox.Show(
            this,
            "Remover o perfil customizado NVIDIA DRS para larp.exe e voltar ao padrão do driver?",
            "Remover Perfil NVIDIA — Hive Queen",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        var (ok, msg) = NvProfileService.RemoveProfile("larp.exe");
        if (CnfNvProfileStatusText != null) CnfNvProfileStatusText.Text = msg;
        CnfLog($"[NV-PROFILE] {(ok ? "OK" : "ERRO")}: {msg}");
        LocBox.Show(this, msg, "Perfil NVIDIA — Hive Queen", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void CnfMfgOptIn_Changed(object sender, RoutedEventArgs e)
    {
        if (_cnfOptInUpdating) return;
        _config.CnfMfgOptInEnabled = CnfMfgOptInCheckBox.IsChecked == true;
        _configService.Save(_config);
        CnfLog(_config.CnfMfgOptInEnabled
            ? $"[OPT-IN MFG] Ativado com trava SHA-256 ({_config.CnfMfgDllSha256[..16]}...)."
            : "[OPT-IN MFG] Desativado pelo usuário.");
        UpdateCnfOptInState();
    }

    private void CnfMfgBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Selecionar DLL de MFG Unlocker auditada (.dll)",
            Filter = "Dynamic Link Library (*.dll)|*.dll",
            CheckFileExists = true
        };
        if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FileName)) return;

        var fullPath = Path.GetFullPath(dlg.FileName);
        var sha = SecurityService.ComputeSha256(fullPath);
        var confirm = LocBox.Show(
            this,
            $"Você está prestes a fixar esta DLL externa para carregamento Opt-In (placas RTX 20/30):\n\n" +
            $"• Arquivo: {fullPath}\n" +
            $"• SHA-256: {sha}\n\n" +
            $"AVISO DE TRANSPARÊNCIA:\n" +
            $"DLLs de terceiros executam código nativo no processo do jogo. Use apenas arquivos que você mesmo auditou.\n" +
            $"O larp.exe verificará este SHA-256 exato em disco antes de carregar e recusará se o arquivo mudar.\n\n" +
            $"Deseja fixar este SHA-256 e ativar o MFG Opt-In?",
            "Confirmar MFG Opt-In (SHA-256) — Hive Queen",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        _config.CnfMfgDllPath = fullPath;
        _config.CnfMfgDllSha256 = sha;
        _config.CnfMfgOptInEnabled = true;
        _configService.Save(_config);
        CnfLog($"[OPT-IN MFG] DLL fixada: {fullPath} | SHA-256: {sha}");
        UpdateCnfOptInState();
    }

    private void CnfMfgClear_Click(object sender, RoutedEventArgs e)
    {
        _config.CnfMfgOptInEnabled = false;
        _config.CnfMfgDllPath = "";
        _config.CnfMfgDllSha256 = "";
        _configService.Save(_config);
        CnfLog("[OPT-IN MFG] Configuração limpa e desativada.");
        UpdateCnfOptInState();
    }

    private void CnfGear_Click(object sender, RoutedEventArgs e) => CnfGearMenu.IsOpen = true;

    private void CnfChangeGameFolder_Click(object sender, RoutedEventArgs e)
    {
        CnfGearMenu.IsOpen = false;
        if (_cnfBusy || _cnfRunning)
        {
            LocBox.Show("Wait until CNF has finished.", "CNF", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var dlg = new OpenFolderDialog
        {
            Title = "Choose the game folder",
            InitialDirectory = Directory.Exists(_config.GameFolder) ? _config.GameFolder : ""
        };
        if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FolderName)) return;

        _config.GameFolder = dlg.FolderName;
        _configService.Save(_config);
        GameFolderBox.Text = _config.GameFolder;
        UpdateMissingPathsBanner();

        if (!Directory.Exists(CnfFolderPath))
        {
            CnfLog($"Game folder set to {_config.GameFolder}. game-dir.txt is written when CNF is deployed.");
            return;
        }
        File.WriteAllText(Path.Combine(CnfFolderPath, "game-dir.txt"), _config.GameFolder);
        CnfLog($"Game folder set to {_config.GameFolder}. game-dir.txt was updated.");
    }

    private void CnfSelectRepo_Click(object sender, RoutedEventArgs e)
    {
        CnfGearMenu.IsOpen = false;
        var dlg = new OpenFolderDialog
        {
            Title = "Selecionar repositório local HiveQueen-Larp",
            InitialDirectory = Directory.Exists(_config.CnfSourceDir) ? _config.CnfSourceDir : @"C:\"
        };
        if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FolderName)) return;
        _config.CnfSourceDir = dlg.FolderName;
        _configService.Save(_config);
        UpdateCnfState();
    }

    private async void CnfPinHash_Click(object sender, RoutedEventArgs e)
    {
        if (!CnfInstalled || _cnfBusy || _cnfRunning) return;
        var shaderDir = Path.Combine(CnfFolderPath, "shader-replace");
        var gitCommit = await SecurityService.TryReadGitCommitAsync(_config.CnfSourceDir);
        var sha = SecurityService.RegisterCompiledBinary(
            Paths.HiveQueenLarpSlug,
            CnfExePath,
            _config.CnfSourceDir,
            Directory.Exists(shaderDir) ? shaderDir : null,
            gitCommit,
            breachCount: 0);
        _cnfNote = string.Format(Localizer.T("SHA-256 pinned: {0}..."), sha[..16]);
        CnfLog($"[SHA-256] Registrado hivequeen-larp ({CnfExePath}) | Shaders + Commit ({gitCommit ?? "local"}): {sha}");
        UpdateCnfState();
    }

    private void CnfOpenOutputFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(CnfFolderPath);
        OpenFolder(CnfFolderPath);
    }

    private void CnfOpenSourceFolder_Click(object sender, RoutedEventArgs e)
    {
        CnfGearMenu.IsOpen = false;
        if (!string.IsNullOrWhiteSpace(_config.CnfSourceDir) && Directory.Exists(_config.CnfSourceDir))
            OpenFolder(_config.CnfSourceDir);
        else
            LocBox.Show(this, string.Format(Localizer.T("Source folder not found:\n{0}"), _config.CnfSourceDir), "CNF — Hive Queen", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private async void CnfBuildLocal_Click(object sender, RoutedEventArgs e) => await BuildLocalCnfAsync();

    private void CnfPlayS_Click(object sender, RoutedEventArgs e) => _ = CnfLaunchDirectAsync("series-s");

    private void CnfPlayX_Click(object sender, RoutedEventArgs e) => _ = CnfLaunchDirectAsync("series-x");

    private (string GameFolder, string GameExe) ResolveCnfGameTarget()
    {
        var gameFolder = _config.GameFolder;
        if (string.IsNullOrWhiteSpace(gameFolder) || !Directory.Exists(gameFolder))
        {
            var gameDirFile = Path.Combine(CnfFolderPath, "game-dir.txt");
            if (File.Exists(gameDirFile))
                gameFolder = File.ReadAllText(gameDirFile).Trim().Trim('"').TrimEnd('\\', '/');
        }

        var gameExe = _config.GameExe;
        if ((string.IsNullOrWhiteSpace(gameExe) || !File.Exists(gameExe)) && !string.IsNullOrWhiteSpace(gameFolder))
            gameExe = Path.Combine(gameFolder, "game_scarlett_master.exe");

        return (gameFolder ?? "", gameExe ?? "");
    }

    private async Task CnfLaunchDirectAsync(string consoleMode)
    {
        if (!CnfInstalled || _cnfRunning || _cnfBusy) return;

        var (gameFolder, gameExe) = ResolveCnfGameTarget();
        if (string.IsNullOrWhiteSpace(gameFolder) || !Directory.Exists(gameFolder) ||
            string.IsNullOrWhiteSpace(gameExe) || !File.Exists(gameExe))
        {
            LocBox.Show(
                this,
                "Pasta do GTA (game_scarlett_master.exe) não encontrada.\nSelecione a pasta do jogo em Settings ou na engrenagem (⚙) desta aba.",
                "CNF — Hive Queen",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (!SecurityService.VerifyBinaryBeforeLaunch(this, Paths.HiveQueenLarpSlug, CnfExePath, "local-hivequeen-larp", CnfLog))
            return;
        if (!SecurityService.ScanThirdPartyBinariesAndWarn(this, gameFolder, CnfFolderPath, CnfLog))
            return;

        await SharedSaveService.PreLaunchSyncAsync(Paths.HiveQueenLarpSlug, CnfFolderPath, _config, CnfLog);

        var dataDir = Path.Combine(CnfFolderPath, "data");
        var cacheDir = Path.Combine(CnfFolderPath, "cache");
        var logsDir = Path.Combine(CnfFolderPath, "logs");
        var shaderDir = Path.Combine(CnfFolderPath, "shader-replace");
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(cacheDir);
        Directory.CreateDirectory(logsDir);
        try { File.WriteAllText(Path.Combine(CnfFolderPath, "game-dir.txt"), gameFolder); } catch { /* best-effort */ }

        var env = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["LARP_GAME_DIR"] = gameFolder,
            ["LARP_DATA_DIR"] = dataDir,
            ["LARP_CACHE_DIR"] = cacheDir
        };
        ApplyPipelineTurbo(env, CnfLog);
        if (_cnfPreloadNext)
        {
            _cnfPreloadNext = false;
            env["LARP_PRELOAD"] = "1";
            CnfLog("[PIPELINES] Modo pré-compilação: compila, salva no cache e fecha sozinho.");
        }
        if (Directory.Exists(shaderDir))
            env["LARP_SHADER_REPLACE"] = shaderDir;
        else
            CnfLog($"[AVISO] Pasta shader-replace não encontrada em {shaderDir}.");

        var dlssDir = Path.Combine(CnfFolderPath, "dlss");
        if (Directory.Exists(dlssDir))
            env["LARP_DLSS_PATH"] = dlssDir;
        var streamlineDir = Path.Combine(CnfFolderPath, "streamline");
        if (Directory.Exists(streamlineDir))
            env["LARP_STREAMLINE_DIR"] = streamlineDir;

        if (_config.CnfHdrEnabled)
        {
            env["LARP_HDR"] = "1";
            if (!string.IsNullOrWhiteSpace(_config.CnfHdrPaperWhite))
                env["LARP_HDR_PAPER_WHITE"] = _config.CnfHdrPaperWhite.Trim();
            if (!string.IsNullOrWhiteSpace(_config.CnfHdrMaxNits))
                env["LARP_HDR_MAX_NITS"] = _config.CnfHdrMaxNits.Trim();
            CnfLog($"[HDR10] Ativado (LARP_HDR=1, PaperWhite={env.GetValueOrDefault("LARP_HDR_PAPER_WHITE", "150")})");
        }
        if (!string.IsNullOrWhiteSpace(_config.CnfFgBackend) &&
            !string.Equals(_config.CnfFgBackend, "auto", StringComparison.OrdinalIgnoreCase))
        {
            env["LARP_FG_BACKEND"] = _config.CnfFgBackend.Trim();
            CnfLog($"[FG-BACKEND] Forçado para: {_config.CnfFgBackend}");
        }

        if (_config.CnfMfgOptInEnabled && !string.IsNullOrWhiteSpace(_config.CnfMfgDllPath))
        {
            if (!File.Exists(_config.CnfMfgDllPath))
            {
                CnfLog($"[BLOQUEADO][OPT-IN MFG] DLL configurada não encontrada: {_config.CnfMfgDllPath}");
                LocBox.Show(this, string.Format(Localizer.T("A DLL MFG Opt-In não foi encontrada:\n{0}"), _config.CnfMfgDllPath), Localizer.T("Hive Queen — MFG Opt-In"), MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            var liveMfgSha = SecurityService.ComputeSha256(_config.CnfMfgDllPath);
            if (!string.Equals(liveMfgSha, _config.CnfMfgDllSha256, StringComparison.OrdinalIgnoreCase))
            {
                CnfLog($"[BLOQUEADO][OPT-IN MFG] Divergência SHA-256 em {_config.CnfMfgDllPath}! Esperado: {_config.CnfMfgDllSha256} | Atual: {liveMfgSha}");
                LocBox.Show(
                    this,
                    $"Lançamento BLOQUEADO: a DLL MFG foi modificada em disco!\n\n" +
                    $"Arquivo:  {_config.CnfMfgDllPath}\n" +
                    $"Esperado: {_config.CnfMfgDllSha256}\n" +
                    $"Atual:    {liveMfgSha}",
                    "Hive Queen — Bloqueio SHA-256 (MFG)",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }
            env["HIVEQUEEN_EXPLICIT_MFG_DLL"] = Path.GetFullPath(_config.CnfMfgDllPath);
            env["HIVEQUEEN_EXPLICIT_MFG_SHA256"] = liveMfgSha;
            CnfLog($"[OPT-IN MFG] DLL verificada ({liveMfgSha[..16]}...): {_config.CnfMfgDllPath}");
        }

        var args = $"run \"{gameExe}\" --console {consoleMode} --execute";

        var cts = new CancellationTokenSource();
        _cnfCts = cts;
        _cnfRunning = true;
        var autoStopped = false;
        _cnfNote = null;
        UpdateCnfState();

        CnfLog($"[FONTE]   {_config.CnfSourceDir}");
        CnfLog($"[BINÁRIO] {CnfExePath}");
        if (Directory.Exists(shaderDir)) CnfLog($"[SHADERS] {shaderDir}");
        CnfLog($"[JOGO]    {gameExe}");
        CnfLog($"> \"{CnfExePath}\" {args}");
        try
        {
            void Line(string line)
            {
                CnfLog(line);
                var plain = TerminalText.StripControlSequences(line).Trim();
                var exited = Regex.IsMatch(plain, @"^exit\s+-?\d+$", RegexOptions.IgnoreCase)
                             || plain.Contains("Press any key", StringComparison.OrdinalIgnoreCase);
                if (!autoStopped && exited)
                {
                    autoStopped = true;
                    cts.Cancel();
                }
            }
            var code = await ProcessRunner.RunInteractiveAsync(
                CnfExePath, args, CnfFolderPath, Line,
                send => { _cnfSend = send; }, cts.Token, environment: env);
            CnfLog(autoStopped
                ? $"larp.exe ({consoleMode}) encerrado: o jogo foi fechado."
                : $"larp.exe ({consoleMode}) finalizado com código {code}.");
        }
        catch (OperationCanceledException)
        {
            CnfLog(autoStopped
                ? $"larp.exe ({consoleMode}) encerrado: o jogo foi fechado."
                : $"larp.exe ({consoleMode}) interrompido.");
        }
        catch (Exception ex)
        {
            CnfLog("ERROR: " + ex.Message);
        }
        finally
        {
            _cnfSend = null;
            _cnfCts = null;
            cts.Dispose();
            _cnfRunning = false;
            await SharedSaveService.PostLaunchSyncAsync(Paths.HiveQueenLarpSlug, CnfFolderPath, _config, CnfLog);
            PortSettingsService.TryApplyStagedPresetIfReady(Paths.HiveQueenLarpSlug, CnfFolderPath);
            UpdateCnfState();
            LoadCnfSettings();
        }
    }

    private void CnfStop_Click(object sender, RoutedEventArgs e) => _cnfCts?.Cancel();

    private bool _cnfPreloadNext;

    private void CnfPreload_Click(object sender, RoutedEventArgs e)
    {
        CnfGearMenu.IsOpen = false;
        _cnfPreloadNext = true;
        _ = CnfLaunchDirectAsync("series-x");
    }

    /// <summary>
    /// Pipeline turbo: workers at normal priority while the title is held at its menu
    /// (upstream default is below-normal) and worker count scaled to CPU and RAM (~1 GB each).
    /// User-set variables always win.
    /// </summary>
    internal static void ApplyPipelineTurbo(IDictionary<string, string?> env, Action<string> log)
    {
        var logical = Environment.ProcessorCount;
        var ramGib = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >> 30;
        var threads = Math.Clamp(Math.Min(logical, (int)Math.Max(4, ramGib / 2)), 2, 32);
        if (Environment.GetEnvironmentVariable("LARP_PIPELINE_HOLD_PRIORITY") == null)
            env["LARP_PIPELINE_HOLD_PRIORITY"] = "normal";
        if (Environment.GetEnvironmentVariable("LARP_PRELOAD_THREADS") == null)
            env["LARP_PRELOAD_THREADS"] = threads.ToString();
        if (Environment.GetEnvironmentVariable("BOGDY_PIPELINE_HOLD_PRIORITY") == null)
            env["BOGDY_PIPELINE_HOLD_PRIORITY"] = "normal";
        if (Environment.GetEnvironmentVariable("BOGDY_PRELOAD_THREADS") == null)
            env["BOGDY_PRELOAD_THREADS"] = threads.ToString();
        log($"[PIPELINES] Turbo: {threads} workers (CPU {logical} / RAM {ramGib} GB), prioridade normal durante o carregamento.");
    }

    private static string? CnfSavesPath => FindSavesFolderIn(Path.Combine(CnfFolderPath, "data"));

    private static string CnfModsPath => Path.Combine(CnfFolderPath, "mods");

    private void RefreshCnfPaths()
    {
        if (CnfModsPathBox == null) return;
        CnfModsPathBox.Text = CnfModsPath;
        try
        {
            Directory.CreateDirectory(CnfModsPath);
            if (CnfModsOpenButton != null) CnfModsOpenButton.IsEnabled = true;
        }
        catch (Exception ex)
        {
            if (CnfModsOpenButton != null) CnfModsOpenButton.IsEnabled = false;
            CnfLog("The HiveQueen-Larp mods folder could not be created: " + ex.Message);
        }
    }

    private void CnfSaveOpen_Click(object sender, RoutedEventArgs e)
    {
        if (CnfSavesPath is string saves) OpenFolder(saves);
    }

    private void CnfSaveRefresh_Click(object sender, RoutedEventArgs e) => RefreshCnfPaths();

    private void CnfModsOpen_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(CnfModsPath);
        OpenFolder(CnfModsPath);
    }

    private void CnfInputBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter) return;
        e.Handled = true;
        SendCnfInput();
    }

    private void CnfSend_Click(object sender, RoutedEventArgs e) => SendCnfInput();

    private void SendCnfInput()
    {
        var text = CnfInputBox.Text;
        CnfInputBox.Clear();
        CnfLog($"> {text}");
        if (_cnfSend != null) _cnfSend(text);
        else CnfLog("(No script is running, so nothing received this.)");
    }
}
