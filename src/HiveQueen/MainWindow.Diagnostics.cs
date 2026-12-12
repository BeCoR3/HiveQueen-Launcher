// SPDX-License-Identifier: GPL-2.0-only
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HiveQueen.Services;

namespace HiveQueen;

public partial class MainWindow
{
    private PerformanceDiagnosticsReport? _lastDiagnosticsReport;

    private void SwitchSettingsSubTab(bool showDiagnostics)
    {
        if (SettingsGeneralPanel == null || SettingsDiagnosticsPanel == null) return;

        SettingsGeneralPanel.Visibility = showDiagnostics ? Visibility.Collapsed : Visibility.Visible;
        SettingsDiagnosticsPanel.Visibility = showDiagnostics ? Visibility.Visible : Visibility.Collapsed;

        var primaryStyle = FindResource("HoneyPrimaryButton") as Style;
        var secondaryStyle = FindResource("SecondaryButton") as Style;
        if (SettingsTabGeneralButton != null && primaryStyle != null && secondaryStyle != null)
            SettingsTabGeneralButton.Style = showDiagnostics ? secondaryStyle : primaryStyle;
        if (SettingsTabDiagnosticsButton != null && primaryStyle != null && secondaryStyle != null)
            SettingsTabDiagnosticsButton.Style = showDiagnostics ? primaryStyle : secondaryStyle;
    }

    private void SettingsTabGeneral_Click(object sender, RoutedEventArgs e)
    {
        SwitchSettingsSubTab(showDiagnostics: false);
    }

    private void SettingsTabDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        SwitchSettingsSubTab(showDiagnostics: true);
    }

    private async void RunPerformanceDiagnostics_Click(object sender, RoutedEventArgs e)
    {
        await RunPerformanceDiagnosticsAsync();
    }

    private async Task RunPerformanceDiagnosticsAsync()
    {
        if (RunDiagnosticsButton != null)
            RunDiagnosticsButton.IsEnabled = false;

        if (DiagnosticsRigSummaryText != null)
            DiagnosticsRigSummaryText.Text = Localizer.T("Analyzing hardware, Windows settings, drivers, and port configuration...");

        try
        {
            var report = await Task.Run(() => PerformanceDiagnosticsService.RunFullDiagnostics(_config));
            _lastDiagnosticsReport = report;

            if (DiagnosticsRigSummaryText != null)
            {
                var hybridNote = report.HasHybridGraphics
                    ? Localizer.T("  ·  [Hybrid iGPU + dGPU detected!]")
                    : "";
                DiagnosticsRigSummaryText.Text = $"{report.Rig.SummaryLine}{hybridNote}";
            }

            if (DiagnosticsCountersPanel != null)
                DiagnosticsCountersPanel.Visibility = Visibility.Visible;
            if (DiagnosticsCriticalCountText != null)
                DiagnosticsCriticalCountText.Text = Localizer.T($"{report.CriticalCount} Critical");
            if (DiagnosticsWarnCountText != null)
                DiagnosticsWarnCountText.Text = Localizer.T($"{report.WarnCount} Warning");
            if (DiagnosticsOkCountText != null)
                DiagnosticsOkCountText.Text = Localizer.T($"{report.OkCount} OK");

            if (DiagnosticsResultsList != null)
                DiagnosticsResultsList.ItemsSource = report.Checks;
        }
        catch (Exception ex)
        {
            ShowDiagnosticsFeedback(Localizer.T($"Diagnostics failed: {ex.Message}"), isError: true);
        }
        finally
        {
            if (RunDiagnosticsButton != null)
                RunDiagnosticsButton.IsEnabled = true;
        }
    }

    private async void DiagnosticsApplyFix_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: DiagnosticCheckResult item } || !item.HasFix)
            return;

        if (string.Equals(item.FixActionId, "fix_precompile_pipelines", StringComparison.OrdinalIgnoreCase))
        {
            if (CnfNavButton != null) CnfNavButton.IsChecked = true;
            CnfPreload_Click(sender, e);
            return;
        }

        var outcome = PerformanceDiagnosticsService.ApplySafeFix(item.FixActionId, _config);
        ShowDiagnosticsFeedback(outcome.Message, isError: !outcome.Success);

        if (outcome.Success && outcome.ShouldRerunDiagnostics)
        {
            RefreshCnfRatingAndConfigCard();
            await RunPerformanceDiagnosticsAsync();
        }
    }

    private void DiagnosticsOpenTutorial_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: DiagnosticCheckResult item } || !item.HasTutorial)
            return;

        ShowDiagnosticsTutorial(
            string.IsNullOrWhiteSpace(item.TutorialTitle) ? item.Title : item.TutorialTitle,
            item.TutorialSteps);
    }

    private void DiagnosticsShowFpsDropGuide_Click(object sender, RoutedEventArgs e)
    {
        var rig = _lastDiagnosticsReport?.Rig ?? HardwareProbeService.DetectLocalHardwareOptIn();
        ShowDiagnosticsTutorial(
            Localizer.T("Severe FPS Drop Checklist (4–7 FPS on Strong GPUs)"),
            PerformanceDiagnosticsService.GetSevereFpsDropChecklist(rig));
    }

    private void DiagnosticsCloseTutorial_Click(object sender, RoutedEventArgs e)
    {
        if (DiagnosticsTutorialCard != null)
            DiagnosticsTutorialCard.Visibility = Visibility.Collapsed;
    }

    private void ShowDiagnosticsTutorial(string title, string body)
    {
        if (DiagnosticsTutorialTitleText != null)
            DiagnosticsTutorialTitleText.Text = title;
        if (DiagnosticsTutorialBodyBox != null)
            DiagnosticsTutorialBodyBox.Text = body;
        if (DiagnosticsTutorialCard != null)
            DiagnosticsTutorialCard.Visibility = Visibility.Visible;
    }

    private void ShowDiagnosticsFeedback(string message, bool isError)
    {
        if (DiagnosticsActionFeedbackText == null) return;
        DiagnosticsActionFeedbackText.Text = message;
        DiagnosticsActionFeedbackText.Foreground = new SolidColorBrush(
            isError ? Color.FromRgb(0xFC, 0xA5, 0xA5) : Color.FromRgb(0x4A, 0xDE, 0x80));
        DiagnosticsActionFeedbackText.Visibility = Visibility.Visible;
    }
}
