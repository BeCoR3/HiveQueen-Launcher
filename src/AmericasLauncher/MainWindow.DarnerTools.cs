// SPDX-License-Identifier: GPL-2.0-only
using System.Diagnostics;
using System.IO;
using System.Windows;
using AmericasLauncher.Services;

namespace AmericasLauncher;

/// <summary>
/// Darner's official vendor SDK commands (darner get-dlss, darner get-fsr) with explicit
/// Transparency Confirmation Dialogs and SHA-256 integrity checks.
/// </summary>
public partial class MainWindow
{
    private void NvGetDlss_Click(object sender, RoutedEventArgs e)
    {
        if (!NvidiaInstalled)
        {
            LocBox.Show("Configure a pasta de darner.exe ou compile localmente primeiro.", "Darner", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var ok = SecurityService.ShowTransparencyDialog(
            this,
            "Obter SDK oficial NVIDIA DLSS via 'darner.exe get-dlss'",
            "https://github.com/NVIDIA-RTX/Streamline",
            ["nvngx_dlss.dll", "nvngx_dlssg.dll", "sl.*.dll"],
            _config.NvidiaFolder,
            "Verificação de SHA-256 + assinatura Authenticode NVIDIA executada por darner-hivequeen (sem -SkipSignatureCheck).");
        if (!ok) return;
        RunDarnerCommand("get-dlss");
    }

    private void NvGetFsr_Click(object sender, RoutedEventArgs e)
    {
        if (!NvidiaInstalled)
        {
            LocBox.Show("Configure a pasta de darner.exe ou compile localmente primeiro.", "Darner", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var ok = SecurityService.ShowTransparencyDialog(
            this,
            "Obter SDK oficial AMD FidelityFX FSR via 'darner.exe get-fsr'",
            "https://raw.githubusercontent.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK",
            ["amd_fidelityfx_dx12.dll", "amd_fidelityfx_framegeneration_dx12.dll", "amd_fidelityfx_upscaler_dx12.dll"],
            _config.NvidiaFolder,
            "Verificação de SHA-256 + assinatura Authenticode AMD (Advanced Micro Devices) executada por darner-hivequeen.");
        if (!ok) return;
        RunDarnerCommand("get-fsr");
    }

    /// <summary>Runs "darner.exe &lt;command&gt;" after verifying SHA-256 against the local manifest.</summary>
    private void RunDarnerCommand(string command)
    {
        if (!SecurityService.VerifyBinaryBeforeLaunch(this, "darner", NvidiaExe, "local-darner", NvidiaLog))
            return;
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", $"/k \"\"{NvidiaExe}\" {command}\"")
            {
                UseShellExecute = true,
                WorkingDirectory = _config.NvidiaFolder
            });
        }
        catch (Exception ex)
        {
            LocBox.Show("Could not start darner.exe: " + ex.Message, "Darner", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void NvOpenSettingsTxt_Click(object sender, RoutedEventArgs e)
    {
        var path = NvSettingsPath();
        if (!File.Exists(path))
        {
            LocBox.Show("darner-settings.txt does not exist yet. Start Darner once: the game creates it.", "Darner", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            LocBox.Show("Could not open the file: " + ex.Message, "Darner", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
