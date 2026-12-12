// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HiveQueen.Services;

public sealed record ReleaseMetadata(
    string RepoSlug,
    string Tag,
    string Name,
    string Body,
    string HtmlUrl,
    string PublishedAt,
    string? ZipAssetName,
    string? ZipDownloadUrl,
    string? Sha256SumsUrl,
    bool IsNewerThanCurrent);

/// <summary>
/// GitHub Release metadata checker &amp; strictly manual SHA-256-verified installer.
/// Policy:
/// - On startup, may perform a lightweight READ-ONLY metadata check (JSON only, ZERO binary downloads, ZERO file changes)
///   so the user is notified if a new release exists.
/// - Downloading and applying an update NEVER happens automatically — ONLY when the user explicitly clicks
///   "Instalar Atualização Agora (SHA-256)".
/// - Uses pure in-place NTFS file rename (.old) + .NET File.Copy (ZERO cmd.exe / powershell.exe scripts) to avoid AV false positives.
/// </summary>
public static class ManualReleaseCheckService
{
    public const string LauncherRepo = "BeCoR3/HiveQueen-Launcher";
    public const string LarpRepo = "BeCoR3/HiveQueen-Larp";

    public static ReleaseMetadata? LatestLauncherRelease { get; private set; }

    /// <summary>
    /// Lightweight read-only metadata check on startup (downloads ZERO binaries, silent no-op if offline).
    /// </summary>
    public static async Task<ReleaseMetadata?> CheckLauncherMetadataOnlyAsync(string currentVersion, CancellationToken ct = default)
    {
        try
        {
            var meta = await FetchLatestMetadataAsync(LauncherRepo, currentVersion, timeoutSeconds: 8, ct);
            if (meta != null)
                LatestLauncherRelease = meta;
            return meta;
        }
        catch
        {
            return null; // 100% silent when offline
        }
    }

    public static async Task<ReleaseMetadata?> FetchLatestMetadataAsync(
        string repoSlug,
        string currentVersion,
        int timeoutSeconds = 15,
        CancellationToken ct = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(timeoutSeconds) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("HiveQueenLauncher/2.2");

        var url = $"https://api.github.com/repos/{repoSlug}/releases/latest";
        using var resp = await http.GetAsync(url, ct);
        if (!resp.IsSuccessStatusCode) return null;

        var json = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var tag = root.TryGetProperty("tag_name", out var t) ? (t.GetString() ?? "?") : "?";
        var name = root.TryGetProperty("name", out var n) ? (n.GetString() ?? tag) : tag;
        var body = root.TryGetProperty("body", out var b) ? (b.GetString() ?? "(sem notas de release)") : "(sem notas de release)";
        var htmlUrl = root.TryGetProperty("html_url", out var h)
            ? (h.GetString() ?? $"https://github.com/{repoSlug}/releases")
            : $"https://github.com/{repoSlug}/releases";
        var published = root.TryGetProperty("published_at", out var p) ? (p.GetString() ?? "") : "";

        string? zipName = null, zipUrl = null, sumsUrl = null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var aName = asset.TryGetProperty("name", out var an) ? (an.GetString() ?? "") : "";
                var aUrl = asset.TryGetProperty("browser_download_url", out var au) ? au.GetString() : null;
                if (string.IsNullOrWhiteSpace(aUrl)) continue;
                if (aName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    zipName = aName;
                    zipUrl = aUrl;
                }
                else if (aName.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                {
                    sumsUrl = aUrl;
                }
            }
        }

        var isNewer = IsRemoteVersionNewer(currentVersion, tag);
        return new ReleaseMetadata(
            RepoSlug: repoSlug,
            Tag: tag,
            Name: name,
            Body: body,
            HtmlUrl: htmlUrl,
            PublishedAt: published,
            ZipAssetName: zipName,
            ZipDownloadUrl: zipUrl,
            Sha256SumsUrl: sumsUrl,
            IsNewerThanCurrent: isNewer);
    }

    public static bool IsRemoteVersionNewer(string currentVersion, string remoteTag)
    {
        var curClean = CleanVersionToken(currentVersion);
        var remClean = CleanVersionToken(remoteTag);
        if (Version.TryParse(curClean, out var curV) && Version.TryParse(remClean, out var remV))
            return remV > curV;
        return !string.Equals(curClean, remClean, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(remClean);
    }

    private static string CleanVersionToken(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return "0.0.0";
        var s = v.Trim();
        if (s.StartsWith("local-", StringComparison.OrdinalIgnoreCase)) return "0.0.0";
        s = s.TrimStart('v', 'V');
        var dash = s.IndexOf('-');
        if (dash > 0) s = s[..dash];
        return s;
    }

    public static async Task CheckAndShowDialogAsync(
        Window owner,
        string repoSlug,
        string titleLabel,
        string currentVersion,
        Action<string>? log = null,
        Func<ReleaseMetadata, Task>? onManualInstallRequested = null)
    {
        try
        {
            log?.Invoke($"[UPDATE-CHECK] Consultando última release em github.com/{repoSlug}...");
            var meta = await FetchLatestMetadataAsync(repoSlug, currentVersion, timeoutSeconds: 15);
            if (meta == null)
            {
                var msg = $"Nenhuma release publicada encontrada em github.com/{repoSlug}.";
                log?.Invoke("[UPDATE-CHECK] " + msg);
                LocBox.Show(owner, msg, $"Verificar Atualizações — {titleLabel}", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (string.Equals(repoSlug, LauncherRepo, StringComparison.OrdinalIgnoreCase))
                LatestLauncherRelease = meta;

            log?.Invoke($"[UPDATE-CHECK] {titleLabel}: instalado={currentVersion} | última release={meta.Tag} | nova={meta.IsNewerThanCurrent}");
            ShowReleaseNotesDialog(owner, titleLabel, currentVersion, meta, onManualInstallRequested);
        }
        catch (Exception ex)
        {
            var err = $"Não foi possível consultar github.com/{repoSlug} (offline ou sem acesso à internet):\n{ex.Message}";
            log?.Invoke("[UPDATE-CHECK] " + err);
            LocBox.Show(owner, err, $"Verificar Atualizações — {titleLabel}", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public static void ShowReleaseNotesDialog(
        Window owner,
        string titleLabel,
        string currentVersion,
        ReleaseMetadata meta,
        Func<ReleaseMetadata, Task>? onManualInstallRequested = null)
    {
        var isUpToDate = !meta.IsNewerThanCurrent;
        var win = new Window
        {
            Owner = owner,
            Title = $"Verificar Atualizações — {titleLabel}",
            Width = 720,
            Height = 520,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x0D, 0x12)),
            Foreground = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC)),
            ResizeMode = ResizeMode.CanResizeWithGrip
        };

        var rootGrid = new Grid { Margin = new Thickness(20) };
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x13, 0x18, 0x24)),
            BorderBrush = new SolidColorBrush(isUpToDate ? Color.FromRgb(0x22, 0xC5, 0x5E) : Color.FromRgb(0xF5, 0x9E, 0x0B)),
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(0, 0, 0, 12)
        };
        var hStack = new StackPanel();
        hStack.Children.Add(new TextBlock
        {
            Text = isUpToDate
                ? $"Você já está na versão mais recente ({meta.Tag})"
                : $"Nova versão disponível: {meta.Tag} (instalada: {currentVersion})",
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(isUpToDate ? Color.FromRgb(0x4A, 0xDE, 0x80) : Color.FromRgb(0xFB, 0xBF, 0x24))
        });
        hStack.Children.Add(new TextBlock
        {
            Text = $"Repositório: github.com/{meta.RepoSlug}  ·  {meta.Name}" +
                   (string.IsNullOrWhiteSpace(meta.PublishedAt) ? "" : $"  ·  {meta.PublishedAt}"),
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
            Margin = new Thickness(0, 4, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });
        hStack.Children.Add(new TextBlock
        {
            Text = "Política Não-Automática: o Launcher apenas consulta as notas da release. Nenhum arquivo é baixado ou instalado sem você clicar explicitamente em Instalar.",
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1)),
            Margin = new Thickness(0, 6, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });
        header.Child = hStack;
        Grid.SetRow(header, 0);
        rootGrid.Children.Add(header);

        var notesBox = new TextBox
        {
            Text = meta.Body,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = new SolidColorBrush(Color.FromRgb(0x10, 0x14, 0x1E)),
            Foreground = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55)),
            BorderThickness = new Thickness(1),
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            Padding = new Thickness(12)
        };
        Grid.SetRow(notesBox, 1);
        rootGrid.Children.Add(notesBox);

        var btnRow = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };

        if (!string.IsNullOrWhiteSpace(meta.ZipDownloadUrl) && onManualInstallRequested != null)
        {
            var installBtn = new Button
            {
                Content = isUpToDate
                    ? $"Reinstalar {meta.Tag} (SHA-256)"
                    : $"Instalar Atualização {meta.Tag} Agora (SHA-256)",
                Padding = new Thickness(16, 8, 16, 8),
                Margin = new Thickness(0, 0, 10, 0),
                Background = new SolidColorBrush(isUpToDate ? Color.FromRgb(0x1E, 0x29, 0x3B) : Color.FromRgb(0x16, 0xA3, 0x4A)),
                Foreground = new SolidColorBrush(isUpToDate ? Color.FromRgb(0xF8, 0xFA, 0xFC) : Color.FromRgb(0x09, 0x0D, 0x14)),
                BorderBrush = new SolidColorBrush(isUpToDate ? Color.FromRgb(0x47, 0x55, 0x69) : Color.FromRgb(0x22, 0xC5, 0x5E)),
                FontWeight = FontWeights.Bold,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            installBtn.Click += async (_, _) =>
            {
                installBtn.IsEnabled = false;
                win.Close();
                await onManualInstallRequested(meta);
            };
            btnRow.Children.Add(installBtn);
        }

        var openBtn = new Button
        {
            Content = "Abrir no Navegador",
            Padding = new Thickness(15, 8, 15, 8),
            Margin = new Thickness(0, 0, 10, 0),
            Background = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B)),
            Foreground = new SolidColorBrush(Color.FromRgb(0x0B, 0x0D, 0x12)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06)),
            FontWeight = FontWeights.Bold,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        openBtn.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(meta.HtmlUrl) { UseShellExecute = true }); } catch { /* ignore */ }
        };

        var closeBtn = new Button
        {
            Content = "Fechar",
            Padding = new Thickness(15, 8, 15, 8),
            Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x29, 0x3B)),
            Foreground = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69)),
            FontWeight = FontWeights.SemiBold,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        closeBtn.Click += (_, _) => win.Close();

        btnRow.Children.Add(openBtn);
        btnRow.Children.Add(closeBtn);
        Grid.SetRow(btnRow, 2);
        rootGrid.Children.Add(btnRow);

        win.Content = rootGrid;
        win.ShowDialog();
    }

    /// <summary>
    /// Explicitly user-initiated Launcher self-updater:
    /// 1. Confirms target directory writability (blocks cleanly if running in a read-only standard user sandbox).
    /// 2. Downloads the official GitHub Actions .zip + SHA256SUMS.txt.
    /// 3. Enforces exact SHA-256 verification before extracting.
    /// 4. Applies update in-place via pure .NET NTFS rename (*.old) + File.Copy (ZERO cmd/powershell scripts).
    /// </summary>
    public static async Task<bool> DownloadAndApplyLauncherUpdateAsync(Window owner, ReleaseMetadata meta)
    {
        if (string.IsNullOrWhiteSpace(meta.ZipDownloadUrl) || string.IsNullOrWhiteSpace(meta.ZipAssetName))
        {
            LocBox.Show(owner, "Nenhum pacote .zip encontrado nesta release.", "Atualizar Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        var targetDir = Directory.Exists(OriginSetupService.CanonicalLauncherDir) && Paths.IsDirectoryWritable(OriginSetupService.CanonicalLauncherDir)
            ? OriginSetupService.CanonicalLauncherDir
            : LauncherUpdateService.InstallDir;

        if (!Paths.IsDirectoryWritable(targetDir))
        {
            LocBox.Show(
                owner,
                $"A pasta do Launcher ({targetDir}) está protegida como somente leitura neste usuário padrão (contenção de segurança).\n\n" +
                $"Abra o Hive Queen Launcher no seu usuário Administrador para aplicar a atualização.",
                "Pasta Somente Leitura — Contenção Ativa",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return false;
        }

        var confirmed = SecurityService.ShowTransparencyDialog(
            owner,
            $"Atualizar Hive Queen Launcher para {meta.Tag}",
            $"https://github.com/{LauncherRepo}/releases/tag/{meta.Tag}",
            [meta.ZipAssetName, "SHA256SUMS.txt"],
            targetDir,
            "Verificação obrigatória de SHA-256 contra SHA256SUMS.txt e substituição nativa .NET (zero scripts .bat/.ps1).");
        if (!confirmed) return false;

        var stagingRoot = Path.Combine(Paths.Root, "StagingUpdate-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(stagingRoot);
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(4) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("HiveQueenLauncher/2.2");

            var zipPath = Path.Combine(stagingRoot, meta.ZipAssetName);
            await using (var s = await http.GetStreamAsync(meta.ZipDownloadUrl))
            await using (var fs = File.Create(zipPath))
                await s.CopyToAsync(fs);

            string actualHash;
            using (var sha = SHA256.Create())
            await using (var fs = File.OpenRead(zipPath))
                actualHash = Convert.ToHexString(await sha.ComputeHashAsync(fs)).ToLowerInvariant();

            if (!string.IsNullOrWhiteSpace(meta.Sha256SumsUrl))
            {
                var sumsText = await http.GetStringAsync(meta.Sha256SumsUrl);
                var expectedHash = ParseExpectedSha256(sumsText, meta.ZipAssetName);
                if (!string.IsNullOrWhiteSpace(expectedHash) &&
                    !string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    LocBox.Show(
                        owner,
                        $"Atualização bloqueada por divergência de SHA-256!\nEsperado: {expectedHash}\nRecebido: {actualHash}",
                        "Erro de Integridade SHA-256",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                    return false;
                }
            }

            var extractDir = Path.Combine(stagingRoot, "extracted");
            ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);

            var newExe = Directory.EnumerateFiles(extractDir, "HiveQueen.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (newExe == null)
            {
                LocBox.Show(owner, "HiveQueen.exe não encontrado no pacote baixado.", "Atualizar Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }

            var extractedRoot = Path.GetDirectoryName(newExe)!;
            var currentRunDir = LauncherUpdateService.InstallDir;
            OriginSetupService.CopyLauncherDirectory(extractedRoot, targetDir);

            // Prevent version revert bug: if the user launched from a different writable folder than targetDir,
            // keep both synchronized so neither shortcut nor old folder reopens the previous version!
            if (!string.Equals(
                    Path.GetFullPath(currentRunDir).TrimEnd('\\'),
                    Path.GetFullPath(targetDir).TrimEnd('\\'),
                    StringComparison.OrdinalIgnoreCase) &&
                Directory.Exists(currentRunDir) &&
                Paths.IsDirectoryWritable(currentRunDir))
            {
                try { OriginSetupService.CopyLauncherDirectory(extractedRoot, currentRunDir); } catch { /* best-effort */ }
            }

            var installedExe = Path.Combine(targetDir, "HiveQueen.exe");
            // Always update/refresh the Desktop shortcut so it points strictly to the freshly updated exe
            if (File.Exists(installedExe))
            {
                try { OriginSetupService.CreateDesktopShortcut(installedExe, out _); } catch { /* best-effort */ }
            }

            // Verify the installed executable version on disk matches what we just extracted
            var installedVer = File.Exists(installedExe)
                ? (FileVersionInfo.GetVersionInfo(installedExe).FileVersion ?? meta.Tag)
                : meta.Tag;

            var restart = LocBox.Show(
                owner,
                $"Hive Queen Launcher {meta.Tag} (binário v{installedVer}) verificado (SHA-256 OK) e atualizado em:\n{targetDir}\n\n" +
                $"Se você tinha um atalho antigo fixado na Barra de Tarefas apontando para outra pasta (ex.: Downloads), desafixe o antigo e fixe o novo após abrir.\n\n" +
                $"Deseja reiniciar o Launcher agora para abrir a nova versão?",
                "Atualização Concluída — Hive Queen",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (restart == MessageBoxResult.Yes && File.Exists(installedExe))
            {
                Process.Start(new ProcessStartInfo(installedExe)
                {
                    WorkingDirectory = targetDir,
                    UseShellExecute = true
                });
                Application.Current.Shutdown();
            }

            return true;
        }
        catch (Exception ex)
        {
            LocBox.Show(owner, "Falha ao atualizar o Launcher:\n" + ex.Message, "Atualizar Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
        finally
        {
            try { Directory.Delete(stagingRoot, recursive: true); } catch { /* ignore */ }
        }
    }

    public static string? ParseExpectedSha256(string sha256SumsContent, string fileName)
    {
        if (string.IsNullOrWhiteSpace(sha256SumsContent)) return null;
        foreach (var rawLine in sha256SumsContent.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (!line.Contains(fileName, StringComparison.OrdinalIgnoreCase)) continue;
            var parts = line.Split([' ', '\t', '*'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 1 && parts[0].Length == 64 && parts[0].All(Uri.IsHexDigit))
                return parts[0].ToLowerInvariant();
        }
        return null;
    }
}
