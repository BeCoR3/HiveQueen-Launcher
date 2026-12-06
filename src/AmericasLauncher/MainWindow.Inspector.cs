// SPDX-License-Identifier: GPL-2.0-only
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using AmericasLauncher.Services;
using Microsoft.Win32;

namespace AmericasLauncher;

/// <summary>
/// Inspeção &amp; Mudanças (Repo &amp; Security Inspector):
/// - Pre-loaded repo selector (C:\Darner-HiveQueen, C:\CNF-Larp, C:\HiveQueen-Launcher) + folder picker
/// - Displays git status changed files, git log commits, and full diff viewer (git show / git diff)
/// - 1-click "Varredura de Segurança &amp; Integridade" (SHA-256 + Authenticode + source scan)
/// </summary>
public partial class MainWindow
{
    public sealed record InspectorCommitItem(string Hash, string Summary);

    private bool _inspectorBusy;
    private bool _inspectorInitialized;

    private void InitInspectorIfNeeded()
    {
        if (_inspectorInitialized || InspectorRepoBox == null) return;
        _inspectorInitialized = true;
        InspectorRepoBox.Items.Clear();
        foreach (var path in new[]
        {
            Paths.ResolveOriginPath("Darner-HiveQueen"),
            Paths.ResolveOriginPath("CNF-Larp"),
            Paths.ResolveOriginPath("HiveQueen-Launcher")
        })
        {
            InspectorRepoBox.Items.Add(path);
        }
        InspectorRepoBox.SelectedIndex = 0;
        _ = RefreshInspectorGitAsync();
    }

    private string CurrentInspectorRepo =>
        (InspectorRepoBox?.Text ?? "").Trim();

    private void InspectorRepo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_inspectorInitialized || !IsLoaded) return;
        Dispatcher.BeginInvoke(() => _ = RefreshInspectorGitAsync());
    }

    private void InspectorBrowseRepo_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Selecionar repositório Git para inspeção",
            InitialDirectory = Directory.Exists(CurrentInspectorRepo) ? CurrentInspectorRepo : @"C:\"
        };
        if (dlg.ShowDialog(this) != true || string.IsNullOrWhiteSpace(dlg.FolderName)) return;
        if (!InspectorRepoBox.Items.Contains(dlg.FolderName))
            InspectorRepoBox.Items.Add(dlg.FolderName);
        InspectorRepoBox.SelectedItem = dlg.FolderName;
        _ = RefreshInspectorGitAsync();
    }

    private async void InspectorRefreshGit_Click(object sender, RoutedEventArgs e) =>
        await RefreshInspectorGitAsync();

    private async Task RefreshInspectorGitAsync()
    {
        if (_inspectorBusy || InspectorStatusList == null) return;
        var repo = CurrentInspectorRepo;
        if (string.IsNullOrWhiteSpace(repo) || !Directory.Exists(repo))
        {
            InspectorSummaryText.Text = $"Pasta não encontrada: {repo}";
            InspectorStatusList.ItemsSource = Array.Empty<string>();
            InspectorCommitsList.ItemsSource = Array.Empty<InspectorCommitItem>();
            InspectorDiffBox.Text = "";
            return;
        }

        _inspectorBusy = true;
        InspectorSummaryText.Text = $"Carregando git status / log / diff de {repo}...";
        try
        {
            var statusTask = ProcessRunner.RunAndCaptureAsync("git", "status --short", repo);
            var logTask = ProcessRunner.RunAndCaptureAsync("git", "log -n 30 --oneline --no-decorate", repo);
            var diffTask = ProcessRunner.RunAndCaptureAsync("git", "diff HEAD", repo);
            await Task.WhenAll(statusTask, logTask, diffTask);

            var statusLines = statusTask.Result
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.TrimEnd('\r'))
                .ToList();
            if (statusLines.Count == 0) statusLines.Add("(working tree clean)");
            InspectorStatusList.ItemsSource = statusLines;

            var commits = new List<InspectorCommitItem>();
            foreach (var raw in logTask.Result.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var line = raw.Trim();
                var space = line.IndexOf(' ');
                if (space <= 0) continue;
                commits.Add(new InspectorCommitItem(line[..space], line[(space + 1)..]));
            }
            InspectorCommitsList.ItemsSource = commits;

            var diffText = diffTask.Result;
            if (string.IsNullOrWhiteSpace(diffText))
                diffText = "(Sem alterações locais não commitadas em 'git diff HEAD'. Clique em um commit à esquerda para ver 'git show <hash>'.)";
            InspectorDiffBox.Text = diffText;
            InspectorSummaryText.Text = $"Repositório: {repo} | {commits.Count} commit(s) recentes | Working tree: {(statusLines[0] == "(working tree clean)" ? "limpo" : $"{statusLines.Count} arquivo(s) alterados")}";
        }
        catch (Exception ex)
        {
            InspectorSummaryText.Text = "Erro ao ler Git: " + ex.Message;
        }
        finally
        {
            _inspectorBusy = false;
        }
    }

    private async void InspectorShowWorkingDiff_Click(object sender, RoutedEventArgs e)
    {
        var repo = CurrentInspectorRepo;
        if (!Directory.Exists(repo)) return;
        InspectorDiffHeaderText.Text = "DIFF ATUAL (git diff HEAD)";
        var diff = await ProcessRunner.RunAndCaptureAsync("git", "diff HEAD", repo);
        InspectorDiffBox.Text = string.IsNullOrWhiteSpace(diff) ? "(Sem alterações não commitadas em HEAD.)" : diff;
    }

    private async void InspectorCommits_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (InspectorCommitsList.SelectedItem is not InspectorCommitItem commit) return;
        var repo = CurrentInspectorRepo;
        if (!Directory.Exists(repo)) return;
        InspectorDiffHeaderText.Text = $"COMMIT {commit.Hash} — git show";
        InspectorDiffBox.Text = $"Carregando git show {commit.Hash}...";
        var output = await ProcessRunner.RunAndCaptureAsync("git", $"show --stat --patch {commit.Hash}", repo);
        InspectorDiffBox.Text = string.IsNullOrWhiteSpace(output) ? "(Sem saída do git show.)" : output;
    }

    private async void InspectorSecurityScan_Click(object sender, RoutedEventArgs e)
    {
        if (_inspectorBusy) return;
        var repo = CurrentInspectorRepo;
        _inspectorBusy = true;
        InspectorScanButton.IsEnabled = false;
        InspectorDiffHeaderText.Text = "RELATÓRIO — VARREDURA DE SEGURANÇA & INTEGRIDADE";
        InspectorDiffBox.Text = "Executando varredura de SHA-256, Authenticode e código-fonte...";
        InspectorSummaryText.Text = "Varredura de segurança em andamento...";

        try
        {
            var report = await SecurityService.RunSecurityAuditAsync(repo, NvidiaExe, _config.GameFolder);
            var sb = new StringBuilder();
            sb.AppendLine("================================================================================");
            sb.AppendLine($"HIVE QUEEN SECURITY & INTEGRITY AUDIT — {report.Timestamp:yyyy-MM-dd HH:mm:ss zzz}");
            sb.AppendLine($"Repositório inspecionado: {report.RepoPath}");
            sb.AppendLine($"Manifesto local: {SecurityService.ManifestPath}");
            sb.AppendLine("================================================================================");
            sb.AppendLine();
            sb.AppendLine("[1] BINÁRIOS & ASSINATURA AUTHENTICODE + SHA-256");
            sb.AppendLine("--------------------------------------------------------------------------------");
            foreach (var b in report.Binaries)
            {
                sb.AppendLine($"• {b.Label}");
                sb.AppendLine($"  Caminho:      {b.Path}");
                sb.AppendLine($"  Status:       {(b.Exists ? "Presente" : "AUSENTE")} | Manifesto: {b.ManifestStatus}");
                sb.AppendLine($"  SHA-256:      {b.Sha256}");
                sb.AppendLine($"  Authenticode: {b.AuthenticodeStatus} | Signatário: {b.Signer}");
            }

            sb.AppendLine();
            sb.AppendLine("[2] VARREDURA ESTÁTICA DE CÓDIGO-FONTE");
            sb.AppendLine("--------------------------------------------------------------------------------");
            var byCat = report.Findings.GroupBy(f => f.Category).OrderBy(g => g.Key).ToList();
            if (byCat.Count == 0)
            {
                sb.AppendLine("  Nenhuma ocorrência de URLs, LoadLibrary, powershell/cmd/curl, Registry ou Bidi oculto encontrada.");
            }
            else
            {
                sb.AppendLine("  Resumo por categoria:");
                foreach (var g in byCat)
                    sb.AppendLine($"    - {g.Key}: {g.Count()} ocorrência(s)");
                sb.AppendLine();
                foreach (var g in byCat)
                {
                    sb.AppendLine($"  --- {g.Key} ({g.Count()}) ---");
                    foreach (var f in g.Take(120))
                        sb.AppendLine($"    {f.File}:{f.Line}: {f.Snippet}");
                    if (g.Count() > 120)
                        sb.AppendLine($"    ... (+{g.Count() - 120} omitidas)");
                    sb.AppendLine();
                }
            }

            InspectorDiffBox.Text = sb.ToString();
            var bidiCount = report.Findings.Count(f => f.Category == "Hidden Unicode / Bidi");
            var mismatchCount = report.Binaries.Count(b => b.ManifestStatus == "MISMATCH!");
            InspectorSummaryText.Text =
                $"Varredura concluída: {report.Binaries.Count} binário(s) checados ({mismatchCount} divergência(s)), " +
                $"{report.Findings.Count} achado(s) no fonte (Bidi oculto: {bidiCount}).";
        }
        catch (Exception ex)
        {
            InspectorDiffBox.Text = "Erro na varredura: " + ex;
            InspectorSummaryText.Text = "Varredura falhou: " + ex.Message;
        }
        finally
        {
            _inspectorBusy = false;
            InspectorScanButton.IsEnabled = true;
        }
    }
}
