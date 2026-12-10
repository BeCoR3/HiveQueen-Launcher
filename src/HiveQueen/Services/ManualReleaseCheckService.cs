// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HiveQueen.Services;

/// <summary>
/// Strictly manual, user-triggered GitHub Release checker (ZERO background checks, ZERO auto-update).
/// Fetches only the latest release metadata + release notes from the official BeCoR3 fork repository
/// and lets the user decide whether to open the release page.
/// </summary>
public static class ManualReleaseCheckService
{
    public const string LauncherRepo = "BeCoR3/HiveQueen-Launcher";
    public const string LarpRepo = "BeCoR3/HiveQueen-Larp";

    public static async Task CheckAndShowDialogAsync(
        Window owner,
        string repoSlug,
        string titleLabel,
        string currentVersion,
        Action<string>? log = null)
    {
        try
        {
            log?.Invoke($"[UPDATE-CHECK] Consultando última release manual em github.com/{repoSlug}...");
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("HiveQueenLauncher/2.0");

            var url = $"https://api.github.com/repos/{repoSlug}/releases/latest";
            using var resp = await http.GetAsync(url);
            if (!resp.IsSuccessStatusCode)
            {
                var msg = $"Nenhuma release publicada encontrada em github.com/{repoSlug} (HTTP {(int)resp.StatusCode}).";
                log?.Invoke("[UPDATE-CHECK] " + msg);
                LocBox.Show(owner, msg, $"Verificar Atualizações — {titleLabel}", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var tag = root.TryGetProperty("tag_name", out var t) ? (t.GetString() ?? "?") : "?";
            var name = root.TryGetProperty("name", out var n) ? (n.GetString() ?? tag) : tag;
            var body = root.TryGetProperty("body", out var b) ? (b.GetString() ?? "(sem notas de release)") : "(sem notas de release)";
            var htmlUrl = root.TryGetProperty("html_url", out var h) ? (h.GetString() ?? $"https://github.com/{repoSlug}/releases") : $"https://github.com/{repoSlug}/releases";
            var published = root.TryGetProperty("published_at", out var p) ? (p.GetString() ?? "") : "";

            var isSame = string.Equals(tag.TrimStart('v', 'V'), currentVersion.TrimStart('v', 'V'), StringComparison.OrdinalIgnoreCase);
            log?.Invoke($"[UPDATE-CHECK] {titleLabel}: instalado={currentVersion} | última release={tag}");

            ShowReleaseNotesDialog(owner, titleLabel, repoSlug, currentVersion, tag, name, published, body, htmlUrl, isSame);
        }
        catch (Exception ex)
        {
            var err = $"Não foi possível consultar github.com/{repoSlug} (offline ou sem acesso à internet):\n{ex.Message}";
            log?.Invoke("[UPDATE-CHECK] " + err);
            LocBox.Show(owner, err, $"Verificar Atualizações — {titleLabel}", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static void ShowReleaseNotesDialog(
        Window owner,
        string titleLabel,
        string repoSlug,
        string currentVersion,
        string latestTag,
        string releaseName,
        string publishedAt,
        string notes,
        string htmlUrl,
        bool isUpToDate)
    {
        var win = new Window
        {
            Owner = owner,
            Title = $"Verificar Atualizações — {titleLabel}",
            Width = 680,
            Height = 500,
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
                ? $"Você já está na versão mais recente ({latestTag})"
                : $"Nova versão disponível: {latestTag} (instalada: {currentVersion})",
            FontSize = 15,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(isUpToDate ? Color.FromRgb(0x4A, 0xDE, 0x80) : Color.FromRgb(0xFB, 0xBF, 0x24))
        });
        hStack.Children.Add(new TextBlock
        {
            Text = $"Repositório: github.com/{repoSlug}  ·  {releaseName}" + (string.IsNullOrWhiteSpace(publishedAt) ? "" : $"  ·  {publishedAt}"),
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
            Margin = new Thickness(0, 4, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });
        hStack.Children.Add(new TextBlock
        {
            Text = "Atualização 100% manual: nada é baixado ou instalado automaticamente. Leia as notas abaixo e decida se deseja atualizar.",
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
            Text = notes,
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

        var btnRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };
        var openBtn = new Button
        {
            Content = "Abrir Release no Navegador",
            Padding = new Thickness(16, 8, 16, 8),
            Margin = new Thickness(0, 0, 10, 0),
            Background = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B)),
            Foreground = new SolidColorBrush(Color.FromRgb(0x0B, 0x0D, 0x12)),
            FontWeight = FontWeights.Bold,
            BorderThickness = new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        openBtn.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(htmlUrl) { UseShellExecute = true }); } catch { /* ignore */ }
        };
        var closeBtn = new Button
        {
            Content = "Fechar",
            Padding = new Thickness(16, 8, 16, 8),
            Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x22, 0x33)),
            Foreground = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55)),
            BorderThickness = new Thickness(1),
            IsCancel = true,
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
}
