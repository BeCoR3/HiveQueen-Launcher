// SPDX-License-Identifier: GPL-2.0-only
using System.IO;

namespace AmericasLauncher.Services;

/// <summary>
/// Offline-hardened version metadata provider.
/// Remote GitHub release polling, binary swapping (*.update-old), and --wait-pid self-replace
/// have been permanently removed in Hive Queen Launcher.
/// </summary>
public sealed class LauncherUpdateService
{
    public const bool AutoUpdatePermanentlyDisabled = true;

    public static readonly string CurrentVersionString = GetCurrentVersion();

    private static string GetCurrentVersion()
    {
        var v = typeof(LauncherUpdateService).Assembly.GetName().Version;
        return v == null ? "0.0.0" : $"{v.Major}.{v.Minor}.{Math.Max(v.Build, 0)}";
    }

    private const string ExeName = "HiveQueen.exe";

    public static string InstallDir
    {
        get
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) exe = Path.Combine(AppContext.BaseDirectory, ExeName);
            return Path.GetDirectoryName(exe)!;
        }
    }

    public static bool CanSelfUpdate => false;
}
